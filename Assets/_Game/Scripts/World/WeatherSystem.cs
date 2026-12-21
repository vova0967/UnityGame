using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class WeatherPreset
{
    public WeatherType type = WeatherType.Clear;

    [Min(0f)]
    public float selectionWeight = 1f;

    [Tooltip("Minimum and maximum duration of this weather in IN-GAME minutes.")]
    public Vector2 durationGameMinutes =
        new Vector2(180f, 480f);

    [Range(0f, 1.5f)]
    public float sunIntensityMultiplier = 1f;

    [Tooltip("Optional rain/fog/storm VFX prefab. No extra HDRP Volume Profile is used.")]
    public GameObject effectsPrefab;

    [Tooltip("Optional looping ambience for this weather.")]
    public AudioClip ambientLoop;

    [Range(0f, 1f)]
    public float ambientVolume = 0.5f;
}

[DefaultExecutionOrder(-200)]
public sealed class WeatherSystem : MonoBehaviour
{
    public static WeatherSystem Instance { get; private set; }

#if UNITY_EDITOR
    // Only the explicit Play Mode diagnostic delays individual weather outputs.
    public enum RainStage { Baseline, Atmosphere, Sound, Drops, Splashes, Globals, Terrain, Materials }
    public static RainStage? MeasuringRain { get; set; }
    public static bool HoldUntil(RainStage stage) =>
        MeasuringRain.HasValue && MeasuringRain.Value < stage;
#endif

    [Header("References")]
    [SerializeField] private GameTimeSystem timeSystem;
    [SerializeField] private Transform effectsAnchor;

    [Header("Automatic Weather")]
    [SerializeField] private bool automaticWeather = true;
    [SerializeField] private WeatherType startingWeather = WeatherType.Clear;

    [Tooltip("Real seconds used to blend from one weather state to another.")]
    [SerializeField, Min(0.1f)] private float visualTransitionSeconds = 12f;

    [Header("Presets")]
    [SerializeField] private List<WeatherPreset> presets =
        new List<WeatherPreset>();

    [Header("Persistence")]
    [SerializeField] private bool keepAcrossScenes = true;

    [Header("Legacy Weather Audio")]
    [Tooltip("Old single ambientLoop system. Keep disabled when using WeatherAudioController.")]
    [SerializeField] private bool useLegacyAmbientLoop = false;

    private AudioSource weatherAudio;
    private GameObject currentEffects;

    private WeatherPreset currentPreset;
    private WeatherPreset targetPreset;

    private float transitionT = 1f;
    private float transitionStartSunMultiplier = 1f;
    private float targetSunMultiplier = 1f;

    private double nextWeatherChangeAtGameMinute =
        double.PositiveInfinity;

    public event Action<WeatherType, WeatherType> WeatherTransitionStarted;
    public event Action<WeatherType> WeatherChanged;

    public WeatherType CurrentWeather =>
        currentPreset != null
            ? currentPreset.type
            : startingWeather;

    public WeatherType TargetWeather =>
        targetPreset != null
            ? targetPreset.type
            : CurrentWeather;

    public bool IsTransitioning => transitionT < 0.9999f;
    public float Transition01 => transitionT;
    public float VisualTransitionSeconds => visualTransitionSeconds;

    public float CurrentSunIntensityMultiplier { get; private set; } = 1f;

    public float CurrentMoonIntensityMultiplier =>
        GetBlendedWeatherMultiplier(GetMoonMultiplier);

    public float CurrentStarVisibilityMultiplier =>
        GetBlendedWeatherMultiplier(GetStarMultiplier);

    public float CurrentNightSkyBrightnessMultiplier =>
        GetBlendedWeatherMultiplier(GetNightSkyMultiplier);

    public bool AutomaticWeather => automaticWeather;

    private void Reset()
    {
        EnsureDefaultPresets();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);

        ResolveReferences();
        EnsureDefaultPresets();
        EnsureRuntimeObjects();

        SceneManager.sceneLoaded += HandleSceneLoaded;

        WeatherPreset start =
            FindPreset(startingWeather) ??
            (presets.Count > 0 ? presets[0] : null);

        if (start != null)
            ApplyWeather(start, true);
    }

    private void Start()
    {
        ScheduleNextWeather();
    }

    private void Update()
    {
        if (timeSystem == null)
            timeSystem = GameTimeSystem.Instance;

        UpdateTransition();

        if (automaticWeather &&
            timeSystem != null &&
            timeSystem.TotalGameMinutes >= nextWeatherChangeAtGameMinute)
        {
            SelectNextRandomWeather();
        }
    }

    public void SetAutomaticWeather(bool enabled)
    {
        automaticWeather = enabled;

        if (enabled)
            ScheduleNextWeather();
        else
            nextWeatherChangeAtGameMinute = double.PositiveInfinity;
    }

    public void SetWeather(WeatherType type)
    {
        WeatherPreset preset = FindPreset(type);

        if (preset == null)
            return;

        ApplyWeather(preset, false);
        ScheduleNextWeatherFor(preset);
    }

    public void SetWeatherImmediate(WeatherType type)
    {
        WeatherPreset preset = FindPreset(type);

        if (preset == null)
            return;

        ApplyWeather(preset, true);
        ScheduleNextWeatherFor(preset);
    }

    public void ForceNextRandomWeather()
    {
        SelectNextRandomWeather();
    }

    public void EnsureDefaultPresets()
    {
        if (presets != null && presets.Count > 0)
            return;

        presets = new List<WeatherPreset>
        {
            CreatePreset(WeatherType.Clear,     45f, 240f, 720f, 1.00f),
            CreatePreset(WeatherType.Cloudy,    30f, 180f, 480f, 0.55f),
            CreatePreset(WeatherType.Rain,      15f,  90f, 240f, 0.28f),
            CreatePreset(WeatherType.HeavyRain,  6f,  45f, 120f, 0.16f),
            CreatePreset(WeatherType.Storm,      2f,  30f,  90f, 0.07f),
            CreatePreset(WeatherType.Fog,         8f,  60f, 180f, 0.40f)
        };
    }

    public void ApplyRecommendedAtmospherePresets()
    {
        EnsureDefaultPresets();

        if (presets == null)
            return;

        for (int i = 0; i < presets.Count; i++)
        {
            WeatherPreset preset = presets[i];

            if (preset == null)
                continue;

            switch (preset.type)
            {
                case WeatherType.Clear:
                    preset.sunIntensityMultiplier = 1.00f;
                    break;

                case WeatherType.Cloudy:
                    preset.sunIntensityMultiplier = 0.55f;
                    break;

                case WeatherType.Rain:
                    preset.sunIntensityMultiplier = 0.28f;
                    break;

                case WeatherType.HeavyRain:
                    preset.sunIntensityMultiplier = 0.16f;
                    break;

                case WeatherType.Storm:
                    preset.sunIntensityMultiplier = 0.07f;
                    break;

                case WeatherType.Fog:
                    preset.sunIntensityMultiplier = 0.40f;
                    break;
            }
        }
    }

    private static WeatherPreset CreatePreset(
        WeatherType type,
        float weight,
        float minMinutes,
        float maxMinutes,
        float sunMultiplier)
    {
        return new WeatherPreset
        {
            type = type,
            selectionWeight = weight,
            durationGameMinutes = new Vector2(minMinutes, maxMinutes),
            sunIntensityMultiplier = sunMultiplier,
            ambientVolume = 0.5f
        };
    }

    private void ApplyWeather(WeatherPreset preset, bool immediate)
    {
        if (preset == null)
            return;

        WeatherType fromWeather = CurrentWeather;

        targetPreset = preset;
        targetSunMultiplier = Mathf.Max(0f, preset.sunIntensityMultiplier);

        if (immediate || currentPreset == null)
        {
            currentPreset = preset;
            transitionT = 1f;
            CurrentSunIntensityMultiplier = targetSunMultiplier;

            SetEffects(preset);
            SetWeatherAudio(preset);

            WeatherChanged?.Invoke(currentPreset.type);
            return;
        }

        if (currentPreset.type == preset.type && !IsTransitioning)
            return;

        transitionStartSunMultiplier = CurrentSunIntensityMultiplier;
        transitionT = 0f;

        SetEffects(preset);
        SetWeatherAudio(preset);

        WeatherTransitionStarted?.Invoke(fromWeather, preset.type);
    }

    private void UpdateTransition()
    {
        if (targetPreset == null || transitionT >= 1f)
            return;

        float duration = Mathf.Max(0.1f, visualTransitionSeconds);

        transitionT = Mathf.Clamp01(
            transitionT + Time.deltaTime / duration
        );

        float eased = Mathf.SmoothStep(0f, 1f, transitionT);

        CurrentSunIntensityMultiplier = Mathf.Lerp(
            transitionStartSunMultiplier,
            targetSunMultiplier,
            eased
        );

        if (transitionT >= 1f)
        {
            currentPreset = targetPreset;
            CurrentSunIntensityMultiplier = targetSunMultiplier;
            WeatherChanged?.Invoke(currentPreset.type);
        }
    }

    private float GetBlendedWeatherMultiplier(
        Func<WeatherType, float> evaluator)
    {
        if (evaluator == null)
            return 1f;

        WeatherType fromType = CurrentWeather;
        WeatherType toType = TargetWeather;

        float from = evaluator(fromType);
        float to = evaluator(toType);

        if (!IsTransitioning || fromType == toType)
            return to;

        float eased = Mathf.SmoothStep(0f, 1f, transitionT);
        return Mathf.Lerp(from, to, eased);
    }

    private static float GetMoonMultiplier(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy:    return 0.40f;
            case WeatherType.Rain:      return 0.15f;
            case WeatherType.HeavyRain: return 0.06f;
            case WeatherType.Storm:     return 0.02f;
            case WeatherType.Fog:       return 0.18f;
            default:                    return 1f;
        }
    }

    private static float GetStarMultiplier(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy:    return 0.25f;
            case WeatherType.Rain:      return 0.03f;
            case WeatherType.HeavyRain: return 0f;
            case WeatherType.Storm:     return 0f;
            case WeatherType.Fog:       return 0.08f;
            default:                    return 1f;
        }
    }

    private static float GetNightSkyMultiplier(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy:    return 0.72f;
            case WeatherType.Rain:      return 0.56f;
            case WeatherType.HeavyRain: return 0.44f;
            case WeatherType.Storm:     return 0.30f;
            case WeatherType.Fog:       return 0.62f;
            default:                    return 1f;
        }
    }

    private void SelectNextRandomWeather()
    {
        WeatherPreset next = PickWeightedPreset();

        if (next == null)
        {
            ScheduleNextWeather();
            return;
        }

        ApplyWeather(next, false);
        ScheduleNextWeatherFor(next);
    }

    private WeatherPreset PickWeightedPreset()
    {
        if (presets == null || presets.Count == 0)
            return null;

        float totalWeight = 0f;

        for (int i = 0; i < presets.Count; i++)
        {
            WeatherPreset preset = presets[i];

            if (preset == null || preset.selectionWeight <= 0f)
                continue;

            if (presets.Count > 1 &&
                preset.type == TargetWeather)
            {
                continue;
            }

            totalWeight += preset.selectionWeight;
        }

        if (totalWeight <= 0f)
            return presets[0];

        float roll = UnityEngine.Random.Range(0f, totalWeight);

        for (int i = 0; i < presets.Count; i++)
        {
            WeatherPreset preset = presets[i];

            if (preset == null || preset.selectionWeight <= 0f)
                continue;

            if (presets.Count > 1 &&
                preset.type == TargetWeather)
            {
                continue;
            }

            roll -= preset.selectionWeight;

            if (roll <= 0f)
                return preset;
        }

        return presets[presets.Count - 1];
    }

    private void ScheduleNextWeather()
    {
        ScheduleNextWeatherFor(targetPreset ?? currentPreset);
    }

    private void ScheduleNextWeatherFor(WeatherPreset preset)
    {
        if (!automaticWeather || timeSystem == null || preset == null)
        {
            nextWeatherChangeAtGameMinute = double.PositiveInfinity;
            return;
        }

        float min = Mathf.Max(
            1f,
            Mathf.Min(
                preset.durationGameMinutes.x,
                preset.durationGameMinutes.y
            )
        );

        float max = Mathf.Max(
            min,
            Mathf.Max(
                preset.durationGameMinutes.x,
                preset.durationGameMinutes.y
            )
        );

        float duration = UnityEngine.Random.Range(min, max);

        nextWeatherChangeAtGameMinute =
            timeSystem.TotalGameMinutes + duration;
    }

    private WeatherPreset FindPreset(WeatherType type)
    {
        if (presets == null)
            return null;

        for (int i = 0; i < presets.Count; i++)
        {
            if (presets[i] != null &&
                presets[i].type == type)
            {
                return presets[i];
            }
        }

        return null;
    }

    private void SetEffects(WeatherPreset preset)
    {
        if (currentEffects != null)
        {
            Destroy(currentEffects);
            currentEffects = null;
        }

        if (preset == null || preset.effectsPrefab == null)
            return;

        ResolveEffectsAnchor();

        Transform parent =
            effectsAnchor != null
                ? effectsAnchor
                : transform;

        currentEffects =
            Instantiate(preset.effectsPrefab, parent);

        currentEffects.transform.localPosition = Vector3.zero;
        currentEffects.transform.localRotation = Quaternion.identity;
    }

    private void SetWeatherAudio(WeatherPreset preset)
    {
        if (!useLegacyAmbientLoop)
        {
            if (weatherAudio != null)
            {
                weatherAudio.Stop();
                weatherAudio.clip = null;
                weatherAudio.volume = 0f;
            }

            return;
        }

        EnsureRuntimeObjects();

        AudioClip clip =
            preset != null
                ? preset.ambientLoop
                : null;

        if (weatherAudio.clip == clip)
        {
            weatherAudio.volume =
                preset != null ? preset.ambientVolume : 0f;
            return;
        }

        weatherAudio.Stop();
        weatherAudio.clip = clip;
        weatherAudio.volume =
            preset != null ? preset.ambientVolume : 0f;

        if (clip != null)
            weatherAudio.Play();
    }

    private void ResolveReferences()
    {
        if (timeSystem == null)
            timeSystem = GameTimeSystem.Instance;

        ResolveEffectsAnchor();
    }

    private void ResolveEffectsAnchor()
    {
        if (effectsAnchor != null)
            return;

        Camera mainCamera = Camera.main;

        if (mainCamera != null)
            effectsAnchor = mainCamera.transform;
    }

    private void EnsureRuntimeObjects()
    {
        if (weatherAudio != null)
            return;

        weatherAudio = GetComponent<AudioSource>();

        if (weatherAudio == null)
            weatherAudio = gameObject.AddComponent<AudioSource>();

        weatherAudio.playOnAwake = false;
        weatherAudio.loop = true;
        weatherAudio.spatialBlend = 0f;
    }

    private void HandleSceneLoaded(
        Scene scene,
        LoadSceneMode mode)
    {
        effectsAnchor = null;
        ResolveEffectsAnchor();

        if (currentEffects != null &&
            effectsAnchor != null)
        {
            currentEffects.transform.SetParent(effectsAnchor, false);
            currentEffects.transform.localPosition = Vector3.zero;
            currentEffects.transform.localRotation = Quaternion.identity;
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;

        if (Instance == this)
            Instance = null;
    }
}

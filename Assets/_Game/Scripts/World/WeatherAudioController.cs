using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Unity.Profiling;

[Serializable]
public sealed class WeatherAudioState
{
    public WeatherType weather = WeatherType.Clear;

    [Tooltip("One clip is selected randomly when this weather becomes active.")]
    public AudioClip[] clips;

    [Range(0f, 1f)]
    public float volume = 1f;
}

[Serializable]
public sealed class WeatherAudioLayerSettings
{
    public bool enabled = true;

    [Range(0f, 1f)]
    public float masterVolume = 1f;

    [Min(0.05f)]
    public float fadeSeconds = 6f;

    [Tooltip("Small random pitch variation when a new clip starts.")]
    public Vector2 pitchRange = new Vector2(0.98f, 1.02f);

    [Tooltip("Optional AudioMixerGroup.")]
    public AudioMixerGroup output;

    public List<WeatherAudioState> states =
        new List<WeatherAudioState>();

    public WeatherAudioState GetState(WeatherType weather)
    {
        if (states == null)
            return null;

        for (int i = 0; i < states.Count; i++)
        {
            WeatherAudioState state = states[i];

            if (state != null &&
                state.weather == weather)
            {
                return state;
            }
        }

        return null;
    }
}

[DefaultExecutionOrder(-40)]
public sealed class WeatherAudioController : MonoBehaviour
{
    private sealed class LayerRuntime
    {
        public readonly string name;

        public AudioSource sourceA;
        public AudioSource sourceB;

        public AudioSource activeSource;
        public AudioSource fadingSource;

        public float activeTargetVolume;
        public float fadingTargetVolume;

        public AudioClip lastSelectedClip;

        public LayerRuntime(string name)
        {
            this.name = name;
        }
    }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;

    [Header("Nature")]
    [Tooltip("Birds, insects, distant forest/village ambience. Completely independent from wind.")]
    [SerializeField] private WeatherAudioLayerSettings nature =
        new WeatherAudioLayerSettings();

    [Header("Wind")]
    [Tooltip("Wind only. Keep birds/nature sounds out of these clips.")]
    [SerializeField] private WeatherAudioLayerSettings wind =
        new WeatherAudioLayerSettings();

    [Header("Rain")]
    [Tooltip("Rain only. Thunder remains controlled by WorldThunderstormController.")]
    [SerializeField] private WeatherAudioLayerSettings rain =
        new WeatherAudioLayerSettings();

    [Header("Global")]
    [SerializeField, Range(0f, 1f)] private float globalVolume = 1f;

    [Tooltip("Use unscaled time so fades continue even if game timeScale is reduced.")]
    [SerializeField] private bool useUnscaledTime = true;

    [Tooltip("If enabled, weather audio starts immediately at the current weather on scene load.")]
    [SerializeField] private bool startImmediately = true;

    private readonly LayerRuntime natureRuntime =
        new LayerRuntime("Nature");

    private readonly LayerRuntime windRuntime =
        new LayerRuntime("Wind");

    private readonly LayerRuntime rainRuntime =
        new LayerRuntime("Rain");

    private static readonly ProfilerMarker WeatherAudioMarker = new ProfilerMarker("GarageTales.WeatherAudio");
    private bool pendingRain;
    private WeatherType appliedWeather;
    private bool hasAppliedWeather;
    private bool previewMode;
    private WeatherType previewWeather;

    public WeatherType AppliedWeather => appliedWeather;
    public bool PreviewMode => previewMode;

    public float NatureVolume =>
        GetRuntimeVolume(natureRuntime);

    public float WindVolume =>
        GetRuntimeVolume(windRuntime);

    public float RainVolume =>
        GetRuntimeVolume(rainRuntime);

    private void Reset()
    {
        nature = CreateNatureDefaults();
        wind = CreateWindDefaults();
        rain = CreateRainDefaults();
    }

    private void Awake()
    {
        ResolveReferences();
        EnsureLayerRuntimes();

        if (startImmediately)
        {
            WeatherType weather =
                weatherSystem != null
                    ? weatherSystem.TargetWeather
                    : WeatherType.Clear;

            ApplyWeather(weather, true);
        }
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureLayerRuntimes();

        if (!hasAppliedWeather)
        {
            WeatherType weather =
                weatherSystem != null
                    ? weatherSystem.TargetWeather
                    : WeatherType.Clear;

            ApplyWeather(weather, true);
        }
    }

    private void Update()
    {
        ResolveReferences();
        EnsureLayerRuntimes();

        WeatherType desiredWeather =
            previewMode
                ? previewWeather
                : weatherSystem != null
                    ? weatherSystem.TargetWeather
                    : appliedWeather;

#if UNITY_EDITOR
        if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Sound)) desiredWeather = appliedWeather;
#endif
        if (!hasAppliedWeather ||
            desiredWeather != appliedWeather)
        {
            // Changing the wind and starting a rain loop can both demand audio data.
            using (WeatherAudioMarker.Auto()) ApplyWeather(desiredWeather, false, deferRain: true);
        }
        else if (pendingRain)
        {
            pendingRain = false;
            using (WeatherAudioMarker.Auto())
                ApplyLayerWeather(rain, rainRuntime, appliedWeather, false, false);
        }

        float deltaTime =
            useUnscaledTime
                ? Time.unscaledDeltaTime
                : Time.deltaTime;

        UpdateLayerRuntime(
            nature,
            natureRuntime,
            deltaTime
        );

        UpdateLayerRuntime(
            wind,
            windRuntime,
            deltaTime
        );

        UpdateLayerRuntime(
            rain,
            rainRuntime,
            deltaTime
        );
    }

    public void Configure(WeatherSystem system)
    {
        weatherSystem = system;
    }

    public void Preview(WeatherType weather)
    {
        previewMode = true;
        previewWeather = weather;
        ApplyWeather(weather, false);
    }

    public void ReturnToLiveWeather()
    {
        previewMode = false;

        WeatherType weather =
            weatherSystem != null
                ? weatherSystem.TargetWeather
                : appliedWeather;

        ApplyWeather(weather, false);
    }

    public void RefreshCurrentWeather()
    {
        ApplyWeather(
            previewMode
                ? previewWeather
                : weatherSystem != null
                    ? weatherSystem.TargetWeather
                    : appliedWeather,
            false,
            true
        );
    }

    private void ApplyWeather(
        WeatherType weather,
        bool immediate,
        bool forceNewClip = false,
        bool deferRain = false)
    {
        // A new target or an explicit preview supersedes the pending layer.
        pendingRain = deferRain && (weather == WeatherType.Rain ||
            weather == WeatherType.HeavyRain || weather == WeatherType.Storm);
        appliedWeather = weather;
        hasAppliedWeather = true;

        ApplyLayerWeather(
            nature,
            natureRuntime,
            weather,
            immediate,
            forceNewClip
        );

        ApplyLayerWeather(
            wind,
            windRuntime,
            weather,
            immediate,
            forceNewClip
        );

        if (!pendingRain)
            ApplyLayerWeather(rain, rainRuntime, weather, immediate, forceNewClip);
    }

    private void ApplyLayerWeather(
        WeatherAudioLayerSettings settings,
        LayerRuntime runtime,
        WeatherType weather,
        bool immediate,
        bool forceNewClip)
    {
        EnsureLayerRuntime(
            settings,
            runtime
        );

        if (settings == null ||
            !settings.enabled)
        {
            FadeLayerToSilence(
                runtime,
                immediate
            );

            return;
        }

        WeatherAudioState state =
            settings.GetState(weather);

        if (state == null)
        {
            FadeLayerToSilence(
                runtime,
                immediate
            );

            return;
        }

        float desiredVolume =
            Mathf.Clamp01(
                state.volume *
                settings.masterVolume *
                globalVolume
            );

        AudioClip selectedClip =
            SelectClip(
                state.clips,
                runtime.lastSelectedClip,
                forceNewClip
            );

        if (selectedClip == null ||
            desiredVolume <= 0.0001f)
        {
            FadeLayerToSilence(
                runtime,
                immediate
            );

            return;
        }

        if (!forceNewClip &&
            runtime.activeSource != null &&
            runtime.activeSource.clip == selectedClip &&
            runtime.activeSource.isPlaying)
        {
            runtime.activeTargetVolume =
                desiredVolume;

            if (immediate)
                runtime.activeSource.volume =
                    desiredVolume;

            return;
        }

        AudioSource incoming =
            GetInactiveSource(runtime);

        AudioSource outgoing =
            runtime.activeSource;

        PrepareSource(
            incoming,
            selectedClip,
            settings
        );

        incoming.volume =
            immediate
                ? desiredVolume
                : 0f;

        incoming.Play();

        runtime.lastSelectedClip =
            selectedClip;

        runtime.fadingSource =
            outgoing;

        runtime.fadingTargetVolume = 0f;

        runtime.activeSource =
            incoming;

        runtime.activeTargetVolume =
            desiredVolume;

        if (immediate)
        {
            StopAndClearSource(outgoing);

            runtime.fadingSource = null;
        }
    }

    private void UpdateLayerRuntime(
        WeatherAudioLayerSettings settings,
        LayerRuntime runtime,
        float deltaTime)
    {
        if (runtime == null)
            return;

        float fadeSeconds =
            settings != null
                ? Mathf.Max(
                    0.05f,
                    settings.fadeSeconds
                )
                : 0.05f;

        float maxDelta =
            Mathf.Max(
                0f,
                deltaTime
            ) / fadeSeconds;

        if (runtime.activeSource != null)
        {
            float desired =
                settings != null &&
                settings.enabled
                    ? runtime.activeTargetVolume
                    : 0f;

            runtime.activeSource.volume =
                Mathf.MoveTowards(
                    runtime.activeSource.volume,
                    desired,
                    maxDelta
                );
        }

        if (runtime.fadingSource != null)
        {
            runtime.fadingSource.volume =
                Mathf.MoveTowards(
                    runtime.fadingSource.volume,
                    runtime.fadingTargetVolume,
                    maxDelta
                );

            if (runtime.fadingSource.volume <= 0.0001f)
            {
                StopAndClearSource(
                    runtime.fadingSource
                );

                runtime.fadingSource = null;
            }
        }
    }

    private void FadeLayerToSilence(
        LayerRuntime runtime,
        bool immediate)
    {
        if (runtime == null)
            return;

        runtime.activeTargetVolume = 0f;
        runtime.fadingTargetVolume = 0f;

        if (!immediate)
            return;

        StopAndClearSource(
            runtime.sourceA
        );

        StopAndClearSource(
            runtime.sourceB
        );

        runtime.activeSource = null;
        runtime.fadingSource = null;
        runtime.lastSelectedClip = null;
    }

    private void PrepareSource(
        AudioSource source,
        AudioClip clip,
        WeatherAudioLayerSettings settings)
    {
        if (source == null)
            return;

        source.Stop();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;

        source.outputAudioMixerGroup =
            settings != null
                ? settings.output
                : null;

        Vector2 pitchRange =
            settings != null
                ? settings.pitchRange
                : new Vector2(1f, 1f);

        float minPitch =
            Mathf.Max(
                0.01f,
                Mathf.Min(
                    pitchRange.x,
                    pitchRange.y
                )
            );

        float maxPitch =
            Mathf.Max(
                minPitch,
                Mathf.Max(
                    pitchRange.x,
                    pitchRange.y
                )
            );

        source.pitch =
            UnityEngine.Random.Range(
                minPitch,
                maxPitch
            );
    }

    private AudioSource GetInactiveSource(
        LayerRuntime runtime)
    {
        if (runtime.activeSource == runtime.sourceA)
            return runtime.sourceB;

        return runtime.sourceA;
    }

    private static AudioClip SelectClip(
        AudioClip[] clips,
        AudioClip previous,
        bool forceNewClip)
    {
        if (clips == null ||
            clips.Length == 0)
        {
            return null;
        }

        List<AudioClip> valid =
            new List<AudioClip>();

        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
                valid.Add(clips[i]);
        }

        if (valid.Count == 0)
            return null;

        if (!forceNewClip &&
            valid.Count == 1)
        {
            return valid[0];
        }

        if (valid.Count == 1)
            return valid[0];

        AudioClip selected =
            valid[
                UnityEngine.Random.Range(
                    0,
                    valid.Count
                )
            ];

        if (selected == previous)
        {
            int index =
                valid.IndexOf(selected);

            index =
                (index + UnityEngine.Random.Range(
                    1,
                    valid.Count
                )) % valid.Count;

            selected = valid[index];
        }

        return selected;
    }

    private void EnsureLayerRuntimes()
    {
        EnsureLayerRuntime(
            nature,
            natureRuntime
        );

        EnsureLayerRuntime(
            wind,
            windRuntime
        );

        EnsureLayerRuntime(
            rain,
            rainRuntime
        );
    }

    private void EnsureLayerRuntime(
        WeatherAudioLayerSettings settings,
        LayerRuntime runtime)
    {
        if (runtime.sourceA == null)
        {
            runtime.sourceA =
                CreateAudioSource(
                    runtime.name + "_A"
                );
        }

        if (runtime.sourceB == null)
        {
            runtime.sourceB =
                CreateAudioSource(
                    runtime.name + "_B"
                );
        }

        AudioMixerGroup output =
            settings != null
                ? settings.output
                : null;

        runtime.sourceA.outputAudioMixerGroup =
            output;

        runtime.sourceB.outputAudioMixerGroup =
            output;
    }

    private AudioSource CreateAudioSource(
        string childName)
    {
        Transform existing =
            transform.Find(
                childName
            );

        GameObject child;

        if (existing != null)
        {
            child = existing.gameObject;
        }
        else
        {
            child =
                new GameObject(
                    childName
                );

            child.transform.SetParent(
                transform,
                false
            );
        }

        AudioSource source =
            child.GetComponent<AudioSource>();

        if (source == null)
        {
            source =
                child.AddComponent<AudioSource>();
        }

        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;

        return source;
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;
    }

    private static float GetRuntimeVolume(
        LayerRuntime runtime)
    {
        float a =
            runtime != null &&
            runtime.sourceA != null
                ? runtime.sourceA.volume
                : 0f;

        float b =
            runtime != null &&
            runtime.sourceB != null
                ? runtime.sourceB.volume
                : 0f;

        return Mathf.Max(a, b);
    }

    private static void StopAndClearSource(
        AudioSource source)
    {
        if (source == null)
            return;

        source.Stop();
        source.volume = 0f;
        source.clip = null;
    }

    private void OnDisable()
    {
        StopAndClearSource(
            natureRuntime.sourceA
        );

        StopAndClearSource(
            natureRuntime.sourceB
        );

        StopAndClearSource(
            windRuntime.sourceA
        );

        StopAndClearSource(
            windRuntime.sourceB
        );

        StopAndClearSource(
            rainRuntime.sourceA
        );

        StopAndClearSource(
            rainRuntime.sourceB
        );

        pendingRain = false;
        hasAppliedWeather = false;
    }

    private void OnValidate()
    {
        EnsureSettings();
    }

    private void EnsureSettings()
    {
        if (nature == null)
            nature = CreateNatureDefaults();

        if (wind == null)
            wind = CreateWindDefaults();

        if (rain == null)
            rain = CreateRainDefaults();

        EnsureWeatherStates(
            nature,
            WeatherAudioLayerKind.Nature
        );

        EnsureWeatherStates(
            wind,
            WeatherAudioLayerKind.Wind
        );

        EnsureWeatherStates(
            rain,
            WeatherAudioLayerKind.Rain
        );
    }

    private enum WeatherAudioLayerKind
    {
        Nature,
        Wind,
        Rain
    }

    private static void EnsureWeatherStates(
        WeatherAudioLayerSettings layer,
        WeatherAudioLayerKind kind)
    {
        if (layer.states == null)
        {
            layer.states =
                new List<WeatherAudioState>();
        }

        Array values =
            Enum.GetValues(
                typeof(WeatherType)
            );

        for (int i = 0; i < values.Length; i++)
        {
            WeatherType weather =
                (WeatherType)values.GetValue(i);

            if (layer.GetState(weather) != null)
                continue;

            layer.states.Add(
                new WeatherAudioState
                {
                    weather = weather,
                    volume = GetDefaultVolume(
                        kind,
                        weather
                    )
                }
            );
        }

        layer.fadeSeconds =
            Mathf.Max(
                0.05f,
                layer.fadeSeconds
            );

        layer.pitchRange.x =
            Mathf.Max(
                0.01f,
                layer.pitchRange.x
            );

        layer.pitchRange.y =
            Mathf.Max(
                0.01f,
                layer.pitchRange.y
            );
    }

    private static WeatherAudioLayerSettings CreateNatureDefaults()
    {
        WeatherAudioLayerSettings layer =
            CreateBaseLayer(
                8f,
                new Vector2(
                    0.99f,
                    1.01f
                )
            );

        FillDefaults(
            layer,
            WeatherAudioLayerKind.Nature
        );

        return layer;
    }

    private static WeatherAudioLayerSettings CreateWindDefaults()
    {
        WeatherAudioLayerSettings layer =
            CreateBaseLayer(
                10f,
                new Vector2(
                    0.97f,
                    1.03f
                )
            );

        FillDefaults(
            layer,
            WeatherAudioLayerKind.Wind
        );

        return layer;
    }

    private static WeatherAudioLayerSettings CreateRainDefaults()
    {
        WeatherAudioLayerSettings layer =
            CreateBaseLayer(
                5f,
                new Vector2(
                    0.99f,
                    1.01f
                )
            );

        FillDefaults(
            layer,
            WeatherAudioLayerKind.Rain
        );

        return layer;
    }

    private static WeatherAudioLayerSettings CreateBaseLayer(
        float fadeSeconds,
        Vector2 pitchRange)
    {
        return new WeatherAudioLayerSettings
        {
            enabled = true,
            masterVolume = 1f,
            fadeSeconds = fadeSeconds,
            pitchRange = pitchRange,
            states = new List<WeatherAudioState>()
        };
    }

    private static void FillDefaults(
        WeatherAudioLayerSettings layer,
        WeatherAudioLayerKind kind)
    {
        Array values =
            Enum.GetValues(
                typeof(WeatherType)
            );

        for (int i = 0; i < values.Length; i++)
        {
            WeatherType weather =
                (WeatherType)values.GetValue(i);

            layer.states.Add(
                new WeatherAudioState
                {
                    weather = weather,
                    volume = GetDefaultVolume(
                        kind,
                        weather
                    )
                }
            );
        }
    }

    private static float GetDefaultVolume(
        WeatherAudioLayerKind kind,
        WeatherType weather)
    {
        switch (kind)
        {
            case WeatherAudioLayerKind.Nature:
                switch (weather)
                {
                    case WeatherType.Clear:
                        return 1.00f;

                    case WeatherType.Cloudy:
                        return 0.80f;

                    case WeatherType.Rain:
                        return 0.35f;

                    case WeatherType.HeavyRain:
                        return 0.15f;

                    case WeatherType.Storm:
                        return 0.05f;

                    case WeatherType.Fog:
                        return 0.25f;
                }

                break;

            case WeatherAudioLayerKind.Wind:
                switch (weather)
                {
                    case WeatherType.Clear:
                        return 0.15f;

                    case WeatherType.Cloudy:
                        return 0.35f;

                    case WeatherType.Rain:
                        return 0.45f;

                    case WeatherType.HeavyRain:
                        return 0.70f;

                    case WeatherType.Storm:
                        return 1.00f;

                    case WeatherType.Fog:
                        return 0.18f;
                }

                break;

            case WeatherAudioLayerKind.Rain:
                switch (weather)
                {
                    case WeatherType.Clear:
                    case WeatherType.Cloudy:
                    case WeatherType.Fog:
                        return 0f;

                    case WeatherType.Rain:
                        return 0.65f;

                    case WeatherType.HeavyRain:
                        return 0.90f;

                    case WeatherType.Storm:
                        return 1.00f;
                }

                break;
        }

        return 0f;
    }
}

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

    [Tooltip("One scene source per distinct clip, in order of first use. Reuse a source across weather states.")]
    public AudioSource[] loopSources = Array.Empty<AudioSource>();

    public List<AudioClip> UniqueClips()
    {
        var result = new List<AudioClip>();
        if (states != null)
            foreach (var state in states)
                if (state?.clips != null)
                    foreach (var clip in state.clips)
                        if (clip != null && !result.Contains(clip)) result.Add(clip);
        return result;
    }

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
    // A voice owns its clip for the entire session. Weather changes only move
    // gain targets, even when another transition interrupts the current fade.
    private sealed class Voice
    {
        public AudioClip clip;
        public AudioSource source;
        public float from, gain, target;
    }

    private sealed class LayerRuntime
    {
        private readonly List<Voice> voices = new List<Voice>();
        private AudioClip selected;
        private float progress;
        private bool enabled;
        public float Volume { get; private set; }

        public void Open(WeatherAudioLayerSettings settings)
        {
            if (settings == null) return;
            var clips = settings.UniqueClips();
            var sources = settings.loopSources ?? Array.Empty<AudioSource>();
            if (clips.Count > sources.Length)
                Debug.LogWarning("Weather audio needs one loop source per unique clip. Run Tools/Project/World/Setup Weather Audio.");
            for (int i = 0; i < clips.Count && i < sources.Length; i++)
            {
                var source = sources[i];
                if (source == null) continue;
                source.volume = 0f;
                source.loop = true;
                source.spatialBlend = 0f;
                source.outputAudioMixerGroup = settings.output;
                var pitch = settings.pitchRange;
                source.pitch = Mathf.Max(0.01f, UnityEngine.Random.Range(
                    Mathf.Min(pitch.x, pitch.y), Mathf.Max(pitch.x, pitch.y)));
                if (source.clip != clips[i]) source.clip = clips[i];
                // With Load In Background Unity queues playback until data is ready.
                source.Play();
                voices.Add(new Voice { clip = clips[i], source = source });
            }
        }

        public void Select(WeatherAudioLayerSettings settings, WeatherType weather, float master,
            bool immediate, bool reselect)
        {
            enabled = settings != null && settings.enabled;
            var state = enabled ? settings.GetState(weather) : null;
            var clips = state?.clips;
            if (clips == null || clips.Length == 0 || state.volume <= 0f)
                selected = null;
            else if (reselect || selected == null || Array.IndexOf(clips, selected) < 0)
            {
                // Uniform selection without allocating a list on the weather frame.
                AudioClip next = null;
                int count = 0;
                foreach (var clip in clips)
                {
                    if (clip == null || clip == selected) continue;
                    count++;
                    if (count == 1 || UnityEngine.Random.Range(0, count) == 0) next = clip;
                }
                if (next != null || Array.IndexOf(clips, selected) < 0) selected = next;
            }

            progress = 0f;
            foreach (var voice in voices)
            {
                voice.from = voice.gain;
                voice.target = selected != null && voice.clip == selected
                    ? Mathf.Clamp01(state.volume * settings.masterVolume * master) : 0f;
            }
            if (immediate) Mix(1f);
        }

        public void Tick(WeatherAudioLayerSettings settings, WeatherType weather, float master, float dt)
        {
            if (settings == null) return;
            if (enabled != settings.enabled) Select(settings, weather, master, false, false);
            if (progress >= 1f) return;
            Mix(Mathf.Clamp01(progress + dt / Mathf.Max(0.05f, settings.fadeSeconds)));
        }

        private void Mix(float t)
        {
            progress = t;
            Volume = 0f;
            float blend = t * t * (3f - 2f * t);
            foreach (var voice in voices)
            {
                if (voice.source == null) continue;
                float gain = t >= 1f ? voice.target : Mathf.Lerp(voice.from, voice.target, blend);
                if (gain != voice.gain) voice.source.volume = gain;
                voice.gain = gain;
                Volume = Mathf.Max(Volume, gain);
            }
        }

        public void Close()
        {
            foreach (var voice in voices)
                if (voice.source != null)
                {
                    voice.source.volume = 0f;
                    voice.source.Stop();
                }
            voices.Clear();
            selected = null;
            Volume = 0f;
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

    private readonly LayerRuntime natureRuntime = new LayerRuntime();
    private readonly LayerRuntime windRuntime = new LayerRuntime();
    private readonly LayerRuntime rainRuntime = new LayerRuntime();

    private static readonly ProfilerMarker WeatherAudioMarker = new ProfilerMarker("GarageTales.WeatherAudio");
    private static readonly ProfilerMarker MixMarker = new ProfilerMarker("GarageTales.WeatherMix");
    private WeatherType appliedWeather;
    private bool previewMode;
    private WeatherType previewWeather;

    public WeatherType AppliedWeather => appliedWeather;
    public bool PreviewMode => previewMode;
    public float NatureVolume => natureRuntime.Volume;
    public float WindVolume => windRuntime.Volume;
    public float RainVolume => rainRuntime.Volume;

    public IEnumerable<WeatherAudioLayerSettings> Layers
    {
        get { yield return nature; yield return wind; yield return rain; }
    }

    private void Reset()
    {
        nature = CreateNatureDefaults();
        wind = CreateWindDefaults();
        rain = CreateRainDefaults();
    }

    private void OnEnable()
    {
        if (weatherSystem == null) weatherSystem = WeatherSystem.Instance;
        natureRuntime.Open(nature);
        windRuntime.Open(wind);
        rainRuntime.Open(rain);
        ApplyWeather(DesiredWeather(), startImmediately);
    }

    private WeatherType DesiredWeather() => previewMode ? previewWeather :
        weatherSystem != null ? weatherSystem.TargetWeather : appliedWeather;

    private void Update()
    {
        if (weatherSystem == null) weatherSystem = WeatherSystem.Instance;
        WeatherType desired = DesiredWeather();
#if UNITY_EDITOR
        if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Sound)) desired = appliedWeather;
#endif
        if (desired != appliedWeather)
            ApplyWeather(desired, false);

        using (MixMarker.Auto())
        {
            float dt = Mathf.Min(0.1f, useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
            natureRuntime.Tick(nature, appliedWeather, globalVolume, dt);
            windRuntime.Tick(wind, appliedWeather, globalVolume, dt);
            rainRuntime.Tick(rain, appliedWeather, globalVolume, dt);
        }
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

    private void ApplyWeather(WeatherType weather, bool immediate, bool forceNewClip = false)
    {
        using (WeatherAudioMarker.Auto())
        {
            appliedWeather = weather;
            natureRuntime.Select(nature, weather, globalVolume, immediate, forceNewClip);
            windRuntime.Select(wind, weather, globalVolume, immediate, forceNewClip);
            rainRuntime.Select(rain, weather, globalVolume, immediate, forceNewClip);
        }
    }

    private void OnDisable()
    {
        natureRuntime.Close();
        windRuntime.Close();
        rainRuntime.Close();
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

using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

[DefaultExecutionOrder(-145)]
public sealed class WeatherEnvironmentController : MonoBehaviour
{
    private struct EnvironmentState
    {
        public float cloudDensity;
        public float shapeFactor;
        public float erosionFactor;
        public float cloudAmbientDimmer;
        public float cloudSunDimmer;
        public float cloudBottomAltitude;
        public float cloudAltitudeRange;

        public float fogMeanFreePath;
        public float fogMaxDistance;
        public float fogMaximumHeight;
        public float fogDepthExtent;
        public float fogAnisotropy;
        public float fogGlobalLightProbeDimmer;
        public Color fogAlbedo;
    }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private WorldEnvironmentController environmentController;

    [Header("Cloud Transition")]
    [Tooltip("Real seconds used only for cloud density/shape/altitude changes after the weather target changes.")]
    [SerializeField, Min(1f)] private float cloudTransitionSeconds = 45f;

    [Header("Cloud Strength")]
    [SerializeField, Range(0.5f, 3f)] private float cloudyDensityMultiplier = 1.50f;
    [SerializeField, Range(0.5f, 3f)] private float rainDensityMultiplier = 1.85f;
    [SerializeField, Range(0.5f, 3f)] private float heavyRainDensityMultiplier = 2.20f;
    [SerializeField, Range(0.5f, 3f)] private float stormDensityMultiplier = 2.40f;
    [SerializeField, Range(0.5f, 3f)] private float fogDensityMultiplier = 1.15f;

    [Header("Volumetric Fog Weather")]
    [Tooltip("Lower Mean Free Path = denser fog.")]
    [SerializeField, Min(1f)] private float cloudyFogMeanFreePath = 260f;
    [SerializeField, Min(1f)] private float rainFogMeanFreePath = 140f;
    [SerializeField, Min(1f)] private float heavyRainFogMeanFreePath = 85f;
    [SerializeField, Min(1f)] private float stormFogMeanFreePath = 60f;
    [SerializeField, Min(1f)] private float fogWeatherMeanFreePath = 30f;

    [SerializeField, Min(16f)] private float cloudyVolumetricDepth = 110f;
    [SerializeField, Min(16f)] private float rainVolumetricDepth = 145f;
    [SerializeField, Min(16f)] private float heavyRainVolumetricDepth = 175f;
    [SerializeField, Min(16f)] private float stormVolumetricDepth = 200f;
    [SerializeField, Min(16f)] private float fogWeatherVolumetricDepth = 180f;

    [SerializeField, Range(-1f, 1f)] private float cloudyAnisotropy = 0.10f;
    [SerializeField, Range(-1f, 1f)] private float rainAnisotropy = 0.18f;
    [SerializeField, Range(-1f, 1f)] private float heavyRainAnisotropy = 0.22f;
    [SerializeField, Range(-1f, 1f)] private float stormAnisotropy = 0.26f;
    [SerializeField, Range(-1f, 1f)] private float fogWeatherAnisotropy = 0.12f;

    [SerializeField, Range(0f, 1f)] private float cloudyFogGiDimmer = 0.82f;
    [SerializeField, Range(0f, 1f)] private float rainFogGiDimmer = 0.62f;
    [SerializeField, Range(0f, 1f)] private float heavyRainFogGiDimmer = 0.48f;
    [SerializeField, Range(0f, 1f)] private float stormFogGiDimmer = 0.34f;
    [SerializeField, Range(0f, 1f)] private float fogWeatherGiDimmer = 0.52f;

    [Header("Fog Color")]
    [SerializeField] private Color cloudyFogAlbedo = new Color(0.88f, 0.90f, 0.92f, 1f);
    [SerializeField] private Color rainFogAlbedo = new Color(0.80f, 0.83f, 0.86f, 1f);
    [SerializeField] private Color heavyRainFogAlbedo = new Color(0.73f, 0.77f, 0.80f, 1f);
    [SerializeField] private Color stormFogAlbedo = new Color(0.66f, 0.70f, 0.74f, 1f);
    [SerializeField] private Color fogWeatherAlbedo = new Color(0.82f, 0.83f, 0.84f, 1f);

    private VolumetricClouds clouds;
    private Fog fog;
    private VolumetricClouds lastClouds;
    private Fog lastFog;

    private EnvironmentState clearBaseline;
    private EnvironmentState transitionStart;
    private EnvironmentState targetState;

    private WeatherType lastTargetWeather;
    private bool baselineCaptured;
    private bool targetInitialized;
    private float cloudTransitionT = 1f;

    private void Awake()
    {
        ResolveReferences();
        RebindEnvironment();
    }

    private void Start()
    {
        ResolveReferences();
        RebindEnvironment();

        if (weatherSystem != null)
        {
            lastTargetWeather = weatherSystem.TargetWeather;
            targetState = BuildWeatherState(lastTargetWeather);
            targetInitialized = true;
            cloudTransitionT = 1f;
            cloudTransitionT = 1f;
            ApplyState(targetState);
        }
    }

    private void Update()
    {
        ResolveReferences();
        RebindIfNeeded();

        if (weatherSystem == null ||
            !baselineCaptured ||
            clouds == null ||
            fog == null)
            return;

        WeatherType targetWeather = weatherSystem.TargetWeather;

        if (!targetInitialized || targetWeather != lastTargetWeather)
        {
            transitionStart = ReadCurrentState();
            targetState = BuildWeatherState(targetWeather);
            lastTargetWeather = targetWeather;
            targetInitialized = true;
            cloudTransitionT = 0f;
        }

        if (cloudTransitionT < 1f)
        {
            cloudTransitionT = Mathf.Clamp01(
                cloudTransitionT +
                Time.deltaTime /
                Mathf.Max(1f, cloudTransitionSeconds)
            );
        }

        float cloudT =
            Mathf.SmoothStep(
                0f,
                1f,
                cloudTransitionT
            );

        float fogT =
            weatherSystem.IsTransitioning
                ? Mathf.SmoothStep(
                    0f,
                    1f,
                    weatherSystem.Transition01
                )
                : 1f;

        ApplyState(
            LerpState(
                transitionStart,
                targetState,
                cloudT,
                fogT
            )
        );
    }

    public void ApplyRecommendedFogDefaults()
    {
        cloudyFogMeanFreePath = 260f;
        rainFogMeanFreePath = 140f;
        heavyRainFogMeanFreePath = 85f;
        stormFogMeanFreePath = 60f;
        fogWeatherMeanFreePath = 30f;

        cloudyVolumetricDepth = 110f;
        rainVolumetricDepth = 145f;
        heavyRainVolumetricDepth = 175f;
        stormVolumetricDepth = 200f;
        fogWeatherVolumetricDepth = 180f;

        cloudyAnisotropy = 0.10f;
        rainAnisotropy = 0.18f;
        heavyRainAnisotropy = 0.22f;
        stormAnisotropy = 0.26f;
        fogWeatherAnisotropy = 0.12f;

        cloudyFogGiDimmer = 0.82f;
        rainFogGiDimmer = 0.62f;
        heavyRainFogGiDimmer = 0.48f;
        stormFogGiDimmer = 0.34f;
        fogWeatherGiDimmer = 0.52f;

        cloudyFogAlbedo = new Color(0.88f, 0.90f, 0.92f, 1f);
        rainFogAlbedo = new Color(0.80f, 0.83f, 0.86f, 1f);
        heavyRainFogAlbedo = new Color(0.73f, 0.77f, 0.80f, 1f);
        stormFogAlbedo = new Color(0.66f, 0.70f, 0.74f, 1f);
        fogWeatherAlbedo = new Color(0.82f, 0.83f, 0.84f, 1f);

        targetInitialized = false;
    }

    public void ForceRebind()
    {
        baselineCaptured = false;
        targetInitialized = false;
        cloudTransitionT = 1f;
        lastClouds = null;
        lastFog = null;
        RebindEnvironment();
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (environmentController == null)
            environmentController = WorldEnvironmentController.Instance;
    }

    private void RebindIfNeeded()
    {
        if (environmentController == null ||
            !environmentController.EnsureBound())
            return;

        if (lastClouds != environmentController.VolumetricClouds ||
            lastFog != environmentController.Fog)
            RebindEnvironment();
    }

    private void RebindEnvironment()
    {
        ResolveReferences();

        clouds = null;
        fog = null;

        if (environmentController == null ||
            !environmentController.EnsureBound())
            return;

        clouds = environmentController.VolumetricClouds;
        fog = environmentController.Fog;
        lastClouds = clouds;
        lastFog = fog;

        if (clouds == null || fog == null)
            return;

        EnableRequiredOverrides();

        if (!baselineCaptured)
        {
            clearBaseline = ReadCurrentState();
            transitionStart = clearBaseline;
            baselineCaptured = true;
        }

        if (weatherSystem != null)
        {
            lastTargetWeather = weatherSystem.TargetWeather;
            targetState = BuildWeatherState(lastTargetWeather);
            targetInitialized = true;
        }
    }

    private void EnableRequiredOverrides()
    {
        clouds.densityMultiplier.overrideState = true;
        clouds.shapeFactor.overrideState = true;
        clouds.erosionFactor.overrideState = true;
        clouds.ambientLightProbeDimmer.overrideState = true;
        clouds.sunLightDimmer.overrideState = true;
        clouds.bottomAltitude.overrideState = true;
        clouds.altitudeRange.overrideState = true;

        fog.enabled.overrideState = true;
        fog.enabled.value = true;
        fog.enableVolumetricFog.overrideState = true;
        fog.enableVolumetricFog.value = true;
        fog.meanFreePath.overrideState = true;
        fog.maxFogDistance.overrideState = true;
        fog.maximumHeight.overrideState = true;
        fog.depthExtent.overrideState = true;
        fog.anisotropy.overrideState = true;
        fog.globalLightProbeDimmer.overrideState = true;
        fog.albedo.overrideState = true;
    }

    private EnvironmentState ReadCurrentState()
    {
        EnvironmentState state = new EnvironmentState();

        state.cloudDensity = clouds.densityMultiplier.value;
        state.shapeFactor = clouds.shapeFactor.value;
        state.erosionFactor = clouds.erosionFactor.value;
        state.cloudAmbientDimmer = clouds.ambientLightProbeDimmer.value;
        state.cloudSunDimmer = clouds.sunLightDimmer.value;
        state.cloudBottomAltitude = clouds.bottomAltitude.value;
        state.cloudAltitudeRange = clouds.altitudeRange.value;

        state.fogMeanFreePath = fog.meanFreePath.value;
        state.fogMaxDistance = fog.maxFogDistance.value;
        state.fogMaximumHeight = fog.maximumHeight.value;
        state.fogDepthExtent = fog.depthExtent.value;
        state.fogAnisotropy = fog.anisotropy.value;
        state.fogGlobalLightProbeDimmer = fog.globalLightProbeDimmer.value;
        state.fogAlbedo = fog.albedo.value;

        return state;
    }

    private EnvironmentState BuildWeatherState(WeatherType type)
    {
        EnvironmentState state = clearBaseline;

        switch (type)
        {
            case WeatherType.Cloudy:
                state.cloudDensity = ClampCloudDensity(clearBaseline.cloudDensity * cloudyDensityMultiplier);
                state.shapeFactor = 0.80f;
                state.erosionFactor = 0.78f;
                state.cloudAmbientDimmer = 0.82f;
                state.cloudSunDimmer = 0.60f;
                state.cloudBottomAltitude = 1100f;
                state.cloudAltitudeRange = 2200f;

                state.fogMeanFreePath = cloudyFogMeanFreePath;
                state.fogMaxDistance = 3000f;
                state.fogMaximumHeight = 90f;
                state.fogDepthExtent = cloudyVolumetricDepth;
                state.fogAnisotropy = cloudyAnisotropy;
                state.fogGlobalLightProbeDimmer = cloudyFogGiDimmer;
                state.fogAlbedo = cloudyFogAlbedo;
                break;

            case WeatherType.Rain:
                state.cloudDensity = ClampCloudDensity(clearBaseline.cloudDensity * rainDensityMultiplier);
                state.shapeFactor = 0.72f;
                state.erosionFactor = 0.68f;
                state.cloudAmbientDimmer = 0.68f;
                state.cloudSunDimmer = 0.32f;
                state.cloudBottomAltitude = 900f;
                state.cloudAltitudeRange = 2300f;

                state.fogMeanFreePath = rainFogMeanFreePath;
                state.fogMaxDistance = 1900f;
                state.fogMaximumHeight = 130f;
                state.fogDepthExtent = rainVolumetricDepth;
                state.fogAnisotropy = rainAnisotropy;
                state.fogGlobalLightProbeDimmer = rainFogGiDimmer;
                state.fogAlbedo = rainFogAlbedo;
                break;

            case WeatherType.HeavyRain:
                state.cloudDensity = ClampCloudDensity(clearBaseline.cloudDensity * heavyRainDensityMultiplier);
                state.shapeFactor = 0.66f;
                state.erosionFactor = 0.56f;
                state.cloudAmbientDimmer = 0.52f;
                state.cloudSunDimmer = 0.18f;
                state.cloudBottomAltitude = 700f;
                state.cloudAltitudeRange = 2600f;

                state.fogMeanFreePath = heavyRainFogMeanFreePath;
                state.fogMaxDistance = 1200f;
                state.fogMaximumHeight = 175f;
                state.fogDepthExtent = heavyRainVolumetricDepth;
                state.fogAnisotropy = heavyRainAnisotropy;
                state.fogGlobalLightProbeDimmer = heavyRainFogGiDimmer;
                state.fogAlbedo = heavyRainFogAlbedo;
                break;

            case WeatherType.Storm:
                state.cloudDensity = ClampCloudDensity(clearBaseline.cloudDensity * stormDensityMultiplier);
                state.shapeFactor = 0.60f;
                state.erosionFactor = 0.45f;
                state.cloudAmbientDimmer = 0.38f;
                state.cloudSunDimmer = 0.08f;
                state.cloudBottomAltitude = 600f;
                state.cloudAltitudeRange = 3000f;

                state.fogMeanFreePath = stormFogMeanFreePath;
                state.fogMaxDistance = 900f;
                state.fogMaximumHeight = 220f;
                state.fogDepthExtent = stormVolumetricDepth;
                state.fogAnisotropy = stormAnisotropy;
                state.fogGlobalLightProbeDimmer = stormFogGiDimmer;
                state.fogAlbedo = stormFogAlbedo;
                break;

            case WeatherType.Fog:
                state.cloudDensity = ClampCloudDensity(clearBaseline.cloudDensity * fogDensityMultiplier);
                state.shapeFactor = 0.82f;
                state.erosionFactor = 0.82f;
                state.cloudAmbientDimmer = 0.72f;
                state.cloudSunDimmer = 0.50f;
                state.cloudBottomAltitude = clearBaseline.cloudBottomAltitude;
                state.cloudAltitudeRange = clearBaseline.cloudAltitudeRange;

                state.fogMeanFreePath = fogWeatherMeanFreePath;
                state.fogMaxDistance = 500f;
                state.fogMaximumHeight = 150f;
                state.fogDepthExtent = fogWeatherVolumetricDepth;
                state.fogAnisotropy = fogWeatherAnisotropy;
                state.fogGlobalLightProbeDimmer = fogWeatherGiDimmer;
                state.fogAlbedo = fogWeatherAlbedo;
                break;

            default:
                state = clearBaseline;
                break;
        }

        return state;
    }

    private static float ClampCloudDensity(float value)
    {
        return Mathf.Clamp(value, 0f, 1f);
    }

    private void ApplyState(EnvironmentState state)
    {
        clouds.densityMultiplier.value = state.cloudDensity;
        clouds.shapeFactor.value = state.shapeFactor;
        clouds.erosionFactor.value = state.erosionFactor;
        clouds.ambientLightProbeDimmer.value = state.cloudAmbientDimmer;
        clouds.sunLightDimmer.value = state.cloudSunDimmer;
        clouds.bottomAltitude.value = state.cloudBottomAltitude;
        clouds.altitudeRange.value = state.cloudAltitudeRange;

        fog.enabled.value = true;
        fog.enableVolumetricFog.value = true;
        fog.meanFreePath.value = Mathf.Max(1f, state.fogMeanFreePath);
        fog.maxFogDistance.value = Mathf.Max(1f, state.fogMaxDistance);
        fog.maximumHeight.value = state.fogMaximumHeight;
        fog.depthExtent.value = Mathf.Max(16f, state.fogDepthExtent);
        fog.anisotropy.value = Mathf.Clamp(state.fogAnisotropy, -1f, 1f);
        fog.globalLightProbeDimmer.value = Mathf.Clamp01(state.fogGlobalLightProbeDimmer);
        fog.albedo.value = state.fogAlbedo;
    }

    private static EnvironmentState LerpState(
        EnvironmentState a,
        EnvironmentState b,
        float cloudT,
        float fogT)
    {
        EnvironmentState result = new EnvironmentState();

        cloudT = Mathf.Clamp01(cloudT);
        fogT = Mathf.Clamp01(fogT);

        result.cloudDensity = Mathf.Lerp(a.cloudDensity, b.cloudDensity, cloudT);
        result.shapeFactor = Mathf.Lerp(a.shapeFactor, b.shapeFactor, cloudT);
        result.erosionFactor = Mathf.Lerp(a.erosionFactor, b.erosionFactor, cloudT);
        result.cloudAmbientDimmer = Mathf.Lerp(a.cloudAmbientDimmer, b.cloudAmbientDimmer, cloudT);
        result.cloudSunDimmer = Mathf.Lerp(a.cloudSunDimmer, b.cloudSunDimmer, cloudT);
        result.cloudBottomAltitude = Mathf.Lerp(a.cloudBottomAltitude, b.cloudBottomAltitude, cloudT);
        result.cloudAltitudeRange = Mathf.Lerp(a.cloudAltitudeRange, b.cloudAltitudeRange, cloudT);

        result.fogMeanFreePath = Mathf.Lerp(a.fogMeanFreePath, b.fogMeanFreePath, fogT);
        result.fogMaxDistance = Mathf.Lerp(a.fogMaxDistance, b.fogMaxDistance, fogT);
        result.fogMaximumHeight = Mathf.Lerp(a.fogMaximumHeight, b.fogMaximumHeight, fogT);
        result.fogDepthExtent = Mathf.Lerp(a.fogDepthExtent, b.fogDepthExtent, fogT);
        result.fogAnisotropy = Mathf.Lerp(a.fogAnisotropy, b.fogAnisotropy, fogT);
        result.fogGlobalLightProbeDimmer = Mathf.Lerp(a.fogGlobalLightProbeDimmer, b.fogGlobalLightProbeDimmer, fogT);
        result.fogAlbedo = Color.Lerp(a.fogAlbedo, b.fogAlbedo, fogT);

        return result;
    }
}

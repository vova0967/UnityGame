using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

[DefaultExecutionOrder(-150)]
public sealed class WorldWindController : MonoBehaviour
{
    public static WorldWindController Instance { get; private set; }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private WorldEnvironmentController environmentController;

    [Header("Wind Direction")]
    [Tooltip("0 = +X, 90 = +Z, 180 = -X, 270 = -Z.")]
    [SerializeField, Range(0f, 360f)] private float baseDirectionDegrees = 35f;

    [Tooltip("Small slow variation around the base wind direction.")]
    [SerializeField, Range(0f, 45f)] private float directionDriftDegrees = 8f;

    [SerializeField, Min(10f)] private float directionDriftPeriodSeconds = 160f;

    [Header("Wind Speed by Weather (km/h)")]
    [SerializeField, Min(0f)] private float clearWindKmh = 20f;
    [SerializeField, Min(0f)] private float cloudyWindKmh = 32f;
    [SerializeField, Min(0f)] private float rainWindKmh = 45f;
    [SerializeField, Min(0f)] private float heavyRainWindKmh = 65f;
    [SerializeField, Min(0f)] private float stormWindKmh = 95f;
    [SerializeField, Min(0f)] private float fogWindKmh = 8f;

    [Header("Transitions")]
    [SerializeField, Min(0.1f)] private float speedChangeKmhPerSecond = 10f;

    [Header("Existing Volumetric Clouds")]
    [SerializeField, Range(0.01f, 5f)] private float cloudMapSpeedMultiplier = 1f;
    [SerializeField, Range(0.01f, 5f)] private float shapeSpeedMultiplier = 1f;
    [SerializeField, Range(0.01f, 5f)] private float erosionSpeedMultiplier = 0.5f;

    private VisualEnvironment visualEnvironment;
    private VolumetricClouds volumetricClouds;

    private VolumeProfile lastProfile;
    private WorldEnvironmentController lastEnvironmentController;

    private float currentSpeedKmh;
    private float currentDirectionDegrees;

    public float CurrentWindSpeedKmh => currentSpeedKmh;
    public float CurrentWindDirectionDegrees => currentDirectionDegrees;
    public bool HasBoundVolumetricClouds => volumetricClouds != null;

    public Vector3 CurrentWindDirectionWorld
    {
        get
        {
            float radians = currentDirectionDegrees * Mathf.Deg2Rad;

            return new Vector3(
                Mathf.Cos(radians),
                0f,
                Mathf.Sin(radians)
            ).normalized;
        }
    }

    public Vector3 CurrentWindVelocityMetersPerSecond =>
        CurrentWindDirectionWorld * (currentSpeedKmh / 3.6f);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        ResolveReferences();

        currentSpeedKmh = GetTargetSpeedKmh();
        currentDirectionDegrees = baseDirectionDegrees;

        RebindEnvironment();
        ApplyWind();
    }

    private void Update()
    {
        ResolveReferences();
        UpdateWind();
        RebindEnvironmentIfNeeded();
        ApplyWind();
    }

    public void ForceRebind()
    {
        lastProfile = null;
        RebindEnvironment();
        ApplyWind();
    }

    public void SetBaseDirection(float degrees)
    {
        baseDirectionDegrees = Mathf.Repeat(degrees, 360f);
    }

    public void SetWindSpeedForCurrentWeather(float kmh)
    {
        kmh = Mathf.Max(0f, kmh);

        switch (GetWeather())
        {
            case WeatherType.Cloudy:
                cloudyWindKmh = kmh;
                break;
            case WeatherType.Rain:
                rainWindKmh = kmh;
                break;
            case WeatherType.HeavyRain:
                heavyRainWindKmh = kmh;
                break;
            case WeatherType.Storm:
                stormWindKmh = kmh;
                break;
            case WeatherType.Fog:
                fogWindKmh = kmh;
                break;
            default:
                clearWindKmh = kmh;
                break;
        }
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (environmentController == null)
            environmentController = WorldEnvironmentController.Instance;
    }

    private void RebindEnvironmentIfNeeded()
    {
        if (environmentController == null ||
            !environmentController.EnsureBound())
        {
            return;
        }

        if (lastEnvironmentController != environmentController ||
            lastProfile != environmentController.RuntimeProfile)
        {
            RebindEnvironment();
        }
    }

    private void RebindEnvironment()
    {
        ResolveReferences();

        visualEnvironment = null;
        volumetricClouds = null;

        if (environmentController == null ||
            !environmentController.EnsureBound())
        {
            return;
        }

        lastEnvironmentController = environmentController;
        lastProfile = environmentController.RuntimeProfile;

        // IMPORTANT:
        // only bind overrides that already exist in Base.asset.
        // Do not add VolumetricClouds or CloudLayer at runtime.
        visualEnvironment = environmentController.VisualEnvironment;
        volumetricClouds = environmentController.VolumetricClouds;

        ConfigureExistingVolumetricClouds();
    }

    private void ConfigureExistingVolumetricClouds()
    {
        if (visualEnvironment != null)
        {
            visualEnvironment.windSpeed.overrideState = true;
            visualEnvironment.windOrientation.overrideState = true;
        }

        if (volumetricClouds == null)
            return;

        volumetricClouds.globalWindSpeed =
            new WindSpeedParameter(
                0f,
                WindParameter.WindOverrideMode.Global,
                true
            );

        volumetricClouds.orientation =
            new WindOrientationParameter(
                0f,
                WindParameter.WindOverrideMode.Global,
                true
            );

        volumetricClouds.cloudMapSpeedMultiplier.overrideState = true;
        volumetricClouds.shapeSpeedMultiplier.overrideState = true;
        volumetricClouds.erosionSpeedMultiplier.overrideState = true;

        volumetricClouds.cloudMapSpeedMultiplier.value =
            cloudMapSpeedMultiplier;

        volumetricClouds.shapeSpeedMultiplier.value =
            shapeSpeedMultiplier;

        volumetricClouds.erosionSpeedMultiplier.value =
            erosionSpeedMultiplier;
    }

    private void UpdateWind()
    {
        float targetSpeed = GetTargetSpeedKmh();

        currentSpeedKmh =
            Mathf.MoveTowards(
                currentSpeedKmh,
                targetSpeed,
                speedChangeKmhPerSecond * Time.deltaTime
            );

        float driftPeriod =
            Mathf.Max(10f, directionDriftPeriodSeconds);

        float phase =
            (Time.time / driftPeriod) *
            Mathf.PI *
            2f;

        float drift =
            Mathf.Sin(phase) *
            directionDriftDegrees *
            0.70f +
            Mathf.Sin(phase * 0.43f + 1.7f) *
            directionDriftDegrees *
            0.30f;

        currentDirectionDegrees =
            Mathf.Repeat(
                baseDirectionDegrees + drift,
                360f
            );
    }

    private void ApplyWind()
    {
        if (visualEnvironment != null)
        {
            visualEnvironment.windSpeed.overrideState = true;
            visualEnvironment.windOrientation.overrideState = true;

            visualEnvironment.windSpeed.value = currentSpeedKmh;
            visualEnvironment.windOrientation.value =
                currentDirectionDegrees;
        }

        if (volumetricClouds == null)
            return;

        volumetricClouds.cloudMapSpeedMultiplier.value =
            cloudMapSpeedMultiplier;

        volumetricClouds.shapeSpeedMultiplier.value =
            shapeSpeedMultiplier;

        volumetricClouds.erosionSpeedMultiplier.value =
            erosionSpeedMultiplier;
    }

    private float GetTargetSpeedKmh()
    {
        switch (GetWeather())
        {
            case WeatherType.Cloudy:
                return cloudyWindKmh;
            case WeatherType.Rain:
                return rainWindKmh;
            case WeatherType.HeavyRain:
                return heavyRainWindKmh;
            case WeatherType.Storm:
                return stormWindKmh;
            case WeatherType.Fog:
                return fogWindKmh;
            default:
                return clearWindKmh;
        }
    }

    private WeatherType GetWeather()
    {
        return weatherSystem != null
            ? weatherSystem.TargetWeather
            : WeatherType.Clear;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        baseDirectionDegrees = Mathf.Repeat(baseDirectionDegrees, 360f);
        directionDriftDegrees = Mathf.Clamp(directionDriftDegrees, 0f, 45f);
        directionDriftPeriodSeconds = Mathf.Max(10f, directionDriftPeriodSeconds);

        clearWindKmh = Mathf.Max(0f, clearWindKmh);
        cloudyWindKmh = Mathf.Max(0f, cloudyWindKmh);
        rainWindKmh = Mathf.Max(0f, rainWindKmh);
        heavyRainWindKmh = Mathf.Max(0f, heavyRainWindKmh);
        stormWindKmh = Mathf.Max(0f, stormWindKmh);
        fogWindKmh = Mathf.Max(0f, fogWindKmh);

        speedChangeKmhPerSecond =
            Mathf.Max(0.1f, speedChangeKmhPerSecond);
    }
#endif
}

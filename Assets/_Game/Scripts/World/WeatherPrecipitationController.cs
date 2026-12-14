using UnityEngine;
using UnityEngine.VFX;

[DefaultExecutionOrder(-120)]
public sealed class WeatherPrecipitationController : MonoBehaviour
{
    public static WeatherPrecipitationController Instance { get; private set; }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private WorldWindController windController;
    [SerializeField] private Transform followTarget;

    [Header("Visual Effects")]
    [SerializeField] private VisualEffect rainEffect;
    [SerializeField] private VisualEffect splashEffect;

    [Header("Rain Spawn Rate")]
    [Tooltip("Particles per second for regular rain.")]
    [SerializeField, Min(0f)] private float rainSpawnRate = 8500f;

    [Tooltip("Particles per second for heavy rain.")]
    [SerializeField, Min(0f)] private float heavyRainSpawnRate = 14000f;

    [Tooltip("Particles per second for storm rain.")]
    [SerializeField, Min(0f)] private float stormSpawnRate = 18000f;

    [Header("Splash Spawn Rate")]
    [SerializeField, Min(0f)] private float rainSplashSpawnRate = 450f;
    [SerializeField, Min(0f)] private float heavyRainSplashSpawnRate = 900f;
    [SerializeField, Min(0f)] private float stormSplashSpawnRate = 1350f;

    [Header("Drop Look")]
    [SerializeField, Min(1f)] private float rainDropSpeed = 22f;
    [SerializeField, Min(1f)] private float heavyRainDropSpeed = 27f;
    [SerializeField, Min(1f)] private float stormDropSpeed = 32f;

    [SerializeField, Min(0.01f)] private float rainDropLength = 1.2f;
    [SerializeField, Min(0.01f)] private float heavyRainDropLength = 1.5f;
    [SerializeField, Min(0.01f)] private float stormDropLength = 1.8f;

    [SerializeField, Min(0.001f)] private float dropWidth = 0.022f;
    [SerializeField, Range(0f, 1f)] private float baseAlpha = 0.55f;

    [Header("Follow")]
    [Tooltip("Rain VFX follows the player camera in world space.")]
    [SerializeField] private Vector3 rainLocalOffset = new Vector3(0f, 8f, 0f);

    [Tooltip("How far below the camera to search for a ground point for splash VFX.")]
    [SerializeField, Min(1f)] private float splashGroundSearchDistance = 40f;

    [SerializeField] private LayerMask splashGroundMask = ~0;

    [Header("Splash Visibility")]
    [Tooltip("Base lift above the hit surface. Prevents splash billboards from being depth-clipped by the ground.")]
    [SerializeField, Min(0f)] private float splashSurfaceOffset = 0.05f;

    [Tooltip("Extra lift added when the camera views the surface at a shallow/grazing angle.")]
    [SerializeField, Min(0f)] private float splashGrazingAngleLift = 0.12f;

    [Tooltip("Below this normal/view dot the full grazing-angle lift is applied.")]
    [SerializeField, Range(0f, 1f)] private float splashGrazingFullLiftDot = 0.25f;

    [Tooltip("Above this normal/view dot no extra grazing-angle lift is needed.")]
    [SerializeField, Range(0f, 1f)] private float splashGrazingNoLiftDot = 0.75f;

    [Header("Cover Check")]
    [Tooltip("Stops precipitation when a collider/roof is above the camera.")]
    [SerializeField] private bool useCoverCheck = true;

    [SerializeField, Min(1f)] private float coverCheckDistance = 25f;
    [SerializeField] private LayerMask coverMask = ~0;
    [SerializeField, Min(0.1f)] private float coverFadeSpeed = 3f;

    [Header("Wind Influence")]
    [Tooltip("Scales WorldWindController velocity before sending it to VFX_Rain.")]
    [SerializeField, Range(0f, 2f)] private float windVelocityMultiplier = 1f;

    [Header("Transitions")]
    [Tooltip("Extra smoothing for precipitation intensity.")]
    [SerializeField, Min(0.1f)] private float intensityResponseSeconds = 4f;

    private float currentIntensity;
    private float coverFactor = 1f;

    private bool rainStarted;
    private bool splashStarted;

    private static readonly int SpawnRateId = Shader.PropertyToID("SpawnRate");
    private static readonly int WindVelocityId = Shader.PropertyToID("WindVelocity");
    private static readonly int DropSpeedId = Shader.PropertyToID("DropSpeed");
    private static readonly int DropLengthId = Shader.PropertyToID("DropLength");
    private static readonly int DropWidthId = Shader.PropertyToID("DropWidth");
    private static readonly int BaseAlphaId = Shader.PropertyToID("BaseAlpha");

    // These are exposed in the supplied graphs but currently not connected.
    // They are still written for forward compatibility if the graphs are
    // connected later.
    private static readonly int RainIntensityId = Shader.PropertyToID("RainIntensity");
    private static readonly int SplashIntensityId = Shader.PropertyToID("SplashIntensity");
    private static readonly int SpawnCenterId = Shader.PropertyToID("SpawnCenter");
    private static readonly int AreaRadiusId = Shader.PropertyToID("AreaRadius");

    public float CurrentRainIntensity => currentIntensity * coverFactor;
    public bool IsUnderCover => coverFactor < 0.5f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        ResolveReferences();
        InitializeEffects();
        ApplyZeroIntensity();
    }

    private void Start()
    {
        ResolveReferences();
        InitializeEffects();
    }

    private void LateUpdate()
    {
        ResolveReferences();

        if (followTarget == null)
            return;

        UpdateFollowPositions();
        UpdateCover();
        UpdateIntensity();
        ApplyVfx();
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (windController == null)
            windController = WorldWindController.Instance;

        if (followTarget == null)
        {
            Camera camera = Camera.main;

            if (camera != null)
                followTarget = camera.transform;
        }
    }

    private void InitializeEffects()
    {
        if (rainEffect != null && !rainStarted)
        {
            rainEffect.Reinit();
            rainEffect.Play();
            rainStarted = true;
        }

        if (splashEffect != null && !splashStarted)
        {
            splashEffect.Reinit();
            splashEffect.Play();
            splashStarted = true;
        }
    }

    private void UpdateFollowPositions()
    {
        if (rainEffect != null)
        {
            rainEffect.transform.position =
                followTarget.TransformPoint(rainLocalOffset);

            // Keep world rain vertical. Wind is supplied separately.
            rainEffect.transform.rotation = Quaternion.identity;
        }

        if (splashEffect == null)
            return;

        Vector3 origin =
            followTarget.position + Vector3.up * 1f;

        Vector3 splashPosition;

        if (Physics.Raycast(
            origin,
            Vector3.down,
            out RaycastHit hit,
            splashGroundSearchDistance,
            splashGroundMask,
            QueryTriggerInteraction.Ignore))
        {
            splashPosition =
                hit.point +
                hit.normal.normalized * splashSurfaceOffset;
        }
        else
        {
            splashPosition =
                followTarget.position + Vector3.down * 1.5f;
        }

        splashEffect.transform.position = splashPosition;
        splashEffect.transform.rotation = Quaternion.identity;

        if (splashEffect.HasVector3(SpawnCenterId))
            splashEffect.SetVector3(SpawnCenterId, splashPosition);
    }

    private void UpdateCover()
    {
        float targetCoverFactor = 1f;

        if (useCoverCheck && followTarget != null)
        {
            Vector3 origin =
                followTarget.position + Vector3.up * 0.15f;

            bool covered = Physics.Raycast(
                origin,
                Vector3.up,
                coverCheckDistance,
                coverMask,
                QueryTriggerInteraction.Ignore
            );

            targetCoverFactor = covered ? 0f : 1f;
        }

        coverFactor = Mathf.MoveTowards(
            coverFactor,
            targetCoverFactor,
            coverFadeSpeed * Time.deltaTime
        );
    }

    private void UpdateIntensity()
    {
        float target = GetTargetRainIntensity();

        float response =
            Mathf.Max(0.1f, intensityResponseSeconds);

        float speed = 1f / response;

        currentIntensity = Mathf.MoveTowards(
            currentIntensity,
            target,
            speed * Time.deltaTime
        );
    }

    private float GetTargetRainIntensity()
    {
        if (weatherSystem == null)
            return 0f;

        switch (weatherSystem.TargetWeather)
        {
            case WeatherType.Rain:
                return 0.50f;

            case WeatherType.HeavyRain:
                return 0.80f;

            case WeatherType.Storm:
                return 1.00f;

            default:
                return 0f;
        }
    }

    private void ApplyVfx()
    {
        float visibleIntensity =
            Mathf.Clamp01(currentIntensity * coverFactor);

        WeatherType weather =
            weatherSystem != null
                ? weatherSystem.TargetWeather
                : WeatherType.Clear;

        GetRainSettings(
            weather,
            out float targetRainRate,
            out float targetSplashRate,
            out float dropSpeed,
            out float dropLength
        );

        float normalizedWeatherIntensity =
            GetWeatherRainStrength(weather);

        float rateScale =
            normalizedWeatherIntensity > 0.0001f
                ? visibleIntensity / normalizedWeatherIntensity
                : 0f;

        rateScale = Mathf.Clamp01(rateScale);

        float actualRainRate =
            targetRainRate * rateScale;

        float actualSplashRate =
            targetSplashRate * rateScale;

        Vector3 windVelocity =
            windController != null
                ? windController.CurrentWindVelocityMetersPerSecond *
                  windVelocityMultiplier
                : Vector3.zero;

        ApplyRain(
            actualRainRate,
            visibleIntensity,
            windVelocity,
            dropSpeed,
            dropLength
        );

        ApplySplash(
            actualSplashRate,
            visibleIntensity,
            windVelocity
        );
    }

    private void ApplyRain(
        float spawnRate,
        float intensity,
        Vector3 windVelocity,
        float dropSpeed,
        float dropLength)
    {
        if (rainEffect == null)
            return;

        if (rainEffect.HasFloat(SpawnRateId))
            rainEffect.SetFloat(SpawnRateId, spawnRate);

        if (rainEffect.HasFloat(RainIntensityId))
            rainEffect.SetFloat(RainIntensityId, intensity);

        if (rainEffect.HasVector3(WindVelocityId))
            rainEffect.SetVector3(WindVelocityId, windVelocity);

        if (rainEffect.HasFloat(DropSpeedId))
            rainEffect.SetFloat(DropSpeedId, dropSpeed);

        if (rainEffect.HasFloat(DropLengthId))
            rainEffect.SetFloat(DropLengthId, dropLength);

        if (rainEffect.HasFloat(DropWidthId))
            rainEffect.SetFloat(DropWidthId, dropWidth);

        if (rainEffect.HasFloat(BaseAlphaId))
            rainEffect.SetFloat(BaseAlphaId, baseAlpha);
    }

    private void ApplySplash(
        float spawnRate,
        float intensity,
        Vector3 windVelocity)
    {
        if (splashEffect == null)
            return;

        if (splashEffect.HasFloat(SpawnRateId))
            splashEffect.SetFloat(SpawnRateId, spawnRate);

        if (splashEffect.HasFloat(SplashIntensityId))
            splashEffect.SetFloat(SplashIntensityId, intensity);

        if (splashEffect.HasVector3(WindVelocityId))
            splashEffect.SetVector3(WindVelocityId, windVelocity);

        if (splashEffect.HasFloat(AreaRadiusId))
            splashEffect.SetFloat(AreaRadiusId, 12f);
    }

    private void GetRainSettings(
        WeatherType weather,
        out float rainRate,
        out float splashRate,
        out float dropSpeed,
        out float dropLength)
    {
        switch (weather)
        {
            case WeatherType.Rain:
                rainRate = rainSpawnRate;
                splashRate = rainSplashSpawnRate;
                dropSpeed = rainDropSpeed;
                dropLength = rainDropLength;
                break;

            case WeatherType.HeavyRain:
                rainRate = heavyRainSpawnRate;
                splashRate = heavyRainSplashSpawnRate;
                dropSpeed = heavyRainDropSpeed;
                dropLength = heavyRainDropLength;
                break;

            case WeatherType.Storm:
                rainRate = stormSpawnRate;
                splashRate = stormSplashSpawnRate;
                dropSpeed = stormDropSpeed;
                dropLength = stormDropLength;
                break;

            default:
                rainRate = 0f;
                splashRate = 0f;
                dropSpeed = rainDropSpeed;
                dropLength = rainDropLength;
                break;
        }
    }

    private static float GetWeatherRainStrength(WeatherType weather)
    {
        switch (weather)
        {
            case WeatherType.Rain:
                return 0.50f;

            case WeatherType.HeavyRain:
                return 0.80f;

            case WeatherType.Storm:
                return 1.00f;

            default:
                return 0f;
        }
    }

    private void ApplyZeroIntensity()
    {
        if (rainEffect != null)
        {
            if (rainEffect.HasFloat(SpawnRateId))
                rainEffect.SetFloat(SpawnRateId, 0f);

            if (rainEffect.HasFloat(RainIntensityId))
                rainEffect.SetFloat(RainIntensityId, 0f);
        }

        if (splashEffect != null)
        {
            if (splashEffect.HasFloat(SpawnRateId))
                splashEffect.SetFloat(SpawnRateId, 0f);

            if (splashEffect.HasFloat(SplashIntensityId))
                splashEffect.SetFloat(SplashIntensityId, 0f);
        }
    }

    private void OnDisable()
    {
        ApplyZeroIntensity();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        rainSpawnRate = Mathf.Max(0f, rainSpawnRate);
        heavyRainSpawnRate = Mathf.Max(0f, heavyRainSpawnRate);
        stormSpawnRate = Mathf.Max(0f, stormSpawnRate);

        rainSplashSpawnRate = Mathf.Max(0f, rainSplashSpawnRate);
        heavyRainSplashSpawnRate = Mathf.Max(0f, heavyRainSplashSpawnRate);
        stormSplashSpawnRate = Mathf.Max(0f, stormSplashSpawnRate);

        rainDropSpeed = Mathf.Max(1f, rainDropSpeed);
        heavyRainDropSpeed = Mathf.Max(1f, heavyRainDropSpeed);
        stormDropSpeed = Mathf.Max(1f, stormDropSpeed);

        rainDropLength = Mathf.Max(0.01f, rainDropLength);
        heavyRainDropLength = Mathf.Max(0.01f, heavyRainDropLength);
        stormDropLength = Mathf.Max(0.01f, stormDropLength);

        dropWidth = Mathf.Max(0.001f, dropWidth);

        splashSurfaceOffset = Mathf.Max(0f, splashSurfaceOffset);
        splashGrazingAngleLift = Mathf.Max(0f, splashGrazingAngleLift);
        splashGrazingFullLiftDot = Mathf.Clamp01(splashGrazingFullLiftDot);
        splashGrazingNoLiftDot = Mathf.Clamp01(splashGrazingNoLiftDot);

        if (splashGrazingNoLiftDot <= splashGrazingFullLiftDot)
        {
            splashGrazingNoLiftDot =
                Mathf.Min(
                    1f,
                    splashGrazingFullLiftDot + 0.05f
                );
        }

        coverCheckDistance = Mathf.Max(1f, coverCheckDistance);
        coverFadeSpeed = Mathf.Max(0.1f, coverFadeSpeed);
        intensityResponseSeconds = Mathf.Max(0.1f, intensityResponseSeconds);
    }
#endif
}

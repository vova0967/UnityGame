using Unity.Profiling;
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

    private static readonly ProfilerMarker RainMarker = new ProfilerMarker("GarageTales.Precipitation");
    private static readonly ProfilerMarker RainStart = new ProfilerMarker("GarageTales.RainStart");
    private static readonly ProfilerMarker SplashStart = new ProfilerMarker("GarageTales.SplashStart");
    private const float SplashDelay = 0.25f;
    private int visibleFrames;
    private float rainSeconds;
    private readonly GraphState drops = new GraphState();
    private readonly GraphState splashes = new GraphState();

    // Keep the authored GPU systems resident between showers. Disabling the
    // VisualEffect restarts its OnPlay event and registration on every return.
    private sealed class GraphState
    {
        private Renderer output;
        private float drainSeconds;
        private bool hiddenByUs;
        public bool Running { get; private set; }

        public void Resume(VisualEffect effect)
        {
            Running = true;
            drainSeconds = 0f;
            if (effect == null) return;
            if (!effect.enabled) effect.enabled = true;
            effect.pause = false;
            ShowOutput();
        }

        public void Idle(VisualEffect effect)
        {
            if (!Running) return;
            Running = false;
            if (effect == null) return;
            if (!effect.HasFloat(SpawnRateId))
            {
                effect.enabled = false;
                return;
            }

            effect.SetFloat(SpawnRateId, 0f);
            if (output == null) output = effect.GetComponent<Renderer>();
            if (output != null && !output.forceRenderingOff)
            {
                output.forceRenderingOff = true;
                hiddenByUs = true;
            }
            // Both graphs simulate off screen. Allow existing drops to expire
            // before pausing so they do not hang in the air at the next shower.
            drainSeconds = 2f;
        }

        public void Drain(VisualEffect effect)
        {
            if (drainSeconds <= 0f) return;
            drainSeconds -= Time.deltaTime;
            if (drainSeconds <= 0f && effect != null) effect.pause = true;
        }

        public void Disable(VisualEffect effect)
        {
            Running = false;
            drainSeconds = 0f;
            if (effect != null)
            {
                if (effect.enabled) effect.enabled = false;
                effect.pause = false;
            }
            ShowOutput();
        }

        private void ShowOutput()
        {
            if (hiddenByUs && output != null) output.forceRenderingOff = false;
            hiddenByUs = false;
        }
    }
    private const float RainStrength = 0.50f;
    private const float HeavyStrength = 0.80f;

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
    public bool IsUnderCover => currentIntensity > 0f ? coverFactor < 0.5f : HasCover();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        ResolveReferences();
        StopEffects();
    }

    private void LateUpdate()
    {
        using (RainMarker.Auto())
        {
            ResolveReferences();
            drops.Drain(rainEffect);
            splashes.Drain(splashEffect);
            bool wasDry = currentIntensity <= 0f;
            float target = weatherSystem != null ? GetWeatherRainStrength(weatherSystem.TargetWeather) : 0f;
#if UNITY_EDITOR
            if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Drops)) target = 0f;
#endif
            currentIntensity = Mathf.MoveTowards(currentIntensity, target,
                Time.deltaTime / Mathf.Max(0.1f, intensityResponseSeconds));

            if (followTarget == null || currentIntensity <= 0f)
            {
                if (visibleFrames > 0) IdleEffects();
                return;
            }

            // Start under a roof without a one-frame burst of rain.
            float exposure = HasCover() ? 0f : 1f;
            coverFactor = wasDry ? exposure : Mathf.MoveTowards(coverFactor, exposure, coverFadeSpeed * Time.deltaTime);
            if (coverFactor <= 0f)
            {
                if (visibleFrames > 0) IdleEffects();
                return;
            }

            // Leave the weather change and audio crossfade their own frames.
            // Never enable both GPU graphs together, even after a long frame.
            if (visibleFrames < 2)
            {
                visibleFrames++;
                return;
            }
            if (drops.Running && !splashes.Running) rainSeconds += Time.deltaTime;
            bool includeSplash = rainSeconds >= SplashDelay;
#if UNITY_EDITOR
            if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Splashes)) includeSplash = false;
#endif
            UpdateFollowPositions(includeSplash);
            ApplyVfx(includeSplash);
            if (!drops.Running)
            {
                using (RainStart.Auto()) drops.Resume(rainEffect);
            }
            else if (includeSplash && !splashes.Running)
            {
                using (SplashStart.Auto()) splashes.Resume(splashEffect);
            }
        }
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

    private void IdleEffects()
    {
        drops.Idle(rainEffect);
        splashes.Idle(splashEffect);
        visibleFrames = 0;
        rainSeconds = 0f;
    }

    private void StopEffects()
    {
        drops.Disable(rainEffect);
        splashes.Disable(splashEffect);
        visibleFrames = 0;
        rainSeconds = 0f;
    }

    private void UpdateFollowPositions(bool includeSplash)
    {
        if (rainEffect != null)
        {
            // Camera pitch must not move the rain emitter in front of or below the player.
            Vector3 offset = Quaternion.Euler(0f, followTarget.eulerAngles.y, 0f) * rainLocalOffset;
            rainEffect.transform.SetPositionAndRotation(followTarget.position + offset, Quaternion.identity);
        }

        if (!includeSplash || splashEffect == null)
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
            Vector3 normal = hit.normal.normalized;
            Vector3 view = (followTarget.position - hit.point).normalized;
            float grazing = 1f - Mathf.InverseLerp(splashGrazingFullLiftDot,
                splashGrazingNoLiftDot, Mathf.Abs(Vector3.Dot(view, normal)));
            splashPosition = hit.point + normal * (splashSurfaceOffset + splashGrazingAngleLift * grazing);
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

    private bool HasCover()
    {
        return useCoverCheck && followTarget != null && Physics.Raycast(
            followTarget.position + Vector3.up * 0.15f, Vector3.up,
            coverCheckDistance, coverMask, QueryTriggerInteraction.Ignore);
    }

    private void ApplyVfx(bool includeSplash)
    {
        // Interpolate between presets, including when leaving a storm for clear skies.
        // Shelter reduces density only, without turning heavy drops into slow drizzle.
        float visibleIntensity = CurrentRainIntensity;
        float actualRainRate = BlendRates(rainSpawnRate, heavyRainSpawnRate, stormSpawnRate) * coverFactor;
        float actualSplashRate = BlendRates(rainSplashSpawnRate, heavyRainSplashSpawnRate, stormSplashSpawnRate) * coverFactor;
        float dropSpeed = BlendRates(rainDropSpeed, heavyRainDropSpeed, stormDropSpeed, rainDropSpeed);
        float dropLength = BlendRates(rainDropLength, heavyRainDropLength, stormDropLength, rainDropLength);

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

        if (includeSplash)
            ApplySplash(actualSplashRate, visibleIntensity, windVelocity);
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

    private float BlendRates(float rain, float heavy, float storm, float clear = 0f)
    {
        if (currentIntensity <= RainStrength)
            return Mathf.Lerp(clear, rain, currentIntensity / RainStrength);
        if (currentIntensity <= HeavyStrength)
            return Mathf.Lerp(rain, heavy, (currentIntensity - RainStrength) / (HeavyStrength - RainStrength));
        return Mathf.Lerp(heavy, storm, (currentIntensity - HeavyStrength) / (1f - HeavyStrength));
    }

    private static float GetWeatherRainStrength(WeatherType weather)
    {
        switch (weather)
        {
            case WeatherType.Rain:
                return RainStrength;

            case WeatherType.HeavyRain:
                return HeavyStrength;

            case WeatherType.Storm:
                return 1.00f;

            default:
                return 0f;
        }
    }

    private void OnDisable()
    {
        if (Instance == this) StopEffects();
        currentIntensity = 0f;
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

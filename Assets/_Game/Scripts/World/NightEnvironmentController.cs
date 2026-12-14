using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

[DefaultExecutionOrder(-80)]
public sealed class NightEnvironmentController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DayNightLightingController dayNight;
    [SerializeField] private WorldEnvironmentController environmentController;
    [SerializeField] private WeatherSystem weatherSystem;

    [Header("Night Darkness")]
    [Tooltip("Exposure offset added at full night. Negative values make the night darker.")]
    [SerializeField, Range(-4f, 0f)] private float fullNightPostExposureOffset = -1.85f;

    [Tooltip("Saturation offset added at full night.")]
    [SerializeField, Range(-40f, 0f)] private float fullNightSaturationOffset = -8f;

    [Header("Night Tone")]
    [SerializeField] private bool useCoolNightTint = false;
    [SerializeField] private Color fullNightColorFilter = new Color(0.92f, 0.95f, 1.00f, 1f);

    [Header("Bad Weather Atmosphere")]
    [SerializeField] private bool useWeatherAtmosphere = true;

    [Tooltip("Makes cloudy/rainy weather slightly darker even during daytime.")]
    [SerializeField, Range(-3f, 0f)] private float cloudyPostExposureOffset = -0.12f;
    [SerializeField, Range(-3f, 0f)] private float rainPostExposureOffset = -0.45f;
    [SerializeField, Range(-3f, 0f)] private float heavyRainPostExposureOffset = -0.80f;
    [SerializeField, Range(-3f, 0f)] private float stormPostExposureOffset = -1.20f;
    [SerializeField, Range(-3f, 0f)] private float fogPostExposureOffset = -0.35f;

    [SerializeField, Range(-50f, 0f)] private float cloudySaturationOffset = -6f;
    [SerializeField, Range(-50f, 0f)] private float rainSaturationOffset = -14f;
    [SerializeField, Range(-50f, 0f)] private float heavyRainSaturationOffset = -24f;
    [SerializeField, Range(-50f, 0f)] private float stormSaturationOffset = -34f;
    [SerializeField, Range(-50f, 0f)] private float fogSaturationOffset = -10f;

    [SerializeField, Range(-50f, 0f)] private float cloudyContrastOffset = -2f;
    [SerializeField, Range(-50f, 0f)] private float rainContrastOffset = -6f;
    [SerializeField, Range(-50f, 0f)] private float heavyRainContrastOffset = -10f;
    [SerializeField, Range(-50f, 0f)] private float stormContrastOffset = -14f;
    [SerializeField, Range(-50f, 0f)] private float fogContrastOffset = -8f;

    [SerializeField] private Color cloudyColorFilter = new Color(0.95f, 0.96f, 0.97f, 1f);
    [SerializeField] private Color rainColorFilter = new Color(0.90f, 0.92f, 0.94f, 1f);
    [SerializeField] private Color heavyRainColorFilter = new Color(0.84f, 0.87f, 0.90f, 1f);
    [SerializeField] private Color stormColorFilter = new Color(0.78f, 0.82f, 0.86f, 1f);
    [SerializeField] private Color fogColorFilter = new Color(0.92f, 0.93f, 0.94f, 1f);

    [Header("Blend")]
    [SerializeField, Min(0.1f)] private float smoothingSpeed = 2.5f;

    private ColorAdjustments colorAdjustments;
    private VolumeProfile lastProfile;

    private float basePostExposure;
    private float baseSaturation;
    private float baseContrast;
    private Color baseColorFilter = Color.white;

    private float currentNightFactor;
    private bool baselineCaptured;

    private void Awake()
    {
        ResolveReferences();
        RebindColorAdjustments();
        UpdateNightVisuals(true);
    }

    private void Update()
    {
        ResolveReferences();
        RebindIfNeeded();
        UpdateNightVisuals(false);
    }

    public void ApplyRecommendedVisualDefaults()
    {
        fullNightPostExposureOffset = -1.85f;
        fullNightSaturationOffset = -8f;
        useCoolNightTint = false;
        fullNightColorFilter = new Color(0.92f, 0.95f, 1.00f, 1f);

        useWeatherAtmosphere = true;

        cloudyPostExposureOffset = -0.12f;
        rainPostExposureOffset = -0.45f;
        heavyRainPostExposureOffset = -0.80f;
        stormPostExposureOffset = -1.20f;
        fogPostExposureOffset = -0.35f;

        cloudySaturationOffset = -6f;
        rainSaturationOffset = -14f;
        heavyRainSaturationOffset = -24f;
        stormSaturationOffset = -34f;
        fogSaturationOffset = -10f;

        cloudyContrastOffset = -2f;
        rainContrastOffset = -6f;
        heavyRainContrastOffset = -10f;
        stormContrastOffset = -14f;
        fogContrastOffset = -8f;

        cloudyColorFilter = new Color(0.95f, 0.96f, 0.97f, 1f);
        rainColorFilter = new Color(0.90f, 0.92f, 0.94f, 1f);
        heavyRainColorFilter = new Color(0.84f, 0.87f, 0.90f, 1f);
        stormColorFilter = new Color(0.78f, 0.82f, 0.86f, 1f);
        fogColorFilter = new Color(0.92f, 0.93f, 0.94f, 1f);

        smoothingSpeed = 2.5f;

        RebindColorAdjustments();
        UpdateNightVisuals(true);
    }

    public void ForceRebind()
    {
        lastProfile = null;
        baselineCaptured = false;
        RebindColorAdjustments();
    }

    private void ResolveReferences()
    {
        if (dayNight == null)
            dayNight = GetComponent<DayNightLightingController>();

        if (dayNight == null)
        {
            dayNight = Object.FindFirstObjectByType<DayNightLightingController>();
        }

        if (environmentController == null)
            environmentController = WorldEnvironmentController.Instance;

        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;
    }

    private void RebindIfNeeded()
    {
        if (environmentController == null)
            return;

        if (!environmentController.EnsureBound())
            return;

        if (lastProfile != environmentController.RuntimeProfile)
            RebindColorAdjustments();
    }

    private void RebindColorAdjustments()
    {
        ResolveReferences();

        if (environmentController == null ||
            !environmentController.EnsureBound())
        {
            return;
        }

        colorAdjustments =
            environmentController.GetOrAddColorAdjustments();

        lastProfile = environmentController.RuntimeProfile;

        if (colorAdjustments == null)
            return;

        CaptureBaseline();
    }

    private void CaptureBaseline()
    {
        if (colorAdjustments == null)
            return;

        basePostExposure = colorAdjustments.postExposure.value;
        baseSaturation = colorAdjustments.saturation.value;
        baseContrast = colorAdjustments.contrast.value;
        baseColorFilter = colorAdjustments.colorFilter.value;

        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.contrast.overrideState = true;
        colorAdjustments.colorFilter.overrideState = true;

        baselineCaptured = true;
    }

    private void UpdateNightVisuals(bool immediate)
    {
        if (dayNight == null ||
            colorAdjustments == null ||
            !baselineCaptured)
        {
            return;
        }

        float targetNightFactor = Mathf.Clamp01(dayNight.NightFactor);

        currentNightFactor =
            immediate
                ? targetNightFactor
                : Mathf.MoveTowards(
                    currentNightFactor,
                    targetNightFactor,
                    Time.deltaTime * smoothingSpeed
                );

        float weatherPostExposure =
            useWeatherAtmosphere
                ? EvaluateWeatherFloat(GetWeatherPostExposureOffset)
                : 0f;

        float weatherSaturation =
            useWeatherAtmosphere
                ? EvaluateWeatherFloat(GetWeatherSaturationOffset)
                : 0f;

        float weatherContrast =
            useWeatherAtmosphere
                ? EvaluateWeatherFloat(GetWeatherContrastOffset)
                : 0f;

        Color weatherFilter =
            useWeatherAtmosphere
                ? EvaluateWeatherColorFilter()
                : Color.white;

        colorAdjustments.postExposure.value =
            basePostExposure +
            fullNightPostExposureOffset * currentNightFactor +
            weatherPostExposure;

        colorAdjustments.saturation.value =
            baseSaturation +
            fullNightSaturationOffset * currentNightFactor +
            weatherSaturation;

        colorAdjustments.contrast.value =
            baseContrast + weatherContrast;

        Color nightFilter =
            useCoolNightTint
                ? Color.Lerp(
                    baseColorFilter,
                    fullNightColorFilter,
                    currentNightFactor
                )
                : baseColorFilter;

        colorAdjustments.colorFilter.value =
            MultiplyColors(
                nightFilter,
                weatherFilter
            );
    }

    private float EvaluateWeatherFloat(System.Func<WeatherType, float> evaluator)
    {
        if (weatherSystem == null || evaluator == null)
            return 0f;

        WeatherType fromType = weatherSystem.CurrentWeather;
        WeatherType toType = weatherSystem.TargetWeather;

        float from = evaluator(fromType);
        float to = evaluator(toType);

        if (!weatherSystem.IsTransitioning || fromType == toType)
            return to;

        float t = Mathf.SmoothStep(0f, 1f, weatherSystem.Transition01);
        return Mathf.Lerp(from, to, t);
    }

    private Color EvaluateWeatherColorFilter()
    {
        if (weatherSystem == null)
            return Color.white;

        WeatherType fromType = weatherSystem.CurrentWeather;
        WeatherType toType = weatherSystem.TargetWeather;

        Color from = GetWeatherColorFilter(fromType);
        Color to = GetWeatherColorFilter(toType);

        if (!weatherSystem.IsTransitioning || fromType == toType)
            return to;

        float t = Mathf.SmoothStep(0f, 1f, weatherSystem.Transition01);
        return Color.Lerp(from, to, t);
    }

    private float GetWeatherPostExposureOffset(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy: return cloudyPostExposureOffset;
            case WeatherType.Rain: return rainPostExposureOffset;
            case WeatherType.HeavyRain: return heavyRainPostExposureOffset;
            case WeatherType.Storm: return stormPostExposureOffset;
            case WeatherType.Fog: return fogPostExposureOffset;
            default: return 0f;
        }
    }

    private float GetWeatherSaturationOffset(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy: return cloudySaturationOffset;
            case WeatherType.Rain: return rainSaturationOffset;
            case WeatherType.HeavyRain: return heavyRainSaturationOffset;
            case WeatherType.Storm: return stormSaturationOffset;
            case WeatherType.Fog: return fogSaturationOffset;
            default: return 0f;
        }
    }

    private float GetWeatherContrastOffset(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy: return cloudyContrastOffset;
            case WeatherType.Rain: return rainContrastOffset;
            case WeatherType.HeavyRain: return heavyRainContrastOffset;
            case WeatherType.Storm: return stormContrastOffset;
            case WeatherType.Fog: return fogContrastOffset;
            default: return 0f;
        }
    }

    private Color GetWeatherColorFilter(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy: return cloudyColorFilter;
            case WeatherType.Rain: return rainColorFilter;
            case WeatherType.HeavyRain: return heavyRainColorFilter;
            case WeatherType.Storm: return stormColorFilter;
            case WeatherType.Fog: return fogColorFilter;
            default: return Color.white;
        }
    }

    private static Color MultiplyColors(Color a, Color b)
    {
        return new Color(
            a.r * b.r,
            a.g * b.g,
            a.b * b.b,
            a.a * b.a
        );
    }
}

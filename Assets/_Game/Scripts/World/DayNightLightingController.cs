using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

[DefaultExecutionOrder(-100)]
public sealed class DayNightLightingController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameTimeSystem timeSystem;
    [SerializeField] private Light sunLight;
    [SerializeField] private Light moonLight;

    [Header("Sun Path")]
    [SerializeField, Range(0f, 24f)] private float sunriseHour = 6f;
    [SerializeField, Range(0f, 24f)] private float sunsetHour = 20f;
    [SerializeField, Range(-180f, 180f)] private float sunAzimuth = -17f;

    [Header("Sun")]
    [SerializeField, Min(0f)] private float sunMaximumLux = 71000f;
    [SerializeField] private AnimationCurve sunIntensityByHeight = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.025f, 0.015f),
        new Keyframe(0.10f, 0.12f),
        new Keyframe(0.30f, 0.52f),
        new Keyframe(1f, 1f)
    );

    [Header("Sun Color")]
    [SerializeField] private bool controlSunColor = true;
    [SerializeField] private Gradient sunColorByHeight;

    [Header("Moon")]
    [Tooltip("Recommended starting value for a dark survival-game night: 0.02-0.05 Lux.")]
    [SerializeField, Min(0f)] private float moonMaximumLux = 0.035f;
    [SerializeField] private Color moonColor = new Color(0.62f, 0.72f, 1f, 1f);
    [SerializeField] private AnimationCurve moonIntensityByHeight = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.10f, 0.12f),
        new Keyframe(0.45f, 0.70f),
        new Keyframe(1f, 1f)
    );

    [Header("Twilight")]
    [Tooltip("Signed sun-height value where the scene is considered full night.")]
    [SerializeField, Range(-0.25f, 0f)] private float fullNightSignedHeight = -0.08f;
    [Tooltip("Signed sun-height value where the scene is considered full day.")]
    [SerializeField, Range(0f, 0.25f)] private float fullDaySignedHeight = 0.10f;

    private HDAdditionalLightData sunHd;
    private HDAdditionalLightData moonHd;

    public float SunHeight01 { get; private set; }
    public float SignedSunHeight { get; private set; }
    public float DayFactor { get; private set; }
    public float NightFactor { get; private set; }
    public bool IsDay => DayFactor > 0.5f;
    public Light SunLight => sunLight;
    public Light MoonLight => moonLight;

    public void SetSunLight(Light value)
    {
        sunLight = value;
        sunHd = sunLight != null ? sunLight.GetComponent<HDAdditionalLightData>() : null;
        UpdateLighting();
    }

    public void SetMoonLight(Light value)
    {
        moonLight = value;
        moonHd = moonLight != null ? moonLight.GetComponent<HDAdditionalLightData>() : null;

        if (moonLight != null)
            moonLight.color = moonColor;

        UpdateLighting();
    }

    private void Reset()
    {
        CreateDefaultGradient();
    }

    private void Awake()
    {
        ResolveReferences();
        CreateDefaultGradientIfNeeded();
        UpdateLighting();
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void Update()
    {
        UpdateLighting();
    }

    public void ApplyRecommendedVisualDefaults()
    {
        controlSunColor = true;
        moonMaximumLux = 0.035f;
        moonColor = new Color(0.62f, 0.72f, 1f, 1f);
        fullNightSignedHeight = -0.08f;
        fullDaySignedHeight = 0.10f;
        CreateDefaultGradient();

        if (moonLight != null)
            moonLight.color = moonColor;

        UpdateLighting();
    }

    public void UpdateLighting()
    {
        if (timeSystem == null)
            timeSystem = GameTimeSystem.Instance;

        if (timeSystem == null || sunLight == null)
            return;

        ResolveReferences();

        float hour = timeSystem.CurrentHourExact;
        float solarAngle = CalculateSolarAngle(hour);

        sunLight.transform.rotation = Quaternion.Euler(solarAngle, sunAzimuth, 0f);

        SignedSunHeight = Mathf.Sin(solarAngle * Mathf.Deg2Rad);
        SunHeight01 = Mathf.Clamp01(SignedSunHeight);

        float day01 = Mathf.InverseLerp(
            fullNightSignedHeight,
            fullDaySignedHeight,
            SignedSunHeight
        );

        DayFactor = Mathf.SmoothStep(0f, 1f, day01);
        NightFactor = 1f - DayFactor;

        float weatherSunMultiplier = WeatherSystem.Instance != null
            ? WeatherSystem.Instance.CurrentSunIntensityMultiplier
            : 1f;

        float sunCurve = Mathf.Max(0f, sunIntensityByHeight.Evaluate(SunHeight01));
        float sunLux = sunMaximumLux * sunCurve * weatherSunMultiplier;

        if (SignedSunHeight <= 0f)
            sunLux = 0f;

        SetLux(sunLight, sunHd, sunLux);
        sunLight.enabled = sunLux > 0.001f;

        if (controlSunColor && sunColorByHeight != null)
            sunLight.color = sunColorByHeight.Evaluate(SunHeight01);

        if (moonLight != null)
        {
            moonLight.transform.rotation = Quaternion.Euler(
                Mathf.Repeat(solarAngle + 180f, 360f),
                Mathf.Repeat(sunAzimuth + 180f, 360f),
                0f
            );

            float moonHeight = Mathf.Clamp01(-SignedSunHeight);
            float weatherMoonMultiplier = WeatherSystem.Instance != null
                ? WeatherSystem.Instance.CurrentMoonIntensityMultiplier
                : 1f;

            float moonLux =
                moonMaximumLux *
                Mathf.Max(0f, moonIntensityByHeight.Evaluate(moonHeight)) *
                weatherMoonMultiplier;

            moonLight.color = moonColor;
            SetLux(moonLight, moonHd, moonLux);
            moonLight.enabled = NightFactor > 0.15f && moonLux > 0.0001f;
        }
    }

    private float CalculateSolarAngle(float hour)
    {
        float sunrise = Mathf.Clamp(sunriseHour, 0f, 23.99f);
        float sunset = Mathf.Clamp(sunsetHour, 0.01f, 24f);

        if (sunset <= sunrise + 0.01f)
            sunset = Mathf.Min(24f, sunrise + 0.01f);

        float daylightDuration = sunset - sunrise;
        float nightDuration = 24f - daylightDuration;

        if (hour >= sunrise && hour < sunset)
        {
            float dayProgress = Mathf.InverseLerp(sunrise, sunset, hour);
            return dayProgress * 180f;
        }

        float elapsedNight = hour >= sunset
            ? hour - sunset
            : (24f - sunset) + hour;

        float nightProgress = nightDuration > 0.001f
            ? Mathf.Clamp01(elapsedNight / nightDuration)
            : 0f;

        return 180f + nightProgress * 180f;
    }

    private void ResolveReferences()
    {
        if (timeSystem == null)
            timeSystem = GameTimeSystem.Instance;

        if (sunLight != null && sunHd == null)
            sunHd = sunLight.GetComponent<HDAdditionalLightData>();

        if (moonLight != null && moonHd == null)
            moonHd = moonLight.GetComponent<HDAdditionalLightData>();
    }

    private static void SetLux(Light light, HDAdditionalLightData hdData, float lux)
    {
        lux = Mathf.Max(0f, lux);

        if (hdData != null)
            hdData.SetIntensity(lux);
        else if (light != null)
            light.intensity = lux;
    }

    private void CreateDefaultGradientIfNeeded()
    {
        if (sunColorByHeight == null)
            CreateDefaultGradient();
    }

    private void CreateDefaultGradient()
    {
        sunColorByHeight = new Gradient();
        sunColorByHeight.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1.00f, 0.26f, 0.10f), 0.00f),
                new GradientColorKey(new Color(1.00f, 0.47f, 0.20f), 0.06f),
                new GradientColorKey(new Color(1.00f, 0.74f, 0.52f), 0.18f),
                new GradientColorKey(new Color(1.00f, 0.94f, 0.86f), 0.45f),
                new GradientColorKey(Color.white, 0.75f),
                new GradientColorKey(Color.white, 1.00f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(1f, 1f)
            }
        );
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        sunriseHour = Mathf.Clamp(sunriseHour, 0f, 23.99f);
        sunsetHour = Mathf.Clamp(sunsetHour, sunriseHour + 0.01f, 24f);
        sunMaximumLux = Mathf.Max(0f, sunMaximumLux);
        moonMaximumLux = Mathf.Max(0f, moonMaximumLux);

        if (fullDaySignedHeight <= fullNightSignedHeight)
            fullDaySignedHeight = Mathf.Min(0.25f, fullNightSignedHeight + 0.01f);

        ResolveReferences();

        if (!Application.isPlaying)
            UpdateLighting();
    }
#endif
}

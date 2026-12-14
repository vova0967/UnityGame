using UnityEngine;

[DefaultExecutionOrder(-135)]
public sealed class WorldVegetationWindController : MonoBehaviour
{
    public static WorldVegetationWindController Instance { get; private set; }

    [Header("Source")]
    [SerializeField] private WorldWindController worldWindController;

    [Header("Unity / SpeedTree Wind")]
    [SerializeField] private bool driveUnityWindZone = true;
    [SerializeField] private WindZone directionalWindZone;

    [Tooltip("WindZone Main = wind km/h multiplied by this value.")]
    [SerializeField, Min(0.001f)] private float windMainPerKmh = 0.025f;

    [SerializeField, Range(0f, 3f)] private float maximumWindMain = 2.5f;
    [SerializeField, Range(0f, 3f)] private float maximumTurbulence = 1.25f;
    [SerializeField, Range(0f, 2f)] private float pulseMagnitude = 0.45f;
    [SerializeField, Range(0.01f, 2f)] private float pulseFrequency = 0.25f;

    [Header("NatureManufacture Wind")]
    [Tooltip("NatureManufacture foliage uses WIND_SETTINGS_* shader globals.")]
    [SerializeField] private bool driveNatureManufactureWind = true;

    [SerializeField] private Texture2D natureManufactureNoiseTexture;
    [SerializeField] private Texture2D natureManufactureGustTexture;

    [SerializeField, Min(1f)] private float flexNoiseWorldSize = 175f;
    [SerializeField, Min(1f)] private float shiverNoiseWorldSize = 10f;

    [SerializeField, Min(0f)] private float turbulenceFromKmh = 0.25f;
    [SerializeField, Min(0f)] private float gustSpeed = 50f;
    [SerializeField, Min(0f)] private float gustScale = 1f;
    [SerializeField, Min(1f)] private float gustWorldSize = 600f;

    [Header("Diagnostics")]
    [SerializeField] private bool applyCommonFallbackGlobals = true;

    private static readonly int NMTexNoise =
        Shader.PropertyToID("WIND_SETTINGS_TexNoise");

    private static readonly int NMTexGust =
        Shader.PropertyToID("WIND_SETTINGS_TexGust");

    private static readonly int NMDirectionAndSpeed =
        Shader.PropertyToID("WIND_SETTINGS_WorldDirectionAndSpeed");

    private static readonly int NMFlexNoiseScale =
        Shader.PropertyToID("WIND_SETTINGS_FlexNoiseScale");

    private static readonly int NMShiverNoiseScale =
        Shader.PropertyToID("WIND_SETTINGS_ShiverNoiseScale");

    private static readonly int NMTurbulence =
        Shader.PropertyToID("WIND_SETTINGS_Turbulence");

    private static readonly int NMGustSpeed =
        Shader.PropertyToID("WIND_SETTINGS_GustSpeed");

    private static readonly int NMGustScale =
        Shader.PropertyToID("WIND_SETTINGS_GustScale");

    private static readonly int NMGustWorldScale =
        Shader.PropertyToID("WIND_SETTINGS_GustWorldScale");

    private static readonly int GlobalWindDirection =
        Shader.PropertyToID("_GlobalWindDirection");

    private static readonly int GlobalWindVelocity =
        Shader.PropertyToID("_GlobalWindVelocity");

    private static readonly int GlobalWindSpeed =
        Shader.PropertyToID("_GlobalWindSpeed");

    public WindZone DirectionalWindZone => directionalWindZone;

    public bool HasNatureManufactureTextures =>
        natureManufactureNoiseTexture != null &&
        natureManufactureGustTexture != null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResolveReferences();
        ApplyWind();
    }

    private void Update()
    {
        ResolveReferences();
        ApplyWind();
    }

    public void ForceApply()
    {
        ResolveReferences();
        ApplyWind();
    }

    private void ResolveReferences()
    {
        if (worldWindController == null)
            worldWindController = WorldWindController.Instance;
    }

    private void ApplyWind()
    {
        if (worldWindController == null)
            return;

        Vector3 direction =
            worldWindController.CurrentWindDirectionWorld;

        float speedKmh =
            worldWindController.CurrentWindSpeedKmh;

        float speedMps =
            speedKmh / 3.6f;

        if (driveUnityWindZone &&
            directionalWindZone != null)
        {
            ApplyUnityWindZone(
                direction,
                speedKmh
            );
        }

        if (driveNatureManufactureWind)
        {
            ApplyNatureManufactureWind(
                direction,
                speedKmh,
                speedMps
            );
        }

        if (applyCommonFallbackGlobals)
        {
            Shader.SetGlobalVector(
                GlobalWindDirection,
                new Vector4(
                    direction.x,
                    direction.y,
                    direction.z,
                    0f
                )
            );

            Shader.SetGlobalVector(
                GlobalWindVelocity,
                new Vector4(
                    direction.x * speedMps,
                    direction.y * speedMps,
                    direction.z * speedMps,
                    0f
                )
            );

            Shader.SetGlobalFloat(
                GlobalWindSpeed,
                speedMps
            );
        }
    }

    private void ApplyUnityWindZone(
        Vector3 direction,
        float speedKmh)
    {
        directionalWindZone.mode =
            WindZoneMode.Directional;

        if (direction.sqrMagnitude > 0.0001f)
        {
            directionalWindZone.transform.rotation =
                Quaternion.LookRotation(
                    direction.normalized,
                    Vector3.up
                );
        }

        float main =
            Mathf.Clamp(
                speedKmh * windMainPerKmh,
                0f,
                maximumWindMain
            );

        float normalized =
            maximumWindMain > 0.0001f
                ? Mathf.Clamp01(
                    main / maximumWindMain
                )
                : 0f;

        directionalWindZone.windMain = main;

        directionalWindZone.windTurbulence =
            Mathf.Lerp(
                0.08f,
                maximumTurbulence,
                normalized
            );

        directionalWindZone.windPulseMagnitude =
            pulseMagnitude;

        directionalWindZone.windPulseFrequency =
            pulseFrequency;
    }

    private void ApplyNatureManufactureWind(
        Vector3 direction,
        float speedKmh,
        float speedMps)
    {
        if (natureManufactureNoiseTexture != null)
        {
            Shader.SetGlobalTexture(
                NMTexNoise,
                natureManufactureNoiseTexture
            );
        }

        if (natureManufactureGustTexture != null)
        {
            Shader.SetGlobalTexture(
                NMTexGust,
                natureManufactureGustTexture
            );
        }

        Shader.SetGlobalVector(
            NMDirectionAndSpeed,
            new Vector4(
                direction.x,
                direction.y,
                direction.z,
                speedMps
            )
        );

        Shader.SetGlobalFloat(
            NMFlexNoiseScale,
            1f / Mathf.Max(1f, flexNoiseWorldSize)
        );

        Shader.SetGlobalFloat(
            NMShiverNoiseScale,
            1f / Mathf.Max(1f, shiverNoiseWorldSize)
        );

        Shader.SetGlobalFloat(
            NMTurbulence,
            speedKmh * turbulenceFromKmh
        );

        Shader.SetGlobalFloat(
            NMGustSpeed,
            gustSpeed
        );

        Shader.SetGlobalFloat(
            NMGustScale,
            gustScale
        );

        Shader.SetGlobalFloat(
            NMGustWorldScale,
            1f / Mathf.Max(1f, gustWorldSize)
        );
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        windMainPerKmh = Mathf.Max(
            0.001f,
            windMainPerKmh
        );

        flexNoiseWorldSize = Mathf.Max(
            1f,
            flexNoiseWorldSize
        );

        shiverNoiseWorldSize = Mathf.Max(
            1f,
            shiverNoiseWorldSize
        );

        gustWorldSize = Mathf.Max(
            1f,
            gustWorldSize
        );
    }
#endif
}

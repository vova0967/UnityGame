using Unity.Profiling;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-110)]
public sealed class WorldWetnessController : MonoBehaviour
{
    private sealed class MaterialState
    {
        public Material source;

        public bool hasBaseColor;
        public int colorPropertyId;
        public Color baseColor;

        public bool hasSecondaryColor;
        public int secondaryColorPropertyId;
        public Color secondaryBaseColor;

        public bool usesMaskSmoothness;
        public int smoothnessPropertyId;
        public float smoothness;
        public float smoothnessRemapMin;
        public float smoothnessRemapMax;

        public bool isCustomRoadShader;
        public bool isVegetationShader;
        public bool isLayeredVegetationShader;

        public readonly List<int> vegetationExtraColorIds = new List<int>();
        public readonly List<Color> vegetationExtraBaseColors = new List<Color>();

        public readonly List<int> vegetationExtraSmoothMinIds = new List<int>();
        public readonly List<int> vegetationExtraSmoothMaxIds = new List<int>();
        public readonly List<float> vegetationExtraSmoothMins = new List<float>();
        public readonly List<float> vegetationExtraSmoothMaxs = new List<float>();
    }

    private sealed class RendererBinding
    {
        public Renderer renderer;
        public int slot;
        public MaterialState state;
        public readonly MaterialPropertyBlock original = new MaterialPropertyBlock();
        public WetnessExposureProbe exposureProbe;
        public float appliedWetness;
    }

    // HDRP/TerrainLit reads up to eight layers. The indices belong to the
    // terrain, not to a TerrainLayer asset shared by several tiles.
    private sealed class TerrainLayerState
    {
        public int diffuseId, maskOffsetId, maskScaleId, smoothnessId;
        public Vector4 diffuseScale, maskMin, maskMax;
        public float smoothness;
        public bool usesMaskMap;
    }

    private sealed class TerrainBinding
    {
        public Terrain terrain;
        public TerrainLayerState[] layers;
        public readonly MaterialPropertyBlock original = new MaterialPropertyBlock();
        public readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public bool applied;

        public void Restore()
        {
            if (applied && terrain != null)
                terrain.SetSplatMaterialPropertyBlock(original);
            applied = false;
        }
    }

    private sealed class TerrainDetailBinding
    {
        public TerrainData terrainData;
        public DetailPrototype[] prototypes;
        public Color[] originalHealthyColors;
        public Color[] originalDryColors;
    }

    private sealed class TerrainVegetationPrototypeBinding
    {
        public TerrainData terrainData;
        public TreePrototype[] originalTrees;
        public DetailPrototype[] originalDetails;
        public readonly List<Terrain> terrains = new List<Terrain>();
    }

    public static WorldWetnessController Instance { get; private set; }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private GameTimeSystem timeSystem;

    [Header("Weather Target Wetness")]
    [SerializeField, Range(0f, 1f)] private float clearWetness = 0f;
    [SerializeField, Range(0f, 1f)] private float cloudyWetness = 0f;
    [SerializeField, Range(0f, 1f)] private float rainWetness = 0.60f;
    [SerializeField, Range(0f, 1f)] private float heavyRainWetness = 0.90f;
    [SerializeField, Range(0f, 1f)] private float stormWetness = 1.00f;
    [SerializeField, Range(0f, 1f)] private float fogWetness = 0.15f;

    [Header("World Wetting Time (game minutes from 0 to 1)")]
    [SerializeField, Min(1f)] private float rainWettingMinutes = 25f;
    [SerializeField, Min(1f)] private float heavyRainWettingMinutes = 12f;
    [SerializeField, Min(1f)] private float stormWettingMinutes = 6f;
    [SerializeField, Min(1f)] private float fogWettingMinutes = 90f;

    [Tooltip("Global multiplier for wetting speed. 2.5 means surfaces wet 2.5x faster while preserving the per-weather ratios above.")]
    [SerializeField, Range(1f, 8f)] private float wettingSpeedMultiplier = 2.5f;

    [Header("World Drying")]
    [SerializeField, Min(1f)] private float dryingMinutes = 180f;

    [Header("HDRP/Lit Materials")]
    [SerializeField, Range(0.3f, 1f)] private float materialWetColorMultiplier = 0.78f;
    [SerializeField, Range(0f, 1f)] private float materialWetSmoothness = 0.72f;
    [SerializeField, Range(0f, 1f)] private float materialWetSmoothnessRemapMin = 0.50f;
    [SerializeField, Range(0f, 1f)] private float materialWetSmoothnessRemapMax = 0.92f;

    [Header("Compatible Road Shaders")]
    [Tooltip("Used for shaders with _Color + _MainSmoothnessPower, like the supplied road material.")]
    [SerializeField, Range(0f, 1f)] private float customRoadWetSmoothness = 0.82f;

    [Tooltip("Roads usually become a little darker when wet.")]
    [SerializeField, Range(0.3f, 1f)] private float customRoadWetColorMultiplier = 0.72f;

    [Header("Exact Vegetation Shaders")]
    [Tooltip("Full-wet multiplier for leaves, grass, fern, ivy and cross/billboard foliage.")]
    [SerializeField, Range(0.3f, 1f)] private float vegetationWetColorMultiplier = 0.70f;

    [Tooltip("Used when a vegetation material has no usable smoothness remap.")]
    [SerializeField, Range(0f, 1f)] private float vegetationWetSmoothness = 0.85f;

    [Tooltip("Full-wet minimum smoothness remap for leaves/grass/cross materials.")]
    [SerializeField, Range(0f, 1f)] private float vegetationWetSmoothnessRemapMin = 0.55f;

    [Tooltip("Full-wet maximum smoothness remap for leaves/grass/cross materials.")]
    [SerializeField, Range(0f, 1f)] private float vegetationWetSmoothnessRemapMax = 1.00f;

    [Tooltip("Full-wet multiplier for bark/trunk layered vegetation materials.")]
    [SerializeField, Range(0.3f, 1f)] private float layeredTrunkWetColorMultiplier = 0.72f;

    [Tooltip("Full-wet minimum for Bark/Trunk and layer 0..3 smoothness remaps.")]
    [SerializeField, Range(0f, 1f)] private float layeredTrunkWetSmoothnessRemapMin = 0.45f;

    [Header("Vegetation Shader Global Wetness")]
    [Tooltip("Final RGB multiplier for wet leaves/grass.")]
    [SerializeField, Range(0.3f, 1f)] private float vegetationShaderWetDarken = 0.72f;

    [Tooltip("Minimum final smoothness for wet leaves/grass.")]
    [SerializeField, Range(0f, 1f)] private float vegetationShaderWetSmoothness = 0.82f;

    [Tooltip("Final RGB multiplier for wet bark/trunks.")]
    [SerializeField, Range(0.3f, 1f)] private float barkShaderWetDarken = 0.80f;

    [Tooltip("Minimum final smoothness for wet bark/trunks.")]
    [SerializeField, Range(0f, 1f)] private float barkShaderWetSmoothness = 0.68f;

    [Tooltip("Minimum specular used by legacy NatureManufacture Specular shaders.")]
    [SerializeField, Range(0f, 1f)] private float vegetationShaderWetSpecular = 0.22f;

    [Header("Terrain Grass / Details")]
    [Tooltip("Tint multiplier applied to Terrain DetailPrototype healthyColor/dryColor at full wetness.")]
    [SerializeField, Range(0.3f, 1f)] private float terrainDetailWetColorMultiplier = 0.70f;

    [Header("Terrain Prototype Rebuild")]
    [Tooltip("Terrain prototypes are rebuilt only after wetness changes by at least this amount.")]
    [SerializeField, Range(0.01f, 0.25f)] private float terrainPrototypeRebuildStep = 0.03f;

    [Tooltip("Also call Terrain.Flush() after replacing prototype arrays.")]
    [SerializeField] private bool flushTerrainAfterPrototypeRebuild = true;

    [Header("Terrain Layers")]
    [SerializeField, Range(0.3f, 1f)] private float terrainWetColorMultiplier = 0.80f;
    [SerializeField, Range(0f, 1f)] private float terrainWetSmoothness = 0.70f;
    [SerializeField, Range(0f, 1f)] private float terrainWetMaskSmoothnessMin = 0.48f;
    [SerializeField, Range(0f, 1f)] private float terrainWetMaskSmoothnessMax = 0.90f;

    [Header("Scanning")]
    [SerializeField] private bool includeInactiveObjects = true;
    [SerializeField] private bool allowCompatibleOpaqueMaterials = false;

    [Header("Persistence")]
    [SerializeField] private bool keepAcrossScenes = true;

    // SetPropertyBlock copies its input. Reuse one buffer across renderers.
    private MaterialPropertyBlock wetnessBlock;

    private readonly Dictionary<Material, MaterialState> materialStates =
        new Dictionary<Material, MaterialState>();

    private readonly List<RendererBinding> rendererBindings =
        new List<RendererBinding>();

    private readonly List<TerrainBinding> terrainBindings = new List<TerrainBinding>();

    private readonly List<TerrainDetailBinding> terrainDetailBindings =
        new List<TerrainDetailBinding>();

    private readonly List<WetnessExclude> exclusions =
        new List<WetnessExclude>();

    private readonly HashSet<WetnessExposureProbe> dynamicProbes =
        new HashSet<WetnessExposureProbe>();

    private readonly HashSet<TerrainData> terrainVegetationDatas =
        new HashSet<TerrainData>();

    private readonly HashSet<Material> terrainPrototypeMaterials =
        new HashSet<Material>();

    private readonly List<TerrainVegetationPrototypeBinding> terrainVegetationBindings =
        new List<TerrainVegetationPrototypeBinding>();

    private float currentWetness;
    private float lastTerrainAppliedWetness = -1f;
    private float lastVegetationSharedWetness = -1f;
    private float lastTerrainDetailWetness = -1f;
    private float lastTerrainPrototypeRebuildWetness = -1f;
    private bool subscribedToTime;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static readonly int MaskMapId = Shader.PropertyToID("_MaskMap");

    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int MainSmoothnessPowerId = Shader.PropertyToID("_MainSmoothnessPower");
    private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
    private static readonly int SmoothnessRemapMinId = Shader.PropertyToID("_SmoothnessRemapMin");
    private static readonly int SmoothnessRemapMaxId = Shader.PropertyToID("_SmoothnessRemapMax");
    private static readonly int SurfaceTypeId = Shader.PropertyToID("_SurfaceType");

    private const string VillageShader = "Garage Tales/Village Wet Lit";
    private static readonly int WetResponseId = Shader.PropertyToID("_GTWetResponse");
    private static readonly int ToRainId = Shader.PropertyToID("_GTToRain");
    private static readonly int WorldWetnessGlobalId =
        Shader.PropertyToID("_WorldWetness");

    private static readonly int WorldWetnessVegetationDarkenGlobalId =
        Shader.PropertyToID("_WorldWetnessVegetationDarken");

    private static readonly int WorldWetnessVegetationSmoothnessGlobalId =
        Shader.PropertyToID("_WorldWetnessVegetationSmoothness");

    private static readonly int WorldWetnessBarkDarkenGlobalId =
        Shader.PropertyToID("_WorldWetnessBarkDarken");

    private static readonly int WorldWetnessBarkSmoothnessGlobalId =
        Shader.PropertyToID("_WorldWetnessBarkSmoothness");

    private static readonly int WorldWetnessSpecularGlobalId =
        Shader.PropertyToID("_WorldWetnessSpecular");

    private static readonly int EnableWindId = Shader.PropertyToID("_EnableWind");
    private static readonly int TransmissionEnableId = Shader.PropertyToID("_TransmissionEnable");
    private static readonly int AlphaCutoffEnableId = Shader.PropertyToID("_AlphaCutoffEnable");
    private static readonly int ThicknessId = Shader.PropertyToID("_Thickness");

    private static readonly int HealthyColorId = Shader.PropertyToID("_HealthyColor");
    private static readonly int DryColorId = Shader.PropertyToID("_DryColor");
    private static readonly int BarkBaseColorId = Shader.PropertyToID("_BarkBaseColor");
    private static readonly int TrunkBaseColorId = Shader.PropertyToID("_TrunkBaseColor");

    private static readonly int[] LayerBaseColorIds =
    {
        Shader.PropertyToID("_BaseColor0"),
        Shader.PropertyToID("_BaseColor1"),
        Shader.PropertyToID("_BaseColor2"),
        Shader.PropertyToID("_BaseColor3")
    };

    private static readonly int BarkSmoothnessRemapMinId = Shader.PropertyToID("_BarkSmoothnessRemapMin");
    private static readonly int BarkSmoothnessRemapMaxId = Shader.PropertyToID("_BarkSmoothnessRemapMax");
    private static readonly int TrunkSmoothnessRemapMinId = Shader.PropertyToID("_TrunkSmoothnessRemapMin");
    private static readonly int TrunkSmoothnessRemapMaxId = Shader.PropertyToID("_TrunkSmoothnessRemapMax");

    private static readonly int[] LayerSmoothnessRemapMinIds =
    {
        Shader.PropertyToID("_SmoothnessRemapMin0"),
        Shader.PropertyToID("_SmoothnessRemapMin1"),
        Shader.PropertyToID("_SmoothnessRemapMin2"),
        Shader.PropertyToID("_SmoothnessRemapMin3")
    };

    private static readonly int[] LayerSmoothnessRemapMaxIds =
    {
        Shader.PropertyToID("_SmoothnessRemapMax0"),
        Shader.PropertyToID("_SmoothnessRemapMax1"),
        Shader.PropertyToID("_SmoothnessRemapMax2"),
        Shader.PropertyToID("_SmoothnessRemapMax3")
    };

    public float CurrentWetness => currentWetness;
    public float TargetWetness => GetTargetWetness();
    public int RuntimeMaterialCount => materialStates.Count;
    public int GlobalVillageSlots { get; private set; }
    public int LocalMaterialSlots => rendererBindings.Count;
    public int RuntimeTerrainLayerCount { get; private set; }
    public int DynamicExposureProbeCount => dynamicProbes.Count;
    public int TerrainVegetationDataCount => terrainVegetationDatas.Count;
    public int TerrainPrototypeMaterialCount => terrainPrototypeMaterials.Count;
    public float TerrainPrototypeAppliedWetness => lastTerrainPrototypeRebuildWetness;

    public string GetTerrainPrototypeMaterialDiagnostic()
    {
        foreach (Material material in terrainPrototypeMaterials)
        {
            if (material == null)
                continue;

            string value = material.name;

            if (material.HasProperty("_HealthyColor"))
                value += " | HealthyColor=" + material.GetColor("_HealthyColor");

            if (material.HasProperty("_BaseColor"))
                value += " | BaseColor=" + material.GetColor("_BaseColor");

            if (material.HasProperty("_SmoothnessRemapMin"))
                value += " | SmoothMin=" + material.GetFloat("_SmoothnessRemapMin").ToString("0.###");

            return value;
        }

        return "<none>";
    }

    private bool bindingsReady;
    private float lastWorldWetness = -1f;
    private bool lastSampleSettled;
    private static readonly ProfilerMarker WetnessMarker = new ProfilerMarker("GarageTales.WetnessMaterials");
    private static readonly ProfilerMarker TerrainMarker = new ProfilerMarker("GarageTales.WetnessTerrain");
    private static readonly ProfilerMarker SlotsMarker = new ProfilerMarker("GarageTales.WetnessSlots");
    // Limit both script time and the number of new per-material overrides sent to HDRP.
    private const int SlotsPerFrame = 96;
    private static readonly long SliceTicks = System.Math.Max(1L, System.Diagnostics.Stopwatch.Frequency / 2000L);
    private int nextSlot, slotsRemaining;
    private const double MaterialInterval = 1.0 / 15.0;
    private double nextMaterialUpdate;
    private bool wetnessDirty;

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

        SceneManager.sceneLoaded += HandleSceneLoaded;

        ResolveReferences();
        SubscribeToTime();
    }

    private void Start()
    {
        // sceneLoaded normally runs between Awake and Start. A controller added
        // at runtime still needs the initial scan.
        if (!bindingsReady)
            RebuildSceneBindings();
    }

    private void Update()
    {
        ResolveReferences();
        SubscribeToTime();

        if (timeSystem == null)
            AdvanceWetness(Time.deltaTime / 2f);

        // Finish pending slots even if the clock has stopped since the last change.
        bool schedule = wetnessDirty && Time.unscaledTimeAsDouble >= nextMaterialUpdate;
        if (!schedule && slotsRemaining == 0) return;
        using (WetnessMarker.Auto())
        {
            if (schedule) ScheduleWetness(false);
#if UNITY_EDITOR
            if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Materials)) return;
#endif
            if (slotsRemaining > 0) ApplyRendererSlice();
        }
    }

    public void RebuildSceneBindings()
    {
        RestoreRendererPropertyBlocks();
        RestoreSharedVegetationMaterials();
        RestoreTerrainVegetationPrototypeArrays();
        RestoreTerrainBlocks();
        terrainBindings.Clear();

        materialStates.Clear();
        rendererBindings.Clear();
        dynamicProbes.Clear();
        terrainVegetationDatas.Clear();
        terrainPrototypeMaterials.Clear();
        terrainVegetationBindings.Clear();

        GlobalVillageSlots = 0;
        CacheExclusions();
        BindRenderers();
        BindTerrainVegetationPrototypes();
        BindTerrains();

        InitializeDynamicProbeWetness();

        lastTerrainAppliedWetness = -1f;
        lastVegetationSharedWetness = -1f;
        lastTerrainDetailWetness = -1f;
        lastTerrainPrototypeRebuildWetness = -1f;
        bindingsReady = true;
        ScheduleWetness(true);
    }

    public void SetWetnessImmediate(float wetness)
    {
        currentWetness = Mathf.Clamp01(wetness);

        foreach (WetnessExposureProbe probe in dynamicProbes)
        {
            if (probe != null)
                probe.SetWetnessImmediate(currentWetness);
        }

        ScheduleWetness(true);
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (timeSystem == null)
            timeSystem = GameTimeSystem.Instance;
    }

    private void SubscribeToTime()
    {
        if (subscribedToTime || timeSystem == null)
            return;

        timeSystem.GameMinutesAdvanced += HandleGameMinutesAdvanced;
        subscribedToTime = true;
    }

    private void UnsubscribeFromTime()
    {
        if (!subscribedToTime || timeSystem == null)
            return;

        timeSystem.GameMinutesAdvanced -= HandleGameMinutesAdvanced;
        subscribedToTime = false;
    }

    private void HandleGameMinutesAdvanced(float gameMinutes)
    {
        if (isActiveAndEnabled) AdvanceWetness(gameMinutes);
    }

    private void AdvanceWetness(float gameMinutes)
    {
#if UNITY_EDITOR
        if (WeatherSystem.HoldUntil(WeatherSystem.RainStage.Globals)) return;
#endif
        if (gameMinutes <= 0f)
            return;

        float target = GetTargetWetness();

        if (currentWetness != target)
        {
            bool isWetting =
                target > currentWetness;

            float duration =
                isWetting
                    ? GetWettingMinutes()
                    : dryingMinutes;

            float effectiveGameMinutes =
                isWetting
                    ? gameMinutes * Mathf.Max(1f, wettingSpeedMultiplier)
                    : gameMinutes;

            currentWetness = Mathf.MoveTowards(
                currentWetness,
                target,
                effectiveGameMinutes / Mathf.Max(1f, duration)
            );
        }

        bool probeChanged = false;
        foreach (WetnessExposureProbe probe in dynamicProbes)
        {
            if (probe == null) continue;
            float previous = probe.CurrentWetness;
            probe.AdvanceWetness(currentWetness, gameMinutes);
            probeChanged |= previous != probe.CurrentWetness;
        }

        // A sheltered object may still be drying after the weather settles.
        wetnessDirty |= probeChanged || currentWetness != lastWorldWetness ||
            (!lastSampleSettled && currentWetness == target);
    }

    private float GetTargetWetness()
    {
        WeatherType weather =
            weatherSystem != null
                ? weatherSystem.TargetWeather
                : WeatherType.Clear;

        switch (weather)
        {
            case WeatherType.Cloudy: return cloudyWetness;
            case WeatherType.Rain: return rainWetness;
            case WeatherType.HeavyRain: return heavyRainWetness;
            case WeatherType.Storm: return stormWetness;
            case WeatherType.Fog: return fogWetness;
            default: return clearWetness;
        }
    }

    private float GetWettingMinutes()
    {
        WeatherType weather =
            weatherSystem != null
                ? weatherSystem.TargetWeather
                : WeatherType.Clear;

        switch (weather)
        {
            case WeatherType.HeavyRain: return heavyRainWettingMinutes;
            case WeatherType.Storm: return stormWettingMinutes;
            case WeatherType.Fog: return fogWettingMinutes;
            default: return rainWettingMinutes;
        }
    }

    private void CacheExclusions()
    {
        exclusions.Clear();

        WetnessExclude[] found =
            UnityEngine.Object.FindObjectsByType<WetnessExclude>(
                includeInactiveObjects
                    ? FindObjectsInactive.Include
                    : FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && found[i].gameObject.scene.IsValid())
                exclusions.Add(found[i]);
        }
    }

    private bool IsExcluded(Transform candidate)
    {
        for (int i = 0; i < exclusions.Count; i++)
        {
            WetnessExclude exclusion = exclusions[i];

            if (exclusion != null && exclusion.Excludes(candidate))
                return true;
        }

        return false;
    }

    private void BindRenderers()
    {
        Renderer[] renderers =
            UnityEngine.Object.FindObjectsByType<Renderer>(
                includeInactiveObjects
                    ? FindObjectsInactive.Include
                    : FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];

            if (!ShouldProcessRenderer(renderer))
                continue;

            Material[] materials = renderer.sharedMaterials;

            if (materials == null || materials.Length == 0)
                continue;

            // One binding per supported slot lets a large multi-material mesh span frames.
            WetnessExposureProbe probe = null;
            bool first = true;
            for (int m = 0; m < materials.Length; m++)
            {
                // Global materials never enter the per-renderer property block queue.
                Material material = materials[m];
                if (material != null && material.shader != null && material.shader.name == VillageShader)
                {
                    GlobalVillageSlots++;
                    continue;
                }
                if (!ShouldProcessMaterial(material)) continue;
                MaterialState state = GetOrCreateMaterialState(materials[m]);
                if (state == null) continue;
                if (first)
                {
                    probe = renderer.GetComponentInParent<WetnessExposureProbe>();
                    if (probe != null) dynamicProbes.Add(probe);
                    first = false;
                }
                rendererBindings.Add(new RendererBinding
                {
                    renderer = renderer,
                    slot = m,
                    state = state,
                    exposureProbe = probe
                });
            }
        }
    }

    private bool ShouldProcessRenderer(Renderer renderer)
    {
        if (renderer == null ||
            !renderer.gameObject.scene.IsValid() ||
            IsExcluded(renderer.transform))
            return false;

        return !(renderer is ParticleSystemRenderer) &&
               !(renderer is TrailRenderer) &&
               !(renderer is LineRenderer) &&
               !(renderer is SpriteRenderer);
    }

    private bool ShouldProcessMaterial(Material material)
    {
        if (material == null || material.shader == null)
            return false;

        string shaderName = material.shader.name;

        if (shaderName.IndexOf("Decal", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            shaderName.IndexOf("Unlit", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            shaderName.IndexOf("Sky", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            shaderName.IndexOf("VFX", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        if (material.HasProperty(SurfaceTypeId) &&
            material.GetFloat(SurfaceTypeId) > 0.5f)
        {
            return false;
        }

        bool isHdrpLit =
            shaderName.IndexOf(
                "HDRP/Lit",
                System.StringComparison.OrdinalIgnoreCase
            ) >= 0;

        bool isSupportedCustomRoad =
            material.HasProperty(ColorId) &&
            material.HasProperty(MainSmoothnessPowerId);

        bool hasAnyColor =
            material.HasProperty(BaseColorId) ||
            material.HasProperty(ColorId);

        bool hasAnySmoothness =
            material.HasProperty(SmoothnessId) ||
            material.HasProperty(MainSmoothnessPowerId) ||
            material.HasProperty(GlossinessId) ||
            (
                material.HasProperty(SmoothnessRemapMinId) &&
                material.HasProperty(SmoothnessRemapMaxId)
            );

        bool hasVegetationIdentity =
            material.HasProperty(EnableWindId) &&
            (
                material.HasProperty(TransmissionEnableId) ||
                material.HasProperty(AlphaCutoffEnableId) ||
                material.HasProperty(ThicknessId)
            );

        bool isSupportedVegetation =
            hasVegetationIdentity &&
            hasAnyColor &&
            hasAnySmoothness;

        if (isSupportedCustomRoad ||
            isSupportedVegetation)
        {
            return true;
        }

        if (isHdrpLit)
            return hasAnyColor && hasAnySmoothness;

        if (allowCompatibleOpaqueMaterials)
            return hasAnyColor && hasAnySmoothness;

        return false;
    }

    private MaterialState GetOrCreateMaterialState(Material source)
    {
        if (materialStates.TryGetValue(source, out MaterialState existing))
            return existing;

        MaterialState state = new MaterialState
        {
            source = source
        };

        bool hasBaseColor = source.HasProperty(BaseColorId);
        bool hasLegacyColor = source.HasProperty(ColorId);

        if (hasBaseColor)
        {
            state.hasBaseColor = true;
            state.colorPropertyId = BaseColorId;
            state.baseColor = source.GetColor(BaseColorId);

            if (hasLegacyColor)
            {
                state.hasSecondaryColor = true;
                state.secondaryColorPropertyId = ColorId;
                state.secondaryBaseColor = source.GetColor(ColorId);
            }
        }
        else if (hasLegacyColor)
        {
            state.hasBaseColor = true;
            state.colorPropertyId = ColorId;
            state.baseColor = source.GetColor(ColorId);
        }

        bool hasMask =
            source.HasProperty(MaskMapId) &&
            source.GetTexture(MaskMapId) != null;

        state.usesMaskSmoothness =
            hasMask &&
            source.HasProperty(SmoothnessRemapMinId) &&
            source.HasProperty(SmoothnessRemapMaxId);

        state.isCustomRoadShader =
            source.HasProperty(ColorId) &&
            source.HasProperty(MainSmoothnessPowerId);

        state.isVegetationShader =
            source.HasProperty(EnableWindId) &&
            (
                source.HasProperty(TransmissionEnableId) ||
                source.HasProperty(AlphaCutoffEnableId) ||
                source.HasProperty(ThicknessId)
            ) &&
            (
                source.HasProperty(BaseColorId) ||
                source.HasProperty(ColorId)
            );

        if (state.usesMaskSmoothness)
        {
            state.smoothnessRemapMin =
                source.GetFloat(SmoothnessRemapMinId);

            state.smoothnessRemapMax =
                source.GetFloat(SmoothnessRemapMaxId);
        }
        else if (source.HasProperty(MainSmoothnessPowerId))
        {
            state.smoothnessPropertyId = MainSmoothnessPowerId;
            state.smoothness = source.GetFloat(MainSmoothnessPowerId);
        }
        else if (source.HasProperty(SmoothnessId))
        {
            state.smoothnessPropertyId = SmoothnessId;
            state.smoothness = source.GetFloat(SmoothnessId);
        }
        else if (source.HasProperty(GlossinessId))
        {
            state.smoothnessPropertyId = GlossinessId;
            state.smoothness = source.GetFloat(GlossinessId);
        }

        if (state.isVegetationShader)
        {
            state.isLayeredVegetationShader =
                source.HasProperty(BarkBaseColorId) ||
                source.HasProperty(TrunkBaseColorId) ||
                source.HasProperty(LayerBaseColorIds[0]);

            CaptureVegetationColorProperty(state, source, HealthyColorId);
            CaptureVegetationColorProperty(state, source, DryColorId);
            CaptureVegetationColorProperty(state, source, BarkBaseColorId);
            CaptureVegetationColorProperty(state, source, TrunkBaseColorId);

            for (int i = 0; i < LayerBaseColorIds.Length; i++)
                CaptureVegetationColorProperty(state, source, LayerBaseColorIds[i]);

            CaptureVegetationSmoothnessPair(
                state,
                source,
                BarkSmoothnessRemapMinId,
                BarkSmoothnessRemapMaxId
            );

            CaptureVegetationSmoothnessPair(
                state,
                source,
                TrunkSmoothnessRemapMinId,
                TrunkSmoothnessRemapMaxId
            );

            for (int i = 0; i < LayerSmoothnessRemapMinIds.Length; i++)
            {
                CaptureVegetationSmoothnessPair(
                    state,
                    source,
                    LayerSmoothnessRemapMinIds[i],
                    LayerSmoothnessRemapMaxIds[i]
                );
            }
        }

        materialStates.Add(source, state);
        return state;
    }

    private static void CaptureVegetationColorProperty(
        MaterialState state,
        Material source,
        int propertyId)
    {
        if (state == null || source == null || !source.HasProperty(propertyId))
            return;

        if (propertyId == state.colorPropertyId ||
            propertyId == state.secondaryColorPropertyId)
        {
            return;
        }

        state.vegetationExtraColorIds.Add(propertyId);
        state.vegetationExtraBaseColors.Add(source.GetColor(propertyId));
    }

    private static void CaptureVegetationSmoothnessPair(
        MaterialState state,
        Material source,
        int minPropertyId,
        int maxPropertyId)
    {
        if (state == null || source == null ||
            !source.HasProperty(minPropertyId) ||
            !source.HasProperty(maxPropertyId))
        {
            return;
        }

        state.vegetationExtraSmoothMinIds.Add(minPropertyId);
        state.vegetationExtraSmoothMaxIds.Add(maxPropertyId);
        state.vegetationExtraSmoothMins.Add(source.GetFloat(minPropertyId));
        state.vegetationExtraSmoothMaxs.Add(source.GetFloat(maxPropertyId));
    }

    private void InitializeDynamicProbeWetness()
    {
        foreach (WetnessExposureProbe probe in dynamicProbes)
        {
            if (probe == null)
                continue;

            probe.RefreshExposure();
            probe.SetWetnessImmediate(currentWetness);
        }
    }

    private void ScheduleWetness(bool force)
    {
        bool settled = currentWetness == GetTargetWetness();
        if (force || currentWetness != lastWorldWetness || (settled && !lastSampleSettled))
        {
            ApplyWeatherShaderGlobals();
#if UNITY_EDITOR
            // Leave this sample pending until terrain is released, even if the
            // clock has already reached its target or the test is cancelled.
            if (!force && WeatherSystem.HoldUntil(WeatherSystem.RainStage.Terrain))
            {
                wetnessDirty = true;
                nextMaterialUpdate = Time.unscaledTimeAsDouble + MaterialInterval;
                return;
            }
#endif
            using (TerrainMarker.Auto()) ApplyTerrainWetness(force);
            lastWorldWetness = currentWetness;
        }
        lastSampleSettled = settled;
        wetnessDirty = false;
        nextMaterialUpdate = Time.unscaledTimeAsDouble + MaterialInterval;

        // A new sample extends the circular pass without restarting at slot zero.
        // Each slot reads the latest value, including when rain stops mid-pass.
        slotsRemaining = rendererBindings.Count;
        if (!force) return;

        // Keep explicit editor previews and scene rebinds synchronous.
        nextSlot = slotsRemaining = 0;
        foreach (RendererBinding binding in rendererBindings)
            ApplySlot(binding, true, true);
    }

    private void ApplyWeatherShaderGlobals()
    {
        // Capture wind exposure as the material wets. The direction stays put
        // during drying rather than making existing wet patches follow gusts.
        var wind = WorldWindController.Instance;
        if (currentWetness >= lastWorldWetness || currentWetness == 0f)
        {
            Vector3 velocity = wind != null ? wind.CurrentWindVelocityMetersPerSecond : Vector3.zero;
            Vector3 toRain = (Vector3.up * 22f - velocity).normalized;
            Shader.SetGlobalVector(ToRainId, new Vector4(toRain.x, toRain.y, toRain.z, 0f));
        }
        Shader.SetGlobalVector(WetResponseId, new Vector4(materialWetColorMultiplier,
            materialWetSmoothness, Mathf.Min(materialWetSmoothnessRemapMin, materialWetSmoothnessRemapMax),
            materialWetSmoothnessRemapMax));
        Shader.SetGlobalFloat(
            WorldWetnessGlobalId,
            Mathf.Clamp01(currentWetness)
        );

        Shader.SetGlobalFloat(
            WorldWetnessVegetationDarkenGlobalId,
            vegetationShaderWetDarken
        );

        Shader.SetGlobalFloat(
            WorldWetnessVegetationSmoothnessGlobalId,
            vegetationShaderWetSmoothness
        );

        Shader.SetGlobalFloat(
            WorldWetnessBarkDarkenGlobalId,
            barkShaderWetDarken
        );

        Shader.SetGlobalFloat(
            WorldWetnessBarkSmoothnessGlobalId,
            barkShaderWetSmoothness
        );

        Shader.SetGlobalFloat(
            WorldWetnessSpecularGlobalId,
            vegetationShaderWetSpecular
        );
    }

    private static void ResetWeatherShaderGlobals()
    {
        Shader.SetGlobalFloat(WorldWetnessGlobalId, 0f);
        Shader.SetGlobalVector(WetResponseId, Vector4.zero);
        Shader.SetGlobalVector(ToRainId, Vector4.zero);
        Shader.SetGlobalFloat(WorldWetnessVegetationDarkenGlobalId, 1f);
        Shader.SetGlobalFloat(WorldWetnessVegetationSmoothnessGlobalId, 0f);
        Shader.SetGlobalFloat(WorldWetnessBarkDarkenGlobalId, 1f);
        Shader.SetGlobalFloat(WorldWetnessBarkSmoothnessGlobalId, 0f);
        Shader.SetGlobalFloat(WorldWetnessSpecularGlobalId, 0f);
    }

    private void ApplySharedVegetationWetness(bool force)
    {
        float wetness = Mathf.Clamp01(currentWetness);

        if (!force &&
            Mathf.Abs(
                wetness -
                lastVegetationSharedWetness
            ) < 0.0005f)
        {
            return;
        }

        foreach (MaterialState state in materialStates.Values)
        {
            if (state == null ||
                state.source == null ||
                !state.isVegetationShader ||
                terrainPrototypeMaterials.Contains(state.source))
            {
                continue;
            }

            ApplyVegetationDirectToMaterial(
                state,
                wetness
            );
        }

        lastVegetationSharedWetness = wetness;
    }

    private void ApplyVegetationDirectToMaterial(
        MaterialState state,
        float wetness)
    {
        float colorMultiplier =
            state.isLayeredVegetationShader
                ? layeredTrunkWetColorMultiplier
                : vegetationWetColorMultiplier;

        if (state.hasBaseColor)
        {
            Color wetColor = MultiplyColorRgb(
                state.baseColor,
                colorMultiplier
            );

            state.source.SetColor(
                state.colorPropertyId,
                Color.Lerp(state.baseColor, wetColor, wetness)
            );
        }

        if (state.hasSecondaryColor)
        {
            Color wetSecondary = MultiplyColorRgb(
                state.secondaryBaseColor,
                colorMultiplier
            );

            state.source.SetColor(
                state.secondaryColorPropertyId,
                Color.Lerp(
                    state.secondaryBaseColor,
                    wetSecondary,
                    wetness
                )
            );
        }

        for (int i = 0; i < state.vegetationExtraColorIds.Count; i++)
        {
            Color original = state.vegetationExtraBaseColors[i];
            Color wetColor = MultiplyColorRgb(original, colorMultiplier);

            state.source.SetColor(
                state.vegetationExtraColorIds[i],
                Color.Lerp(original, wetColor, wetness)
            );
        }

        if (state.usesMaskSmoothness)
        {
            float targetMin = Mathf.Max(
                state.smoothnessRemapMin,
                state.isLayeredVegetationShader
                    ? layeredTrunkWetSmoothnessRemapMin
                    : vegetationWetSmoothnessRemapMin
            );

            float targetMax = Mathf.Max(
                state.smoothnessRemapMax,
                vegetationWetSmoothnessRemapMax
            );

            targetMax = Mathf.Clamp01(targetMax);
            targetMin = Mathf.Clamp(targetMin, 0f, targetMax);

            state.source.SetFloat(
                SmoothnessRemapMinId,
                Mathf.Lerp(state.smoothnessRemapMin, targetMin, wetness)
            );

            state.source.SetFloat(
                SmoothnessRemapMaxId,
                Mathf.Lerp(state.smoothnessRemapMax, targetMax, wetness)
            );
        }
        else if (state.smoothnessPropertyId != 0)
        {
            float targetSmoothness = Mathf.Max(
                state.smoothness,
                vegetationWetSmoothness
            );

            state.source.SetFloat(
                state.smoothnessPropertyId,
                Mathf.Lerp(state.smoothness, targetSmoothness, wetness)
            );
        }

        for (int i = 0; i < state.vegetationExtraSmoothMinIds.Count; i++)
        {
            float originalMin = state.vegetationExtraSmoothMins[i];
            float originalMax = state.vegetationExtraSmoothMaxs[i];

            float targetMin = Mathf.Max(
                originalMin,
                layeredTrunkWetSmoothnessRemapMin
            );

            float targetMax = Mathf.Max(
                originalMax,
                vegetationWetSmoothnessRemapMax
            );

            targetMax = Mathf.Clamp01(targetMax);
            targetMin = Mathf.Clamp(targetMin, 0f, targetMax);

            state.source.SetFloat(
                state.vegetationExtraSmoothMinIds[i],
                Mathf.Lerp(originalMin, targetMin, wetness)
            );

            state.source.SetFloat(
                state.vegetationExtraSmoothMaxIds[i],
                Mathf.Lerp(originalMax, targetMax, wetness)
            );
        }
    }

    private void RestoreSharedVegetationMaterials()
    {
        foreach (MaterialState state in materialStates.Values)
        {
            if (state == null ||
                state.source == null ||
                !state.isVegetationShader)
            {
                continue;
            }

            if (state.hasBaseColor)
            {
                state.source.SetColor(
                    state.colorPropertyId,
                    state.baseColor
                );
            }

            if (state.hasSecondaryColor)
            {
                state.source.SetColor(
                    state.secondaryColorPropertyId,
                    state.secondaryBaseColor
                );
            }

            for (int i = 0; i < state.vegetationExtraColorIds.Count; i++)
            {
                state.source.SetColor(
                    state.vegetationExtraColorIds[i],
                    state.vegetationExtraBaseColors[i]
                );
            }

            if (state.usesMaskSmoothness)
            {
                state.source.SetFloat(
                    SmoothnessRemapMinId,
                    state.smoothnessRemapMin
                );

                state.source.SetFloat(
                    SmoothnessRemapMaxId,
                    state.smoothnessRemapMax
                );
            }
            else if (state.smoothnessPropertyId != 0)
            {
                state.source.SetFloat(
                    state.smoothnessPropertyId,
                    state.smoothness
                );
            }

            for (int i = 0; i < state.vegetationExtraSmoothMinIds.Count; i++)
            {
                state.source.SetFloat(
                    state.vegetationExtraSmoothMinIds[i],
                    state.vegetationExtraSmoothMins[i]
                );

                state.source.SetFloat(
                    state.vegetationExtraSmoothMaxIds[i],
                    state.vegetationExtraSmoothMaxs[i]
                );
            }
        }

        lastVegetationSharedWetness = -1f;
    }

    private void ApplyRendererSlice()
    {
        using (SlotsMarker.Auto())
        {
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + SliceTicks;
            bool settled = currentWetness == GetTargetWetness();
            int count = System.Math.Min(slotsRemaining, SlotsPerFrame);
            for (int i = 0; i < count; i++)
            {
                ApplySlot(rendererBindings[nextSlot], false, settled);
                if (++nextSlot == rendererBindings.Count) nextSlot = 0;
                slotsRemaining--;
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline) break;
            }
        }
    }

    private void ApplySlot(RendererBinding binding, bool force, bool settled)
    {
        if (binding.renderer == null) return;
        bool local = binding.exposureProbe != null;
        float wetness = local ? binding.exposureProbe.CurrentWetness : currentWetness;
        if (wetness <= 0f)
        {
            RestoreDryRenderer(binding);
            return;
        }
        if (!force && binding.appliedWetness == wetness) return;
        if (!force && !local && !settled && Mathf.Abs(binding.appliedWetness - wetness) < 1f / 255f)
            return;

        if (wetnessBlock == null) wetnessBlock = new MaterialPropertyBlock();
        // Keep unrelated gameplay overrides, including changes made between showers.
        if (binding.appliedWetness == 0f)
            binding.renderer.GetPropertyBlock(binding.original, binding.slot);
        if (binding.appliedWetness == 0f && binding.original.isEmpty)
            wetnessBlock.Clear();
        else
            binding.renderer.GetPropertyBlock(wetnessBlock, binding.slot);
        ApplyMaterialWetness(binding.state, wetnessBlock, wetness);
        binding.renderer.SetPropertyBlock(wetnessBlock, binding.slot);
        binding.appliedWetness = wetness;
    }

    private void ApplyMaterialWetness(
        MaterialState state,
        MaterialPropertyBlock block,
        float wetness)
    {
        wetness = Mathf.Clamp01(wetness);

        float colorMultiplier =
            state.isCustomRoadShader
                ? customRoadWetColorMultiplier
                : state.isVegetationShader
                    ? vegetationWetColorMultiplier
                    : materialWetColorMultiplier;

        if (state.hasBaseColor)
        {
            Color wetColor =
                new Color(
                    state.baseColor.r * colorMultiplier,
                    state.baseColor.g * colorMultiplier,
                    state.baseColor.b * colorMultiplier,
                    state.baseColor.a
                );

            block.SetColor(
                state.colorPropertyId,
                Color.Lerp(
                    state.baseColor,
                    wetColor,
                    wetness
                )
            );
        }

        if (state.hasSecondaryColor)
        {
            Color secondaryWetColor =
                new Color(
                    state.secondaryBaseColor.r * colorMultiplier,
                    state.secondaryBaseColor.g * colorMultiplier,
                    state.secondaryBaseColor.b * colorMultiplier,
                    state.secondaryBaseColor.a
                );

            block.SetColor(
                state.secondaryColorPropertyId,
                Color.Lerp(
                    state.secondaryBaseColor,
                    secondaryWetColor,
                    wetness
                )
            );
        }

        // Colour responds first. A reflective film needs more water than absorption.
        // Keep this curve in sync with the terrain and VillageWetSurface.hlsl.
        float film = wetness * wetness;
        if (state.usesMaskSmoothness)
        {
            float desiredMin =
                state.isVegetationShader
                    ? vegetationWetSmoothnessRemapMin
                    : materialWetSmoothnessRemapMin;

            float desiredMax =
                state.isVegetationShader
                    ? vegetationWetSmoothnessRemapMax
                    : materialWetSmoothnessRemapMax;

            float targetMin =
                Mathf.Max(
                    state.smoothnessRemapMin,
                    desiredMin
                );

            float targetMax =
                Mathf.Max(
                    state.smoothnessRemapMax,
                    desiredMax
                );

            targetMax = Mathf.Clamp01(targetMax);
            targetMin = Mathf.Clamp(targetMin, 0f, targetMax);

            block.SetFloat(
                SmoothnessRemapMinId,
                Mathf.Lerp(
                    state.smoothnessRemapMin,
                    targetMin,
                    film
                )
            );

            block.SetFloat(
                SmoothnessRemapMaxId,
                Mathf.Lerp(
                    state.smoothnessRemapMax,
                    targetMax,
                    film
                )
            );
        }
        else if (state.smoothnessPropertyId != 0)
        {
            float desiredWetSmoothness =
                state.isCustomRoadShader
                    ? customRoadWetSmoothness
                    : state.isVegetationShader
                        ? vegetationWetSmoothness
                        : materialWetSmoothness;

            float targetSmoothness =
                Mathf.Max(
                    state.smoothness,
                    desiredWetSmoothness
                );

            block.SetFloat(
                state.smoothnessPropertyId,
                Mathf.Lerp(
                    state.smoothness,
                    targetSmoothness,
                    film
                )
            );
        }
    }

    private void BindTerrainVegetationPrototypes()
    {
        Terrain[] terrains =
            UnityEngine.Object.FindObjectsByType<Terrain>(
                includeInactiveObjects
                    ? FindObjectsInactive.Include
                    : FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        Dictionary<TerrainData, TerrainVegetationPrototypeBinding> byData =
            new Dictionary<TerrainData, TerrainVegetationPrototypeBinding>();

        for (int i = 0; i < terrains.Length; i++)
        {
            Terrain terrain = terrains[i];

            if (terrain == null ||
                !terrain.gameObject.scene.IsValid() ||
                IsExcluded(terrain.transform) ||
                terrain.terrainData == null)
            {
                continue;
            }

            TerrainData data = terrain.terrainData;

            if (!byData.TryGetValue(
                data,
                out TerrainVegetationPrototypeBinding binding))
            {
                binding =
                    new TerrainVegetationPrototypeBinding
                    {
                        terrainData = data,
                        originalTrees =
                            CloneTreePrototypes(
                                data.treePrototypes
                            ),
                        originalDetails =
                            CloneDetailPrototypes(
                                data.detailPrototypes
                            )
                    };

                byData.Add(data, binding);
                terrainVegetationBindings.Add(binding);
                terrainVegetationDatas.Add(data);

                RegisterPrototypeArrayMaterials(
                    binding.originalTrees,
                    binding.originalDetails
                );
            }

            binding.terrains.Add(terrain);
        }
    }

    private void RegisterPrototypeArrayMaterials(
        TreePrototype[] trees,
        DetailPrototype[] details)
    {
        if (trees != null)
        {
            for (int i = 0; i < trees.Length; i++)
            {
                TreePrototype prototype = trees[i];

                if (prototype != null &&
                    prototype.prefab != null)
                {
                    RegisterPrototypeMaterials(
                        prototype.prefab
                    );
                }
            }
        }

        if (details != null)
        {
            for (int i = 0; i < details.Length; i++)
            {
                DetailPrototype prototype = details[i];

                if (prototype != null &&
                    prototype.prototype != null)
                {
                    RegisterPrototypeMaterials(
                        prototype.prototype
                    );
                }
            }
        }
    }

    private void RegisterPrototypeMaterials(GameObject prototypeRoot)
    {
        if (prototypeRoot == null)
            return;

        Renderer[] renderers =
            prototypeRoot.GetComponentsInChildren<Renderer>(true);

        for (int r = 0; r < renderers.Length; r++)
        {
            Renderer renderer = renderers[r];

            if (renderer == null)
                continue;

            Material[] materials =
                renderer.sharedMaterials;

            if (materials == null)
                continue;

            for (int m = 0; m < materials.Length; m++)
            {
                Material material = materials[m];

                if (material == null ||
                    !ShouldProcessMaterial(material))
                {
                    continue;
                }

                MaterialState state =
                    GetOrCreateMaterialState(material);

                if (state == null ||
                    !state.isVegetationShader)
                {
                    continue;
                }

                terrainPrototypeMaterials.Add(material);
            }
        }
    }

    private static TreePrototype[] CloneTreePrototypes(
        TreePrototype[] source)
    {
        if (source == null)
            return System.Array.Empty<TreePrototype>();

        TreePrototype[] result =
            new TreePrototype[source.Length];

        for (int i = 0; i < source.Length; i++)
        {
            result[i] =
                source[i] != null
                    ? new TreePrototype(source[i])
                    : null;
        }

        return result;
    }

    private static DetailPrototype[] CloneDetailPrototypes(
        DetailPrototype[] source)
    {
        if (source == null)
            return System.Array.Empty<DetailPrototype>();

        DetailPrototype[] result =
            new DetailPrototype[source.Length];

        for (int i = 0; i < source.Length; i++)
        {
            result[i] =
                source[i] != null
                    ? new DetailPrototype(source[i])
                    : null;
        }

        return result;
    }

    private void ApplyForcedTerrainPrototypeWetness(
        bool force)
    {
        if (terrainVegetationBindings.Count == 0)
            return;

        float wetness =
            Mathf.Clamp01(currentWetness);

        if (!force &&
            lastTerrainPrototypeRebuildWetness >= 0f &&
            Mathf.Abs(
                wetness -
                lastTerrainPrototypeRebuildWetness
            ) < Mathf.Max(
                0.01f,
                terrainPrototypeRebuildStep
            ))
        {
            return;
        }

        // Stage wet values on the real prototype materials.
        // Terrain reads these values while prototype arrays are reassigned.
        foreach (
            Material material
            in terrainPrototypeMaterials)
        {
            if (material == null ||
                !materialStates.TryGetValue(
                    material,
                    out MaterialState state))
            {
                continue;
            }

            ApplyVegetationDirectToMaterial(
                state,
                wetness
            );
        }

        for (int b = 0;
            b < terrainVegetationBindings.Count;
            b++)
        {
            TerrainVegetationPrototypeBinding binding =
                terrainVegetationBindings[b];

            if (binding == null ||
                binding.terrainData == null)
            {
                continue;
            }

            TreePrototype[] trees =
                CloneTreePrototypes(
                    binding.originalTrees
                );

            DetailPrototype[] details =
                CloneDetailPrototypes(
                    binding.originalDetails
                );

            ApplyWetDetailPrototypeColors(
                binding.originalDetails,
                details,
                wetness
            );

            // IMPORTANT:
            // Assigning the arrays goes through TerrainData's native setter.
            // This forces Terrain to rebuild its internal tree/detail prototypes.
            binding.terrainData.treePrototypes =
                trees;

            binding.terrainData.detailPrototypes =
                details;

            binding.terrainData.RefreshPrototypes();

            if (flushTerrainAfterPrototypeRebuild)
            {
                for (int t = 0;
                    t < binding.terrains.Count;
                    t++)
                {
                    Terrain terrain =
                        binding.terrains[t];

                    if (terrain != null)
                        terrain.Flush();
                }
            }
        }

        // IMPORTANT:
        // Do NOT restore prototype materials here.
        // Unity Terrain keeps using the same Material objects referenced by
        // TreePrototype / DetailPrototype prefabs. Restoring them immediately
        // would make the vegetation dry again in the same frame.
        //
        // They are restored only by Dry 0%, Rescan, OnDisable or OnDestroy.
        lastTerrainPrototypeRebuildWetness =
            wetness;
    }

    private void ApplyWetDetailPrototypeColors(
        DetailPrototype[] originals,
        DetailPrototype[] runtimeCopies,
        float wetness)
    {
        if (originals == null ||
            runtimeCopies == null)
        {
            return;
        }

        int count =
            Mathf.Min(
                originals.Length,
                runtimeCopies.Length
            );

        for (int i = 0; i < count; i++)
        {
            DetailPrototype original =
                originals[i];

            DetailPrototype copy =
                runtimeCopies[i];

            if (original == null ||
                copy == null)
            {
                continue;
            }

            Color wetHealthy =
                MultiplyColorRgb(
                    original.healthyColor,
                    terrainDetailWetColorMultiplier
                );

            Color wetDry =
                MultiplyColorRgb(
                    original.dryColor,
                    terrainDetailWetColorMultiplier
                );

            copy.healthyColor =
                Color.Lerp(
                    original.healthyColor,
                    wetHealthy,
                    wetness
                );

            copy.dryColor =
                Color.Lerp(
                    original.dryColor,
                    wetDry,
                    wetness
                );
        }
    }

    private void RestoreTerrainPrototypeSourceMaterials()
    {
        foreach (
            Material material
            in terrainPrototypeMaterials)
        {
            if (material == null ||
                !materialStates.TryGetValue(
                    material,
                    out MaterialState state))
            {
                continue;
            }

            RestoreSingleVegetationMaterial(
                state
            );
        }
    }

    private void RestoreSingleVegetationMaterial(
        MaterialState state)
    {
        if (state == null ||
            state.source == null)
        {
            return;
        }

        if (state.hasBaseColor)
        {
            state.source.SetColor(
                state.colorPropertyId,
                state.baseColor
            );
        }

        if (state.hasSecondaryColor)
        {
            state.source.SetColor(
                state.secondaryColorPropertyId,
                state.secondaryBaseColor
            );
        }

        for (int i = 0;
            i < state.vegetationExtraColorIds.Count;
            i++)
        {
            state.source.SetColor(
                state.vegetationExtraColorIds[i],
                state.vegetationExtraBaseColors[i]
            );
        }

        if (state.usesMaskSmoothness)
        {
            state.source.SetFloat(
                SmoothnessRemapMinId,
                state.smoothnessRemapMin
            );

            state.source.SetFloat(
                SmoothnessRemapMaxId,
                state.smoothnessRemapMax
            );
        }
        else if (state.smoothnessPropertyId != 0)
        {
            state.source.SetFloat(
                state.smoothnessPropertyId,
                state.smoothness
            );
        }

        for (int i = 0;
            i < state.vegetationExtraSmoothMinIds.Count;
            i++)
        {
            state.source.SetFloat(
                state.vegetationExtraSmoothMinIds[i],
                state.vegetationExtraSmoothMins[i]
            );

            state.source.SetFloat(
                state.vegetationExtraSmoothMaxIds[i],
                state.vegetationExtraSmoothMaxs[i]
            );
        }
    }

    private void RestoreTerrainVegetationPrototypeArrays()
    {
        for (int i = 0;
            i < terrainVegetationBindings.Count;
            i++)
        {
            TerrainVegetationPrototypeBinding binding =
                terrainVegetationBindings[i];

            if (binding == null ||
                binding.terrainData == null)
            {
                continue;
            }

            binding.terrainData.treePrototypes =
                CloneTreePrototypes(
                    binding.originalTrees
                );

            binding.terrainData.detailPrototypes =
                CloneDetailPrototypes(
                    binding.originalDetails
                );

            binding.terrainData.RefreshPrototypes();

            if (flushTerrainAfterPrototypeRebuild)
            {
                for (int t = 0;
                    t < binding.terrains.Count;
                    t++)
                {
                    Terrain terrain =
                        binding.terrains[t];

                    if (terrain != null)
                        terrain.Flush();
                }
            }
        }

        RestoreTerrainPrototypeSourceMaterials();
        lastTerrainPrototypeRebuildWetness = -1f;
    }

    private void BindTerrains()
    {
        var terrains = UnityEngine.Object.FindObjectsByType<Terrain>(
            includeInactiveObjects ? FindObjectsInactive.Include : FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);

        RuntimeTerrainLayerCount = 0;
        foreach (Terrain terrain in terrains)
        {
            if (!terrain || !terrain.gameObject.scene.IsValid() || !terrain.terrainData ||
                IsExcluded(terrain.transform)) continue;

            var layers = terrain.terrainData.terrainLayers;
            if (layers == null || layers.Length == 0) continue;
            var binding = new TerrainBinding
            {
                terrain = terrain,
                layers = new TerrainLayerState[Mathf.Min(8, layers.Length)]
            };
            for (int i = 0; i < binding.layers.Length; i++)
            {
                TerrainLayer layer = layers[i];
                if (!layer) continue;
                binding.layers[i] = new TerrainLayerState
                {
                    diffuseId = Shader.PropertyToID("_DiffuseRemapScale" + i),
                    maskOffsetId = Shader.PropertyToID("_MaskMapRemapOffset" + i),
                    maskScaleId = Shader.PropertyToID("_MaskMapRemapScale" + i),
                    smoothnessId = Shader.PropertyToID("_Smoothness" + i),
                    diffuseScale = layer.diffuseRemapMax - layer.diffuseRemapMin,
                    usesMaskMap = layer.maskMapTexture != null,
                    maskMin = layer.maskMapRemapMin,
                    maskMax = layer.maskMapRemapMax,
                    smoothness = layer.smoothness
                };
                RuntimeTerrainLayerCount++;
            }
            terrainBindings.Add(binding);
        }
    }

    private void BindTerrainDetails()
    {
        terrainDetailBindings.Clear();

        Terrain[] terrains =
            UnityEngine.Object.FindObjectsByType<Terrain>(
                includeInactiveObjects
                    ? FindObjectsInactive.Include
                    : FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        HashSet<TerrainData> processed =
            new HashSet<TerrainData>();

        for (int i = 0; i < terrains.Length; i++)
        {
            Terrain terrain = terrains[i];

            if (terrain == null ||
                !terrain.gameObject.scene.IsValid() ||
                IsExcluded(terrain.transform) ||
                terrain.terrainData == null)
            {
                continue;
            }

            TerrainData data =
                terrain.terrainData;

            if (!processed.Add(data))
                continue;

            DetailPrototype[] prototypes =
                data.detailPrototypes;

            if (prototypes == null ||
                prototypes.Length == 0)
            {
                continue;
            }

            Color[] healthy =
                new Color[prototypes.Length];

            Color[] dry =
                new Color[prototypes.Length];

            for (int p = 0; p < prototypes.Length; p++)
            {
                if (prototypes[p] == null)
                    continue;

                healthy[p] =
                    prototypes[p].healthyColor;

                dry[p] =
                    prototypes[p].dryColor;
            }

            terrainDetailBindings.Add(
                new TerrainDetailBinding
                {
                    terrainData = data,
                    prototypes = prototypes,
                    originalHealthyColors = healthy,
                    originalDryColors = dry
                }
            );
        }
    }

    private void ApplyTerrainDetailWetness(bool force)
    {
        float wetness =
            Mathf.Clamp01(
                currentWetness
            );

        if (!force &&
            Mathf.Abs(
                wetness -
                lastTerrainDetailWetness
            ) < 0.0005f)
        {
            return;
        }

        for (int i = 0;
            i < terrainDetailBindings.Count;
            i++)
        {
            TerrainDetailBinding binding =
                terrainDetailBindings[i];

            if (binding == null ||
                binding.terrainData == null ||
                binding.prototypes == null)
            {
                continue;
            }

            for (int p = 0;
                p < binding.prototypes.Length;
                p++)
            {
                DetailPrototype prototype =
                    binding.prototypes[p];

                if (prototype == null)
                    continue;

                Color healthyOriginal =
                    binding.originalHealthyColors[p];

                Color dryOriginal =
                    binding.originalDryColors[p];

                Color healthyWet =
                    MultiplyColorRgb(
                        healthyOriginal,
                        terrainDetailWetColorMultiplier
                    );

                Color dryWet =
                    MultiplyColorRgb(
                        dryOriginal,
                        terrainDetailWetColorMultiplier
                    );

                prototype.healthyColor =
                    Color.Lerp(
                        healthyOriginal,
                        healthyWet,
                        wetness
                    );

                prototype.dryColor =
                    Color.Lerp(
                        dryOriginal,
                        dryWet,
                        wetness
                    );
            }

            // Reassign so Terrain refreshes detail rendering.
            binding.terrainData.detailPrototypes =
                binding.prototypes;
        }

        lastTerrainDetailWetness =
            wetness;
    }

    private void RestoreTerrainDetails()
    {
        for (int i = 0;
            i < terrainDetailBindings.Count;
            i++)
        {
            TerrainDetailBinding binding =
                terrainDetailBindings[i];

            if (binding == null ||
                binding.terrainData == null ||
                binding.prototypes == null)
            {
                continue;
            }

            for (int p = 0;
                p < binding.prototypes.Length;
                p++)
            {
                DetailPrototype prototype =
                    binding.prototypes[p];

                if (prototype == null)
                    continue;

                prototype.healthyColor =
                    binding.originalHealthyColors[p];

                prototype.dryColor =
                    binding.originalDryColors[p];
            }

            binding.terrainData.detailPrototypes =
                binding.prototypes;
        }

        terrainDetailBindings.Clear();
        lastTerrainDetailWetness = -1f;
    }

    private static Color MultiplyColorRgb(
        Color source,
        float multiplier)
    {
        return new Color(
            source.r * multiplier,
            source.g * multiplier,
            source.b * multiplier,
            source.a
        );
    }

    private void ApplyTerrainWetness(bool force)
    {
        float wetness = Mathf.Clamp01(currentWetness);
        if (!force && wetness == lastTerrainAppliedWetness) return;

        // Updating TerrainLayer properties also invalidates the terrain basemap.
        // Only override the detailed surface shader. Leave distant basemaps intact.
        float darken = Mathf.Lerp(1f, terrainWetColorMultiplier, wetness);
        float film = wetness * wetness;
        foreach (TerrainBinding binding in terrainBindings)
        {
            if (!binding.terrain) continue;
            if (wetness <= 0f)
            {
                binding.Restore();
                continue;
            }
            if (!binding.applied)
                binding.terrain.GetSplatMaterialPropertyBlock(binding.original);
            var block = binding.block;
            binding.terrain.GetSplatMaterialPropertyBlock(block);
            foreach (TerrainLayerState layer in binding.layers)
            {
                if (layer == null) continue;
                Vector4 diffuse = layer.diffuseScale;
                // W selects density blending and must stay unchanged.
                diffuse.x *= darken;
                diffuse.y *= darken;
                diffuse.z *= darken;
                block.SetVector(layer.diffuseId, diffuse);
                if (layer.usesMaskMap)
                {
                    Vector4 min = layer.maskMin;
                    Vector4 max = layer.maskMax;
                    float wetMax = Mathf.Clamp01(Mathf.Max(max.w, terrainWetMaskSmoothnessMax));
                    float wetMin = Mathf.Clamp(Mathf.Max(min.w, terrainWetMaskSmoothnessMin), 0f, wetMax);
                    min.w = Mathf.Lerp(min.w, wetMin, film);
                    max.w = Mathf.Lerp(max.w, wetMax, film);
                    block.SetVector(layer.maskOffsetId, min);
                    block.SetVector(layer.maskScaleId, max - min);
                }
                else
                {
                    block.SetFloat(layer.smoothnessId, Mathf.Lerp(layer.smoothness,
                        Mathf.Max(layer.smoothness, terrainWetSmoothness), film));
                }
            }
            binding.terrain.SetSplatMaterialPropertyBlock(block);
            binding.applied = true;
        }
        lastTerrainAppliedWetness = wetness;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RebuildSceneBindings();
    }

    private static void RestoreDryRenderer(RendererBinding binding)
    {
        if (binding.appliedWetness <= 0f)
            return;

        binding.renderer.SetPropertyBlock(binding.original.isEmpty ? null : binding.original, binding.slot);
        binding.appliedWetness = 0f;
    }

    private void RestoreRendererPropertyBlocks()
    {
        foreach (var binding in rendererBindings)
        {
            if (binding != null && binding.renderer != null)
                RestoreDryRenderer(binding);
        }
    }

    private void RestoreTerrainBlocks()
    {
        foreach (var binding in terrainBindings) binding.Restore();
        lastTerrainAppliedWetness = -1f;
    }

    private void OnEnable()
    {
        if (Instance == this && bindingsReady)
            ScheduleWetness(true);
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        RestoreRendererPropertyBlocks();
        RestoreTerrainBlocks();
        ResetWeatherShaderGlobals();

        if (!Application.isPlaying)
            return;

        RestoreTerrainVegetationPrototypeArrays();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        ResetWeatherShaderGlobals();

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnsubscribeFromTime();
        RestoreRendererPropertyBlocks();
        RestoreSharedVegetationMaterials();
        RestoreTerrainVegetationPrototypeArrays();
        RestoreTerrainBlocks();
        terrainBindings.Clear();

        if (Instance == this)
            Instance = null;
    }
}

using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-260)]
public sealed class WorldEnvironmentController : MonoBehaviour
{
    public static WorldEnvironmentController Instance { get; private set; }

    [Header("Main Environment Volume")]
    [Tooltip("The ONE environment Volume used by time, wind and later weather. Normally this is the existing 'Sky and Fog Volume'.")]
    [SerializeField] private Volume mainEnvironmentVolume;

    [SerializeField] private string preferredVolumeName = "Sky and Fog Volume";

    [Header("Persistence")]
    [SerializeField] private bool keepAcrossScenes = true;

    private VolumeProfile runtimeProfile;
    private VolumeProfile sourceSharedProfile;

    private VisualEnvironment visualEnvironment;
    private VolumetricClouds volumetricClouds;
    private Fog fog;
    private ColorAdjustments colorAdjustments;

    public event Action EnvironmentRebound;

    public Volume MainEnvironmentVolume => mainEnvironmentVolume;
    public VolumeProfile RuntimeProfile => runtimeProfile;
    public VolumeProfile SourceSharedProfile => sourceSharedProfile;
    public bool IsBound => mainEnvironmentVolume != null && runtimeProfile != null;

    public VisualEnvironment VisualEnvironment => visualEnvironment;
    public VolumetricClouds VolumetricClouds => volumetricClouds;
    public Fog Fog => fog;
    public ColorAdjustments ColorAdjustments => colorAdjustments;

    public bool HasVisualEnvironment => visualEnvironment != null;
    public bool HasVolumetricClouds => volumetricClouds != null;
    public bool HasFog => fog != null;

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
        BindToMainVolume();
    }

    private void Start()
    {
        BindToMainVolume();
    }

    public bool BindToMainVolume()
    {
        Volume candidate = ResolveMainVolume();

        if (candidate == null)
            return false;

        if (candidate == mainEnvironmentVolume && runtimeProfile != null)
        {
            CacheExistingOverrides();
            return true;
        }

        ReleaseRuntimeProfile();

        mainEnvironmentVolume = candidate;
        sourceSharedProfile = candidate.sharedProfile;

        // Unity creates a runtime copy of the assigned shared profile here.
        runtimeProfile = candidate.profile;

        if (runtimeProfile == null)
            return false;

        CacheExistingOverrides();
        EnvironmentRebound?.Invoke();
        return true;
    }

    public bool EnsureBound()
    {
        if (IsBound)
            return true;

        return BindToMainVolume();
    }

    /// <summary>
    /// Night visuals are allowed to add Color Adjustments to the same runtime profile.
    /// Cloud overrides are NEVER created here.
    /// </summary>
    public ColorAdjustments GetOrAddColorAdjustments()
    {
        if (!EnsureBound())
            return null;

        if (colorAdjustments == null)
            colorAdjustments = runtimeProfile.Add<ColorAdjustments>(false);

        return colorAdjustments;
    }

    public void RebindCurrentScene()
    {
        mainEnvironmentVolume = null;
        BindToMainVolume();
    }

    private void CacheExistingOverrides()
    {
        visualEnvironment = null;
        volumetricClouds = null;
        fog = null;
        colorAdjustments = null;

        if (runtimeProfile == null)
            return;

        runtimeProfile.TryGet(out visualEnvironment);
        runtimeProfile.TryGet(out volumetricClouds);
        runtimeProfile.TryGet(out fog);
        runtimeProfile.TryGet(out colorAdjustments);
    }

    private Volume ResolveMainVolume()
    {
        if (mainEnvironmentVolume != null &&
            mainEnvironmentVolume.gameObject.scene.IsValid())
        {
            return mainEnvironmentVolume;
        }

        GameObject preferred = GameObject.Find(preferredVolumeName);

        if (preferred != null)
        {
            Volume preferredVolume = preferred.GetComponent<Volume>();

            if (preferredVolume != null)
                return preferredVolume;
        }

        Volume[] volumes =
            UnityEngine.Object.FindObjectsByType<Volume>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        Volume bestEnvironmentVolume = null;
        float bestPriority = float.MinValue;

        for (int i = 0; i < volumes.Length; i++)
        {
            Volume volume = volumes[i];

            if (volume == null ||
                !volume.gameObject.scene.IsValid() ||
                !volume.isGlobal)
            {
                continue;
            }

            VolumeProfile profile = volume.sharedProfile;

            if (profile == null)
                continue;

            if (profile.TryGet(out VisualEnvironment environment) &&
                environment != null)
            {
                if (bestEnvironmentVolume == null ||
                    volume.priority > bestPriority)
                {
                    bestEnvironmentVolume = volume;
                    bestPriority = volume.priority;
                }
            }
        }

        return bestEnvironmentVolume;
    }

    private void ReleaseRuntimeProfile()
    {
        visualEnvironment = null;
        volumetricClouds = null;
        fog = null;
        colorAdjustments = null;

        // Do not explicitly destroy Volume.profile here.
        // Unity owns the instantiated runtime profile for this Volume.
        runtimeProfile = null;
        sourceSharedProfile = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        mainEnvironmentVolume = null;
        BindToMainVolume();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;

        ReleaseRuntimeProfile();

        if (Instance == this)
            Instance = null;
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

// The mip limit affects all loaded textures that respect the global limit.
// Only change it at scene boundaries, never in response to camera movement.
public static class Title3TextureQuality
{
    private const int MemoryThresholdMB = 4096;
    private const string ScenePath = "Assets/_Game/START GAME/title 3.unity";

    public static bool IsActive { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        SceneManager.activeSceneChanged -= OnSceneChanged;
        SceneManager.activeSceneChanged += OnSceneChanged;
#if UNITY_EDITOR
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
        AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
        AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
#endif
        ApplyForScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneChanged(Scene previous, Scene current)
    {
        ApplyForScene(current);
    }

    private static void ApplyForScene(Scene scene)
    {
        if (scene.path != ScenePath)
        {
            Restore();
            return;
        }

        int memoryMB = SystemInfo.graphicsMemorySize;
        if (IsActive || memoryMB <= 0 || memoryMB > MemoryThresholdMB ||
            QualitySettings.globalTextureMipmapLimit != 0)
            return;

        QualitySettings.globalTextureMipmapLimit = 1;
        IsActive = true;
        Debug.Log($"Garage Tales — title 3 | {memoryMB} МБ видеопамяти. Включено половинное разрешение текстур (mip 1).");
    }

    private static void Restore()
    {
        if (!IsActive) return;
        IsActive = false;
        if (QualitySettings.globalTextureMipmapLimit == 1)
            QualitySettings.globalTextureMipmapLimit = 0;
    }

#if UNITY_EDITOR
    [UnityEditor.Callbacks.DidReloadScripts]
    private static void ResumeAfterCompilation()
    {
        if (EditorApplication.isPlaying) Initialize();
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) Shutdown();
    }

    private static void Shutdown()
    {
        SceneManager.activeSceneChanged -= OnSceneChanged;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
        Restore();
    }
#endif
}

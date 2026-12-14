#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StrongVolumetricFogSetupWizard
{
    [MenuItem("Tools/Project/World/Fix Strong Volumetric Fog")]
    public static void Setup()
    {
        WeatherEnvironmentController controller =
            Object.FindFirstObjectByType<WeatherEnvironmentController>(
                FindObjectsInactive.Include
            );

        if (controller == null)
        {
            EditorUtility.DisplayDialog(
                "Strong Volumetric Fog",
                "WeatherEnvironmentController was not found.",
                "OK"
            );
            return;
        }

        Undo.RecordObject(controller, "Fix strong volumetric fog");
        controller.ApplyRecommendedFogDefaults();
        EditorUtility.SetDirty(controller);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeGameObject = controller.gameObject;

        EditorUtility.DisplayDialog(
            "Strong Volumetric Fog",
            "Recommended volumetric fog settings applied.\n\n" +
            "Fog weather:\n" +
            "- Mean Free Path: 30 m\n" +
            "- Volumetric Depth: 180 m\n\n" +
            "Bad weather now also changes:\n" +
            "- Volumetric Depth Extent\n" +
            "- Anisotropy\n" +
            "- GI Dimmer\n" +
            "- Fog Albedo\n\n" +
            "Test with Fog / Rain / Heavy Rain / Storm.",
            "OK"
        );
    }
}
#endif

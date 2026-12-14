#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DynamicWetnessExposureSetupWizard
{
    [MenuItem("Tools/Project/World/Add Dynamic Wetness Probe To Selected")]
    public static void AddToSelected()
    {
        GameObject selected = Selection.activeGameObject;

        if (selected == null)
        {
            EditorUtility.DisplayDialog(
                "Dynamic Wetness",
                "Select the ROOT GameObject of the vehicle/object first.",
                "OK"
            );
            return;
        }

        WetnessExposureProbe probe =
            selected.GetComponent<WetnessExposureProbe>();

        if (probe == null)
            probe = Undo.AddComponent<WetnessExposureProbe>(selected);

        EditorUtility.SetDirty(probe);

        WorldWetnessController wetness =
            Object.FindFirstObjectByType<WorldWetnessController>(
                FindObjectsInactive.Include
            );

        if (wetness != null)
            EditorUtility.SetDirty(wetness);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        EditorUtility.DisplayDialog(
            "Dynamic Wetness",
            "WetnessExposureProbe added to:\\n" +
            selected.name + "\\n\\n" +
            "It checks the sky above the whole vehicle/object.\\n" +
            "Under a garage roof: new wetness stops.\\n" +
            "Outside: the object starts getting wet.\\n" +
            "An already-wet object dries gradually under cover.",
            "OK"
        );
    }
}
#endif

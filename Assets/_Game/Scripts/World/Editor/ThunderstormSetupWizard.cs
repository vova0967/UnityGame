#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class ThunderstormSetupWizard
{
    [MenuItem("Tools/Project/World/Setup Thunderstorm")]
    public static void Setup()
    {
        GameObject worldRoot = GameObject.Find("WorldSimulation");

        if (worldRoot == null)
        {
            EditorUtility.DisplayDialog(
                "Thunderstorm Setup",
                "WorldSimulation was not found. Run the main world setup first.",
                "OK"
            );
            return;
        }

        WeatherSystem weather = worldRoot.GetComponent<WeatherSystem>();

        if (weather == null)
        {
            EditorUtility.DisplayDialog(
                "Thunderstorm Setup",
                "WeatherSystem was not found on WorldSimulation.",
                "OK"
            );
            return;
        }

        WorldThunderstormController thunder =
            worldRoot.GetComponent<WorldThunderstormController>();

        if (thunder == null)
        {
            thunder = Undo.AddComponent<WorldThunderstormController>(
                worldRoot
            );
        }

        SerializedObject serialized = new SerializedObject(thunder);
        serialized.FindProperty("weatherSystem").objectReferenceValue = weather;

        Camera mainCamera = Camera.main;

        if (mainCamera != null)
        {
            serialized.FindProperty("followTarget").objectReferenceValue =
                mainCamera.transform;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(thunder);
        EditorUtility.SetDirty(worldRoot);
        Selection.activeGameObject = worldRoot;

        EditorUtility.DisplayDialog(
            "Thunderstorm Setup",
            "WorldThunderstormController is ready on WorldSimulation.\n\n" +
            "Storm lightning works immediately without audio.\n" +
            "To enable thunder, assign one or more AudioClips to Thunder Clips.\n\n" +
            "In Play Mode use the test buttons in WorldThunderstormController.",
            "OK"
        );
    }
}
#endif

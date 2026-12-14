#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WetnessSetupWizard
{
    [MenuItem("Tools/Project/World/Setup Wetness System")]
    public static void Setup()
    {
        GameObject worldSimulation =
            GameObject.Find("WorldSimulation");

        if (worldSimulation == null)
        {
            worldSimulation =
                new GameObject("WorldSimulation");

            Undo.RegisterCreatedObjectUndo(
                worldSimulation,
                "Create WorldSimulation"
            );
        }

        WorldWetnessController wetness =
            worldSimulation.GetComponent<
                WorldWetnessController
            >();

        if (wetness == null)
        {
            wetness =
                Undo.AddComponent<
                    WorldWetnessController
                >(worldSimulation);
        }

        WeatherSystem weather =
            worldSimulation.GetComponent<
                WeatherSystem
            >();

        GameTimeSystem time =
            worldSimulation.GetComponent<
                GameTimeSystem
            >();

        SerializedObject so =
            new SerializedObject(wetness);

        SerializedProperty weatherProperty =
            so.FindProperty("weatherSystem");

        if (weatherProperty != null)
            weatherProperty.objectReferenceValue = weather;

        SerializedProperty timeProperty =
            so.FindProperty("timeSystem");

        if (timeProperty != null)
            timeProperty.objectReferenceValue = time;

        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(wetness);
        EditorUtility.SetDirty(worldSimulation);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeGameObject =
            worldSimulation;

        EditorUtility.DisplayDialog(
            "Wetness System",
            "WorldWetnessController installed.\\n\\n" +
            "It does NOT modify source material or TerrainLayer assets.\\n" +
            "At runtime it creates one shared wet clone per unique material/layer.\\n\\n" +
            "Default weather targets:\\n" +
            "- Clear: 0.00\\n" +
            "- Cloudy: 0.00\\n" +
            "- Rain: 0.60\\n" +
            "- Heavy Rain: 0.90\\n" +
            "- Storm: 1.00\\n" +
            "- Fog: 0.15\\n\\n" +
            "Use WetnessExclude on interiors or objects that must stay dry.",
            "OK"
        );
    }
}
#endif

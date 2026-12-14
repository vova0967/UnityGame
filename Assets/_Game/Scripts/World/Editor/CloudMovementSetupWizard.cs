#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CloudMovementSetupWizard
{
    [MenuItem(
        "Tools/Project/World/Setup Cloud Movement")]
    public static void Setup()
    {
        GameObject worldSimulation =
            GameObject.Find(
                "WorldSimulation"
            );

        if (worldSimulation == null)
        {
            worldSimulation =
                new GameObject(
                    "WorldSimulation"
                );

            Undo.RegisterCreatedObjectUndo(
                worldSimulation,
                "Create WorldSimulation"
            );
        }

        WorldEnvironmentController environment =
            worldSimulation
                .GetComponent<
                    WorldEnvironmentController
                >();

        if (environment == null)
        {
            environment =
                Undo.AddComponent<
                    WorldEnvironmentController
                >(worldSimulation);
        }

        WorldWindController wind =
            worldSimulation
                .GetComponent<
                    WorldWindController
                >();

        if (wind == null)
        {
            wind =
                Undo.AddComponent<
                    WorldWindController
                >(worldSimulation);
        }

        WeatherSystem weather =
            worldSimulation
                .GetComponent<
                    WeatherSystem
                >();

        SerializedObject windSO =
            new SerializedObject(wind);

        SerializedProperty weatherProperty =
            windSO.FindProperty(
                "weatherSystem"
            );

        if (weatherProperty != null)
        {
            weatherProperty
                .objectReferenceValue =
                weather;
        }

        SerializedProperty envProperty =
            windSO.FindProperty(
                "environmentController"
            );

        if (envProperty != null)
        {
            envProperty
                .objectReferenceValue =
                environment;
        }

        windSO
            .ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(
            worldSimulation
        );

        EditorUtility.SetDirty(
            environment
        );

        EditorUtility.SetDirty(wind);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager
                .GetActiveScene()
        );

        Selection.activeGameObject =
            worldSimulation;

        EditorUtility.DisplayDialog(
            "Cloud Movement",
            "WorldWindController now uses the ONE main environment Volume.\n\n" +
            "No World Wind Volume is created anymore.\n\n" +
            "Run:\n" +
            "Tools -> Project -> World -> Consolidate To One Main Volume\n\n" +
            "if you have not done it yet.",
            "OK"
        );
    }
}
#endif

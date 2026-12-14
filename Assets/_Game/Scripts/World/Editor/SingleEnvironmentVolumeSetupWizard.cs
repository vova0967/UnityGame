#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SingleEnvironmentVolumeSetupWizard
{
    [MenuItem(
        "Tools/Project/World/Consolidate To One Main Volume")]
    public static void Setup()
    {
        Volume mainVolume =
            FindMainEnvironmentVolume();

        if (mainVolume == null)
        {
            EditorUtility.DisplayDialog(
                "Single Environment Volume",
                "Main environment Volume was not found.\n\n" +
                "Expected object: Sky and Fog Volume",
                "OK"
            );

            return;
        }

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

        SerializedObject environmentSO =
            new SerializedObject(
                environment
            );

        SerializedProperty mainVolumeProperty =
            environmentSO.FindProperty(
                "mainEnvironmentVolume"
            );

        if (mainVolumeProperty != null)
        {
            mainVolumeProperty
                .objectReferenceValue =
                mainVolume;
        }

        environmentSO
            .ApplyModifiedPropertiesWithoutUndo();

        WorldWindController wind =
            worldSimulation
                .GetComponent<
                    WorldWindController
                >();

        if (wind != null)
        {
            SerializedObject windSO =
                new SerializedObject(wind);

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

            EditorUtility.SetDirty(wind);
        }

        WeatherSystem weather =
            worldSimulation
                .GetComponent<
                    WeatherSystem
                >();

        if (weather != null)
        {
            SerializedObject weatherSO =
                new SerializedObject(weather);

            SerializedProperty autoWeather =
                weatherSO.FindProperty(
                    "automaticWeather"
                );

            if (autoWeather != null)
                autoWeather.boolValue = false;

            weatherSO
                .ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(weather);
        }

        NightEnvironmentController night =
            Object.FindFirstObjectByType<
                NightEnvironmentController
            >();

        if (night != null)
        {
            SerializedObject nightSO =
                new SerializedObject(night);

            SerializedProperty envProperty =
                nightSO.FindProperty(
                    "environmentController"
                );

            if (envProperty != null)
            {
                envProperty
                    .objectReferenceValue =
                    environment;
            }

            nightSO
                .ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(night);
        }

        int removed =
            RemoveLegacyVolumeObjects();

        EditorUtility.SetDirty(
            worldSimulation
        );

        EditorUtility.SetDirty(
            environment
        );

        EditorUtility.SetDirty(
            mainVolume
        );

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager
                .GetActiveScene()
        );

        Selection.activeGameObject =
            mainVolume.gameObject;

        EditorUtility.DisplayDialog(
            "Single Environment Volume",
            "Environment consolidated.\n\n" +
            "Main Volume:\n" +
            mainVolume.name + "\n\n" +
            "Removed legacy extra Volume objects: " +
            removed + "\n\n" +
            "Automatic weather was temporarily disabled.\n\n" +
            "Time, night and wind will now modify ONE runtime clone " +
            "of this main Volume Profile.\n\n" +
            "Enter Play Mode and verify that clouds continue moving " +
            "through day -> night -> day.",
            "OK"
        );
    }

    private static Volume
        FindMainEnvironmentVolume()
    {
        GameObject preferred =
            GameObject.Find(
                "Sky and Fog Volume"
            );

        if (preferred != null)
        {
            Volume volume =
                preferred
                    .GetComponent<Volume>();

            if (volume != null)
                return volume;
        }

        Volume[] volumes =
            Object.FindObjectsByType<Volume>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        Volume best = null;
        float bestPriority =
            float.MinValue;

        for (int i = 0;
            i < volumes.Length;
            i++)
        {
            Volume volume =
                volumes[i];

            if (volume == null ||
                !volume.isGlobal)
            {
                continue;
            }

            if (best == null ||
                volume.priority >
                bestPriority)
            {
                best = volume;
                bestPriority =
                    volume.priority;
            }
        }

        return best;
    }

    private static int
        RemoveLegacyVolumeObjects()
    {
        string[] names =
        {
            "Night Atmosphere Volume",
            "Weather Volume A",
            "Weather Volume B",
            "World Wind Volume"
        };

        int removed = 0;

        for (int i = 0;
            i < names.Length;
            i++)
        {
            GameObject go =
                GameObject.Find(
                    names[i]
                );

            if (go == null)
                continue;

            Undo.DestroyObjectImmediate(
                go
            );

            removed++;
        }

        return removed;
    }
}
#endif

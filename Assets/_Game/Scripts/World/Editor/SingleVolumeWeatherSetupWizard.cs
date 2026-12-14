#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SingleVolumeWeatherSetupWizard
{
    [MenuItem("Tools/Project/World/Setup Single Volume Weather")]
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

        WeatherSystem weather =
            worldSimulation.GetComponent<WeatherSystem>();

        if (weather == null)
            weather = Undo.AddComponent<WeatherSystem>(worldSimulation);

        WeatherEnvironmentController environmentWeather =
            worldSimulation.GetComponent<WeatherEnvironmentController>();

        if (environmentWeather == null)
        {
            environmentWeather =
                Undo.AddComponent<WeatherEnvironmentController>(
                    worldSimulation
                );
        }

        WorldEnvironmentController environment =
            worldSimulation.GetComponent<WorldEnvironmentController>();

        SerializedObject weatherSO =
            new SerializedObject(weather);

        SerializedProperty automatic =
            weatherSO.FindProperty("automaticWeather");

        if (automatic != null)
            automatic.boolValue = true;

        SerializedProperty transition =
            weatherSO.FindProperty("visualTransitionSeconds");

        if (transition != null && transition.floatValue < 8f)
            transition.floatValue = 12f;

        weatherSO.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject envWeatherSO =
            new SerializedObject(environmentWeather);

        SerializedProperty weatherRef =
            envWeatherSO.FindProperty("weatherSystem");

        if (weatherRef != null)
            weatherRef.objectReferenceValue = weather;

        SerializedProperty environmentRef =
            envWeatherSO.FindProperty("environmentController");

        if (environmentRef != null)
            environmentRef.objectReferenceValue = environment;

        envWeatherSO.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(weather);
        EditorUtility.SetDirty(environmentWeather);
        EditorUtility.SetDirty(worldSimulation);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeGameObject = worldSimulation;

        EditorUtility.DisplayDialog(
            "Single Volume Weather",
            "Weather is configured on the ONE main environment profile.\n\n" +
            "Added/updated:\n" +
            "- WeatherEnvironmentController\n" +
            "- Automatic Weather = ON\n" +
            "- Transition = 12 real seconds\n\n" +
            "No Weather Volume A/B is created.\n\n" +
            "Clear uses the exact Base.asset values captured at runtime.\n" +
            "Cloudy / Rain / HeavyRain / Storm / Fog smoothly modify the same runtime profile.",
            "OK"
        );
    }
}
#endif

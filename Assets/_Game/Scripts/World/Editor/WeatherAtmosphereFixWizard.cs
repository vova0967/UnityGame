#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WeatherAtmosphereFixWizard
{
    [MenuItem("Tools/Project/World/Fix Bad Weather Atmosphere")]
    public static void Setup()
    {
        WeatherSystem weather =
            Object.FindFirstObjectByType<WeatherSystem>(
                FindObjectsInactive.Include
            );

        NightEnvironmentController nightEnvironment =
            Object.FindFirstObjectByType<NightEnvironmentController>(
                FindObjectsInactive.Include
            );

        if (weather == null && nightEnvironment == null)
        {
            EditorUtility.DisplayDialog(
                "Weather Atmosphere Fix",
                "WeatherSystem and NightEnvironmentController were not found in the scene.",
                "OK"
            );
            return;
        }

        if (weather != null)
        {
            Undo.RecordObject(weather, "Fix bad weather atmosphere");
            weather.ApplyRecommendedAtmospherePresets();
            EditorUtility.SetDirty(weather);
        }

        if (nightEnvironment != null)
        {
            Undo.RecordObject(nightEnvironment, "Fix bad weather atmosphere");
            nightEnvironment.ApplyRecommendedVisualDefaults();
            EditorUtility.SetDirty(nightEnvironment);
        }

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        EditorUtility.DisplayDialog(
            "Weather Atmosphere Fix",
            "Applied recommended bad-weather atmosphere.\n\n" +
            "Changes:\n" +
            "- darker sun during Cloudy / Rain / HeavyRain / Storm / Fog\n" +
            "- grayer and less saturated atmosphere during poor weather\n" +
            "- reduced daytime brightness in heavy weather\n" +
            "- stronger cloud dimming in bad weather\n\n" +
            "Test with WeatherSystem -> Rain / Heavy Rain / Storm.",
            "OK"
        );
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class WorldSimulationSetupWizard
{
    [MenuItem("Tools/Project/World/Setup Time + Day Night + Weather")]
    public static void Setup()
    {
        GameObject worldRoot = GameObject.Find("WorldSimulation");

        if (worldRoot == null)
        {
            worldRoot = new GameObject("WorldSimulation");
            Undo.RegisterCreatedObjectUndo(worldRoot, "Create WorldSimulation");
        }

        GameTimeSystem timeSystem = worldRoot.GetComponent<GameTimeSystem>();
        if (timeSystem == null)
            timeSystem = Undo.AddComponent<GameTimeSystem>(worldRoot);

        WorldEnvironmentController environmentController =
            worldRoot.GetComponent<WorldEnvironmentController>();

        if (environmentController == null)
            environmentController =
                Undo.AddComponent<WorldEnvironmentController>(worldRoot);

        Volume mainVolume = FindMainEnvironmentVolume();

        if (mainVolume != null)
        {
            SerializedObject environmentSerialized =
                new SerializedObject(environmentController);

            environmentSerialized
                .FindProperty("mainEnvironmentVolume")
                .objectReferenceValue = mainVolume;

            environmentSerialized.ApplyModifiedPropertiesWithoutUndo();
        }

        WeatherSystem weatherSystem = worldRoot.GetComponent<WeatherSystem>();
        if (weatherSystem == null)
            weatherSystem = Undo.AddComponent<WeatherSystem>(worldRoot);

        weatherSystem.EnsureDefaultPresets();

        GameObject environmentObject = GameObject.Find("DayNight Environment");

        if (environmentObject == null)
        {
            environmentObject = new GameObject("DayNight Environment");
            Undo.RegisterCreatedObjectUndo(environmentObject, "Create DayNight Environment");
        }

        DayNightLightingController dayNight =
            environmentObject.GetComponent<DayNightLightingController>();

        if (dayNight == null)
            dayNight = Undo.AddComponent<DayNightLightingController>(environmentObject);

        Light sun = FindMainDirectionalLight();

        SerializedObject dayNightSerialized = new SerializedObject(dayNight);
        dayNightSerialized.FindProperty("timeSystem").objectReferenceValue = timeSystem;
        dayNightSerialized.FindProperty("sunLight").objectReferenceValue = sun;

        if (sun != null)
        {
            dayNightSerialized.FindProperty("sunAzimuth").floatValue =
                NormalizeSignedAngle(sun.transform.eulerAngles.y);

            HDAdditionalLightData hd = sun.GetComponent<HDAdditionalLightData>();

            if (hd != null)
                dayNightSerialized.FindProperty("sunMaximumLux").floatValue =
                    Mathf.Max(1000f, hd.intensity);
        }

        dayNightSerialized.ApplyModifiedPropertiesWithoutUndo();

        SerializedObject weatherSerialized = new SerializedObject(weatherSystem);
        weatherSerialized.FindProperty("timeSystem").objectReferenceValue = timeSystem;
        weatherSerialized.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(worldRoot);
        EditorUtility.SetDirty(environmentObject);
        EditorUtility.SetDirty(timeSystem);
        EditorUtility.SetDirty(weatherSystem);
        EditorUtility.SetDirty(dayNight);

        Selection.activeGameObject = worldRoot;

        string sunName = sun != null ? sun.name : "NOT FOUND";

        EditorUtility.DisplayDialog(
            "World simulation",
            "Setup completed.\n\n" +
            "Sun: " + sunName + "\n" +
            "Start time: 08:00\n" +
            "Default speed: 2 real seconds = 1 game minute\n" +
            "Full game day: 48 real minutes\n\n" +
            "The existing Sky and Fog Volume remains the single main environment Volume.\n\n" +
            "Weather will be configured later by changing this same runtime profile, without swapping Volumes.",
            "OK"
        );
    }

    private static Light FindMainDirectionalLight()
    {
        Light[] lights = Object.FindObjectsByType<Light>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        Light best = null;
        float bestIntensity = float.MinValue;

        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];

            if (light == null || light.type != LightType.Directional)
                continue;

            HDAdditionalLightData hd = light.GetComponent<HDAdditionalLightData>();
            float intensity = hd != null ? hd.intensity : light.intensity;

            if (best == null || intensity > bestIntensity)
            {
                best = light;
                bestIntensity = intensity;
            }
        }

        return best;
    }

    private static Volume FindMainEnvironmentVolume()
    {
        GameObject preferred = GameObject.Find("Sky and Fog Volume");

        if (preferred != null)
        {
            Volume volume = preferred.GetComponent<Volume>();

            if (volume != null)
                return volume;
        }

        Volume[] volumes = Object.FindObjectsByType<Volume>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        Volume best = null;
        float bestPriority = float.MinValue;

        for (int i = 0; i < volumes.Length; i++)
        {
            Volume volume = volumes[i];

            if (volume == null || !volume.isGlobal)
                continue;

            if (best == null || volume.priority > bestPriority)
            {
                best = volume;
                bestPriority = volume.priority;
            }
        }

        return best;
    }

    private static float NormalizeSignedAngle(float angle)
    {
        angle = Mathf.Repeat(angle, 360f);
        return angle > 180f ? angle - 360f : angle;
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.VFX;

public static class RainVFXSetupWizard
{
    private const string RainAssetPath =
        "Assets/_Game/VFX/Weather/VFX_Rain.vfx";

    private const string SplashAssetPath =
        "Assets/_Game/VFX/Weather/VFX_RainSplash.vfx";

    [MenuItem("Tools/Project/World/Setup Rain VFX")]
    public static void Setup()
    {
        VisualEffectAsset rainAsset =
            AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(
                RainAssetPath
            );

        VisualEffectAsset splashAsset =
            AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(
                SplashAssetPath
            );

        if (rainAsset == null || splashAsset == null)
        {
            EditorUtility.DisplayDialog(
                "Rain VFX",
                "Rain VFX assets were not found.\n\n" +
                "Expected:\n" +
                RainAssetPath + "\n" +
                SplashAssetPath,
                "OK"
            );
            return;
        }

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

        WeatherPrecipitationController controller =
            worldSimulation.GetComponent<
                WeatherPrecipitationController
            >();

        if (controller == null)
        {
            controller =
                Undo.AddComponent<
                    WeatherPrecipitationController
                >(worldSimulation);
        }

        GameObject rainObject =
            GetOrCreateChild(
                worldSimulation.transform,
                "Weather Rain VFX"
            );

        GameObject splashObject =
            GetOrCreateChild(
                worldSimulation.transform,
                "Weather Rain Splash VFX"
            );

        VisualEffect rain =
            rainObject.GetComponent<VisualEffect>();

        if (rain == null)
            rain = Undo.AddComponent<VisualEffect>(rainObject);

        VisualEffect splash =
            splashObject.GetComponent<VisualEffect>();

        if (splash == null)
            splash = Undo.AddComponent<VisualEffect>(splashObject);

        Undo.RecordObject(rain, "Assign Rain VFX");
        Undo.RecordObject(splash, "Assign Rain Splash VFX");

        rain.visualEffectAsset = rainAsset;
        splash.visualEffectAsset = splashAsset;

        SerializedObject controllerSO =
            new SerializedObject(controller);

        SerializedProperty weatherProperty =
            controllerSO.FindProperty("weatherSystem");

        WeatherSystem weather =
            worldSimulation.GetComponent<WeatherSystem>();

        if (weatherProperty != null)
            weatherProperty.objectReferenceValue = weather;

        SerializedProperty windProperty =
            controllerSO.FindProperty("windController");

        WorldWindController wind =
            worldSimulation.GetComponent<WorldWindController>();

        if (windProperty != null)
            windProperty.objectReferenceValue = wind;

        SerializedProperty rainProperty =
            controllerSO.FindProperty("rainEffect");

        if (rainProperty != null)
            rainProperty.objectReferenceValue = rain;

        SerializedProperty splashProperty =
            controllerSO.FindProperty("splashEffect");

        if (splashProperty != null)
            splashProperty.objectReferenceValue = splash;

        controllerSO.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(rain);
        EditorUtility.SetDirty(splash);
        EditorUtility.SetDirty(worldSimulation);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeGameObject = worldSimulation;

        EditorUtility.DisplayDialog(
            "Rain VFX",
            "Your VFX_Rain and VFX_RainSplash are connected.\n\n" +
            "Rain / HeavyRain / Storm now control their SpawnRate.\n" +
            "VFX_Rain also receives WindVelocity from WorldWindController.\n\n" +
            "Rain follows the Main Camera.\n" +
            "Splash follows the ground below the Main Camera.\n" +
            "A roof check is enabled by default.\n\n" +
            "Test in Play Mode with WeatherSystem buttons.",
            "OK"
        );
    }

    private static GameObject GetOrCreateChild(
        Transform parent,
        string childName)
    {
        Transform existing =
            parent.Find(childName);

        if (existing != null)
            return existing.gameObject;

        GameObject child =
            new GameObject(childName);

        Undo.RegisterCreatedObjectUndo(
            child,
            "Create " + childName
        );

        child.transform.SetParent(parent, false);
        return child;
    }
}
#endif

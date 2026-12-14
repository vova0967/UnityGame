#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WorldNightVisualUpgradeWizard
{
    [MenuItem("Tools/Project/World/Upgrade Night Visuals")]
    public static void UpgradeNight()
    {
        DayNightLightingController dayNight =
            Object.FindFirstObjectByType<DayNightLightingController>();

        if (dayNight == null)
        {
            EditorUtility.DisplayDialog(
                "Night visuals",
                "DayNightLightingController was not found in the current scene.\n\n" +
                "Run:\nTools -> Project -> World -> Setup Time + Day Night + Weather\nfirst.",
                "OK"
            );

            return;
        }

        Undo.RecordObject(dayNight, "Upgrade night visuals");
        dayNight.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(dayNight);

        GameObject environment = dayNight.gameObject;

        NightEnvironmentController nightEnvironment =
            environment.GetComponent<NightEnvironmentController>();

        if (nightEnvironment == null)
            nightEnvironment = Undo.AddComponent<NightEnvironmentController>(environment);

        Undo.RecordObject(nightEnvironment, "Configure night environment");
        nightEnvironment.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(nightEnvironment);

        NightSkyStarsController stars =
            environment.GetComponent<NightSkyStarsController>();

        if (stars == null)
            stars = Undo.AddComponent<NightSkyStarsController>(environment);

        Shader shader = Shader.Find("Game/World/NightStars");

        Undo.RecordObject(stars, "Configure night stars");
        stars.SetStarShader(shader);
        stars.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(stars);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "Night visuals",
            "Night visuals upgraded.\n\n" +
            "Changes:\n" +
            "- Moon maximum intensity: 0.035 Lux\n" +
            "- Moon color: cool white/blue\n" +
            "- Sun color now changes at sunrise/sunset\n" +
            "- Night post exposure: -1.85 EV\n" +
            "- Slight cool night tint\n" +
            "- Procedural stars added\n" +
            "- Stars are hidden by rain/storm/fog\n\n" +
            "Your existing daytime Sky/Fog Volume was not replaced.",
            "OK"
        );
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

public static class FullNightSkyUpgradeWizard
{
    [MenuItem("Tools/Project/World/Upgrade Full Night Sky")]
    public static void Upgrade()
    {
        DayNightLightingController dayNight =
            Object.FindFirstObjectByType<DayNightLightingController>();

        if (dayNight == null)
        {
            EditorUtility.DisplayDialog(
                "Full night sky",
                "DayNightLightingController was not found.\n\n" +
                "First run:\nTools -> Project -> World -> Setup Time + Day Night + Weather",
                "OK"
            );
            return;
        }

        GameObject environment = dayNight.gameObject;

        Undo.RecordObject(dayNight, "Configure day night lighting");
        dayNight.ApplyRecommendedVisualDefaults();

        Light moon = dayNight.MoonLight;

        if (moon == null)
        {
            GameObject existingMoon = GameObject.Find("Moon Light");

            if (existingMoon != null)
                moon = existingMoon.GetComponent<Light>();
        }

        if (moon == null)
        {
            GameObject moonObject = new GameObject("Moon Light");
            Undo.RegisterCreatedObjectUndo(moonObject, "Create Moon Light");

            moon = Undo.AddComponent<Light>(moonObject);
            moon.type = LightType.Directional;
            moon.shadows = LightShadows.Soft;
            moon.color = new Color(0.62f, 0.72f, 1f, 1f);

            HDAdditionalLightData hd = moonObject.GetComponent<HDAdditionalLightData>();
            if (hd == null)
                hd = Undo.AddComponent<HDAdditionalLightData>(moonObject);

            hd.SetIntensity(0.035f);
        }

        dayNight.SetMoonLight(moon);
        EditorUtility.SetDirty(dayNight);

        CleanupLegacyStarRenderer(environment);

        NightEnvironmentController nightEnvironment =
            environment.GetComponent<NightEnvironmentController>();

        if (nightEnvironment == null)
            nightEnvironment = Undo.AddComponent<NightEnvironmentController>(environment);

        Undo.RecordObject(nightEnvironment, "Configure night environment");
        nightEnvironment.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(nightEnvironment);

        NightSkyDomeController skyDome =
            environment.GetComponent<NightSkyDomeController>();

        if (skyDome == null)
            skyDome = Undo.AddComponent<NightSkyDomeController>(environment);

        Undo.RecordObject(skyDome, "Configure night sky dome");
        skyDome.SetSkyShader(Shader.Find("Game/World/NightSkyDome"));
        skyDome.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(skyDome);

        NightSkyStarsController stars =
            environment.GetComponent<NightSkyStarsController>();

        if (stars == null)
            stars = Undo.AddComponent<NightSkyStarsController>(environment);

        Undo.RecordObject(stars, "Configure night stars");
        stars.SetStarShader(Shader.Find("Game/World/NightStars"));
        stars.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(stars);

        MoonVisualController moonVisual =
            environment.GetComponent<MoonVisualController>();

        if (moonVisual == null)
            moonVisual = Undo.AddComponent<MoonVisualController>(environment);

        Undo.RecordObject(moonVisual, "Configure moon visual");
        moonVisual.SetMoonShader(Shader.Find("Game/World/MoonDisc"));
        moonVisual.ApplyRecommendedVisualDefaults();
        EditorUtility.SetDirty(moonVisual);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "Full night sky",
            "Night sky upgraded.\n\n" +
            "Added:\n" +
            "- dark neutral-blue procedural night sky dome\n" +
            "- separate twilight horizon colors\n" +
            "- procedural star field\n" +
            "- visible moon disc\n" +
            "- automatic Moon Light creation if missing\n" +
            "- weather-dependent stars and moon visibility\n\n" +
            "The daytime Sky/Fog Volume was not replaced.",
            "OK"
        );
    }

    private static void CleanupLegacyStarRenderer(GameObject environment)
    {
        MeshFilter filter = environment.GetComponent<MeshFilter>();
        MeshRenderer renderer = environment.GetComponent<MeshRenderer>();

        bool looksLikeOldStars = false;

        if (filter != null && filter.sharedMesh != null)
            looksLikeOldStars |= filter.sharedMesh.name.Contains("Night Star");

        if (renderer != null && renderer.sharedMaterial != null)
            looksLikeOldStars |= renderer.sharedMaterial.name.Contains("Night Stars");

        if (!looksLikeOldStars)
            return;

        if (renderer != null)
            Undo.DestroyObjectImmediate(renderer);

        if (filter != null)
            Undo.DestroyObjectImmediate(filter);
    }
}
#endif

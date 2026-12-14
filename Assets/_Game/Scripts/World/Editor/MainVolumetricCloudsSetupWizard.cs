#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class MainVolumetricCloudsSetupWizard
{
    [MenuItem("Tools/Project/World/Fix Main Volumetric Clouds")]
    public static void Fix()
    {
        Volume mainVolume = FindMainVolume();

        if (mainVolume == null || mainVolume.sharedProfile == null)
        {
            EditorUtility.DisplayDialog(
                "Volumetric Clouds",
                "Sky and Fog Volume with an assigned profile was not found.",
                "OK"
            );
            return;
        }

        VolumeProfile profile = mainVolume.sharedProfile;

        if (!profile.TryGet(out VisualEnvironment environment) ||
            environment == null)
        {
            EditorUtility.DisplayDialog(
                "Volumetric Clouds",
                "Visual Environment is missing in the main profile.\n\n" +
                "Nothing was added automatically.",
                "OK"
            );
            return;
        }

        if (!profile.TryGet(out VolumetricClouds clouds) ||
            clouds == null)
        {
            EditorUtility.DisplayDialog(
                "Volumetric Clouds",
                "Volumetric Clouds is missing in the main profile.\n\n" +
                "Nothing was added automatically.",
                "OK"
            );
            return;
        }

        Undo.RecordObject(profile, "Fix main volumetric clouds");
        Undo.RecordObject(environment, "Fix global wind");
        Undo.RecordObject(clouds, "Fix volumetric cloud wind");

        environment.windSpeed.overrideState = true;
        environment.windOrientation.overrideState = true;

        // Visible defaults. Runtime WorldWindController will update these.
        if (environment.windSpeed.value <= 0f)
            environment.windSpeed.value = 20f;

        clouds.active = true;
        clouds.enable.overrideState = true;
        clouds.enable.value = true;

        clouds.globalWindSpeed =
            new WindSpeedParameter(
                0f,
                WindParameter.WindOverrideMode.Global,
                true
            );

        clouds.orientation =
            new WindOrientationParameter(
                0f,
                WindParameter.WindOverrideMode.Global,
                true
            );

        clouds.cloudMapSpeedMultiplier.overrideState = true;
        clouds.cloudMapSpeedMultiplier.value = 1f;

        clouds.shapeSpeedMultiplier.overrideState = true;
        clouds.shapeSpeedMultiplier.value = 1f;

        clouds.erosionSpeedMultiplier.overrideState = true;
        clouds.erosionSpeedMultiplier.value = 0.5f;

        EditorUtility.SetDirty(environment);
        EditorUtility.SetDirty(clouds);
        EditorUtility.SetDirty(profile);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        WorldEnvironmentController worldEnvironment =
            Object.FindFirstObjectByType<WorldEnvironmentController>();

        if (worldEnvironment != null)
            EditorUtility.SetDirty(worldEnvironment);

        WorldWindController wind =
            Object.FindFirstObjectByType<WorldWindController>();

        if (wind != null)
            EditorUtility.SetDirty(wind);

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeObject = profile;

        EditorUtility.DisplayDialog(
            "Volumetric Clouds",
            "The MAIN profile was fixed in place.\n\n" +
            "Profile: " + profile.name + "\n\n" +
            "Volumetric Clouds now use:\n" +
            "- Wind Speed: Global\n" +
            "- Orientation: Global\n" +
            "- Cloud Map Speed Multiplier: 1.0\n" +
            "- Shape Speed Multiplier: 1.0\n" +
            "- Erosion Speed Multiplier: 0.5\n\n" +
            "No Cloud Layer or additional Volumetric Clouds override was created.\n\n" +
            "The profile GUID is unchanged.",
            "OK"
        );
    }

    private static Volume FindMainVolume()
    {
        GameObject preferred = GameObject.Find("Sky and Fog Volume");

        if (preferred != null)
        {
            Volume volume = preferred.GetComponent<Volume>();

            if (volume != null)
                return volume;
        }

        Volume[] volumes =
            Object.FindObjectsByType<Volume>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        for (int i = 0; i < volumes.Length; i++)
        {
            Volume volume = volumes[i];

            if (volume == null ||
                !volume.isGlobal ||
                volume.sharedProfile == null)
            {
                continue;
            }

            if (volume.sharedProfile.TryGet(
                out VolumetricClouds clouds) &&
                clouds != null)
            {
                return volume;
            }
        }

        return null;
    }
}
#endif

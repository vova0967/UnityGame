#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WeatherRainWindFixWizard
{
    [MenuItem("Tools/Project/World/Fix Rain + Setup Vegetation Wind")]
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

        WorldWindController worldWind =
            worldSimulation.GetComponent<
                WorldWindController
            >();

        if (worldWind == null)
        {
            EditorUtility.DisplayDialog(
                "Rain + Vegetation Wind",
                "WorldWindController was not found on WorldSimulation.",
                "OK"
            );
            return;
        }

        WorldVegetationWindController vegetationWind =
            worldSimulation.GetComponent<
                WorldVegetationWindController
            >();

        if (vegetationWind == null)
        {
            vegetationWind =
                Undo.AddComponent<
                    WorldVegetationWindController
                >(worldSimulation);
        }

        WindZone windZone =
            FindExistingDirectionalWindZone();

        if (windZone == null)
        {
            GameObject windObject =
                new GameObject("World Wind Zone");

            Undo.RegisterCreatedObjectUndo(
                windObject,
                "Create World Wind Zone"
            );

            windObject.transform.SetParent(
                worldSimulation.transform,
                false
            );

            windZone =
                Undo.AddComponent<WindZone>(
                    windObject
                );

            windZone.mode =
                WindZoneMode.Directional;
        }

        SerializedObject vegetationSO =
            new SerializedObject(vegetationWind);

        SetObjectReference(
            vegetationSO,
            "worldWindController",
            worldWind
        );

        SetObjectReference(
            vegetationSO,
            "directionalWindZone",
            windZone
        );

        Texture2D noise =
            FindTextureByExactName(
                "3DNoise"
            );

        Texture2D gust =
            FindTextureByExactName(
                "GustNoise"
            );

        // If an existing NM_Wind component is present,
        // copy its textures before disabling it.
        int disabledNmWind =
            CopyTexturesAndDisableExistingNmWind(
                ref noise,
                ref gust
            );

        if (noise != null)
        {
            SetObjectReference(
                vegetationSO,
                "natureManufactureNoiseTexture",
                noise
            );
        }

        if (gust != null)
        {
            SetObjectReference(
                vegetationSO,
                "natureManufactureGustTexture",
                gust
            );
        }

        vegetationSO
            .ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(
            vegetationWind
        );

        EditorUtility.SetDirty(
            windZone
        );

        EditorUtility.SetDirty(
            worldSimulation
        );

        EditorSceneManager.MarkSceneDirty(
            EditorSceneManager.GetActiveScene()
        );

        Selection.activeGameObject =
            worldSimulation;

        string nmState =
            noise != null && gust != null
                ? "NatureManufacture textures: FOUND"
                : "NatureManufacture textures: NOT FOUND automatically";

        EditorUtility.DisplayDialog(
            "Rain + Vegetation Wind",
            "Setup completed.\n\n" +
            "Rain VFX fixes are included in the package:\n" +
            "- VFX_Rain bounds enlarged\n" +
            "- Rain visibility increased\n" +
            "- RainSplash faces the camera\n\n" +
            "Vegetation wind:\n" +
            "- Directional WindZone connected to WorldWindController\n" +
            "- NatureManufacture WIND_SETTINGS_* globals connected\n\n" +
            nmState + "\n" +
            "Existing NM_Wind components disabled: " +
            disabledNmWind + "\n\n" +
            "Test with WeatherSystem -> Storm.",
            "OK"
        );
    }

    private static WindZone
        FindExistingDirectionalWindZone()
    {
        WindZone[] zones =
            UnityEngine.Object.FindObjectsByType<
                WindZone
            >(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        for (int i = 0; i < zones.Length; i++)
        {
            if (zones[i] != null &&
                zones[i].mode ==
                WindZoneMode.Directional)
            {
                return zones[i];
            }
        }

        return null;
    }

    private static Texture2D
        FindTextureByExactName(
            string exactName)
    {
        string[] guids =
            AssetDatabase.FindAssets(
                exactName + " t:Texture2D"
            );

        for (int i = 0; i < guids.Length; i++)
        {
            string path =
                AssetDatabase.GUIDToAssetPath(
                    guids[i]
                );

            if (!string.Equals(
                Path.GetFileNameWithoutExtension(
                    path
                ),
                exactName,
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Texture2D texture =
                AssetDatabase.LoadAssetAtPath<
                    Texture2D
                >(path);

            if (texture != null)
                return texture;
        }

        return null;
    }

    private static int
        CopyTexturesAndDisableExistingNmWind(
            ref Texture2D noise,
            ref Texture2D gust)
    {
        MonoBehaviour[] behaviours =
            UnityEngine.Object.FindObjectsByType<
                MonoBehaviour
            >(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        int disabled = 0;

        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour =
                behaviours[i];

            if (behaviour == null)
                continue;

            if (!string.Equals(
                behaviour.GetType().Name,
                "NM_Wind",
                StringComparison.Ordinal))
            {
                continue;
            }

            SerializedObject nmSO =
                new SerializedObject(
                    behaviour
                );

            if (noise == null)
            {
                SerializedProperty noiseProperty =
                    nmSO.FindProperty(
                        "NoiseTexture"
                    );

                if (noiseProperty != null)
                {
                    noise =
                        noiseProperty
                            .objectReferenceValue
                        as Texture2D;
                }
            }

            if (gust == null)
            {
                SerializedProperty gustProperty =
                    nmSO.FindProperty(
                        "GustMaskTexture"
                    );

                if (gustProperty != null)
                {
                    gust =
                        gustProperty
                            .objectReferenceValue
                        as Texture2D;
                }
            }

            Undo.RecordObject(
                behaviour,
                "Disable old NM_Wind"
            );

            behaviour.enabled = false;
            EditorUtility.SetDirty(behaviour);
            disabled++;
        }

        return disabled;
    }

    private static void SetObjectReference(
        SerializedObject serializedObject,
        string propertyName,
        UnityEngine.Object value)
    {
        SerializedProperty property =
            serializedObject.FindProperty(
                propertyName
            );

        if (property != null)
            property.objectReferenceValue = value;
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WorldWetnessController))]
public sealed class WorldWetnessControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        WorldWetnessController wetness =
            (WorldWetnessController)target;

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Runtime Wetness", EditorStyles.boldLabel);

        EditorGUILayout.LabelField("World Current", wetness.CurrentWetness.ToString("0.000"));
        EditorGUILayout.LabelField("World Target", wetness.TargetWetness.ToString("0.000"));
        EditorGUILayout.LabelField("Village shader slots", wetness.GlobalVillageSlots.ToString());
        EditorGUILayout.LabelField("Property block slots", wetness.LocalMaterialSlots.ToString());
        EditorGUILayout.LabelField("Unique fallback materials", wetness.RuntimeMaterialCount.ToString());
        EditorGUILayout.LabelField("Runtime Terrain Layers", wetness.RuntimeTerrainLayerCount.ToString());
        EditorGUILayout.LabelField("Dynamic Exposure Probes", wetness.DynamicExposureProbeCount.ToString());
        EditorGUILayout.LabelField("Terrain Vegetation Data", wetness.TerrainVegetationDataCount.ToString());
        EditorGUILayout.LabelField("Terrain Prototype Materials", wetness.TerrainPrototypeMaterialCount.ToString());
        EditorGUILayout.LabelField("Terrain Prototype Applied Wetness", wetness.TerrainPrototypeAppliedWetness.ToString("0.000"));
        EditorGUILayout.LabelField("Prototype Material Live State", wetness.GetTerrainPrototypeMaterialDiagnostic());


        EditorGUILayout.HelpBox(
            "Village Wet Lit and supported foliage use shader globals. Terrain uses per-tile overrides. Other supported materials use the sliced property block queue.",
            MessageType.Info
        );

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "Add WetnessExposureProbe to moving objects such as the car.",
                MessageType.Info
            );
            return;
        }

        EditorGUILayout.Space(6);

        if (GUILayout.Button("Rescan Scene"))
            wetness.RebuildSceneBindings();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Dry 0%"))
            wetness.SetWetnessImmediate(0f);

        if (GUILayout.Button("Wet 50%"))
            wetness.SetWetnessImmediate(0.5f);

        if (GUILayout.Button("Wet 100%"))
            wetness.SetWetnessImmediate(1f);

        EditorGUILayout.EndHorizontal();
    }
}
#endif

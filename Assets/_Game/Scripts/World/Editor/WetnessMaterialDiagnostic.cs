#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class WetnessMaterialDiagnostic
{
    [MenuItem("Tools/Project/World/Diagnose Selected Wetness Material")]
    public static void Diagnose()
    {
        Material material = Selection.activeObject as Material;

        if (material == null)
        {
            EditorUtility.DisplayDialog(
                "Wetness Material Diagnostic",
                "Select a Material asset in Project first.",
                "OK"
            );
            return;
        }

        string report =
            "Material: " + material.name + "\n" +
            "Shader: " + (material.shader != null ? material.shader.name : "<null>") + "\n\n" +
            "_BaseColor: " + material.HasProperty("_BaseColor") + "\n" +
            "_Color: " + material.HasProperty("_Color") + "\n" +
            "_MaskMap: " + material.HasProperty("_MaskMap") + "\n" +
            "_Smoothness: " + material.HasProperty("_Smoothness") + "\n" +
            "_SmoothnessRemapMin: " + material.HasProperty("_SmoothnessRemapMin") + "\n" +
            "_SmoothnessRemapMax: " + material.HasProperty("_SmoothnessRemapMax") + "\n" +
            "_MainSmoothnessPower: " + material.HasProperty("_MainSmoothnessPower") + "\n" +
            "_Glossiness: " + material.HasProperty("_Glossiness") + "\n\n" +
            "Vegetation identity:\n" +
            "_EnableWind: " + material.HasProperty("_EnableWind") + "\n" +
            "_TransmissionEnable: " + material.HasProperty("_TransmissionEnable") + "\n" +
            "_AlphaCutoffEnable: " + material.HasProperty("_AlphaCutoffEnable") + "\n" +
            "_Thickness: " + material.HasProperty("_Thickness") + "\n\n" +
            "Terrain vegetation tint:\n" +
            "_HealthyColor: " + material.HasProperty("_HealthyColor") + "\n" +
            "_DryColor: " + material.HasProperty("_DryColor") + "\n\n" +
            "Layered trunk/bark:\n" +
            "_BarkBaseColor: " + material.HasProperty("_BarkBaseColor") + "\n" +
            "_TrunkBaseColor: " + material.HasProperty("_TrunkBaseColor") + "\n" +
            "_BarkSmoothnessRemapMin: " + material.HasProperty("_BarkSmoothnessRemapMin") + "\n" +
            "_TrunkSmoothnessRemapMin: " + material.HasProperty("_TrunkSmoothnessRemapMin") + "\n" +
            "_BaseColor0: " + material.HasProperty("_BaseColor0") + "\n" +
            "_SmoothnessRemapMin0: " + material.HasProperty("_SmoothnessRemapMin0");

        EditorUtility.DisplayDialog(
            "Wetness Material Diagnostic",
            report,
            "OK"
        );
    }
}
#endif

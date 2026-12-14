#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(RailwayTrackGenerator))]
public sealed class RailwayTrackGeneratorEditor : Editor
{
    private const string BaseFolder = "Assets/GeneratedRailway";
    private const string MaterialsFolder = BaseFolder + "/Materials";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        RailwayTrackGenerator generator = (RailwayTrackGenerator)target;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Инструменты узкоколейки", EditorStyles.boldLabel);

        if (GUILayout.Button("Создать материалы по умолчанию"))
            CreateDefaultMaterials(generator);

        if (GUILayout.Button("Построить / перестроить рельсы"))
        {
            Undo.RecordObject(generator, "Rebuild railway track");
            generator.RebuildTrack();
            EditorUtility.SetDirty(generator);
            MarkSceneDirty(generator);
        }

        if (GUILayout.Button("Удалить сгенерированную геометрию"))
        {
            Undo.RecordObject(generator, "Clear generated railway track");
            // Otherwise the live preview would restore the deleted meshes on its next update.
            generator.SetAutoRebuildInEditor(false);
            generator.ClearGeneratedTrack();
            EditorUtility.SetDirty(generator);
            MarkSceneDirty(generator);
        }

        EditorGUILayout.HelpBox(
            "Включи Auto Rebuild In Editor для автоматического обновления геометрии при перемещении точек, изменении колеи или параметров шпал. Кнопка перестройки остаётся для ручного режима. Обновляется только объект _GeneratedRailway; при очень длинных маршрутах автообновление можно отключить.",
            MessageType.Info);
    }

    private static void CreateDefaultMaterials(RailwayTrackGenerator generator)
    {
        EnsureFolder("Assets", "GeneratedRailway");
        EnsureFolder(BaseFolder, "Materials");

        Material rail = GetOrCreateMaterial(MaterialsFolder + "/RailMetal.mat", "RailMetal", new Color(0.24f, 0.25f, 0.25f));
        Material sleeper = GetOrCreateMaterial(MaterialsFolder + "/WeatheredSleepers.mat", "WeatheredSleepers", new Color(0.29f, 0.21f, 0.13f));
        Material ballast = GetOrCreateMaterial(MaterialsFolder + "/GreyBallast.mat", "GreyBallast", new Color(0.31f, 0.30f, 0.28f));

        Undo.RecordObject(generator, "Assign railway materials");
        generator.AssignDefaultMaterialsIfMissing(rail, sleeper, ballast);
        EditorUtility.SetDirty(generator);
        MarkSceneDirty(generator);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static Material GetOrCreateMaterial(string path, string materialName, Color color)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");
        if (shader == null)
            shader = Shader.Find("Legacy Shaders/Diffuse");

        if (shader == null)
        {
            Debug.LogError("Could not find a supported shader to create railway materials.");
            return null;
        }

        var material = new Material(shader) { name = materialName };
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", materialName == "RailMetal" ? 0.35f : 0.1f);
        if (material.HasProperty("_Glossiness"))
            material.SetFloat("_Glossiness", materialName == "RailMetal" ? 0.35f : 0.1f);

        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string path = parent + "/" + folderName;
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, folderName);
    }

    private static void MarkSceneDirty(RailwayTrackGenerator generator)
    {
        if (generator != null && generator.gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
    }
}
#endif

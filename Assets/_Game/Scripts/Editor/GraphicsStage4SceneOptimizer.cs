#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

internal static class GraphicsStage4SceneOptimizer
{
    private const string MenuRoot = "Tools/Project/Graphics/Stage 4/";
    private const string ExpectedSceneName = "title 3";
    private const string GarageProbeName = "Garage Reflection Probe";
    private const string OcclusionAreaName = "Garage Occlusion Area";
    private const string LodReportFolder = "Assets/OptimizationReports";
    private const string LodReportPath = LodReportFolder + "/Stage4_LOD_Candidates.txt";

    private static readonly string[] DynamicNameTokens =
    {
        "player", "character", "camera", "car", "vehicle", "wheel", "tire", "hub",
        "suspension", "control arm", "shock", "spring", "jack", "bolt", "partslot",
        "part slot", "door", "gate", "item", "pickup", "bag", "letter", "quest",
        "rope", "zone", "npc", "canvas", "ui", "probe", "volume"
    };

    private static readonly string[] DynamicScriptTokens =
    {
        "carpart", "carbolt", "carjack", "carsuspension", "carshock", "partslot",
        "heldobject", "cameraray", "character", "item", "pickup", "bag", "letter",
        "door", "rope", "intro", "headlight", "animation", "vehicle"
    };

    private static bool waitingForOcclusionBake;

    [MenuItem(MenuRoot + "1. Prepare safe static geometry", priority = 100)]
    private static void PrepareSafeStaticGeometry()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!ValidateScene(scene))
            return;

        MeshRenderer[] renderers = FindSceneObjects<MeshRenderer>(scene);
        Terrain[] terrains = FindSceneObjects<Terrain>(scene);
        Camera[] cameras = FindSceneObjects<Camera>(scene);

        int changed = 0;
        int occluders = 0;
        int occludees = 0;
        int skippedDynamic = 0;
        int skippedTransparent = 0;

        foreach (MeshRenderer renderer in renderers)
        {
            if (renderer == null || renderer.gameObject == null)
                continue;

            if (!IsSafeStaticCandidate(renderer))
            {
                skippedDynamic++;
                continue;
            }

            GameObject go = renderer.gameObject;
            StaticEditorFlags oldFlags = GameObjectUtility.GetStaticEditorFlags(go);
            StaticEditorFlags newFlags = oldFlags |
                                         StaticEditorFlags.OccludeeStatic |
                                         StaticEditorFlags.ReflectionProbeStatic;

            occludees++;

            bool opaque = IsOpaqueOccluder(renderer);
            if (opaque && IsLargeEnoughOccluder(renderer.bounds))
            {
                newFlags |= StaticEditorFlags.OccluderStatic;
                occluders++;
            }
            else if (!opaque)
            {
                skippedTransparent++;
            }

            if (newFlags != oldFlags)
            {
                Undo.RecordObject(go, "Stage 4 static flags");
                GameObjectUtility.SetStaticEditorFlags(go, newFlags);
                EditorUtility.SetDirty(go);
                changed++;
            }
        }

        foreach (Terrain terrain in terrains)
        {
            if (terrain == null)
                continue;

            GameObject go = terrain.gameObject;
            StaticEditorFlags oldFlags = GameObjectUtility.GetStaticEditorFlags(go);
            StaticEditorFlags newFlags = oldFlags |
                                         StaticEditorFlags.OccluderStatic |
                                         StaticEditorFlags.OccludeeStatic |
                                         StaticEditorFlags.ReflectionProbeStatic;

            if (newFlags != oldFlags)
            {
                Undo.RecordObject(go, "Stage 4 terrain static flags");
                GameObjectUtility.SetStaticEditorFlags(go, newFlags);
                EditorUtility.SetDirty(go);
                changed++;
            }
        }

        foreach (Camera camera in cameras)
        {
            if (camera == null || camera.useOcclusionCulling)
                continue;

            Undo.RecordObject(camera, "Enable occlusion culling");
            camera.useOcclusionCulling = true;
            EditorUtility.SetDirty(camera);
        }

        CreateOrUpdateGarageOcclusionArea(scene);
        GenerateLodCandidateReport(scene, renderers);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog(
            "Graphics Stage 4",
            "Подготовка завершена.\n\n" +
            $"Изменены Static-флаги: {changed}\n" +
            $"Occludee-кандидатов: {occludees}\n" +
            $"Крупных непрозрачных Occluder: {occluders}\n" +
            $"Исключено как динамические/интерактивные: {skippedDynamic}\n" +
            $"Не использованы как Occluder из-за прозрачности/alpha clip: {skippedTransparent}\n\n" +
            "Создан/обновлён Garage Occlusion Area.\n" +
            "LOD-отчёт: " + LodReportPath,
            "OK");
    }

    [MenuItem(MenuRoot + "2. Generate LOD candidate report", priority = 110)]
    private static void GenerateLodReportMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!ValidateScene(scene))
            return;

        GenerateLodCandidateReport(scene, FindSceneObjects<MeshRenderer>(scene));
        AssetDatabase.Refresh();

        TextAsset report = AssetDatabase.LoadAssetAtPath<TextAsset>(LodReportPath);
        if (report != null)
            Selection.activeObject = report;

        EditorUtility.DisplayDialog(
            "Graphics Stage 4",
            "LOD-отчёт сформирован:\n" + LodReportPath +
            "\n\nАвтоматически создавать упрощённые меши этот этап не будет: сначала нужно увидеть реальные тяжёлые модели.",
            "OK");
    }

    [MenuItem(MenuRoot + "3. Bake occlusion for current scene", priority = 120)]
    private static void BakeOcclusion()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!ValidateScene(scene))
            return;

        if (StaticOcclusionCulling.isRunning)
        {
            EditorUtility.DisplayDialog("Graphics Stage 4", "Occlusion Culling уже запекается.", "OK");
            return;
        }

        bool confirmed = EditorUtility.DisplayDialog(
            "Bake Occlusion Culling",
            "Сцена будет сохранена, старые occlusion-данные очищены и запущено фоновое запекание.\n\n" +
            "Запускай это после пункта 1.",
            "Bake",
            "Отмена");

        if (!confirmed)
            return;

        EditorSceneManager.SaveScene(scene);
        StaticOcclusionCulling.Clear();

        if (!StaticOcclusionCulling.GenerateInBackground())
        {
            EditorUtility.DisplayDialog(
                "Graphics Stage 4",
                "Unity не смогла запустить Occlusion bake. Проверь, что в сцене есть Occluder/Occludee Static объекты.",
                "OK");
            return;
        }

        waitingForOcclusionBake = true;
        EditorApplication.update -= WatchOcclusionBake;
        EditorApplication.update += WatchOcclusionBake;
    }

    [MenuItem(MenuRoot + "4. Clear occlusion data", priority = 130)]
    private static void ClearOcclusion()
    {
        if (StaticOcclusionCulling.isRunning)
            StaticOcclusionCulling.Cancel();

        StaticOcclusionCulling.Clear();
        waitingForOcclusionBake = false;
        EditorApplication.update -= WatchOcclusionBake;

        EditorUtility.DisplayDialog("Graphics Stage 4", "Occlusion Culling data очищены.", "OK");
    }

    private static void WatchOcclusionBake()
    {
        if (!waitingForOcclusionBake || StaticOcclusionCulling.isRunning)
            return;

        waitingForOcclusionBake = false;
        EditorApplication.update -= WatchOcclusionBake;

        Scene scene = SceneManager.GetActiveScene();
        if (scene.IsValid() && scene.isLoaded)
            EditorSceneManager.SaveScene(scene);

        float megabytes = StaticOcclusionCulling.umbraDataSize / (1024f * 1024f);
        EditorUtility.DisplayDialog(
            "Graphics Stage 4",
            $"Occlusion Culling bake завершён.\nРазмер PVS: {megabytes:F2} MB.\n\n" +
            "Теперь проверь Scene View в режиме Occlusion Culling и пройди гараж в Play Mode.",
            "OK");
    }

    private static bool ValidateScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Graphics Stage 4", "Нет активной загруженной сцены.", "OK");
            return false;
        }

        if (!string.Equals(scene.name, ExpectedSceneName, StringComparison.OrdinalIgnoreCase))
        {
            bool continueAnyway = EditorUtility.DisplayDialog(
                "Graphics Stage 4",
                $"Инструмент подготовлен для сцены '{ExpectedSceneName}', а сейчас открыта '{scene.name}'.\n\nПродолжить всё равно?",
                "Продолжить",
                "Отмена");

            if (!continueAnyway)
                return false;
        }

        return true;
    }

    private static T[] FindSceneObjects<T>(Scene scene) where T : Component
    {
        return UnityEngine.Object
            .FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(x => x != null && x.gameObject.scene == scene)
            .ToArray();
    }

    private static bool IsSafeStaticCandidate(MeshRenderer renderer)
    {
        GameObject go = renderer.gameObject;

        if (go.layer == 5 || go.layer == 10)
            return false;

        MeshFilter filter = go.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
            return false;

        Transform current = renderer.transform;
        while (current != null)
        {
            GameObject currentGo = current.gameObject;

            if (ContainsDynamicNameToken(currentGo.name))
                return false;

            if (currentGo.GetComponent<Rigidbody>() != null ||
                currentGo.GetComponent<ArticulationBody>() != null ||
                currentGo.GetComponent<Joint>() != null ||
                currentGo.GetComponent<Animator>() != null ||
                currentGo.GetComponent<Animation>() != null ||
                currentGo.GetComponent<CharacterController>() != null ||
                currentGo.GetComponent<Cloth>() != null)
            {
                return false;
            }

            MonoBehaviour[] behaviours = currentGo.GetComponents<MonoBehaviour>();
            foreach (MonoBehaviour behaviour in behaviours)
            {
                if (behaviour == null)
                    return false;

                string typeName = behaviour.GetType().Name.ToLowerInvariant();
                if (DynamicScriptTokens.Any(typeName.Contains))
                    return false;
            }

            if (current.parent == null || current.parent.gameObject.scene != go.scene)
                break;

            current = current.parent;
        }

        return true;
    }

    private static bool ContainsDynamicNameToken(string objectName)
    {
        if (string.IsNullOrWhiteSpace(objectName))
            return false;

        string lower = objectName.ToLowerInvariant();
        return DynamicNameTokens.Any(lower.Contains);
    }

    private static bool IsOpaqueOccluder(Renderer renderer)
    {
        foreach (Material material in renderer.sharedMaterials)
        {
            if (material == null)
                continue;

            if (material.renderQueue >= (int)RenderQueue.Transparent)
                return false;

            if (material.HasProperty("_SurfaceType") && material.GetFloat("_SurfaceType") > 0.5f)
                return false;

            if (material.IsKeywordEnabled("_ALPHATEST_ON"))
                return false;

            if (material.HasProperty("_AlphaCutoffEnable") && material.GetFloat("_AlphaCutoffEnable") > 0.5f)
                return false;
        }

        string name = renderer.gameObject.name.ToLowerInvariant();
        if (name.Contains("glass") || name.Contains("window") || name.Contains("grass") ||
            name.Contains("leaf") || name.Contains("leaves") || name.Contains("foliage") ||
            name.Contains("bush"))
        {
            return false;
        }

        return true;
    }

    private static bool IsLargeEnoughOccluder(Bounds bounds)
    {
        float[] dimensions = { bounds.size.x, bounds.size.y, bounds.size.z };
        Array.Sort(dimensions);

        // Стена может быть очень тонкой, поэтому оцениваем две крупнейшие стороны.
        return dimensions[2] >= 2.5f && dimensions[1] >= 1.0f;
    }

    private static void CreateOrUpdateGarageOcclusionArea(Scene scene)
    {
        ReflectionProbe probe = FindSceneObjects<ReflectionProbe>(scene)
            .FirstOrDefault(x => x.name == GarageProbeName);

        if (probe == null)
            return;

        GameObject areaObject = scene.GetRootGameObjects()
            .FirstOrDefault(x => x.name == OcclusionAreaName);

        if (areaObject == null)
        {
            areaObject = new GameObject(OcclusionAreaName);
            Undo.RegisterCreatedObjectUndo(areaObject, "Create garage occlusion area");
            SceneManager.MoveGameObjectToScene(areaObject, scene);
        }

        OcclusionArea area = areaObject.GetComponent<OcclusionArea>();
        if (area == null)
            area = Undo.AddComponent<OcclusionArea>(areaObject);

        Bounds probeBounds = probe.bounds;
        Vector3 expandedSize = probeBounds.size + new Vector3(20f, 8f, 20f);

        Undo.RecordObject(areaObject.transform, "Configure garage occlusion area");
        areaObject.transform.position = probeBounds.center;
        areaObject.transform.rotation = Quaternion.identity;
        areaObject.transform.localScale = Vector3.one;

        Undo.RecordObject(area, "Configure garage occlusion area");
        area.center = Vector3.zero;
        area.size = expandedSize;

        // Is View Volume не опубликован как обычное свойство API, но сериализуется инспектором Unity.
        SerializedObject serializedArea = new SerializedObject(area);
        SerializedProperty isViewVolume = serializedArea.FindProperty("m_IsViewVolume");
        if (isViewVolume != null)
        {
            isViewVolume.boolValue = true;
            serializedArea.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorUtility.SetDirty(areaObject);
        EditorUtility.SetDirty(area);
    }

    private static void GenerateLodCandidateReport(Scene scene, IEnumerable<MeshRenderer> renderers)
    {
        if (!Directory.Exists(LodReportFolder))
            Directory.CreateDirectory(LodReportFolder);

        List<LodCandidate> candidates = new List<LodCandidate>();

        foreach (MeshRenderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !IsSafeStaticCandidate(renderer))
                continue;

            if (renderer.GetComponentInParent<LODGroup>() != null)
                continue;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
                continue;

            long triangles = CountTriangles(mesh);
            float maxWorldSize = Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.y, renderer.bounds.size.z);

            // Мелкие и очень дешёвые меши пока не требуют отдельного LOD.
            if (triangles < 1500 || maxWorldSize < 1.0f)
                continue;

            candidates.Add(new LodCandidate
            {
                path = GetHierarchyPath(renderer.transform),
                triangles = triangles,
                worldSize = renderer.bounds.size,
                meshName = mesh.name
            });
        }

        candidates = candidates
            .OrderByDescending(x => x.triangles)
            .ThenBy(x => x.path)
            .ToList();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("GRAPHICS STAGE 4 — LOD CANDIDATES");
        sb.AppendLine("Scene: " + scene.name);
        sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine();
        sb.AppendLine("Это только кандидаты. Скрипт НЕ создаёт упрощённые меши автоматически.");
        sb.AppendLine("Критерии: статичная безопасная геометрия, без LODGroup, >= 1500 треугольников, размер >= 1 м.");
        sb.AppendLine();
        sb.AppendLine("Count: " + candidates.Count);
        sb.AppendLine(new string('-', 100));

        foreach (LodCandidate candidate in candidates)
        {
            sb.AppendLine(candidate.path);
            sb.AppendLine($"  Mesh: {candidate.meshName}");
            sb.AppendLine($"  Triangles: {candidate.triangles:N0}");
            sb.AppendLine($"  World size: {candidate.worldSize.x:F2} x {candidate.worldSize.y:F2} x {candidate.worldSize.z:F2} m");
            sb.AppendLine();
        }

        File.WriteAllText(LodReportPath, sb.ToString(), Encoding.UTF8);
        AssetDatabase.ImportAsset(LodReportPath, ImportAssetOptions.ForceUpdate);
    }

    private static long CountTriangles(Mesh mesh)
    {
        long indices = 0;
        for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
        {
            if (mesh.GetTopology(subMesh) == MeshTopology.Triangles)
                indices += (long)mesh.GetIndexCount(subMesh);
        }

        return indices / 3L;
    }

    private static string GetHierarchyPath(Transform transform)
    {
        Stack<string> names = new Stack<string>();
        Transform current = transform;

        while (current != null)
        {
            names.Push(current.name);
            current = current.parent;
        }

        return string.Join("/", names);
    }

    private sealed class LodCandidate
    {
        public string path;
        public string meshName;
        public long triangles;
        public Vector3 worldSize;
    }
}
#endif

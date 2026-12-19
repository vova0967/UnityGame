using System;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    // Assign existing editable prefab assets; never generate or replace their contents.
    public static class TownHallCustomPrefabsInstaller
    {
        const string Definition = "Assets/_Game/Data/Buildings/BD_TownHall.asset";
        const string Folder = "Assets/_Game/Prefabs/Buildings/";
        const string Menu = "Tools/City Builder/Buildings/";
        static bool queued;
        internal static string PrefabPath(int level) => Folder + "PF_TownHall_L" + level.ToString("D2") + "_Custom.prefab";

        [InitializeOnLoadMethod]
        internal static void Queue()
        {
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += AutoAssign;
        }

        static void AutoAssign()
        {
            queued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Queue(); return; }
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def) return;
            string path = AssetDatabase.GetAssetPath(def.prefab);
            // Do not automatically override an unrelated future custom setup.
            if (def.prefab && path != Folder + "PF_town_hall.prefab" &&
                path != Folder + "PF_TownHall_L1_Slavic.prefab" &&
                path != Folder + "PF_Medieval_V2_TownHall_L01.prefab" && path != PrefabPath(1)) return;
            Assign(false);
        }

        [MenuItem(Menu + "Assign custom town hall prefabs L1-L5")]
        public static void AssignFromMenu() => Assign(true);

        static bool TryCollect(out BuildingDefinition def, out GameObject[] prefabs, out string error)
        {
            def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            prefabs = new GameObject[5];
            if (!def || def.id != "town_hall" || def.BaseLevel != 1 || def.MaxLevel != 5 || def.footprint != new Vector2Int(3,3))
            { error = "Expected the existing 3x3 town hall with levels 1-5."; return false; }
            for (int level = 1; level <= 5; level++)
            {
                if (level > 1 && def.UpgradeFor(level) == null)
                { error = "Missing upgrade L" + level; return false; }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(level));
                if (!prefab || !prefab.activeSelf || !BuildingModelFactory.TryBounds(prefab.transform, prefab.GetComponentsInChildren<Renderer>(true), out var bounds) ||
                    bounds.size.x <= .0001f || bounds.size.y <= .0001f || bounds.size.z <= .0001f)
                { error = "L" + level + ": add an active mesh to the prefab's Model child and save it: " + PrefabPath(level); return false; }
                prefabs[level - 1] = prefab;
            }
            error = null;
            return true;
        }

        static bool Assigned(BuildingDefinition def, GameObject[] prefabs)
        {
            if (def.prefab != prefabs[0]) return false;
            for (int level = 2; level <= 5; level++)
                if (def.UpgradeFor(level).model != prefabs[level - 1]) return false;
            return true;
        }

        static void Assign(bool report)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            { if (report) Debug.LogWarning("Stop Play Mode and finish importing before assigning town hall prefabs."); return; }
            if (!TryCollect(out var def, out var prefabs, out var error))
            { if (report) Debug.LogWarning(error + " Previous visual assignments were not changed."); return; }
            if (Assigned(def, prefabs))
            { if (report) Debug.Log("All five custom town hall prefabs are already assigned.", def); return; }
            Undo.RecordObject(def, "Assign custom town hall prefabs L1-L5");
            def.prefab = prefabs[0];
            for (int level = 2; level <= 5; level++) def.UpgradeFor(level).model = prefabs[level - 1];
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssets();
            Debug.Log("Town hall: all five custom prefabs assigned. Gameplay and upgrade settings unchanged.", def);
        }

        [MenuItem(Menu + "Validate custom town hall prefabs L1-L5")]
        public static void Validate()
        {
            if (!TryCollect(out var def, out var prefabs, out var error)) { Debug.LogWarning(error); return; }
            if (!Assigned(def, prefabs)) { Debug.LogWarning("Prefabs are ready but not assigned. Run Assign custom town hall prefabs L1-L5.", def); return; }
            for (int i = 0; i < prefabs.Length; i++)
            {
                long triangles = 0;
                foreach (var filter in prefabs[i].GetComponentsInChildren<MeshFilter>(true)) triangles += TriangleCount(filter.sharedMesh);
                foreach (var skin in prefabs[i].GetComponentsInChildren<SkinnedMeshRenderer>(true)) triangles += TriangleCount(skin.sharedMesh);
                if (triangles > 5000) Debug.LogWarning("Town hall L" + (i+1) + ": " + triangles + " triangles, above the 5000 target.", prefabs[i]);
                else Debug.Log("Town hall L" + (i+1) + ": " + triangles + " triangles.", prefabs[i]);
            }
            Debug.Log("Custom town hall L1-L5 links verified.", def);
        }
        static long TriangleCount(Mesh mesh)
        {
            long count = 0;
            if (!mesh) return count;
            for (int s = 0; s < mesh.subMeshCount; s++)
                if (mesh.GetTopology(s) == MeshTopology.Triangles) count += mesh.GetIndexCount(s) / 3;
                else if (mesh.GetTopology(s) == MeshTopology.Quads) count += mesh.GetIndexCount(s) / 4 * 2;
            return count;
        }
    }

    // Prefab saves/imports can finish without a domain reload; defer changes until import ends.
    public sealed class TownHallCustomPrefabPostprocessor : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            foreach (string path in importedAssets)
                for (int level = 1; level <= 5; level++)
                    if (path == TownHallCustomPrefabsInstaller.PrefabPath(level))
                    { TownHallCustomPrefabsInstaller.Queue(); return; }
        }
    }
}

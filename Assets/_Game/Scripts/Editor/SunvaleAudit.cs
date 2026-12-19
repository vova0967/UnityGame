using System;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

namespace CityBuilder.EditorTools
{
    // Read-only checks. No asset rebuild and no save-game access.
    public static class SunvaleAudit
    {
        const string Root = "Assets/_Game/";
        const string Art = Root + "Art/Sunvale/";
        const string Buildings = Art + "Prefabs/Buildings/";
        [MenuItem("Tools/City Builder/Sunvale/Validate art")]
        public static void Validate()
        {
            int errors = 0, assets = 0, slots = 0;
            void Check(bool success, string label)
            {
                if (success) return;
                ++errors;
                Debug.LogError("[Sunvale] " + label);
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Art + "M_Sunvale.mat");
            Check(mat && mat.shader && mat.shader.isSupported && mat.shader.name == "WildTown/Sunvale", "Check URP and Sunvale.shader");
            foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { Art }))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Check(prefab, path);
                if (!prefab) continue;
                ++assets;
                var all = prefab.GetComponentsInChildren<MeshFilter>(true);
                Check(all.Length > 0, "Empty prefab " + path);
                foreach (var mf in all)
                {
                    var mesh = mf.sharedMesh;
                    Check(mesh && mesh.vertexCount > 0 && mesh.HasVertexAttribute(VertexAttribute.Color)
                        && mesh.HasVertexAttribute(VertexAttribute.Normal) && mesh.bounds.size.sqrMagnitude > 0,
                        "Invalid mesh " + path + " / " + mf.name);
                    var mr = mf.GetComponent<MeshRenderer>();
                    Check(mr && mr.sharedMaterial == mat, "Material " + path + " / " + mf.name);
                }
                if (prefab.name.StartsWith("Warehouse_L"))
                    Check(prefab.TryGetComponent<WarehouseStockVisual>(out var stock) && stock.Configured, "Cargo " + path);
            }
            var cat = AssetDatabase.LoadAssetAtPath<BuildingCatalog>(Root + "Data/Buildings/BuildingCatalog.asset");
            Check(cat && cat.Definitions.Count == 40, "Building catalog");
            if (cat)
            {
                foreach (var d in cat.Definitions)
                {
                    Check(d && d.icon && BuildingCatalog.IsValid(d), "Building definition or icon " + d);
                    if (!d) continue;
                    string key = d.name.Substring(3);
                    for (int level = 1; level <= 5; level++)
                    {
                        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Buildings + key + "_L" + level + ".prefab");
                        Check(model, key + " L" + level);
                        Check(d.MaxLevel==5 && d.ValidLevel(level), "Invalid level " + key + level);
                        var linked = level == 1 ? d.prefab : d.UpgradeFor(level)?.model;
                        Check(linked && linked == model, "Level reference " + key + " L" + level);
                        ++slots;
                    }
                    if (key == "Watchtower") for(int tier=3;tier<=5;tier++)Check(d.UpgradeFor(tier)?.HasTowerBranches == true, "Tower variations "+tier);
                }
            }
            foreach (string key in Enum.GetNames(typeof(WorkerRole))) Check(Resources.Load<GameObject>("SunvaleActors/Worker_" + key), key);
            foreach (string key in Enum.GetNames(typeof(WarriorKind))) Check(Resources.Load<GameObject>("SunvaleActors/Guard_" + key), key);
            foreach (string key in Enum.GetNames(typeof(EnemyKind))) Check(Resources.Load<GameObject>("SunvaleActors/Enemy_" + key), key);
            var nature = AssetDatabase.LoadAssetAtPath<NatureCatalog>(Root + "Data/Environment/NatureCatalog.asset");
            Check(nature && nature.definitions.Length == 9, "Nature catalog");
            if (nature) foreach (var n in nature.definitions) Check(n && n.prefab, "Nature " + n);
            Check(assets >= 295 && slots==200, "Missing prefabs or level links");
            foreach(string cue in new[]{"village","raid","rain","clash","flight","thunder","build","craft","step","rise","quest","lost","letter","spin","tick","tap","trade","alarm","fail"})
                Check(Resources.Load<AudioClip>("TownSound/"+cue),"Missing audio "+cue);
            Debug.Log($"[Sunvale] {assets} prefabs, {slots} active levels, {errors} errors.");
        }
    }
}

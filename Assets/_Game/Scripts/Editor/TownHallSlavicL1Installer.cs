using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CityBuilder.EditorTools
{
    // One-time asset installation. No runtime scripts, scene changes or save migrations.
    public static class TownHallSlavicL1Installer
    {
        const string Folder = "Assets/_Game/Art/Models/TownHall_L1/";
        const string Source = Folder + "ratusha.fbx";
        const string Definition = "Assets/_Game/Data/Buildings/BD_TownHall.asset";
        const string Legacy = "Assets/_Game/Prefabs/Buildings/PF_town_hall.prefab";
        const string Output = "Assets/_Game/Prefabs/Buildings/PF_TownHall_L1_Slavic.prefab";
        const string MaterialPath = "Assets/_Game/Art/Materials/M_TownHall_L1_Slavic.mat";
        static bool running;

        [InitializeOnLoadMethod]
        static void QueueInstall() => EditorApplication.delayCall += AutoInstall;

        static void AutoInstall()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            { EditorApplication.delayCall += AutoInstall; return; }
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (running || !def) return;
            string current = AssetDatabase.GetAssetPath(def.prefab);
            // Migrate an already installed L1 prefab without reimporting its model.
            // Preserve any individually installed future upgrade visuals on auto-install.
            if (current == Output)
            {
                try { AssignSharedModel(def, def.prefab, false); }
                catch (Exception ex) { Debug.LogError("Town hall upgrade visual migration failed: " + ex); }
                return;
            }
            // Never replace a subsequently installed custom base model automatically.
            if (current == Legacy && AssetDatabase.LoadAssetAtPath<GameObject>(Source)) Install();
        }

        [MenuItem("Tools/City Builder/Buildings/Install Slavic town hall L1-L5")]
        public static void Install()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            { Debug.LogWarning("Stop Play Mode and finish compilation before installing the town hall."); return; }
            running = true;
            GameObject root = null;
            ModelImporter importer = null;
            try
            {
                var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
                CheckDefinition(def);
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(Output);
                if (existing && BuildingModelFactory.TryBounds(existing.transform, existing.GetComponentsInChildren<Renderer>(true), out _))
                {
                    AssignSharedModel(def, existing, true);
                    return;
                }
                // FBX contains one static mesh and external texture maps.
                importer = AssetImporter.GetAtPath(Source) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("FBX model importer not found: " + Source);
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.addCollider = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.isReadable = true; // temporary CPU access for doorway orientation
                importer.SaveAndReimport();
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
                if (!source) throw new InvalidOperationException("Imported FBX has no GameObject.");
                var albedo = LoadTexture("TownHall_Albedo", TextureImporterType.Default, true);
                var ao = LoadTexture("TownHall_AO", TextureImporterType.Default, false);
                var normal = LoadTexture("TownHall_Normal", TextureImporterType.NormalMap, false);
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) throw new InvalidOperationException("URP Lit shader is missing.");
                var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                if (!material)
                {
                    material = new Material(shader) { name = "M_TownHall_L1_Slavic" };
                    AssetDatabase.CreateAsset(material, MaterialPath);
                }
                material.shader = shader;
                material.SetColor("_BaseColor", Color.white);
                material.SetTexture("_BaseMap", albedo);
                material.SetTexture("_MainTex", albedo);
                material.SetTexture("_BumpMap", normal);
                material.SetTexture("_OcclusionMap", ao);
                material.SetFloat("_BumpScale", .75f);
                material.SetFloat("_OcclusionStrength", .55f);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Smoothness", .15f);
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_OCCLUSIONMAP");
                EditorUtility.SetDirty(material);

                root = new GameObject("PF_TownHall_L1_Slavic");
                var oriented = new GameObject("EntranceAlignedModel");
                oriented.transform.SetParent(root.transform, false);
                var child = PrefabUtility.InstantiatePrefab(source, oriented.transform) as GameObject;
                if (!child) throw new InvalidOperationException("Could not instantiate imported FBX.");
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                if (!BuildingModelFactory.TryBounds(root.transform, renderers, out var before))
                    throw new InvalidOperationException("FBX has no visible mesh bounds.");
                var front = FindPorchDirection(root.transform, before);
                var expected = Quaternion.Euler(0, 90f * def.entranceQuarterTurns, 0) * Vector3.back;
                oriented.transform.localRotation = Quaternion.Euler(0, Vector3.SignedAngle(front, expected, Vector3.up), 0);
                foreach (var renderer in renderers)
                {
                    var mats = renderer.sharedMaterials;
                    if (mats.Length == 0) mats = new Material[1];
                    for (int i = 0; i < mats.Length; i++) mats[i] = material;
                    renderer.sharedMaterials = mats;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                }
                if (!BuildingModelFactory.TryBounds(root.transform, renderers, out var bounds) || bounds.size.y <= 0f)
                    throw new InvalidOperationException("Invalid aligned town hall geometry.");
                // Factory fits horizontally into 3x3 and aligns the minimum Y to terrain.
                var output = PrefabUtility.SaveAsPrefabAsset(root, Output, out bool ok);
                if (!ok || !output) throw new InvalidOperationException("Could not save town hall prefab.");
                Object.DestroyImmediate(root); root = null;
                importer = AssetImporter.GetAtPath(Source) as ModelImporter;
                if (importer != null) { importer.isReadable = false; importer.SaveAndReimport(); }
                output = AssetDatabase.LoadAssetAtPath<GameObject>(Output);
                if (!output) throw new InvalidOperationException("Generated prefab not found after import.");

                AssignSharedModel(def, output, true);
            }
            catch (Exception ex) { Debug.LogError("Town hall L1-L5 installation failed: " + ex); }
            finally
            {
                if (root) Object.DestroyImmediate(root);
                running = false;
            }
        }

        static void CheckDefinition(BuildingDefinition def)
        {
            if (!def || def.id != "town_hall" || def.BaseLevel != 1 || def.MaxLevel != 5 || def.footprint != new Vector2Int(3,3))
                throw new InvalidOperationException("Expected a 3x3 town hall with levels 1-5.");
            for (int level = 2; level <= 5; level++)
                if (def.UpgradeFor(level) == null)
                    throw new InvalidOperationException("Missing town hall upgrade for level " + level);
        }

        static void AssignSharedModel(BuildingDefinition def, GameObject model, bool force)
        {
            CheckDefinition(def);
            if (!model || AssetDatabase.GetAssetPath(model) != Output)
                throw new InvalidOperationException("Slavic town hall prefab is missing.");
            bool changed = def.prefab != model;
            for (int level = 2; level <= 5; level++)
            {
                var u = def.UpgradeFor(level);
                if (u.model != model && (force || !u.model || AssetDatabase.GetAssetPath(u.model) == Legacy)) changed = true;
            }
            if (!changed) return;
            Undo.RecordObject(def, "Share Slavic town hall visual across levels");
            def.prefab = model;
            for (int level = 2; level <= 5; level++)
            {
                var u = def.UpgradeFor(level);
                if (force || !u.model || AssetDatabase.GetAssetPath(u.model) == Legacy) u.model = model;
            }
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssets();
            Debug.Log("Slavic town hall visual assigned to levels 1-5 (existing custom upgrades preserved on automatic migration).", def);
        }

        static Texture2D LoadTexture(string name, TextureImporterType type, bool srgb)
        {
            string path = Folder + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing texture: " + path);
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.mipmapEnabled = true;
            importer.isReadable = false;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 512;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!texture) throw new InvalidOperationException("Could not import: " + path);
            return texture;
        }

        // The supplied model has a narrow projecting porch on the short horizontal axis.
        // Detect it in Unity coordinates after FBX axis conversion, not in source axes.
        static Vector3 FindPorchDirection(Transform root, Bounds bounds)
        {
            var points = new List<Vector3>();
            float limit = bounds.min.y + bounds.size.y * .18f;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                var matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in filter.sharedMesh.vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (p.y <= limit) points.Add(p);
                }
            }
            if (points.Count < 4) throw new InvalidOperationException("Could not detect the porch from the FBX ground vertices.");
            var ground = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) ground.Encapsulate(p);
            bool alongX = ground.size.x < ground.size.z;
            float Along(Vector3 p) => alongX ? p.x : p.z;
            float Across(Vector3 p) => alongX ? p.z : p.x;
            float lo = Along(ground.min), hi = Along(ground.max), band = (hi - lo) * .15f;
            float Span(bool positive)
            {
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                foreach (var p in points)
                {
                    if (positive ? Along(p) < hi - band : Along(p) > lo + band) continue;
                    min = Mathf.Min(min, Across(p)); max = Mathf.Max(max, Across(p));
                }
                return max - min;
            }
            float negative = Span(false), positive = Span(true);
            if (float.IsInfinity(negative) || float.IsInfinity(positive) || Mathf.Abs(positive-negative)<.05f*Mathf.Max(positive,negative))
                throw new InvalidOperationException("Porch direction is ambiguous; check the imported mesh orientation.");
            return (alongX ? Vector3.right : Vector3.forward) * (positive < negative ? 1f : -1f);
        }

        [MenuItem("Tools/City Builder/Buildings/Validate Slavic town hall L1-L5")]
        static void Validate()
        {
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!def || def.BaseLevel != 1 || def.MaxLevel != 5 || !mat || AssetDatabase.GetAssetPath(def.prefab) != Output || !BuildingCatalog.IsValid(def) ||
                !BuildingModelFactory.TryBounds(def.prefab.transform, def.prefab.GetComponentsInChildren<Renderer>(true), out var bounds) ||
                !mat.GetTexture("_BaseMap") || !mat.GetTexture("_BumpMap") || !mat.GetTexture("_OcclusionMap"))
            { Debug.LogError("Slavic town hall L1-L5 validation failed. Run the installer and inspect the Console."); return; }
            for(int level = 2; level <= def.MaxLevel; level++)
                if (def.UpgradeFor(level) == null || def.UpgradeFor(level).model != def.prefab)
                { Debug.LogError("Shared Slavic visual not assigned to town hall level " + level); return; }
            Debug.Log("Slavic town hall L1-L5 validated. Model bounds: " + bounds.size + "; footprint: " + def.footprint, def);
        }
    }
}

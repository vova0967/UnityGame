using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CityBuilder.EditorTools
{
    // Generates native Unity assets from the exact V2 source geometry. No external importer required.
    public static class MedievalTownHallV2Installer
    {
        const string Folder = "Assets/_Game/Art/Models/TownHall_Medieval_V2/";
        const string Definition = "Assets/_Game/Data/Buildings/BD_TownHall.asset";
        const string Legacy = "Assets/_Game/Prefabs/Buildings/PF_town_hall.prefab";
        const string Slavic = "Assets/_Game/Prefabs/Buildings/PF_TownHall_L1_Slavic.prefab";
        const string MaterialPath = Folder + "M_TownHall_Medieval_V2.mat";
        const string Menu = "Tools/City Builder/Buildings/";
        static readonly int[] Counts = { 1492, 1599, 3120, 4038, 4548 };
        static bool running;
        static string Name(int level) => "TownHall_L" + level.ToString("D2", CultureInfo.InvariantCulture);
        static string PrefabPath(int level) => "Assets/_Game/Prefabs/Buildings/PF_Medieval_V2_" + Name(level) + ".prefab";
        static string MeshPath(int level) => Folder + Name(level) + ".asset";
        static string SourcePath(int level) => Folder + Name(level) + ".obj.txt";

        [InitializeOnLoadMethod]
        static void Queue() => EditorApplication.delayCall += AutoInstall;
        static void AutoInstall()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            { EditorApplication.delayCall += AutoInstall; return; }
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def || !AssetDatabase.LoadAssetAtPath<TextAsset>(SourcePath(1))) return;
            string current = AssetDatabase.GetAssetPath(def.prefab);
            // Never replace a later custom model on domain reload.
            if (current == Legacy || current == Slavic || !def.prefab) Install();
        }

        [MenuItem(Menu + "Install Medieval town hall V2 L1-L5")]
        public static void Install()
        {
            if (running || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            { Debug.LogWarning("Finish importing and compiling, and stop Play Mode before installing the town hall."); return; }
            running = true;
            var pending = new Mesh[5];
            try
            {
                var def = GetDefinition();
                // Parse and validate all five sources before changing existing assets.
                for (int level = 1; level <= 5; level++) pending[level - 1] = ReadMesh(level);
                var material = InstallMaterial();
                var prefabs = new GameObject[5];
                for (int level = 1; level <= 5; level++)
                {
                    var data = pending[level - 1];
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(level));
                    if (mesh)
                    {
                        EditorUtility.CopySerialized(data, mesh);
                        EditorUtility.SetDirty(mesh);
                    }
                    else
                    {
                        AssetDatabase.CreateAsset(data, MeshPath(level));
                        mesh = data;
                        pending[level - 1] = null;
                    }
                    prefabs[level - 1] = MakePrefab(level, mesh, material, def.entranceQuarterTurns);
                    ValidatePrefab(prefabs[level - 1], level, material, def.entranceQuarterTurns);
                }
                AssetDatabase.SaveAssets();
                Undo.RecordObject(def, "Install Medieval town hall V2 L1-L5");
                // ONLY visual references are changed; no stat, cost, rotation, or save fields.
                def.prefab = prefabs[0];
                for (int level = 2; level <= 5; level++) def.UpgradeFor(level).model = prefabs[level - 1];
                EditorUtility.SetDirty(def);
                AssetDatabase.SaveAssets();
                ValidateAssignment();
            }
            catch (Exception ex) { Debug.LogError("Medieval town hall V2 installation failed: " + ex); }
            finally
            {
                foreach (var mesh in pending) if (mesh && !EditorUtility.IsPersistent(mesh)) Object.DestroyImmediate(mesh);
                running = false;
            }
        }

        static BuildingDefinition GetDefinition()
        {
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def || def.id != "town_hall" || def.BaseLevel != 1 || def.MaxLevel != 5 || def.footprint != new Vector2Int(3, 3))
                throw new InvalidOperationException("Expected the existing 3x3 town hall with levels 1-5.");
            for (int level = 2; level <= 5; level++)
                if (def.UpgradeFor(level) == null) throw new InvalidOperationException("Missing upgrade " + level);
            return def;
        }

        static float Number(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        static Mesh ReadMesh(int level)
        {
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(SourcePath(level));
            if (!source) throw new InvalidOperationException("Missing V2 geometry: " + SourcePath(level));
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            using (var reader = new StringReader(source.text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var s = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (s.Length == 0) continue;
                    // Convert the right-handed OBJ convention to Unity: reflect X, retain Y up / -Z entrance.
                    // Reverse triangle order under reflection to preserve outward normals.
                    if (s[0] == "v") vertices.Add(new Vector3(-Number(s[1]), Number(s[2]), Number(s[3])));
                    else if (s[0] == "vn") normals.Add(new Vector3(-Number(s[1]), Number(s[2]), Number(s[3])).normalized);
                    else if (s[0] == "vt") uv.Add(new Vector2(Number(s[1]), Number(s[2])));
                    else if (s[0] == "f")
                    {
                        if (s.Length != 4) throw new InvalidDataException("Expected triangulated V2 source.");
                        int a = Corner(s[1]), b = Corner(s[2]), c = Corner(s[3]);
                        indices.Add(a); indices.Add(c); indices.Add(b);
                    }
                }
            }
            if (vertices.Count == 0 || vertices.Count > 65535 || vertices.Count != normals.Count || vertices.Count != uv.Count || indices.Count != Counts[level - 1] * 3 || indices.Count > 15000)
                throw new InvalidDataException("Unexpected V2 mesh size for level " + level);
            for (int i = 0; i < indices.Count; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= vertices.Count || b >= vertices.Count || c >= vertices.Count)
                    throw new InvalidDataException("Invalid face index.");
                Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (cross.sqrMagnitude < 1e-14f || Vector3.Dot(cross, normals[a] + normals[b] + normals[c]) <= 0f)
                    throw new InvalidDataException("Invalid triangle winding or degenerate face.");
            }
            var mesh = new Mesh { name = Name(level), indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0, true);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            if (bounds.size.x > 3.001f || bounds.size.z > 3.001f || bounds.size.y <= 0f || Mathf.Abs(bounds.min.y) > .001f || Mathf.Abs(bounds.center.x) > .001f || Mathf.Abs(bounds.center.z) > .001f)
            { Object.DestroyImmediate(mesh); throw new InvalidDataException("Invalid V2 footprint/pivot for level " + level); }
            return mesh;
        }
        static int Corner(string s)
        {
            var fields = s.Split('/');
            if (fields.Length != 3 || fields[0] != fields[1] || fields[0] != fields[2])
                throw new InvalidDataException("Expected aligned V2 OBJ position/UV/normal indices.");
            return int.Parse(fields[0], CultureInfo.InvariantCulture) - 1;
        }

        static Material InstallMaterial()
        {
            string path = Folder + "TownHall_Atlas.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing V2 atlas.");
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.isReadable = false;
            importer.maxTextureSize = 1024;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!texture || !shader) throw new InvalidOperationException("Atlas or URP Lit shader missing.");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!mat)
            {
                mat = new Material(shader) { name = "M_TownHall_Medieval_V2" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", texture);
            mat.SetTextureScale("_BaseMap", Vector2.one);
            mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", .14f);
            mat.SetFloat("_Cull", 2f);
            mat.DisableKeyword("_NORMALMAP");
            mat.DisableKeyword("_OCCLUSIONMAP");
            mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject MakePrefab(int level, Mesh mesh, Material material, int entranceTurns)
        {
            var root = new GameObject("PF_Medieval_V2_" + Name(level));
            try
            {
                var visual = new GameObject("Model");
                visual.transform.SetParent(root.transform, false);
                // The building factory resets prefab-root rotation; align only the child.
                visual.transform.localRotation = Quaternion.Euler(0, 90f * entranceTurns, 0);
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(level), out bool ok);
                if (!ok || !saved) throw new InvalidOperationException("Could not save level " + level);
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void ValidatePrefab(GameObject prefab, int level, Material material, int entranceTurns)
        {
            if (!prefab || AssetDatabase.GetAssetPath(prefab) != PrefabPath(level)) throw new InvalidOperationException("Incorrect prefab L" + level);
            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            if (filters.Length != 1 || renderers.Length != 1 || !filters[0].sharedMesh || renderers[0].sharedMaterial != material)
                throw new InvalidOperationException("Mesh/material count mismatch L" + level);
            var mesh = filters[0].sharedMesh;
            if (mesh.subMeshCount != 1 || mesh.GetIndexCount(0) != (uint)(Counts[level - 1] * 3) || AssetDatabase.GetAssetPath(mesh) != MeshPath(level))
                throw new InvalidOperationException("Triangle count or mesh link mismatch L" + level);
            if (Quaternion.Angle(filters[0].transform.localRotation, Quaternion.Euler(0, 90f * entranceTurns, 0)) > .01f)
                throw new InvalidOperationException("Entrance alignment mismatch L" + level);
            if (!BuildingModelFactory.TryBounds(prefab.transform, prefab.GetComponentsInChildren<Renderer>(true), out var b) || b.size.x > 3.001f || b.size.z > 3.001f || Mathf.Abs(b.min.y) > .001f)
                throw new InvalidOperationException("Prefab bounds mismatch L" + level);
        }

        [MenuItem(Menu + "Validate Medieval town hall V2 L1-L5")]
        public static void ValidateAssignment()
        {
            try
            {
                var def = GetDefinition();
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                if (!mat || !mat.GetTexture("_BaseMap") || !BuildingCatalog.IsValid(def)) throw new InvalidOperationException("Town hall definition/material invalid.");
                for (int level = 1; level <= 5; level++)
                    ValidatePrefab(level == 1 ? def.prefab : def.UpgradeFor(level).model, level, mat, def.entranceQuarterTurns);
                Debug.Log("Medieval V2: all five distinct town hall prefabs assigned; triangle counts 1492/1599/3120/4038/4548. Shared atlas, 3x3 footprint, gameplay settings unchanged.", def);
            }
            catch (Exception ex) { Debug.LogError("Medieval town hall V2 validation failed: " + ex); }
        }
    }
}

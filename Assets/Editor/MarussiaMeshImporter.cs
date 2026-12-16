using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

// Editor-only. The player loads native meshes and materials, never the source archive.
// The interchange stream contains frame-space batches with independent UV seams and
// split normals. One child per mechanical socket keeps moving pieces independent.
[ScriptedImporter(1, "m81")]
public sealed class MarussiaMeshImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        Shader shader = Shader.Find("HDRP/Lit");
        if (!shader) throw new InvalidDataException("Marussia M81 requires HDRP/Lit.");
        using (var file = File.OpenRead(context.assetPath))
        using (var gzip = new GZipStream(file, CompressionMode.Decompress))
        using (var input = new BinaryReader(new BufferedStream(gzip)))
        {
            if (input.ReadUInt32() != 0x3031384d) throw new InvalidDataException("Unknown M81 revision");
            var textures = new Dictionary<string, Texture2D>();
            int count = input.ReadInt32();
            for (int i = 0; i < count; ++i)
            {
                string key = input.ReadString();
                bool data = key.EndsWith("_Normal") || key.EndsWith("_Mask");
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, data)
                {
                    name = key, anisoLevel = 4, filterMode = FilterMode.Trilinear
                };
                if (!tex.LoadImage(input.ReadBytes(input.ReadInt32()), true))
                    throw new InvalidDataException("Bad texture: " + key);
                textures.Add(key, tex);
                context.AddObjectToAsset("map-" + key, tex);
            }
            var materials = new Dictionary<string, Material>();
            count = input.ReadInt32();
            for (int i = 0; i < count; ++i)
            {
                string key = input.ReadString();
                string surface = input.ReadString();
                var mat = new Material(shader) {name = key, enableInstancing = true};
                Vector3 rgb = ReadVector(input);
                mat.SetColor("_BaseColor", new Color(rgb.x, rgb.y, rgb.z));
                mat.SetFloat("_Metallic", input.ReadSingle());
                mat.SetFloat("_Smoothness", input.ReadSingle());
                if (surface == "Print") mat.SetTexture("_BaseColorMap", textures["Print"]);
                if (textures.TryGetValue(surface + "_Base", out var albedo))
                {
                    mat.SetTexture("_BaseColorMap", albedo);
                    mat.SetTexture("_MaskMap", textures[surface + "_Mask"]);
                    mat.SetTexture("_NormalMap", textures[surface + "_Normal"]);
                    mat.SetFloat("_MetallicRemapMax", mat.GetFloat("_Metallic"));
                    mat.SetFloat("_NormalMapSpace", 0);
                    mat.EnableKeyword("_NORMALMAP");
                    mat.EnableKeyword("_MASKMAP");
                }
                if (surface == "Enamel")
                {
                    mat.SetFloat("_CoatMask", .4f);
                    mat.EnableKeyword("_MATERIAL_FEATURE_CLEAR_COAT");
                }
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                materials.Add(key, mat);
                context.AddObjectToAsset("surface-" + key, mat);
            }
            var root = new GameObject("Marussia81");
            count = input.ReadInt32();
            for (int i = 0; i < count; ++i)
            {
                string id = input.ReadString();
                var child = new GameObject(id);
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = ReadVector(input);
                int n = input.ReadInt32();
                var v = new Vector3[n];
                var normal = new Vector3[n];
                var uv = new Vector2[n];
                for (int j = 0; j < n; ++j)
                {
                    v[j] = ReadVector(input);
                    normal[j] = ReadVector(input);
                    uv[j] = new Vector2(input.ReadSingle(), input.ReadSingle());
                }
                var mesh = new Mesh { name = id, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = v;
                mesh.normals = normal;
                mesh.uv = uv;
                int groups = input.ReadInt32();
                mesh.subMeshCount = groups;
                var slots = new Material[groups];
                for (int j = 0; j < groups; ++j)
                {
                    slots[j] = materials[input.ReadString()];
                    var indices = new int[input.ReadInt32()];
                    for (int k = 0; k < indices.Length; ++k) indices[k] = input.ReadInt32();
                    mesh.SetTriangles(indices, j, false);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                context.AddObjectToAsset("mesh-" + id, mesh);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>().sharedMaterials = slots;
            }
            context.AddObjectToAsset("assembly", root);
            context.SetMainObject(root);
        }
    }

    private static Vector3 ReadVector(BinaryReader input) =>
        new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
}

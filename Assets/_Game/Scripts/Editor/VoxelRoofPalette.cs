using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    // Shared, authored roof palette: no runtime material copies, no extra renderers.
    public static class VoxelRoofPalette
    {
        const string Base = "Assets/_Game/Art/VoxelBuildings/";
        const string Folder = Base + "RoofPalette/";
        const string Menu = "Tools/City Builder/Buildings/Roof palette/";
        static readonly string[] Colors = {"Terracotta", "Copper", "Forest", "Slate", "Umber"};
        static readonly string[] Types = {"TownHall", "House", "WorkerHut", "Farm", "GrainField", "Lumberjack", "Stonecutter", "Forester"};
        static readonly int[] Offsets = {0, 3, 4, 2, 0, 2, 1, 2};

        static int Index(string modelName)
        {
            if (string.IsNullOrEmpty(modelName)) return -1;
            if (modelName.StartsWith("PF_", StringComparison.Ordinal)) modelName = modelName.Substring(3);
            int sep = modelName.IndexOf("_Voxel_", StringComparison.Ordinal);
            if (sep < 0) return -1;
            int type = Array.IndexOf(Types, modelName.Substring(0, sep));
            string suffix = modelName.Substring(sep + 7);
            if (type < 0 || suffix.Length != 3 || suffix[0] != (type == 2 || Types[type] == "Forester" ? 'V' : 'L') ||
                !int.TryParse(suffix.Substring(1), out int level) || level < 1 || level > 5) return -1;
            return (Offsets[type] + level - 1) % Colors.Length;
        }
        static string TexturePath(int index) => index == 0 ? Base + "TownHall/RebuildTextures/Roof.png" : Folder + "Roof_" + Colors[index] + ".png";
        public static bool IsPaletteTexture(Texture texture)
        {
            if (!texture) return false;
            string path = AssetDatabase.GetAssetPath(texture);
            for(int i=0;i<Colors.Length;i++) if (path == TexturePath(i)) return true;
            return false;
        }
        public static bool Matches(string modelName, Texture texture)
        {
            int i = Index(modelName);
            return i >= 0 && texture && AssetDatabase.GetAssetPath(texture) == TexturePath(i);
        }
        public static Material ForModel(string modelName, Material original)
        {
            int index = Index(modelName);
            if(index < 0 || index == 0) return original;
            if(!original || !original.HasProperty("_BaseMap")) throw new InvalidOperationException("Missing original URP roof material for " + modelName);
            string texturePath = TexturePath(index);
            var importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing roof palette texture: " + texturePath);
            if (importer.wrapMode != TextureWrapMode.Repeat || importer.filterMode != FilterMode.Point || !importer.mipmapEnabled || !importer.sRGBTexture)
            {
                importer.wrapMode = TextureWrapMode.Repeat; importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = true; importer.sRGBTexture = true; importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (!tex) throw new InvalidOperationException("Missing texture: " + texturePath);
            string path = Folder + "M_Voxel_Roof_" + Colors[index] + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(original); AssetDatabase.CreateAsset(mat,path); }
            else { mat.shader = original.shader; mat.CopyPropertiesFromMaterial(original); }
            mat.name = "M_Voxel_Roof_" + Colors[index];
            mat.SetTexture("_BaseMap",tex); mat.SetColor("_BaseColor",Color.white); mat.SetFloat("_Smoothness",.06f);
            mat.enableInstancing = true; EditorUtility.SetDirty(mat);
            return mat;
        }
        [MenuItem(Menu+"Apply to generated prefabs")]
        static void Apply() => Recolor(false);
        [MenuItem(Menu+"Restore original roof color")]
        static void Restore() => Recolor(true);
        static void Recolor(bool restore)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            { Debug.LogWarning("Stop Play Mode and finish importing before recoloring roofs."); return; }
            if(!EditorUtility.DisplayDialog("WildTown roof palette", restore ? "Restore the original roof color on generated voxel prefabs?" : "Apply the five-color roof palette to generated voxel prefabs? Custom prefabs and geometry are not changed.", "OK", "Cancel"))return;
            int changed=0,skipped=0;
            foreach(var guid in AssetDatabase.FindAssets("t:Prefab",new[]{Base.TrimEnd('/')}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                string name=Path.GetFileNameWithoutExtension(path);
                if(!name.StartsWith("PF_",StringComparison.Ordinal) || Index(name)<0 || !path.Contains("/Generated/")) continue;
                string type=name.Substring(3,name.IndexOf("_Voxel_",StringComparison.Ordinal)-3);
                string expectedFolder=Base+(type=="Farm"||type=="GrainField"?"Fields":type)+"/Generated/";
                if(path!=expectedFolder+name+".prefab") continue;
                var original=AssetDatabase.LoadAssetAtPath<Material>(expectedFolder+(type=="Farm"||type=="GrainField"?"M_Field_Roof.mat":"M_Voxel_Roof.mat"));
                if(!original){skipped++;continue;}
                GameObject root=null;
                try
                {
                    var next=restore?original:ForModel(name,original);
                    root=PrefabUtility.LoadPrefabContents(path);
                    bool dirty=false;
                    foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if(r.gameObject.name!="Roof" || !r.sharedMaterial || !IsPaletteTexture(r.sharedMaterial.GetTexture("_BaseMap")))continue;
                        if(r.sharedMaterial==next)continue;
                        r.sharedMaterial=next;dirty=true;
                    }
                    if(dirty){PrefabUtility.SaveAsPrefabAsset(root,path,out bool success);if(!success)throw new IOException("Cannot save "+path);changed++;}
                }
                catch(Exception e){skipped++;Debug.LogError("Roof palette: "+path+"\n"+e);}
                finally{if(root)PrefabUtility.UnloadPrefabContents(root);}
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Voxel roof palette: "+changed+" prefabs updated; "+skipped+" skipped/errors.");
        }
    }
}

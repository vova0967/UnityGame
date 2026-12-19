using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CityBuilder.EditorTools
{
    // Offline authored voxel surfaces. Only editor code; no runtime mesh generation.
    public static class VoxelBarracksInstaller
    {
        const string Base = "Assets/_Game/Art/VoxelBuildings/";
        const string Source = Base + "Barracks/";
        const string Generated = Source + "Generated/";
        const string Definition = "Assets/_Game/Data/Buildings/BD_Barracks.asset";
        const string Menu = "Tools/City Builder/Buildings/Voxel barracks/";
        const string Backup = Source + "PreviousModels.json";
        static readonly string[] Names = { "Planks", "Timber", "Masonry", "Plaster", "Roof", "Glass", "Gold", "Banner", "Iron", "Stone", "Dirt", "Leaves", "Flowers", "Moss" };
        static readonly int[] Counts = { 9464, 10556, 11436, 12244, 13834 };
        static readonly int[] GroupCounts = { 12, 12, 12, 12, 18 };
        const string GeometryRevision = "7D9g-barracks-L5-reference";
        const string L5Generated = Generated + "ReferenceL5/";
        const string L5Textures = Source + "ReferenceL5/";
        const string L5Backup = Source + "PreviousReferenceL5.txt";
        static readonly string[] L5Names = { "Dirt", "Grass", "Leaves", "Moss", "Flowers", "Masonry", "TrimStone", "Stone", "LightWood", "Timber", "Roof", "DarkWood", "Plaster", "Glass", "Planks", "Gold", "Banner", "Iron" };
        const string RevisionFile = Generated + "GeometryRevision.txt";
        static bool busy;

        // No automatic regeneration: the new reference is L5 only.
        [MenuItem(Menu+"Refresh installed geometry (7D9g - L5 only)")]
        public static void RefreshGeometry() => RunL5(false);
        [MenuItem(Menu+"Generate L5 reference (preview only)")]
        public static void GenerateL5() => RunL5(false);
        [MenuItem(Menu+"Install L5 reference")]
        public static void InstallL5() => RunL5(true);
        [MenuItem(Menu+"Validate L5 reference")]
        public static void ValidateL5()
        {
            try
            {
                var def = GetDefinition();
                var data = ReadL5();
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(5));
                Check(prefab != null, "Generate L5 reference first.");
                var rr = prefab.GetComponentsInChildren<MeshRenderer>(true);
                Check(rr.Length == data.groups.Length, "L5 renderer count mismatch");
                int faces = 0;
                foreach (var r in rr)
                {
                    var g = Array.Find(data.groups, x => x.name == r.gameObject.name);
                    var filter = r.GetComponent<MeshFilter>();
                    Check(g != null && filter != null && filter.sharedMesh != null && r.sharedMaterial != null, "Missing L5 mesh or material: " + r.name);
                    var mesh = filter.sharedMesh;
                    var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var tri = mesh.triangles;
                    Check(v.Length * 3 == g.vertices.Length && n.Length == v.Length && uv.Length == v.Length && tri.Length == g.triangles.Length, "Stale L5 mesh " + g.name);
                    for(int i=0;i<v.Length;i++)
                    {
                        Check((v[i]-new Vector3(g.vertices[3*i],g.vertices[3*i+1],g.vertices[3*i+2])).sqrMagnitude<1e-10f,"Stale L5 vertex " + g.name);
                        Check((n[i]-new Vector3(g.normals[3*i],g.normals[3*i+1],g.normals[3*i+2])).sqrMagnitude<1e-10f,"Stale L5 normal " + g.name);
                        Check((uv[i]-new Vector2(g.uv[2*i],g.uv[2*i+1])).sqrMagnitude<1e-10f,"Stale L5 UV " + g.name);
                    }
                    for(int i=0;i<tri.Length;i++)Check(tri[i]==g.triangles[i],"Stale L5 index " + g.name);
                    var texture = r.sharedMaterial.GetTexture("_BaseMap");
                    Check(texture != null && texture.wrapMode == TextureWrapMode.Repeat, "Invalid L5 texture " + g.name);
                    faces += tri.Length / 3;
                }
                Check(faces == Counts[4], "Unexpected L5 triangle count");
                Check(BuildingModelFactory.TryBounds(prefab.transform,rr,out var bounds) && Mathf.Abs(bounds.size.x-2.8f)<.01f && Mathf.Abs(bounds.size.z-2.8f)<.01f && Mathf.Abs(bounds.min.y)<.001f, "Invalid L5 bounds");
                Debug.Log("Voxel barracks L5 reference validated: " + faces + " triangles, " + rr.Length + " renderers; assigned=" + (Current(def,5)==prefab), prefab);
            }
            catch(Exception e){Debug.LogError("L5 reference validation failed: "+e);}
        }
        static ModelData ReadL5()
        {
            var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"Barracks_L05.json");
            Check(asset!=null,"Missing L5 reference geometry");
            var data=JsonUtility.FromJson<ModelData>(asset.text); ValidateSource(data,5); return data;
        }
        static void EnsureL5Folder()
        {
            if(!AssetDatabase.IsValidFolder(Generated.TrimEnd('/'))) AssetDatabase.CreateFolder(Source.TrimEnd('/'),"Generated");
            if(!AssetDatabase.IsValidFolder(L5Generated.TrimEnd('/'))) AssetDatabase.CreateFolder(Generated.TrimEnd('/'),"ReferenceL5");
        }
        static Dictionary<string,Material> L5Materials(Shader shader)
        {
            EnsureL5Folder(); var mats=new Dictionary<string,Material>();
            foreach(string name in L5Names) mats.Add(name,GetMaterial(name,shader,true)); return mats;
        }
        static void RunL5(bool assign)
        {
            if(!Ready()){Debug.LogWarning("Stop Play Mode and finish importing before generating L5 reference.");return;}
            busy=true;
            try
            {
                var def=GetDefinition();
                if(assign)Check(def.UpgradeFor(5)!=null,"L5 gameplay upgrade missing. Generate preview first or enable gameplay upgrades separately.");
                var data=ReadL5();
                var shader=Shader.Find("Universal Render Pipeline/Lit"); Check(shader!=null,"URP Lit shader missing.");
                var prefab=BuildPrefab(data,L5Materials(shader),def.entranceQuarterTurns);
                if(assign)
                {
                    var old=Current(def,5);
                    if(old!=prefab && !File.Exists(L5Backup))
                    {
                        string guid=old?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(old)):string.Empty;
                        Check(!old || !string.IsNullOrEmpty(guid),"Cannot back up current L5 model");
                        File.WriteAllText(L5Backup,guid); AssetDatabase.ImportAsset(L5Backup);
                    }
                    Undo.RecordObject(def,"Install barracks L5 reference");
                    def.UpgradeFor(5).model=prefab; EditorUtility.SetDirty(def);
                }
                AssetDatabase.SaveAssets();
                Selection.activeObject=prefab; EditorGUIUtility.PingObject(prefab);
                Debug.Log("Voxel barracks ["+GeometryRevision+"]: L5 created"+(assign?" and assigned.":"; gameplay assignment unchanged.")+" L1-L4 untouched.",prefab);
            }
            catch(Exception e){Debug.LogError("L5 reference generation failed: "+e);}
            finally{busy=false;}
        }
        [MenuItem(Menu+"Restore previous L5 reference assignment")]
        public static void RestoreL5()
        {
            if(!Ready())return;
            try
            {
                var def=GetDefinition(); Check(def.UpgradeFor(5)!=null && File.Exists(L5Backup),"No previous L5 assignment backup.");
                string guid=File.ReadAllText(L5Backup).Trim();
                GameObject previous=string.IsNullOrEmpty(guid)?null:AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                Check(string.IsNullOrEmpty(guid) || previous!=null,"Previous L5 prefab not found.");
                Undo.RecordObject(def,"Restore barracks L5 assignment"); def.UpgradeFor(5).model=previous;
                EditorUtility.SetDirty(def); AssetDatabase.SaveAssets();
            }
            catch(Exception e){Debug.LogError(e);}
        }

        [Serializable] sealed class ModelData { public int level; public GroupData[] groups; }
        [Serializable] sealed class GroupData { public string name; public float[] vertices, normals, uv; public int[] triangles; }
        [Serializable] sealed class ModelBackup { public string[] guids; }
        static string Name(int level) => "Barracks_Voxel_L" + level.ToString("D2");
        static string Prefab(int level) => (level==5?L5Generated:Generated) + "PF_" + Name(level) + ".prefab";

        static BuildingDefinition GetDefinition()
        {
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def || def.id != "barracks" || def.BaseLevel != 1 || (def.MaxLevel != 1 && def.MaxLevel != 5) || def.footprint != new Vector2Int(3,3))
                throw new InvalidOperationException("Expected barracks 3x3 with one or five levels.");
            // Preview generation must also work before gameplay upgrades are enabled.
            for (int l=2; l<=def.MaxLevel; l++) if (def.UpgradeFor(l) == null) throw new InvalidOperationException("Missing upgrade L" + l);
            return def;
        }
        static bool Ready() => !busy && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating;
        static void Check(bool ok, string error) { if (!ok) throw new InvalidOperationException(error); }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static void ValidateSource(ModelData data, int level)
        {
            Check(data != null && data.level == level && data.groups != null && data.groups.Length == GroupCounts[level-1], "Invalid source L" + level);
            var used = new HashSet<string>(); int faces = 0;
            foreach (var g in data.groups)
            {
                Check(g != null && Array.IndexOf(level==5?L5Names:Names, g.name)>=0 && used.Add(g.name), "Invalid material group L" + level);
                Check(g.vertices != null && g.normals != null && g.uv != null && g.triangles != null, "Missing mesh data " + g.name);
                int n = g.vertices.Length / 3;
                Check(n>0 && n<65536 && g.vertices.Length==3*n && g.normals.Length==3*n && g.uv.Length==2*n && g.triangles.Length%3==0, "Bad mesh arrays " + g.name);
                foreach (float f in g.vertices) Check(Finite(f), "Bad vertex");
                foreach (float f in g.normals) Check(Finite(f), "Bad normal");
                foreach (float f in g.uv) Check(Finite(f), "Bad UV");
                for (int i=0;i<g.triangles.Length;i++) Check(g.triangles[i]>=0 && g.triangles[i]<n, "Invalid triangle index");
                faces += g.triangles.Length/3;
            }
            Check(faces==Counts[level-1], "Unexpected triangle count L"+level);
        }
        static ModelData[] ReadAll()
        {
            var models = new ModelData[5];
            for(int i=0;i<5;i++)
            {
                var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"Barracks_L"+(i+1).ToString("D2")+".json");
                Check(asset!=null,"Missing voxel source L"+(i+1));
                models[i]=JsonUtility.FromJson<ModelData>(asset.text);
                ValidateSource(models[i],i+1);
            }
            foreach (string n in Names) Check(AssetDatabase.LoadAssetAtPath<Texture2D>(Base+"TownHall/RebuildTextures/"+n+".png")!=null, "Missing texture " + n);
            return models;
        }
        static Material GetMaterial(string name, Shader shader, bool referenceL5=false)
        {
            string texturePath=(referenceL5?L5Textures:Base+"TownHall/RebuildTextures/")+name+".png";
            var imp=AssetImporter.GetAtPath(texturePath) as TextureImporter;
            Check(imp!=null,"Texture importer missing: "+name);
            if(imp.wrapMode!=TextureWrapMode.Repeat || imp.filterMode!=FilterMode.Point || !imp.mipmapEnabled || !imp.sRGBTexture || imp.textureCompression!=TextureImporterCompression.Uncompressed || imp.isReadable)
            {
                imp.wrapMode=TextureWrapMode.Repeat; imp.filterMode=FilterMode.Point;
                imp.mipmapEnabled=true; imp.sRGBTexture=true; imp.isReadable=false;
                imp.textureCompression=TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            string path=(referenceL5?L5Generated:Generated)+"M_Voxel_"+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(shader); AssetDatabase.CreateAsset(mat,path);}
            mat.shader=shader; mat.name="M_Voxel_"+name;
            mat.SetColor("_BaseColor",!referenceL5 && name=="Roof"?new Color(.72f,.35f,.38f):Color.white); mat.SetTexture("_BaseMap",tex);
            mat.SetTextureScale("_BaseMap",Vector2.one); mat.SetTextureOffset("_BaseMap",Vector2.zero);
            mat.SetFloat("_Metallic",0f); mat.SetFloat("_Smoothness",name=="Glass"?0f:.06f);
            if(name=="Glass")
            {
                mat.SetTexture("_EmissionMap",tex); mat.SetColor("_EmissionColor",new Color(.28f,.22f,.13f));
                mat.EnableKeyword("_EMISSION"); mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            }
            else {mat.DisableKeyword("_EMISSION"); mat.SetColor("_EmissionColor",Color.black);}
            mat.enableInstancing=true; EditorUtility.SetDirty(mat);
            return mat;
        }
        static Mesh SaveMesh(GroupData g, int level)
        {
            int n=g.vertices.Length/3;
            var verts=new Vector3[n]; var norms=new Vector3[n]; var uv=new Vector2[n];
            for(int i=0;i<n;i++)
            {
                verts[i]=new Vector3(g.vertices[3*i],g.vertices[3*i+1],g.vertices[3*i+2]);
                norms[i]=new Vector3(g.normals[3*i],g.normals[3*i+1],g.normals[3*i+2]);
                uv[i]=new Vector2(g.uv[2*i],g.uv[2*i+1]);
            }
            string path=(level==5?L5Generated:Generated)+Name(level)+"_"+g.name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh=!mesh; if(fresh)mesh=new Mesh(); else mesh.Clear();
            mesh.name=Name(level)+"_"+g.name;
            mesh.vertices=verts; mesh.normals=norms; mesh.uv=uv; mesh.triangles=g.triangles;
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            if(fresh)AssetDatabase.CreateAsset(mesh,path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }
        static GameObject BuildPrefab(ModelData data, Dictionary<string,Material> materials, int entrance)
        {
            var root=new GameObject("PF_"+Name(data.level));
            try
            {
                var model=new GameObject("Model"); model.transform.SetParent(root.transform,false);
                model.transform.localRotation=Quaternion.Euler(0,90f*entrance,0);
                foreach(var group in data.groups)
                {
                    var child=new GameObject(group.name); child.transform.SetParent(model.transform,false);
                    child.AddComponent<MeshFilter>().sharedMesh=SaveMesh(group,data.level);
                    var r=child.AddComponent<MeshRenderer>(); r.sharedMaterial=materials[group.name];
                    r.shadowCastingMode=ShadowCastingMode.On; r.receiveShadows=true;
                }
                Check(BuildingModelFactory.TryBounds(root.transform,root.GetComponentsInChildren<Renderer>(true),out var bounds) && Mathf.Abs(bounds.size.x-2.8f)<.01f && Mathf.Abs(bounds.size.z-2.8f)<.01f && Mathf.Abs(bounds.min.y)<.001f,"Invalid footprint L"+data.level);
                // No colliders or gameplay scripts on the visual prefab: the grid owns occupancy.
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefab(data.level),out bool success);
                Check(success && prefab!=null,"Cannot save prefab L"+data.level);
                return prefab;
            }
            finally {Object.DestroyImmediate(root);}
        }
        static GameObject[] BuildAll(BuildingDefinition def)
        {
            var models=ReadAll();
            var shader=Shader.Find("Universal Render Pipeline/Lit"); Check(shader!=null,"URP Lit shader missing.");
            if(!AssetDatabase.IsValidFolder(Generated.TrimEnd('/'))) AssetDatabase.CreateFolder(Source.TrimEnd('/'),"Generated");
            var mats=new Dictionary<string,Material>();
            foreach(string name in Names)mats.Add(name,GetMaterial(name,shader));
            var prefabs=new GameObject[5];
            var l5mats=L5Materials(shader);
            for(int i=0;i<5;i++)prefabs[i]=BuildPrefab(models[i],i==4?l5mats:mats,def.entranceQuarterTurns);
            AssetDatabase.SaveAssets();
            File.WriteAllText(RevisionFile,GeometryRevision);
            AssetDatabase.ImportAsset(RevisionFile);
            return prefabs;
        }
        static GameObject Current(BuildingDefinition def,int level)=>level==1?def.prefab:def.UpgradeFor(level)?.model;
        static void Assign(BuildingDefinition def,GameObject[] prefabs)
        {
            Undo.RecordObject(def,"Change barracks visuals"); def.prefab=prefabs[0];
            for(int i=1;i<5;i++) if(def.UpgradeFor(i+1)!=null) def.UpgradeFor(i+1).model=prefabs[i];
            EditorUtility.SetDirty(def); AssetDatabase.SaveAssets();
        }
        static void SavePrevious(BuildingDefinition def,GameObject[] prefabs)
        {
            bool different=false;
            var b=new ModelBackup{guids=new string[5]};
            for(int i=0;i<5;i++)
            {
                var old=Current(def,i+1); different|=old!=prefabs[i];
                b.guids[i]=old?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(old)):string.Empty;
                Check(!old || !string.IsNullOrEmpty(b.guids[i]),"Cannot back up current model L"+(i+1));
            }
            if(!different || File.Exists(Backup))return;
            File.WriteAllText(Backup,JsonUtility.ToJson(b,true)); AssetDatabase.ImportAsset(Backup);
        }
        [MenuItem(Menu+"Generate L1-L5 (preview assets only)")]
        public static void Generate(){Run(false);}
        [MenuItem(Menu+"Install L1-L5")]
        public static void Install(){Run(true);}
        static void Run(bool assign)
        {
            if(!Ready()){Debug.LogWarning("Stop Play Mode and finish importing before generating voxel barracks.");return;}
            busy=true;
            try
            {
                var def=GetDefinition();var prefabs=BuildAll(def);
                if(assign){SavePrevious(def,prefabs); Assign(def,prefabs); if(def.MaxLevel==1) Debug.LogWarning("Barracks: only L1 assigned; L2-L5 are preview assets. Enable gameplay upgrades separately.");}
                Debug.Log("Voxel barracks ["+GeometryRevision+"]: L1-L5 created"+(assign?" and available gameplay levels assigned.":"; current game models unchanged."));
                Selection.activeObject=prefabs[0]; EditorGUIUtility.PingObject(prefabs[0]);
            }
            catch(Exception e){Debug.LogError("Voxel barracks ["+GeometryRevision+"] generation failed: "+e);}
            finally{busy=false;}
        }
        [MenuItem(Menu+"Enable gameplay upgrades L2-L5 (proposed balance)")]
        static void EnableUpgrades()
        {
            if(!Ready())return;
            try {
                var def=GetDefinition(); Check(def.MaxLevel==1,"Existing upgrades are not overwritten.");
                if(!EditorUtility.DisplayDialog("Barracks upgrades", "Add four upgrades with gold/wood/stone costs 100/50/40, 200/80/80, 350/120/150, 500/180/220; Town Hall L2-L5; 60/90/120/180 seconds. Capacity unchanged.", "Enable", "Cancel"))return;
                var p=BuildAll(def); SavePrevious(def,p);
                Undo.RecordObject(def,"Enable barracks upgrades");
                int[] gold={100,200,350,500}, wood={50,80,120,180}, stone={40,80,150,220}, seconds={60,90,120,180};
                def.upgrades=new BuildingUpgrade[4];
                for(int i=0;i<4;i++)def.upgrades[i]=new BuildingUpgrade{gold=gold[i],wood=wood[i],stone=stone[i],seconds=seconds[i],requiredTownHallLevel=i+2,model=p[i+1]};
                Assign(def,p);
            }catch(Exception e){Debug.LogError(e);}
        }
        [MenuItem(Menu+"Restore previous models")]
        public static void Restore()
        {
            if(!Ready())return;
            try
            {
                var def=GetDefinition(); Check(File.Exists(Backup),"No previous model backup.");
                var b=JsonUtility.FromJson<ModelBackup>(File.ReadAllText(Backup));
                Check(b!=null && b.guids!=null && b.guids.Length==5,"Invalid backup.");
                var prefabs=new GameObject[5];
                for(int i=0;i<5;i++)
                {
                    if(string.IsNullOrEmpty(b.guids[i]))continue;
                    prefabs[i]=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(b.guids[i]));
                    Check(prefabs[i]!=null,"Previous prefab not found L"+(i+1));
                }
                Check(prefabs[0]!=null,"Missing previous base prefab.");
                // A backup made at L1 has no higher-level visuals. Retain newly enabled upgrade models.
                for(int i=1;i<5;i++) if(string.IsNullOrEmpty(b.guids[i]) && def.UpgradeFor(i+1)!=null) prefabs[i]=Current(def,i+1);
                Assign(def,prefabs);
                Debug.Log("Previous barracks visuals restored. Voxel assets retained.");
            }
            catch(Exception e){Debug.LogError("Voxel barracks restore failed: "+e);}
        }
        [MenuItem(Menu+"Validate generated L1-L5")]
        public static void Validate()
        {
            try
            {
                var def=GetDefinition(); var models=ReadAll();
                for(int l=1;l<=5;l++)
                {
                    var p=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(l)); Check(p!=null,"Generate L"+l+" first.");
                    var renderers=p.GetComponentsInChildren<MeshRenderer>(true);
                    Check(renderers.Length==GroupCounts[l-1],"Invalid renderer count L"+l);
                    int count=0;
                    foreach(var r in renderers)
                    {
                        var mesh=r.GetComponent<MeshFilter>().sharedMesh; Check(mesh!=null && r.sharedMaterial!=null,"Missing mesh/material L"+l);
                        count+=(int)mesh.GetIndexCount(0)/3;
                        var source=Array.Find(models[l-1].groups,g=>g.name==r.gameObject.name);
                        Check(source!=null,"Unknown renderer "+r.gameObject.name);
                        var vertices=mesh.vertices; var indices=mesh.triangles; var normals=mesh.normals; var uv=mesh.uv;
                        Check(normals.Length==vertices.Length && uv.Length==vertices.Length,"Missing normals/UV L"+l);
                        Check(vertices.Length*3==source.vertices.Length && indices.Length==source.triangles.Length,"Stale generated mesh L"+l+": "+source.name+"; run Refresh installed geometry.");
                        for(int i=0;i<vertices.Length;i++)
                        {
                            var expected=new Vector3(source.vertices[3*i],source.vertices[3*i+1],source.vertices[3*i+2]);
                            Check((vertices[i]-expected).sqrMagnitude<1e-10f,"Stale vertex L"+l+": "+source.name);
                            var expectedNormal=new Vector3(source.normals[3*i],source.normals[3*i+1],source.normals[3*i+2]);
                            var expectedUv=new Vector2(source.uv[2*i],source.uv[2*i+1]);
                            Check((normals[i]-expectedNormal).sqrMagnitude<1e-9f && (uv[i]-expectedUv).sqrMagnitude<1e-10f,"Stale normals/UV L"+l+": "+source.name);
                        }
                        for(int i=0;i<indices.Length;i++) Check(indices[i]==source.triangles[i],"Stale mesh index L"+l+": "+source.name);
                        var tex=r.sharedMaterial.GetTexture("_BaseMap"); Check(tex!=null && tex.wrapMode==TextureWrapMode.Repeat,"Invalid texture L"+l);
                    }
                    Check(count==Counts[l-1],"Invalid triangle count L"+l);
                    Check(BuildingModelFactory.TryBounds(p.transform,renderers,out var b) && Mathf.Abs(b.size.x-2.8f)<.01f && Mathf.Abs(b.size.z-2.8f)<.01f && Mathf.Abs(b.min.y)<.001f,"Invalid bounds L"+l);
                    Debug.Log("Voxel L"+l+": "+count+" triangles, "+renderers.Length+" renderers; assigned="+(Current(def,l)==p),p);
                }
            }
            catch(Exception e){Debug.LogError("Voxel barracks validation failed: "+e);}
        }
    }
}

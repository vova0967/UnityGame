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
    public static class VoxelWorkerHutInstaller
    {
        const string Base = "Assets/_Game/Art/VoxelBuildings/";
        const string Source = Base + "WorkerHut/";
        const string Generated = Source + "Generated/";
        const string Definition = "Assets/_Game/Data/Buildings/BD_WorkerHut.asset";
        const string Menu = "Tools/City Builder/Buildings/Voxel worker hut/";
        const string Backup = Source + "PreviousModels.json";
        static readonly string[] Names = { "Planks", "Timber", "Masonry", "Plaster", "Roof", "Glass", "Gold", "Banner", "Leaves", "Iron", "Stone", "Moss", "Dirt" };
        static readonly int[] Counts = { 3032, 3302, 3494, 3522, 3720 };
        static readonly int[] GroupCounts = { 11, 12, 13, 12, 12 };
        const string GeometryRevision = "7D3B-wide-workshop";
        const string RevisionFile = Generated + "GeometryRevision.txt";
        static bool busy;

        // The JSON files are authoring sources, not runtime meshes. On an update,
        // refresh the existing generated assets in place without touching custom assignments.
        [InitializeOnLoadMethod]
        static void QueueGeometryRefresh() => EditorApplication.delayCall += RefreshExistingIfNeeded;
        static void RefreshExistingIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RefreshExistingIfNeeded;
                return;
            }
            if (busy || !AssetDatabase.IsValidFolder(Generated.TrimEnd('/'))) return;
            if (!File.Exists(Prefab(1))) return;
            if (File.Exists(RevisionFile) && File.ReadAllText(RevisionFile).Trim() == GeometryRevision) return;
            Run(false);
        }
        [MenuItem(Menu+"Refresh installed geometry (7D3B)")]
        public static void RefreshGeometry() => Run(false);


        [Serializable] sealed class ModelData { public int level; public GroupData[] groups; }
        [Serializable] sealed class GroupData { public string name; public float[] vertices, normals, uv; public int[] triangles; }
        [Serializable] sealed class ModelBackup { public string[] guids; }
        static string Name(int level) => "WorkerHut_Voxel_V" + level.ToString("D2");
        static string Prefab(int level) => Generated + "PF_" + Name(level) + ".prefab";

        static BuildingDefinition GetDefinition()
        {
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def || def.id != "worker_hut" || def.BaseLevel != 1 || def.MaxLevel != 1 || def.footprint != new Vector2Int(2,2))
                throw new InvalidOperationException("Expected worker_hut 2x2 with one gameplay level.");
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
                Check(g != null && Array.IndexOf(Names, g.name)>=0 && used.Add(g.name), "Invalid material group L" + level);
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
                var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"WorkerHut_V"+(i+1).ToString("D2")+".json");
                Check(asset!=null,"Missing voxel source L"+(i+1));
                models[i]=JsonUtility.FromJson<ModelData>(asset.text);
                ValidateSource(models[i],i+1);
            }
            foreach (string n in Names) Check(AssetDatabase.LoadAssetAtPath<Texture2D>(Base+"TownHall/RebuildTextures/"+n+".png")!=null, "Missing texture " + n);
            return models;
        }
        static Material GetMaterial(string name, Shader shader)
        {
            string texturePath=Base+"TownHall/RebuildTextures/"+name+".png";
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
            string path=Generated+"M_Voxel_"+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(shader); AssetDatabase.CreateAsset(mat,path);}
            mat.shader=shader; mat.name="M_Voxel_"+name;
            mat.SetColor("_BaseColor",Color.white); mat.SetTexture("_BaseMap",tex);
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
            string path=Generated+Name(level)+"_"+g.name+".asset";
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
                    var r=child.AddComponent<MeshRenderer>(); r.sharedMaterial=group.name=="Roof"?VoxelRoofPalette.ForModel(Name(data.level),materials[group.name]):materials[group.name];
                    r.shadowCastingMode=ShadowCastingMode.On; r.receiveShadows=true;
                }
                Check(BuildingModelFactory.TryBounds(root.transform,root.GetComponentsInChildren<Renderer>(true),out var bounds) && Mathf.Abs(bounds.size.x-1.86f)<.01f && Mathf.Abs(bounds.size.z-1.86f)<.01f && Mathf.Abs(bounds.min.y)<.001f,"Invalid footprint L"+data.level);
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
            for(int i=0;i<5;i++)prefabs[i]=BuildPrefab(models[i],mats,def.entranceQuarterTurns);
            AssetDatabase.SaveAssets();
            File.WriteAllText(RevisionFile,GeometryRevision);
            AssetDatabase.ImportAsset(RevisionFile);
            return prefabs;
        }
        static void Assign(BuildingDefinition def, GameObject prefab)
        {
            Check(prefab!=null,"Missing worker hut prefab.");
            Undo.RecordObject(def,"Change worker hut visuals"); def.prefab=prefab;
            EditorUtility.SetDirty(def); AssetDatabase.SaveAssets();
        }
        static void SavePrevious(BuildingDefinition def, GameObject[] prefabs)
        {
            // Preserve original model on first installation. Switching V1-V5 cannot overwrite it.
            if(File.Exists(Backup) || Array.IndexOf(prefabs,def.prefab)>=0)return;
            Check(def.prefab!=null,"Original worker hut prefab missing.");
            var guid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(def.prefab));
            Check(!string.IsNullOrEmpty(guid),"Cannot back up current worker hut prefab.");
            File.WriteAllText(Backup,JsonUtility.ToJson(new ModelBackup{guids=new[]{guid}},true));
            AssetDatabase.ImportAsset(Backup);
        }
        [MenuItem(Menu+"Generate V1-V5 (preview assets only)")]
        public static void Generate(){Run(false);}
        [MenuItem(Menu+"Install V1 (default)")]
        public static void Install(){Run(true,1);}
        [MenuItem(Menu+"Install V2")]
        public static void InstallV2(){Run(true,2);}
        [MenuItem(Menu+"Install V3")]
        public static void InstallV3(){Run(true,3);}
        [MenuItem(Menu+"Install V4")]
        public static void InstallV4(){Run(true,4);}
        [MenuItem(Menu+"Install V5")]
        public static void InstallV5(){Run(true,5);}
        static void Run(bool assign, int variant=1)
        {
            if(!Ready()){Debug.LogWarning("Stop Play Mode and finish importing before generating voxel worker hut.");return;}
            busy=true;
            try
            {
                var def=GetDefinition();var prefabs=BuildAll(def);
                if(assign){SavePrevious(def,prefabs); Assign(def,prefabs[variant-1]);}
                Debug.Log("Voxel worker hut ["+GeometryRevision+"]: V1-V5 created"+(assign?"; V"+variant+" assigned.":"; current game model unchanged."));
                Selection.activeObject=prefabs[variant-1]; EditorGUIUtility.PingObject(prefabs[variant-1]);
            }
            catch(Exception e){Debug.LogError("Voxel worker hut generation failed: "+e);}
            finally{busy=false;}
        }
        [MenuItem(Menu+"Restore previous model")]
        public static void Restore()
        {
            if(!Ready())return;
            try
            {
                var def=GetDefinition(); Check(File.Exists(Backup),"No previous model backup.");
                var b=JsonUtility.FromJson<ModelBackup>(File.ReadAllText(Backup));
                Check(b!=null && b.guids!=null && b.guids.Length==1,"Invalid backup.");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(b.guids[0]));
                Check(prefab!=null,"Previous prefab not found."); Assign(def,prefab);
                Debug.Log("Previous worker hut visuals restored. Voxel assets retained.");
            }
            catch(Exception e){Debug.LogError("Voxel worker hut restore failed: "+e);}
        }
        [MenuItem(Menu+"Validate generated V1-V5")]
        public static void Validate()
        {
            try
            {
                var def=GetDefinition(); var models=ReadAll();
                for(int l=1;l<=5;l++)
                {
                    var p=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(l)); Check(p!=null,"Generate L"+l+" first.");
                    var renderers=p.GetComponentsInChildren<MeshRenderer>(true);
                    Check(renderers.Length==models[l-1].groups.Length,"Invalid renderer count L"+l);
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
                    Check(BuildingModelFactory.TryBounds(p.transform,renderers,out var b) && Mathf.Abs(b.size.x-1.86f)<.01f && Mathf.Abs(b.size.z-1.86f)<.01f && Mathf.Abs(b.min.y)<.001f,"Invalid bounds L"+l);
                    Debug.Log("Voxel V"+l+": "+count+" triangles, "+renderers.Length+" renderers; assigned="+(def.prefab==p),p);
                }
            }
            catch(Exception e){Debug.LogError("Voxel worker hut validation failed: "+e);}
        }
    }
}

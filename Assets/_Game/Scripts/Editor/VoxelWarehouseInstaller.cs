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
    public static class VoxelWarehouseInstaller
    {
        const string Base = "Assets/_Game/Art/VoxelBuildings/";
        const string Source = Base + "Warehouse/";
        const string Generated = Source + "Generated/";
        const string Definition = "Assets/_Game/Data/Buildings/BD_Warehouse.asset";
        const string Menu = "Tools/City Builder/Buildings/Voxel warehouse/";
        const string Backup = Source + "PreviousModels.json";
        static readonly string[] Names = { "Planks", "Timber", "Masonry", "Plaster", "Gold", "Banner", "Leaves", "Iron", "Stone", "Moss", "Dirt" };
        static readonly int[] Counts = { 1284, 1332, 1300, 1432, 1560 };
        static readonly int[] GroupCounts = { 9, 9, 10, 10, 10 };
        const string GeometryRevision = "7D8a-open-stockyard-cargo-fit";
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
        [MenuItem(Menu+"Refresh installed geometry (7D8)")]
        public static void RefreshGeometry() => Run(false);


        [Serializable] sealed class ModelData { public int level; public GroupData[] groups; }
        [Serializable] sealed class GroupData { public string name; public float[] vertices, normals, uv; public int[] triangles; }
        [Serializable] sealed class ModelBackup { public string[] guids; }
        static string Name(int level) => "Warehouse_Voxel_L" + level.ToString("D2");
        static string Prefab(int level) => Generated + "PF_" + Name(level) + ".prefab";

        static BuildingDefinition GetDefinition()
        {
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Definition);
            if (!def || def.id != "warehouse" || def.BaseLevel != 1 || def.MaxLevel != 5 || def.footprint != new Vector2Int(2,2))
                throw new InvalidOperationException("Expected warehouse 2x2 with five levels.");
            for (int l=2; l<=5; l++) if (def.UpgradeFor(l) == null) throw new InvalidOperationException("Missing upgrade L" + l);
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
                var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"Warehouse_L"+(i+1).ToString("D2")+".json");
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
        static GameObject BuildPrefab(ModelData data, Dictionary<string,Material> materials, int entrance, WarehouseStockVisual.CargoStyle[] cargo)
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
                var cargoRoot=new GameObject("WarehouseCargo"); cargoRoot.transform.SetParent(model.transform,false);
                var filters=new MeshFilter[WarehouseStockVisual.SlotCount]; var views=new MeshRenderer[WarehouseStockVisual.SlotCount];
                float deck=.082f+.012f*(data.level-1);
                float[] xs={-.66f,.66f,-.42f,.42f}, zs={-.415f,.015f,.445f};
                for(int i=0;i<filters.Length;i++)
                {
                    var go=new GameObject("CargoSlot_"+i.ToString("D2")); go.transform.SetParent(cargoRoot.transform,false);
                    go.transform.localPosition=new Vector3(xs[i%4],deck,zs[i/4]);
                    go.transform.localScale=new Vector3(1f,1f+.13f*(data.level-1),1f);
                    filters[i]=go.AddComponent<MeshFilter>(); filters[i].sharedMesh=cargo[0].mesh;
                    views[i]=go.AddComponent<MeshRenderer>(); views[i].sharedMaterials=cargo[0].materials;
                    views[i].enabled=false;
                }
                model.AddComponent<WarehouseStockVisual>().Configure(filters,views,cargo);
                Check(BuildingModelFactory.TryBounds(root.transform,root.GetComponentsInChildren<Renderer>(true),out var bounds) && Mathf.Abs(bounds.size.x-1.86f)<.01f && Mathf.Abs(bounds.size.z-1.86f)<.01f && Mathf.Abs(bounds.min.y)<.001f,"Invalid footprint L"+data.level);
                // No colliders or gameplay scripts on the visual prefab: the grid owns occupancy.
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefab(data.level),out bool success);
                Check(success && prefab!=null,"Cannot save prefab L"+data.level);
                return prefab;
            }
            finally {Object.DestroyImmediate(root);}
        }
        static WarehouseStockVisual.CargoStyle[] BuildCargo(Dictionary<string,Material> materials)
        {
            var result=new WarehouseStockVisual.CargoStyle[WarehouseStockVisual.CargoKinds];
            for(int k=0;k<result.Length;k++)
            {
                var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"Cargo_"+k+".json");
                Check(asset!=null,"Missing cargo source "+k);
                var data=JsonUtility.FromJson<ModelData>(asset.text);
                Check(data!=null && data.groups!=null && data.groups.Length>0,"Invalid cargo source "+k);
                var vertices=new List<Vector3>(); var normals=new List<Vector3>(); var uv=new List<Vector2>();
                var indices=new List<int[]>(); var mats=new List<Material>();
                foreach(var g in data.groups)
                {
                    int n=g.vertices.Length/3, offset=vertices.Count;
                    Check(n>0 && g.vertices.Length==3*n && g.normals.Length==3*n && g.uv.Length==2*n && g.triangles.Length%3==0,"Invalid cargo group");
                    for(int i=0;i<n;i++)
                    {
                        vertices.Add(new Vector3(g.vertices[3*i],g.vertices[3*i+1],g.vertices[3*i+2]));
                        normals.Add(new Vector3(g.normals[3*i],g.normals[3*i+1],g.normals[3*i+2]));
                        uv.Add(new Vector2(g.uv[2*i],g.uv[2*i+1]));
                    }
                    var t=new int[g.triangles.Length];
                    for(int i=0;i<t.Length;i++){Check(g.triangles[i]>=0 && g.triangles[i]<n,"Cargo index out of bounds");t[i]=offset+g.triangles[i];}
                    indices.Add(t); mats.Add(materials[g.name]);
                }
                string path=Generated+"WarehouseCargo_"+k+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path); bool fresh=!mesh;
                if(fresh)mesh=new Mesh();else mesh.Clear();
                mesh.name="WarehouseCargo_"+k; mesh.SetVertices(vertices); mesh.SetNormals(normals);mesh.SetUVs(0,uv);
                mesh.subMeshCount=indices.Count;
                for(int i=0;i<indices.Count;i++)mesh.SetTriangles(indices[i],i,false);
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                Check(mesh.bounds.size.x<=.22f && mesh.bounds.size.z<=.32f && Mathf.Abs(mesh.bounds.min.y)<.001f,"Cargo "+k+" exceeds slot: size="+mesh.bounds.size.ToString("F6")+", minY="+mesh.bounds.min.y.ToString("F6"));
                if(fresh)AssetDatabase.CreateAsset(mesh,path);else EditorUtility.SetDirty(mesh);
                result[k]=new WarehouseStockVisual.CargoStyle{mesh=mesh,materials=mats.ToArray()};
            }
            return result;
        }
        [MenuItem(Menu+"Test stock visualization math")]
        public static void TestStockMath()
        {
            var result=new int[4];var scratch=new decimal[4];var c=new decimal[4];int tested=0;
            foreach(int cap in new[]{500,1000,1500,2250,3000})
            for(int n=0;n<=cap+1;n++)
            {
                c[0]=n/3m;c[1]=n/4m;c[2]=n/5m;c[3]=n-c[0]-c[1]-c[2];
                int shown=WarehouseStockVisual.Calculate(n,cap,c,result,scratch),total=0;
                foreach(int v in result){Check(v>=0,"Negative cargo count");total+=v;}
                Check(shown==(int)Math.Ceiling(Math.Min((decimal)cap,n)*12m/cap) && total==shown,"Incorrect cargo count"); tested++;
            }
            c[0]=0;c[1]=0;c[2]=10;c[3]=0;
            Check(WarehouseStockVisual.Calculate(10,500,c,result,scratch)==1 && result[2]==1,"Single resource mapping failed");
            Debug.Log("Warehouse stock math passed: "+tested+" cases.");
        }
        static GameObject[] BuildAll(BuildingDefinition def)
        {
            var models=ReadAll();
            var shader=Shader.Find("Universal Render Pipeline/Lit"); Check(shader!=null,"URP Lit shader missing.");
            if(!AssetDatabase.IsValidFolder(Generated.TrimEnd('/'))) AssetDatabase.CreateFolder(Source.TrimEnd('/'),"Generated");
            var mats=new Dictionary<string,Material>();
            foreach(string name in Names)mats.Add(name,GetMaterial(name,shader));
            var cargo=BuildCargo(mats);
            var prefabs=new GameObject[5];
            for(int i=0;i<5;i++)prefabs[i]=BuildPrefab(models[i],mats,def.entranceQuarterTurns,cargo);
            AssetDatabase.SaveAssets();
            File.WriteAllText(RevisionFile,GeometryRevision);
            AssetDatabase.ImportAsset(RevisionFile);
            return prefabs;
        }
        static GameObject Current(BuildingDefinition def,int level)=>level==1?def.prefab:def.UpgradeFor(level).model;
        static void Assign(BuildingDefinition def,GameObject[] prefabs)
        {
            Undo.RecordObject(def,"Change warehouse visuals"); def.prefab=prefabs[0];
            for(int i=1;i<5;i++)def.UpgradeFor(i+1).model=prefabs[i];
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
            if(!Ready()){Debug.LogWarning("Stop Play Mode and finish importing before generating voxel warehouse.");return;}
            busy=true;
            try
            {
                var def=GetDefinition();var prefabs=BuildAll(def);
                if(assign){SavePrevious(def,prefabs); Assign(def,prefabs);}
                Debug.Log("Voxel warehouse ["+GeometryRevision+"]: L1-L5 created"+(assign?" and assigned.":"; current game models unchanged."));
                Selection.activeObject=prefabs[0]; EditorGUIUtility.PingObject(prefabs[0]);
            }
            catch(Exception e){Debug.LogError("Voxel warehouse 7D8 generation failed: "+e);}
            finally{busy=false;}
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
                Check(prefabs[0]!=null,"Missing previous base prefab."); Assign(def,prefabs);
                Debug.Log("Previous warehouse visuals restored. Voxel assets retained.");
            }
            catch(Exception e){Debug.LogError("Voxel warehouse restore failed: "+e);}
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
                    Check(renderers.Length==GroupCounts[l-1]+WarehouseStockVisual.SlotCount,"Invalid renderer count L"+l);
                    var stock=p.GetComponentInChildren<WarehouseStockVisual>(true); Check(stock!=null && stock.Configured,"Missing cargo controller L"+l);
                    int cargoSlots=0;
                    int count=0;
                    foreach(var r in renderers)
                    {
                        var mesh=r.GetComponent<MeshFilter>().sharedMesh; Check(mesh!=null && r.sharedMaterial!=null,"Missing mesh/material L"+l);
                        if(r.name.StartsWith("CargoSlot_",StringComparison.Ordinal)){Check(!r.enabled,"Cargo must start empty");cargoSlots++;continue;}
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
                    Check(cargoSlots==WarehouseStockVisual.SlotCount,"Invalid cargo slot count L"+l);
                    Check(count==Counts[l-1],"Invalid triangle count L"+l);
                    Check(BuildingModelFactory.TryBounds(p.transform,renderers,out var b) && Mathf.Abs(b.size.x-1.86f)<.01f && Mathf.Abs(b.size.z-1.86f)<.01f && Mathf.Abs(b.min.y)<.001f,"Invalid bounds L"+l);
                    Debug.Log("Voxel L"+l+": "+count+" triangles, "+renderers.Length+" renderers; assigned="+(Current(def,l)==p),p);
                }
            }
            catch(Exception e){Debug.LogError("Voxel warehouse validation failed: "+e);}
        }
    }
}

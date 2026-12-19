using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CityBuilder.EditorTools
{
    // Shared editor-only installer. Crop meshes use centred vertical pivots for the existing FarmCycle.
    public static class VoxelFieldInstaller
    {
        const string Base = "Assets/_Game/Art/VoxelBuildings/";
        const string Source = Base + "Fields/";
        const string Generated = Source + "Generated/";
        const string Menu = "Tools/City Builder/Buildings/Voxel fields/";
        const string Revision = "7D4-farm-and-grain";
        static readonly string[] Kinds = { "Farm", "GrainField" };
        static readonly string[] Ids = { "farm", "grain_field" };
        static readonly int[][] Counts = { new[] { 3072, 3784, 4568, 4616, 4896 }, new[] { 3230, 3814, 4518, 4566, 4846 } };
        static readonly string[] Materials = { "Planks", "Timber", "Masonry", "Plaster", "Roof", "Glass", "Gold", "Banner", "Leaves", "Iron", "Stone", "Moss", "Dirt", "Soil", "Crop" };
        static bool busy;
        [Serializable] sealed class ModelData { public int level; public GroupData[] groups; }
        [Serializable] sealed class GroupData { public string name; public float[] vertices, normals, uv; public int[] triangles; }
        [Serializable] sealed class ModelBackup { public string[] guids; }
        static void Check(bool ok,string error) { if(!ok) throw new InvalidOperationException(error); }
        static bool Ready() => !busy && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating;
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static string Name(int kind,int level)=>Kinds[kind]+"_Voxel_L"+level.ToString("D2");
        static string Prefab(int kind,int level)=>Generated+"PF_"+Name(kind,level)+".prefab";
        static string Backup(int kind)=>Source+Kinds[kind]+"_PreviousModels.json";
        static bool IsCrop(string name)=>name.StartsWith("Crop_",StringComparison.Ordinal);
        static string MaterialName(string name)=>IsCrop(name)?"Crop":name;
        static string TexturePath(string name)=>(name=="Soil"||name=="Crop"?Source+"Textures/":Base+"TownHall/RebuildTextures/")+name+".png";
        static BuildingDefinition Definition(int kind)
        {
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+Kinds[kind]+".asset");
            Check(def!=null&&def.id==Ids[kind]&&def.BaseLevel==1&&def.MaxLevel==5&&def.footprint==new Vector2Int(3,3)&&def.workerRole==WorkerRole.Farmer,"Expected "+Ids[kind]+" 3x3 with five levels and Farmer role.");
            for(int l=2;l<=5;l++) Check(def.UpgradeFor(l)!=null,"Missing upgrade "+Kinds[kind]+" L"+l);
            return def;
        }
        static ModelData Read(int kind,int level)
        {
            var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+Kinds[kind]+"_L"+level.ToString("D2")+".json");
            Check(asset!=null,"Missing source "+Name(kind,level));
            var data=JsonUtility.FromJson<ModelData>(asset.text);
            Check(data!=null&&data.level==level&&data.groups!=null,"Invalid model "+Name(kind,level));
            var seen=new HashSet<string>(); int count=0,crops=0;
            foreach(var g in data.groups)
            {
                Check(g!=null&&!string.IsNullOrEmpty(g.name)&&seen.Add(g.name)&&Array.IndexOf(Materials,MaterialName(g.name))>=0,"Invalid material group");
                if(IsCrop(g.name))crops++;
                Check(g.vertices!=null&&g.normals!=null&&g.uv!=null&&g.triangles!=null,"Missing mesh arrays "+g.name);
                int n=g.vertices.Length/3;
                Check(n>0&&n<65536&&g.vertices.Length==n*3&&g.normals.Length==n*3&&g.uv.Length==n*2&&g.triangles.Length%3==0,"Invalid mesh arrays "+g.name);
                foreach(float v in g.vertices)Check(Finite(v),"Invalid vertex");
                foreach(float v in g.normals)Check(Finite(v),"Invalid normal");
                foreach(float v in g.uv)Check(Finite(v),"Invalid UV");
                foreach(int i in g.triangles)Check(i>=0&&i<n,"Invalid mesh index");
                count+=g.triangles.Length/3;
            }
            Check(crops==8&&count==Counts[kind][level-1],"Invalid crops/triangle count "+Name(kind,level));
            return data;
        }
        static Material GetMaterial(string name,Shader shader)
        {
            string tp=TexturePath(name); var imp=AssetImporter.GetAtPath(tp) as TextureImporter;
            Check(imp!=null,"Missing texture "+tp);
            // Shared texture settings remain those of the approved library; only repair when necessary.
            if(imp.wrapMode!=TextureWrapMode.Repeat||imp.filterMode!=FilterMode.Point||!imp.mipmapEnabled||!imp.sRGBTexture||imp.textureCompression!=TextureImporterCompression.Uncompressed||imp.isReadable)
            {
                imp.wrapMode=TextureWrapMode.Repeat;imp.filterMode=FilterMode.Point;imp.mipmapEnabled=true;imp.sRGBTexture=true;imp.isReadable=false;
                imp.textureCompression=TextureImporterCompression.Uncompressed;imp.SaveAndReimport();
            }
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(tp);Check(tex!=null,"Texture load failed "+tp);
            string path=Generated+"M_Field_"+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}
            mat.shader=shader;mat.name="M_Field_"+name;
            mat.SetTexture("_BaseMap",tex);mat.SetColor("_BaseColor",name=="Crop"?new Color(.28f,.57f,.17f):Color.white);
            mat.SetTextureScale("_BaseMap",Vector2.one);mat.SetTextureOffset("_BaseMap",Vector2.zero);
            mat.SetFloat("_Metallic",0f);mat.SetFloat("_Smoothness",.04f);
            if(name=="Glass")
            {
                mat.SetTexture("_EmissionMap",tex);mat.SetColor("_EmissionColor",new Color(.28f,.22f,.13f));
                mat.EnableKeyword("_EMISSION");mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            }
            else {mat.SetColor("_EmissionColor",Color.black);mat.DisableKeyword("_EMISSION");}
            mat.enableInstancing=true;EditorUtility.SetDirty(mat);return mat;
        }
        static void CropPivot(GroupData g,out float midpoint,out float height)
        {
            float min=float.PositiveInfinity,max=float.NegativeInfinity;
            for(int i=1;i<g.vertices.Length;i+=3){min=Mathf.Min(min,g.vertices[i]);max=Mathf.Max(max,g.vertices[i]);}
            height=max-min;midpoint=(min+max)*.5f;Check(height>.001f,"Invalid crop height "+g.name);
        }
        static Vector3 Vertex(GroupData g,int i,float midpoint,float height)
            =>new Vector3(g.vertices[3*i],(g.vertices[3*i+1]-midpoint)/height,g.vertices[3*i+2]);
        static Mesh SaveMesh(int kind,int level,GroupData g,float midpoint,float height)
        {
            int n=g.vertices.Length/3;
            var v=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
            for(int i=0;i<n;i++)
            {
                v[i]=Vertex(g,i,midpoint,height);
                normals[i]=new Vector3(g.normals[3*i],g.normals[3*i+1],g.normals[3*i+2]);
                uv[i]=new Vector2(g.uv[2*i],g.uv[2*i+1]);
            }
            string path=Generated+Name(kind,level)+"_"+g.name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);bool fresh=!mesh;
            if(fresh)mesh=new Mesh();else mesh.Clear();
            mesh.name=Name(kind,level)+"_"+g.name;
            mesh.vertices=v;mesh.normals=normals;mesh.uv=uv;mesh.triangles=g.triangles;
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            if(fresh)AssetDatabase.CreateAsset(mesh,path);else EditorUtility.SetDirty(mesh);
            return mesh;
        }
        static GameObject BuildPrefab(int kind,ModelData data,Dictionary<string,Material> materials)
        {
            var root=new GameObject("PF_"+Name(kind,data.level));
            try
            {
                var model=new GameObject("Model");model.transform.SetParent(root.transform,false);
                // No internal rotation: FarmField.ShedCell reserves local +X,+Z. WorldGrid rotates the whole building.
                foreach(var g in data.groups)
                {
                    var child=new GameObject(g.name);child.transform.SetParent(model.transform,false);
                    bool crop=IsCrop(g.name);float midpoint=0,height=1;
                    if(crop)
                    {
                        CropPivot(g,out midpoint,out height);
                        child.transform.localPosition=new Vector3(0,midpoint,0);
                        child.transform.localScale=new Vector3(1,height,1);
                    }
                    child.AddComponent<MeshFilter>().sharedMesh=SaveMesh(kind,data.level,g,midpoint,height);
                    var r=child.AddComponent<MeshRenderer>();r.sharedMaterial=g.name=="Roof"?VoxelRoofPalette.ForModel(Name(kind,data.level),materials["Roof"]):materials[MaterialName(g.name)];
                    r.shadowCastingMode=crop?ShadowCastingMode.Off:ShadowCastingMode.On;r.receiveShadows=true;
                }
                CheckBounds(root);
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefab(kind,data.level),out bool success);
                Check(success&&prefab!=null,"Cannot save "+Name(kind,data.level));return prefab;
            }
            finally {Object.DestroyImmediate(root);}
        }
        static void CheckBounds(GameObject root)
        {
            Check(BuildingModelFactory.TryBounds(root.transform,root.GetComponentsInChildren<Renderer>(true),out var b)&&Mathf.Abs(b.size.x-3)<.001f&&Mathf.Abs(b.size.z-3)<.001f&&Mathf.Abs(b.center.x)<.001f&&Mathf.Abs(b.center.z)<.001f&&Mathf.Abs(b.min.y)<.001f,"Invalid field footprint "+root.name);
        }
        static GameObject Current(BuildingDefinition def,int level)=>level==1?def.prefab:def.UpgradeFor(level).model;
        static void Assign(BuildingDefinition def,GameObject[] prefabs)
        {
            Undo.RecordObject(def,"Change field visuals");def.prefab=prefabs[0];
            for(int i=1;i<5;i++)def.UpgradeFor(i+1).model=prefabs[i];
            EditorUtility.SetDirty(def);AssetDatabase.SaveAssets();
        }
        static void SavePrevious(int kind,BuildingDefinition def,GameObject[] prefabs)
        {
            bool different=false;var b=new ModelBackup{guids=new string[5]};
            for(int i=0;i<5;i++)
            {
                var old=Current(def,i+1);different|=old!=prefabs[i];
                b.guids[i]=old?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(old)):string.Empty;
                Check(!old||!string.IsNullOrEmpty(b.guids[i]),"Cannot back up current model L"+(i+1));
            }
            if(!different||File.Exists(Backup(kind)))return;
            File.WriteAllText(Backup(kind),JsonUtility.ToJson(b,true));AssetDatabase.ImportAsset(Backup(kind));
        }
        [MenuItem(Menu+"Generate L1-L5 (preview assets only)")]
        public static void Generate()=>Run(3,false);
        [MenuItem(Menu+"Install farm L1-L5")]
        public static void InstallFarm()=>Run(1,true);
        [MenuItem(Menu+"Install grain field L1-L5")]
        public static void InstallGrain()=>Run(2,true);
        [MenuItem(Menu+"Install both L1-L5")]
        public static void InstallBoth()=>Run(3,true);
        static void Run(int mask,bool assign)
        {
            if(!Ready()){Debug.LogWarning("Stop Play Mode and finish importing before generating voxel fields.");return;}
            busy=true;
            try
            {
                var defs=new BuildingDefinition[2];var data=new ModelData[2][];var prefabs=new GameObject[2][];
                var names=new HashSet<string>();
                for(int k=0;k<2;k++)if((mask&(1<<k))!=0)
                {
                    defs[k]=Definition(k);data[k]=new ModelData[5];prefabs[k]=new GameObject[5];
                    for(int i=0;i<5;i++){data[k][i]=Read(k,i+1);foreach(var g in data[k][i].groups)names.Add(MaterialName(g.name));}
                }
                var shader=Shader.Find("Universal Render Pipeline/Lit");Check(shader!=null,"URP Lit shader missing.");
                if(!AssetDatabase.IsValidFolder(Generated.TrimEnd('/')))AssetDatabase.CreateFolder(Source.TrimEnd('/'),"Generated");
                var mats=new Dictionary<string,Material>();foreach(string n in names)mats.Add(n,GetMaterial(n,shader));
                for(int k=0;k<2;k++)if(defs[k]!=null)for(int i=0;i<5;i++)prefabs[k][i]=BuildPrefab(k,data[k][i],mats);
                AssetDatabase.SaveAssets();
                if(assign)
                {
                    for(int k=0;k<2;k++)if(defs[k]!=null)SavePrevious(k,defs[k],prefabs[k]);
                    for(int k=0;k<2;k++)if(defs[k]!=null)Assign(defs[k],prefabs[k]);
                }
                var first=prefabs[0]!=null?prefabs[0][0]:prefabs[1][0];
                Selection.activeObject=first;EditorGUIUtility.PingObject(first);
                Debug.Log("Voxel fields ["+Revision+"]: generated"+(assign?" and assigned.":"; definition links unchanged."));
            }
            catch(Exception e){Debug.LogError("Voxel fields generation failed: "+e);}
            finally {busy=false;}
        }
        [MenuItem(Menu+"Restore previous farm")]
        public static void RestoreFarm()=>Restore(0);
        [MenuItem(Menu+"Restore previous grain field")]
        public static void RestoreGrain()=>Restore(1);
        static void Restore(int kind)
        {
            if(!Ready())return;
            try
            {
                var def=Definition(kind);Check(File.Exists(Backup(kind)),"No previous model backup.");
                var b=JsonUtility.FromJson<ModelBackup>(File.ReadAllText(Backup(kind)));
                Check(b!=null&&b.guids!=null&&b.guids.Length==5,"Invalid backup.");var prefabs=new GameObject[5];
                for(int i=0;i<5;i++)
                {
                    if(string.IsNullOrEmpty(b.guids[i]))continue;
                    prefabs[i]=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(b.guids[i]));
                    Check(prefabs[i]!=null,"Previous prefab not found L"+(i+1));
                }
                Check(prefabs[0]!=null,"Missing previous base prefab.");Assign(def,prefabs);Debug.Log("Previous "+Kinds[kind]+" visuals restored.");
            }
            catch(Exception e){Debug.LogError("Voxel fields restore failed: "+e);}
        }
        [MenuItem(Menu+"Validate generated fields")]
        public static void Validate()
        {
            try
            {
                for(int k=0;k<2;k++)
                {
                    var def=Definition(k);
                    for(int l=1;l<=5;l++)
                    {
                        var data=Read(k,l);var p=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(k,l));Check(p!=null,"Generate "+Name(k,l)+" first.");
                        CheckBounds(p);var renderers=p.GetComponentsInChildren<MeshRenderer>(true);
                        Check(renderers.Length==data.groups.Length,"Renderer count mismatch "+p.name);int count=0,crops=0;
                        var seen=new HashSet<string>();
                        foreach(var r in renderers)
                        {
                            var g=Array.Find(data.groups,x=>x.name==r.gameObject.name);
                            Check(g!=null&&seen.Add(r.gameObject.name),"Unexpected renderer "+r.name);
                            var mesh=r.GetComponent<MeshFilter>().sharedMesh;Check(mesh!=null&&r.sharedMaterial!=null,"Missing mesh/material "+r.name);
                            float mid=0,height=1;if(IsCrop(g.name)){CropPivot(g,out mid,out height);crops++;}
                            Check((r.transform.localPosition-new Vector3(0,mid,0)).sqrMagnitude<1e-10f&&(r.transform.localScale-new Vector3(1,height,1)).sqrMagnitude<1e-10f,"Stale crop pivot "+r.name);
                            var vs=mesh.vertices;var ns=mesh.normals;var uv=mesh.uv;var tris=mesh.triangles;
                            Check(vs.Length*3==g.vertices.Length&&ns.Length==vs.Length&&uv.Length==vs.Length&&tris.Length==g.triangles.Length,"Stale mesh arrays "+r.name);
                            for(int i=0;i<vs.Length;i++)
                            {
                                Check((vs[i]-Vertex(g,i,mid,height)).sqrMagnitude<1e-10f,"Stale vertex "+r.name);
                                Check((ns[i]-new Vector3(g.normals[3*i],g.normals[3*i+1],g.normals[3*i+2])).sqrMagnitude<1e-9f&&(uv[i]-new Vector2(g.uv[2*i],g.uv[2*i+1])).sqrMagnitude<1e-10f,"Stale normal/UV "+r.name);
                            }
                            for(int i=0;i<tris.Length;i++)Check(tris[i]==g.triangles[i],"Stale triangle "+r.name);
                            var tex=r.sharedMaterial.GetTexture("_BaseMap");Check(tex!=null&&tex.wrapMode==TextureWrapMode.Repeat&&(g.name=="Roof"?VoxelRoofPalette.IsPaletteTexture(tex):AssetDatabase.GetAssetPath(tex)==TexturePath(MaterialName(g.name))),"Wrong material texture "+r.name);
                            count+=tris.Length/3;
                        }
                        Check(count==Counts[k][l-1]&&crops==8,"Triangle/crop count mismatch "+p.name);
                        Debug.Log(p.name+": "+count+" triangles, 8 crop groups; assigned="+(Current(def,l)==p),p);
                    }
                }
                Debug.Log("Voxel fields ["+Revision+"] validation passed.");
            }
            catch(Exception e){Debug.LogError("Voxel fields validation failed: "+e);}
        }
    }
}

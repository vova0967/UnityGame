using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder.EditorTools
{
    public static class GlobalWorldTools
    {
        [MenuItem("Tools/City Builder/World/Test map graphic lifecycle")]
        public static void TestGraphicLifecycle()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("Run the map graphic lifecycle test in Edit Mode.");return;}
            GameObject root=null;int errors=0;
            Application.LogCallback onLog=(condition,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors++;};
            Application.logMessageReceived+=onLog;
            try
            {
                root=new GameObject("MapGraphicLifecycleTest",typeof(RectTransform),typeof(Canvas));
                root.hideFlags=HideFlags.HideAndDontSave;
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var mask=new GameObject("Mask",typeof(RectTransform),typeof(RectMask2D));
                mask.transform.SetParent(root.transform,false);
                ((RectTransform)mask.transform).sizeDelta=new Vector2(320,240);
                // Exercise both the explicit runtime setup and the component dependency.
                foreach(bool explicitRenderer in new[]{true,false})
                {
                    var routeObject=explicitRenderer?new GameObject("Route",typeof(RectTransform),typeof(CanvasRenderer)):new GameObject("Route",typeof(RectTransform));
                    routeObject.transform.SetParent(mask.transform,false);
                    var route=routeObject.AddComponent<GlobalRouteGraphic>();
                    var terrainObject=explicitRenderer?new GameObject("Terrain",typeof(RectTransform),typeof(CanvasRenderer)):new GameObject("Terrain",typeof(RectTransform));
                    terrainObject.transform.SetParent(mask.transform,false);
                    var terrain=terrainObject.AddComponent<GlobalMapSurface>();
                    if(!routeObject.GetComponent<CanvasRenderer>()||!terrainObject.GetComponent<CanvasRenderer>())throw new System.InvalidOperationException("Map graphic has no CanvasRenderer");
                    route.SetRoute(new[]{Vector2Int.zero,Vector2Int.one},0);
                    for(int i=0;i<5;i++){Canvas.ForceUpdateCanvases();root.SetActive(false);root.SetActive(true);}
                    root.SetActive(false);
                    Object.DestroyImmediate(routeObject);Object.DestroyImmediate(terrainObject);
                    root.SetActive(true);
                }
            }
            catch(System.Exception e){Debug.LogException(e);}
            finally
            {
                if(root){root.SetActive(false);Object.DestroyImmediate(root);}
                Application.logMessageReceived-=onLog;
            }
            if(errors==0)Debug.Log("Map graphic lifecycle: passed (10 deactivate/reactivate cycles).");
            else Debug.LogError($"Map graphic lifecycle: {errors} errors.");
        }
        [MenuItem("Tools/City Builder/World/Test global map")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var seeds=new List<int>{0,GlobalWorld.DefaultSeed,int.MinValue,int.MaxValue,-1};
            for(int i=0;i<32;i++)seeds.Add(unchecked(i*104729-1000007));
            foreach(int seed in seeds)
            {
                var a=new GlobalWorld(seed);var b=new GlobalWorld(seed);var seen=a.Reachable(a.Capital.Cell);var unique=new HashSet<Vector2Int>();var counts=new int[5];
                Check(a.Sites.Count==21&&b.Sites.Count==21,"site count "+seed);
                Check(a.Capital.Id==0&&a.Capital.Kind==WorldSiteKind.Capital&&a.Biome(a.Capital.Cell)==WorldBiome.Plains,"capital");
                foreach(var site in a.Sites)
                {
                    Check(unique.Add(site.Cell)&&GlobalWorld.Inside(site.Cell)&&a.IsTraversable(site.Cell)&&seen[site.Cell.x,site.Cell.y],"valid reachable site "+seed);
                    counts[(int)site.Kind]++;
                    var copy=b.Sites[site.Id];Check(site.Id==copy.Id&&site.Cell==copy.Cell&&site.Kind==copy.Kind&&site.Name==copy.Name,"stable site ID");
                }
                Check(counts[0]==1&&counts[1]==8&&counts[2]==4&&counts[3]==4&&counts[4]==4,"site types");
                for(int y=0;y<GlobalWorld.Height;y++)for(int x=0;x<GlobalWorld.Width;x++)
                {
                    var p=new Vector2Int(x,y);Check(a.Biome(p)==b.Biome(p)&&a.Elevation(p)==b.Elevation(p),"stable terrain");
                    int region=GlobalWorld.RegionId(p);Check(region>=0&&region<GlobalWorld.RegionCount,"region range");
                }
                var json=JsonUtility.ToJson(new SettlementSnapshot{globalMapSchema=GlobalWorld.GenerationVersion,globalMapSeed=seed});
                var saved=JsonUtility.FromJson<SettlementSnapshot>(json);Check(saved.globalMapSeed==seed&&saved.globalMapSchema==GlobalWorld.GenerationVersion,"seed roundtrip");
            }
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1}");Check(legacy.globalMapSchema==0,"legacy schema");
            Check(GlobalWorld.RegionCount==48&&GlobalWorld.RegionId(new Vector2Int(63,47))==47&&GlobalWorld.RegionId(new Vector2Int(-1,0))==-1,"region bounds");
            var tex=GlobalMapUI.MakeTexture(new GlobalWorld(GlobalWorld.DefaultSeed));Check(tex.width==768&&tex.height==576,"map texture");Object.DestroyImmediate(tex);
            Debug.Log($"Global map: {pass} passed, {fail} failed.");
        }
    }
}

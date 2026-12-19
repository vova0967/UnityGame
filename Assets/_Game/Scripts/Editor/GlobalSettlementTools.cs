using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class GlobalSettlementTools
    {
        [MenuItem("Tools/City Builder/World/Test global settlements")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var seeds=new List<int>{0,GlobalWorld.DefaultSeed,int.MinValue,int.MaxValue,-1};
            for(int i=0;i<32;i++)seeds.Add(unchecked(i*104729-1000007));
            foreach(int seed in seeds)
            {
                var world=new GlobalWorld(seed);var sim=new GlobalSettlements(world);
                Check(sim.States.Count==16&&sim.At(0)==null&&sim.At(17)==null,"external sites");
                for(int f=2;f<=5;f++)Check(sim.SettlementCount((WorldFaction)f)>0,"faction presence");
                Check(sim.RegionOwner(GlobalWorld.RegionId(world.Capital.Cell))==WorldFaction.Player,"capital region");
                int total=0;for(int f=0;f<=5;f++)total+=sim.RegionCount((WorldFaction)f);Check(total==GlobalWorld.RegionCount,"region coverage");
                var snap=new SettlementSnapshot{globalMapSchema=GlobalWorld.GenerationVersion,globalMapSeed=seed};
                for(int minute=1;minute<=2400;minute++)
                {
                    sim.CompleteMinute(minute);if(minute%4!=0)continue;
                    snap.mainCycles=minute;sim.Capture(snap);Check(GlobalSettlements.ValidSnapshot(snap),"state bounds");
                    if(minute%96!=0)continue;
                    string saved=JsonUtility.ToJson(snap);sim.CompleteMinute(minute);sim.Capture(snap);Check(saved==JsonUtility.ToJson(snap),"idempotent minute");
                    var copy=JsonUtility.FromJson<SettlementSnapshot>(saved);var loaded=new GlobalSettlements(world,minute);loaded.Restore(copy);
                    loaded.Capture(copy);Check(JsonUtility.ToJson(copy)==saved,"save roundtrip");
                    foreach(var site in world.Sites)Check(sim.Owner(site.Id)==loaded.Owner(site.Id),"stable owner");
                    loaded.CompleteMinute(minute+4);loaded.Capture(copy);copy.mainCycles=minute+4;Check(GlobalSettlements.ValidSnapshot(copy),"next step after restore");
                }
                Check(sim.LastStep==600,"simulation clock");
                snap.globalSettlements[1].siteId=snap.globalSettlements[0].siteId;Check(!GlobalSettlements.ValidSnapshot(snap),"duplicate rejection");
            }
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1,\"mainCycles\":101,\"globalMapSchema\":1,\"globalMapSeed\":1481}");
            Check(GlobalSettlements.ValidSnapshot(legacy),"legacy accepted");
            var migrated=new GlobalSettlements(new GlobalWorld(legacy.globalMapSeed),legacy.mainCycles);migrated.Restore(legacy);migrated.Capture(legacy);
            Check(migrated.LastStep==25&&GlobalSettlements.ValidSnapshot(legacy),"migration without catch-up");
            var map=new GlobalWorld(GlobalWorld.DefaultSeed);var a=GlobalMapUI.MakeTexture(map);var b=GlobalMapUI.MakeTexture(map,new GlobalSettlements(map),true);
            Check(a.width==b.width&&a.height==b.height,"political texture dimensions");UnityEngine.Object.DestroyImmediate(a);UnityEngine.Object.DestroyImmediate(b);
            Debug.Log($"Global settlements: {pass} passed, {fail} failed.");
        }
    }
}

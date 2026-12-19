using System;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class GlobalExpeditionTools
    {
        [MenuItem("Tools/City Builder/World/Test global expeditions")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            foreach(int seed in new[]{0,1481,-1,int.MinValue,int.MaxValue,104729,777777})
            {
                var world=new GlobalWorld(seed);
                foreach(var site in world.Sites)
                {
                    if(site.Id==0)continue;
                    if(!GlobalRoutes.Find(world,world.Capital.Cell,site.Cell,out var path,out int cost)){Check(false,"route exists");continue;}
                    Check(path[0]==world.Capital.Cell&&path[path.Count-1]==site.Cell&&GlobalRoutes.Cost(world,path)==cost,"route endpoints/cost");
                    Check(GlobalRoutes.Find(world,site.Cell,world.Capital.Cell,out _,out int back)&&cost==back,"symmetric shortest cost");
                    int spent=0;for(int i=1;i<path.Count;i++){spent+=GlobalRoutes.EdgeCost(world,path[i-1],path[i]);Check(world.IsTraversable(path[i]),"traversable");Check(GlobalRoutes.Minutes(spent)*2<=GlobalRoutes.Minutes(cost)*2,"recall reserve");}
                    var snap=new SettlementSnapshot{globalMapSchema=1,globalMapSeed=seed,globalExpeditionSchema=1,globalExpeditionNext=2};
                    var party=new SaveGlobalExpedition{id=1,route=path,targetSite=site.Id,food=2*GlobalRoutes.Minutes(cost)+2};party.warriors.Add(new SaveWarrior{kind=0,level=1,health=100});snap.globalExpeditions.Add(party);
                    Check(GlobalExpeditions.ValidSnapshot(snap),"valid departure");
                    var restored=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snap));Check(GlobalExpeditions.ValidSnapshot(restored),"save roundtrip");
                    restored.globalExpeditions.Add(restored.globalExpeditions[0]);Check(!GlobalExpeditions.ValidSnapshot(restored),"duplicate ID rejected");
                }
            }
            Check(GlobalExpeditions.ValidSnapshot(new SettlementSnapshot()),"legacy accepted");
            Debug.Log($"Global expeditions: {pass} passed, {fail} failed.");
        }
    }
}

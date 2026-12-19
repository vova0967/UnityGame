using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class GlobalConquestTools
    {
        [MenuItem("Tools/City Builder/World/Test global conquest")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            foreach(int seed in new[]{0,1481,-1,int.MinValue,int.MaxValue,104729,777777})
            {
                var world=new GlobalWorld(seed);var sim=new GlobalSettlements(world);
                var snap=new SettlementSnapshot{globalMapSchema=1,globalMapSeed=seed,globalExpeditionSchema=1,globalExpeditionNext=2};
                sim.Capture(snap);snap.globalSettlementSchema=1;Check(GlobalSettlements.ValidSnapshot(snap),"legacy schema");
                sim.Restore(snap);sim.Capture(snap);
                // Strong veteran army captures the first village; test actual combat HP and population changes.
                var army=new List<SaveWarrior>();for(int i=0;i<12;i++){
                    var u=new SaveWarrior{kind=i%5,level=10,experience=100,weapon=true,armor=true};u.health=GlobalConquest.MaxHealth(u);army.Add(u);}
                var state=sim.At(1);int population=state.Population;
                Check(GlobalConquest.Resolve(state,WorldSiteKind.Village,army),"strong force wins");
                Check(state.Garrison==0&&state.Population>=1&&state.Population<=population&&army.Count>0,"combat bounds");
                foreach(var u in army)Check(u.health>0&&u.health<=GlobalConquest.MaxHealth(u)&&u.experience==120,"survivor stats");
                sim.Capture(snap);snap.globalSettlements.Find(d=>d.siteId==1).faction=(int)WorldFaction.Player;
                // Founded village is persisted at an existing ruin ID, with no change to world generation.
                snap.globalRuinsExplored.Add(17);
                snap.globalSettlements.Add(new SaveGlobalSettlement{siteId=17,faction=(int)WorldFaction.Player,level=1,population=8,food=40});
                Check(GlobalSettlements.ValidSnapshot(snap),"owned and founded states accepted");
                var restored=new GlobalSettlements(world);restored.Restore(snap);
                Check(restored.Owner(1)==WorldFaction.Player&&restored.Owner(17)==WorldFaction.Player&&restored.Kind(17)==WorldSiteKind.Village&&!restored.CanFound(17),"ownership and founding restored");
                Check(restored.RegionOwner(GlobalWorld.RegionId(world.Sites[1].Cell))==WorldFaction.Player&&restored.RegionOwner(GlobalWorld.RegionId(world.Sites[17].Cell))==WorldFaction.Player,"captured borders");
                for(int minute=1;minute<=480;minute++){
                    int tax=restored.CompleteMinute(minute);Check(tax>=0&&restored.CompleteMinute(minute)==0,"tribute idempotence");
                    if(minute%4!=0)continue;snap.mainCycles=minute;restored.Capture(snap);Check(GlobalSettlements.ValidSnapshot(snap),"continued development");}
                var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snap));Check(GlobalSettlements.ValidSnapshot(copy),"roundtrip");
                copy.globalRuinsExplored.Clear();Check(!GlobalSettlements.ValidSnapshot(copy),"unexplored founding rejected");
                snap.globalRuinsExplored.Add(18);GlobalRoutes.Find(world,world.Capital.Cell,world.Sites[18].Cell,out var route,out int cost);
                var party=new SaveGlobalExpedition{id=1,mission=GlobalConquest.Founding,targetSite=18,route=route,food=8*GlobalRoutes.Minutes(cost)};
                for(int i=0;i<4;i++)party.warriors.Add(new SaveWarrior{kind=0,level=1,health=100});
                snap.globalExpeditions.Add(party);Check(GlobalExpeditions.ValidSnapshot(snap),"founding mission saved");
                party.missionResult=1;Check(!GlobalExpeditions.ValidSnapshot(snap),"premature success rejected");party.missionResult=0;
                party.warriors.RemoveAt(0);Check(!GlobalExpeditions.ValidSnapshot(snap),"undersized founding rejected");
                snap.globalExpeditions.Clear();
                var weak=new List<SaveWarrior>{new SaveWarrior{kind=0,level=1,health=51}};
                Check(!GlobalConquest.Resolve(sim.At(13),WorldSiteKind.Fortress,weak),"weak assault defeated");
                Check(weak.Count==0,"casualty removed");
            }
            for(int gold=0;gold<=6000;gold+=10)for(int pop=1;pop<=224;pop+=7){int tax=GlobalSettlements.Tribute(gold,pop);Check(tax>=0&&tax<=gold/10&&tax<=pop/5,"bounded tribute");}
            Debug.Log($"Global conquest: {pass} passed, {fail} failed.");
        }
    }
}

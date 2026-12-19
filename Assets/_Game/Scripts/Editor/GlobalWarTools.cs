using System;
using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class GlobalWarTools
    {
        [MenuItem("Tools/City Builder/World/Test global wars")]
        public static void Test()
        {
            int passed=0,failed=0,departures=0,captures=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            foreach(int seed in new[]{1481,0,-1,int.MinValue,int.MaxValue,104729,777777})
            {
                var world=new GlobalWorld(seed);var towns=new GlobalSettlements(world);var wars=new GlobalWars(world,towns);
                var snapshot=new SettlementSnapshot{globalMapSchema=GlobalWorld.GenerationVersion,globalMapSeed=seed,globalTradeSchema=GlobalTrade.Schema,globalRelations=new[]{0,0,40,0,-60,0}};
                Check(GlobalWars.ValidSnapshot(snapshot),"legacy no-war schema");
                towns.Capture(snapshot);snapshot.globalSettlementSchema=2;Check(GlobalSettlements.ValidSnapshot(snapshot),"6E migration");towns.Restore(snapshot);
                Check(wars.AtWar(WorldFaction.IronPrincipality)&&!wars.AtWar(WorldFaction.FreeCities),"initial war");
                Check(wars.Enemies(WorldFaction.IronPrincipality,WorldFaction.NorthernUnion)&&!wars.Enemies(WorldFaction.NorthernUnion,WorldFaction.FreeCities),"AI hostility");
                // Set up an existing founded player village, with a hostile army already on its way.
                snapshot.globalRuinsExplored.Add(17);
                snapshot.globalSettlements.Add(new SaveGlobalSettlement{siteId=17,faction=1,level=1,population=8,food=40});towns.Restore(snapshot);
                towns.Capture(snapshot);wars.Capture(snapshot);
                Check(GlobalWars.ValidSnapshot(snapshot),"new schema");
                GlobalRoutes.Find(world,world.Sites[13].Cell,world.Sites[17].Cell,out var route,out int cost);
                snapshot.globalArmies.Add(new SaveWorldArmy{id=1,faction=4,source=13,target=17,soldiers=24,route=route});snapshot.globalArmyNext=2;
                Check(GlobalWars.ValidSnapshot(snapshot),"valid march");
                var allied=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));allied.globalAllianceMask=4;allied.globalTradeAgreements=4;allied.globalRelations[2]=60;
                Check(GlobalWars.ValidSnapshot(allied),"alliance accepted");
                var alliedWars=new GlobalWars(world,towns);alliedWars.Restore(allied);
                Check(alliedWars.Allied(WorldFaction.FreeCities)&&!alliedWars.CanAttack(WorldFaction.FreeCities)&&alliedWars.Enemies(WorldFaction.FreeCities,WorldFaction.IronPrincipality),"allied military assistance");
                // Peace cancels hostilities at arrival. Test via pure snapshot, without debiting a live capital.
                var peace=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));peace.globalWarMask=0;peace.globalTruceUntil[4]=24;peace.globalRelations[4]=-20;
                Check(GlobalWars.ValidSnapshot(peace),"truce accepted");
                var peacefulTowns=new GlobalSettlements(world);peacefulTowns.Restore(peace);var peacefulWars=new GlobalWars(world,peacefulTowns);peacefulWars.Restore(peace);
                Check(!peacefulWars.CanAttack(WorldFaction.IronPrincipality)&&!peacefulWars.Enemies(WorldFaction.IronPrincipality,WorldFaction.Player),"truce blocks attack");
                for(int m=1;m<=GlobalRoutes.Minutes(cost);m++)peacefulWars.CompleteMinute(m);
                Check(peacefulTowns.Owner(17)==WorldFaction.Player,"peaceful arrival cannot capture");
                wars.Restore(snapshot);int travel=GlobalRoutes.Minutes(cost);
                for(int m=1;m<=travel;m++)wars.CompleteMinute(m);
                Check(towns.Owner(17)==WorldFaction.IronPrincipality,"founded village can be lost");
                snapshot.mainCycles=travel;for(int m=1;m<=travel;m++)towns.CompleteMinute(m);towns.Capture(snapshot);wars.Capture(snapshot);
                Check(GlobalSettlements.ValidSnapshot(snapshot)&&GlobalWars.ValidSnapshot(snapshot),"captured founded site serializes");
                // Validate alliance and a broken route. Clone prevents mutating the live army list.
                var invalid=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));invalid.globalAllianceMask=16;Check(!GlobalWars.ValidSnapshot(invalid),"war and alliance incompatible");
                var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));var loadedTowns=new GlobalSettlements(world,travel);loadedTowns.Restore(copy);var loadedWars=new GlobalWars(world,loadedTowns,travel);loadedWars.Restore(copy);
                int next=copy.globalArmyNext;int territory=loadedTowns.TerritoryRevision;
                for(int m=travel+1;m<=travel+960;m++)
                {
                    loadedTowns.CompleteMinute(m);loadedWars.CompleteMinute(m);copy.mainCycles=m;loadedTowns.Capture(copy);loadedWars.Capture(copy);
                    Check(GlobalSettlements.ValidSnapshot(copy)&&loadedWars.Armies.Count<=GlobalWars.MaxArmies,"simulation invariants");
                    if(m%96!=0)continue;Check(GlobalWars.ValidSnapshot(copy),"army route and clock invariants");string json=JsonUtility.ToJson(copy);loadedWars.CompleteMinute(m);loadedWars.Capture(copy);Check(JsonUtility.ToJson(copy)==json,"minute idempotent");
                }
                departures+=copy.globalArmyNext-next;captures+=loadedTowns.TerritoryRevision-territory;
                var round=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(copy));Check(GlobalWars.ValidSnapshot(round),"JSON roundtrip");
                if(round.globalArmies.Count>0){round.globalArmies[0].index=round.globalArmies[0].route.Count;Check(!GlobalWars.ValidSnapshot(round),"invalid route index rejected");}
            }
            for(int soldiers=1;soldiers<=24;soldiers++)for(int defense=0;defense<=1000;defense++)
            {bool win=GlobalConquest.Wins(GlobalWars.AttackPower(soldiers),defense);int alive=GlobalWars.SurvivingAttackers(soldiers,defense,win);Check(alive>=0&&alive<=soldiers,"survivor bounds");}
            Debug.Log($"Global wars: {passed} passed, {failed} failed. AI departures: {departures}, territory changes: {captures}.");
        }
    }
}

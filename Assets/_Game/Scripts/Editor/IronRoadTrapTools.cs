using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class IronRoadTrapTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test iron, roads and traps")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            BuildingDefinition Load(string name)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
            void Cost(BuildingDefinition d,int gold,int wood,int stone)
            {if(!BuildingCatalog.IsValid(d)||!d.TryGetCosts(out var c)){Check(false,"definition");return;}int Get(string k)=>c.TryGetValue(k,out int n)?n:0;Check(d.requiredTownHallLevel==2&&Get(ResourceStock.Gold)==gold&&Get(ResourceStock.Wood)==wood&&Get(ResourceStock.Stone)==stone,d.id+" costs");}
            var mine=Load("IronMine");var smelter=Load("IronSmelter");var road=Load("Road");var pit=Load("WolfPit");
            Cost(mine,50,25,0);Cost(smelter,70,25,30);Cost(pit,100,25,10);
            Check(mine&&mine.isIronMine&&mine.workerSlots==2&&mine.footprint==Vector2Int.one,"mine roles and size");
            Check(smelter&&smelter.isIronSmelter&&smelter.workerSlots==1,"one smelter worker");
            var u=road?road.UpgradeFor(2):null;
            var third=road?road.UpgradeFor(3):null;
            Check(third!=null&&third.model&&third.gold==15&&third.stone==8&&third.wood==0&&Mathf.Approximately(road.RoadSpeedAt(3),1.65f),"paved road level 3");
            Check(u!=null&&u.model&&u.gold==5&&u.stone==4&&u.wood==0&&u.requiredTownHallLevel==2&&Mathf.Approximately(road.RoadSpeedAt(1),1.1f)&&Mathf.Approximately(road.RoadSpeedAt(2),1.3f),"road upgrade speed and costs");
            var m=new IronProduction(true);m.SetReserve(23);m.Dig(59);Check(m.Reserve==23&&m.Buffer==0,"no early mining");m.Dig(1);Check(m.Reserve==3&&m.Buffer==20,"20 ore per 60 seconds");
            Check(m.TakeOre()==5&&m.Buffer==15,"physical shipment");m.Dig(60);Check(m.Reserve==0&&m.Buffer==18,"finite deposit, last partial batch");m.Dig(60);Check(m.Buffer==18,"depleted mine cannot create ore");
            var s=new IronProduction(false);Check(s.AcceptOre(5)==5&&!s.Smelt(20),"partial batch cannot smelt");Check(s.AcceptOre(10)==5&&s.Buffer==10,"smelter capacity");Check(!s.Smelt(19)&&s.Smelt(1)&&s.Buffer==0&&!s.Smelt(20),"one ingot per 10 ore and 20 seconds");
            var stock=new ResourceStock();stock.Credit(ResourceStock.IronOre,10);stock.Credit(ResourceStock.Iron,1);Check(stock.Used==11,"iron occupies shared storage");
            if(pit)
            {
                var go=new GameObject("TrapTest");try
                {
                    var b=go.AddComponent<PlacedBuilding>();const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
                    typeof(PlacedBuilding).GetMethod("Initialize",f).Invoke(b,new object[]{pit,Vector2Int.zero,0});
                    Check(!b.TrapArmed,"unfinished trap inactive");
                    typeof(PlacedBuilding).GetMethod("BeginConstruction",f).Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                    Check(b.TrapArmed,"completed trap armed");
                    typeof(PlacedBuilding).GetMethod("TakeDamage",f).Invoke(b,new object[]{b.MaxHealth*.5f});Check(!b.TrapArmed,"spent trap inactive");
                    typeof(PlacedBuilding).GetMethod("PrepareRepair",f).Invoke(b,null);
                    stock.Credit(ResourceStock.Wood,7);stock.Credit(ResourceStock.Stone,3);
                    var ledger=b.RepairMaterials;while(ledger.TryClaim(stock,out string id,out int amount))ledger.Deliver(id,amount);
                    Check(ledger.Ready,"repair materials delivered");typeof(PlacedBuilding).GetMethod("AdvanceRepair",f).Invoke(b,new object[]{20f});Check(b.TrapArmed,"repair re-arms trap");
                }finally{Object.DestroyImmediate(go);}
            }
            Debug.Log($"Iron, road and trap tests: {pass} passed, {fail} failed. Run Play Mode for routing and visual integration.");
        }
    }
}

using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class TextileDepotCampTools
    {
        [MenuItem("Tools/City Builder/Economy/Test textile, independent depots and camps")]
        public static void Run()
        {
            int pass=0,fail=0;void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var a=new GameObject("TestHall");var b=new GameObject("TestWarehouse");
            try
            {
                var hall=a.AddComponent<PlacedBuilding>();var warehouse=b.AddComponent<PlacedBuilding>();var stock=new ResourceStock();
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                void Register(ResourceStock s,PlacedBuilding obj,int cap,bool h)=>typeof(ResourceStock).GetMethod("RegisterDepot",flags).Invoke(s,new object[]{obj,cap,h});
                Register(stock,hall,10,true);Register(stock,warehouse,20,false);
                var localHall=stock.AtDepot(hall);var localWarehouse=stock.AtDepot(warehouse);
                Check(stock.Capacity==30&&stock.Free==30,"independent capacity sum");
                Check(localHall.Credit(ResourceStock.Wood,8)&&localWarehouse.Credit(ResourceStock.Stone,17),"local deposits");
                Check(localHall.Get(ResourceStock.Stone)==0&&localWarehouse.Get(ResourceStock.Wood)==0&&stock.Get(ResourceStock.Wood)==8&&stock.Get(ResourceStock.Stone)==17,"local inventories independent / HUD sum");
                Check(!localHall.Credit(ResourceStock.Wool,3)&&localHall.Get(ResourceStock.Wool)==0,"local capacity prevents using another depot space");
                Check(stock.Credit(ResourceStock.Food,5)&&stock.Free==0&&localHall.Get(ResourceStock.Food)==2&&localWarehouse.Get(ResourceStock.Food)==3,"global rewards split without overflow");
                Check(stock.ConsumeFood(1.5m)==1.5m&&localHall.GetExact(ResourceStock.Food)==.5m&&localWarehouse.GetExact(ResourceStock.Food)==3,"fractional food consumption");
                Check(stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Stone,5}})&&localWarehouse.Get(ResourceStock.Stone)==12&&localHall.Get(ResourceStock.Stone)==0,"global spending updates real local stock");
                var snap=new SettlementSnapshot();snap.buildings.Add(new SaveBuilding());snap.buildings.Add(new SaveBuilding());
                typeof(ResourceStock).GetMethod("Capture",flags).Invoke(stock,new object[]{snap});
                typeof(ResourceStock).GetMethod("CaptureDepot",flags).Invoke(stock,new object[]{hall,snap.buildings[0]});
                typeof(ResourceStock).GetMethod("CaptureDepot",flags).Invoke(stock,new object[]{warehouse,snap.buildings[1]});
                var restored=new ResourceStock();Register(restored,hall,10,true);Register(restored,warehouse,20,false);
                typeof(ResourceStock).GetMethod("Restore",flags).Invoke(restored,new object[]{snap,new List<PlacedBuilding>{hall,warehouse}});
                Check(restored.AtDepot(hall).Get(ResourceStock.Wood)==8&&restored.AtDepot(warehouse).Get(ResourceStock.Stone)==12&&restored.GetExact(ResourceStock.Food)==3.5m,"round-trip per-depot inventory");
                var textiles=new ResourceStock();textiles.Credit(ResourceStock.Wool,50);var convert=typeof(ResourceStock).GetMethod("TryConvert",flags);
                for(int i=0;i<5;i++)Check((bool)convert.Invoke(textiles,new object[]{ResourceStock.Wool,10,ResourceStock.Fabric,1}),"spinning "+i);
                Check((bool)convert.Invoke(textiles,new object[]{ResourceStock.Fabric,5,ResourceStock.Clothing,1})&&textiles.Get(ResourceStock.Clothing)==1&&textiles.Get(ResourceStock.Wool)==0&&textiles.Get(ResourceStock.Fabric)==0,"50 wool -> 5 fabric -> 1 clothing");
                Check(!(bool)convert.Invoke(textiles,new object[]{ResourceStock.Fabric,5,ResourceStock.Clothing,1}),"no ingredients, no production");
                Check(TextileProduction.ClothingComfort(1,3)==1&&TextileProduction.ClothingComfort(2,3)==2&&TextileProduction.ClothingComfort(0,0)==0&&Mathf.Approximately(TextileProduction.ClothingComfort(1,4),.75f),"average clothing bonus");
                for(int level=1;level<=3;level++)Check(BanditExpedition.Enemies(level).Length==level*2+1&&BanditExpedition.Rewards(level)[ResourceStock.Gold]==250*level,"camp difficulty "+level);
                for(int cycle=0;cycle<=192;cycle++)
                {
                    Check(BanditWorld.IsRaidCycle(cycle)==(cycle==108||cycle==132||cycle==156||cycle==180),"bandit raid schedule "+cycle);
                    Check(SettlementEconomy.IsMajorRaidMinute(cycle)==(cycle>0&&cycle%24==0),"major raid schedule "+cycle);
                    Check(SettlementEconomy.CompletedVisibleTicks(cycle)==(cycle%24)/2,"completed HUD cells "+cycle);
                    Check(!(BanditWorld.IsRaidCycle(cycle)&&SettlementEconomy.IsMajorRaidMinute(cycle)),"exclusive raid schedule "+cycle);
                }
                var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
                foreach(var id in new[]{"sheep_farm","spinnery","weavery"})
                {BuildingDefinition d=null;foreach(var item in catalog.Definitions)if(item&&item.id==id)d=item;Check(BuildingCatalog.IsValid(d)&&d.requiredTownHallLevel==2&&d.workerSlots==(id=="sheep_farm"?4:2),"catalogue "+id);}
            }
            finally{Object.DestroyImmediate(a);Object.DestroyImmediate(b);}
            Debug.Log($"Textile / depot / camps: {pass} passed, {fail} failed.");
        }
    }
}

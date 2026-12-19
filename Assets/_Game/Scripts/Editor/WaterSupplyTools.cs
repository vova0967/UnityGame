using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class WaterSupplyTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test water supply L1-L5")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            var well=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Well.asset");
            bool found=false;if(catalog)foreach(var d in catalog.Definitions)if(d==well)found=true;
            Check(found&&BuildingCatalog.IsValid(well)&&well.MaxLevel==5&&well.requiredTownHallLevel==1&&well.workerSlots==1&&well.footprint==Vector2Int.one,"well in catalogue");
            if(!well)return;
            for(int level=1;level<=5;level++)
            {
                int output=16+(level-1)*8;
                Check(WaterSupply.Output(well,level,0)==0&&WaterSupply.Output(well,level,1)==output&&WaterSupply.Output(well,level,2)==output&&WaterSupply.Output(well,level,99)==output,"staff and output L"+level);
                if(level>1)Check(well.UpgradeFor(level).requiredTownHallLevel==level,"upgrade gate L"+level);
            }
            var stock=new ResourceStock();
            Check(WaterSupply.Serve(stock,6,16)==0&&stock.Get(ResourceStock.Water)==10,"fresh supply and reserve");
            Check(WaterSupply.Serve(stock,6,16)==0&&stock.Get(ResourceStock.Water)==12,"reserve cap");
            Check(WaterSupply.Serve(stock,6,0)==0&&stock.Get(ResourceStock.Water)==6,"reserve when well is idle");
            Check(WaterSupply.Serve(stock,8,0)==2&&stock.Get(ResourceStock.Water)==0,"partial shortage");
            Check(WaterSupply.Serve(stock,0,16)==0&&stock.Get(ResourceStock.Water)==0,"no population, no automatic reserve");
            var full=new ResourceStock();typeof(ResourceStock).GetProperty("Capacity").SetValue(full,4);full.Credit(ResourceStock.Wood,4);
            Check(WaterSupply.Serve(full,4,8)==0&&full.Get(ResourceStock.Wood)==4&&full.Get(ResourceStock.Water)==0,"fresh water with full warehouse");
            Check(WaterSupply.Serve(full,6,2)==4&&full.Get(ResourceStock.Wood)==4,"partial fresh water in full warehouse");
            Check(WaterSupply.Comfort(10,10,false)==0&&WaterSupply.Comfort(10,0,true)==5&&WaterSupply.Comfort(10,5,true)==-15&&WaterSupply.Comfort(10,10,true)==-30&&WaterSupply.Comfort(0,0,true)==0,"grace and happiness");
            var offers=MerchantService.GenerateOffers(123,1);Check(offers.Count==ResourceStock.MaterialIds.Length&&offers.Exists(x=>x.Resource==ResourceStock.Water),"water trade");
            var oldOffers=new List<SaveAmount>();foreach(var offer in offers)if(offer.Resource!=ResourceStock.Water&&offer.Resource!=ResourceStock.Meat)oldOffers.Add(new SaveAmount(offer.Resource,0));
            var valid=typeof(MerchantService).GetMethod("ValidSavedOffers",BindingFlags.Static|BindingFlags.NonPublic);
            Check((bool)valid.Invoke(null,new object[]{oldOffers}),"pre-water trade stock accepted");
            stock.Credit(ResourceStock.Water,7);
            var snap=new SettlementSnapshot{waterMinutes=5,waterDemand=8,waterShortage=2,waterProduction=3};
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(ResourceStock).GetMethod("Capture",flags).Invoke(stock,new object[]{snap});
            var loaded=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snap));
            var restored=new ResourceStock();typeof(ResourceStock).GetMethod("Restore",flags).Invoke(restored,new object[]{loaded,new List<PlacedBuilding>()});
            Check(restored.Get(ResourceStock.Water)==7&&loaded.waterMinutes==5&&loaded.waterDemand==8&&loaded.waterShortage==2&&loaded.waterProduction==3,"water stock and stats save roundtrip");
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1}");Check(legacy.waterMinutes==0&&legacy.waterDemand==0&&legacy.waterShortage==0,"legacy grace defaults");
            Debug.Log($"Water supply: {pass} passed, {fail} failed.");
        }
    }
}

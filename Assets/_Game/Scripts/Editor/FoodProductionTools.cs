using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class FoodProductionTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test food production L1-L5")]
        public static void Run()
        {
            int pass=0,fail=0;void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            if(!catalog){Debug.LogError("Missing building catalogue");return;}
            BuildingDefinition Find(string id){foreach(var d in catalog.Definitions)if(d&&d.id==id)return d;return null;}
            var farm=Find("farm");var field=Find(FoodProduction.GrainFieldId);var mill=Find(FoodProduction.MillId);var bakery=Find(FoodProduction.BakeryId);
            foreach(var d in new[]{field,mill,bakery})Check(BuildingCatalog.IsValid(d)&&d.MaxLevel==5&&d.requiredTownHallLevel==2,"new building definition");
            if(!farm||!field||!mill||!bakery)return;
            Check(FoodProduction.HarvestResource(farm)==ResourceStock.Food&&FoodProduction.HarvestResource(field)==ResourceStock.Grain,"original farm unchanged");
            for(int level=1;level<=5;level++)
            {
                int harvest=8+4*level;var s=new ResourceStock();
                Check(field.FoodForStaff(4,level)==harvest&&field.workerSlots==4,"grain harvest L"+level);
                s.Credit(ResourceStock.Grain,harvest);
                Check(FoodProduction.ProduceForStaff(s,mill,level,0)==0&&s.Get(ResourceStock.Grain)==harvest,"idle mill L"+level);
                Check(FoodProduction.ProduceForStaff(s,mill,level,2)==harvest/2&&s.Get(ResourceStock.Flour)==harvest&&s.Get(ResourceStock.Grain)==0,"mill L"+level);
                Check(FoodProduction.ProduceForStaff(s,bakery,level,2)==harvest/2&&s.Get(ResourceStock.Bread)==harvest/2*5&&s.Get(ResourceStock.Flour)==0,"bakery L"+level);
                Check(FoodProduction.ProduceForStaff(s,bakery,level,2)==0,"no duplicate baking L"+level);
                Check(s.AvailableFood==harvest/2*5&&s.Get(ResourceStock.Food)==0,"bread counts as edible L"+level);
            }
            var capped=new ResourceStock();typeof(ResourceStock).GetProperty("Capacity").SetValue(capped,4);capped.Credit(ResourceStock.Grain,4);
            Check(FoodProduction.ProduceForStaff(capped,mill,1,1)==2&&capped.Free==0,"milling in a full warehouse");
            Check(FoodProduction.ProduceForStaff(capped,bakery,1,1)==0&&capped.Get(ResourceStock.Flour)==4&&capped.Get(ResourceStock.Bread)==0,"blocked baking is atomic");
            var meal=new ResourceStock();meal.Credit(ResourceStock.Food,1);meal.Credit(ResourceStock.Bread,4);
            Check(meal.ConsumeFood(1.25m)==1.25m&&meal.Get(ResourceStock.Bread)==3&&meal.GetExact(ResourceStock.Food)==.75m&&meal.AvailableFood==3.75m,"fractional bread without loss");
            Check(RationPolicy.Serve(meal,RationLevel.Increased,2,out var demand,out var shortage)==RationLevel.Increased&&demand==3m&&shortage==0m&&meal.AvailableFood==.75m,"premium ration includes bread");
            Check(RationPolicy.Serve(meal,RationLevel.Double,1,out demand,out shortage)==RationLevel.Normal&&shortage==.25m&&meal.AvailableFood==0m,"ration fallback and shortage");
            // Old visits retain existing stock. New offers are generated after their old entries.
            var offers=MerchantService.GenerateOffers(123,1);Check(offers.Count==ResourceStock.MaterialIds.Length&&offers.Exists(x=>x.Resource==ResourceStock.Bread)&&offers.Exists(x=>x.Resource==ResourceStock.Grain)&&offers.Exists(x=>x.Resource==ResourceStock.Flour),"trade offers");
            var valid=typeof(MerchantService).GetMethod("ValidSavedOffers",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(int n in new[]{9,11,14})
            {var saved=new List<SaveAmount>();for(int i=0;i<n;i++)saved.Add(new SaveAmount(offers[i].Resource,0));Check((bool)valid.Invoke(null,new object[]{saved}),"saved trade list "+n);}
            // Existing snapshot format stores all integer resources, and fractional food separately.
            var ledger=new ResourceStock();ledger.Credit(ResourceStock.Grain,7);ledger.Credit(ResourceStock.Flour,3);ledger.Credit(ResourceStock.Bread,5);ledger.ConsumeFood(.25m);
            var snap=new SettlementSnapshot();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(ResourceStock).GetMethod("Capture",flags).Invoke(ledger,new object[]{snap});
            var restored=new ResourceStock();typeof(ResourceStock).GetMethod("Restore",flags).Invoke(restored,new object[]{snap,new List<PlacedBuilding>()});
            Check(restored.Get(ResourceStock.Grain)==7&&restored.Get(ResourceStock.Flour)==3&&restored.Get(ResourceStock.Bread)==4&&restored.GetExact(ResourceStock.Food)==.75m,"save round trip");
            Debug.Log($"Food production: {pass} passed, {fail} failed.");
        }
    }
}

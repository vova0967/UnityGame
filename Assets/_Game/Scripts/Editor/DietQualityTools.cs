using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class DietQualityTools
    {
        [MenuItem("Tools/City Builder/Economy/Test diet quality and meat")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            ResourceStock Stock(int food,int bread,int meat)
            {var s=new ResourceStock();s.Credit(ResourceStock.Food,food);s.Credit(ResourceStock.Bread,bread);s.Credit(ResourceStock.Meat,meat);return s;}
            var stock=Stock(12,12,12);
            var meal=stock.ConsumeBalancedFood(12);
            Check(meal.Ordinary==4&&meal.Bread==4&&meal.Meat==4&&DietQuality.Comfort(meal,12)==10&&stock.AvailableFood==24,"balanced three foods");
            stock=Stock(12,12,0);meal=stock.ConsumeBalancedFood(12);
            Check(meal.Ordinary==6&&meal.Bread==6&&DietQuality.Comfort(meal,12)==5,"two foods");
            stock=Stock(0,0,8);meal=stock.ConsumeBalancedFood(8);
            Check(meal.Meat==8&&DietQuality.Comfort(meal,8)==0&&stock.AvailableFood==0,"meat alone sustains residents");
            stock=Stock(2,2,2);meal=stock.ConsumeBalancedFood(12);
            Check(meal.Total==6&&DietQuality.Comfort(meal,12)==0,"no diet bonus during shortage");
            Check(DietQuality.Comfort(new MealComposition(18,1,1),20)==0,"token portions do not qualify");
            Check(DietQuality.Comfort(new MealComposition(12,4,4),20)==10,"20 percent threshold inclusive");
            Check(DietQuality.Comfort(new MealComposition(0,0,0),0)==0,"zero population");
            stock=Stock(1,1,1);
            var served=RationPolicy.Serve(stock,RationLevel.Double,3,out var demand,out var shortage,out meal);
            Check(served==RationLevel.Normal&&demand==3&&shortage==0&&meal.Total==3&&DietQuality.Comfort(meal,demand)==10,"normal fallback with all foods");
            stock=Stock(0,0,2);meal=stock.ConsumeBalancedFood(1.25m);
            Check(meal.Meat==1.25m&&stock.Get(ResourceStock.Meat)==0&&stock.GetExact(ResourceStock.Food)==.75m&&stock.AvailableFood==.75m&&stock.ExactUsed==.75m,"fractional meat conservation");
            int cases=0;bool valid=true;
            for(int f=0;f<=4;f++)for(int b=0;b<=4;b++)for(int m=0;m<=4;m++)for(int q=0;q<=48;q++)
            {
                var s=Stock(f,b,m);decimal wanted=q*.25m,before=s.AvailableFood,used=s.ExactUsed;
                var actual=s.ConsumeBalancedFood(wanted,false);
                valid &= actual.Total==System.Math.Min(before,wanted)&&actual.Ordinary>=0&&actual.Ordinary<=f&&actual.Bread>=0&&actual.Bread<=b&&actual.Meat>=0&&actual.Meat<=m&&s.AvailableFood==before-actual.Total&&s.ExactUsed==used-actual.Total&&s.GetExact(ResourceStock.Food)>=0&&s.GetExact(ResourceStock.Bread)>=0&&s.GetExact(ResourceStock.Meat)>=0;
                cases++;
            }
            Check(valid,"food and storage conserved in "+cases+" combinations");
            var a=new GameObject("DietTestHall");var w=new GameObject("DietTestWarehouse");
            try
            {
                var hall=a.AddComponent<PlacedBuilding>();var warehouse=w.AddComponent<PlacedBuilding>();
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var register=typeof(ResourceStock).GetMethod("RegisterDepot",flags);
                var s=new ResourceStock();register.Invoke(s,new object[]{hall,10,true});register.Invoke(s,new object[]{warehouse,10,false});
                s.AtDepot(hall).Credit(ResourceStock.Food,4);s.AtDepot(hall).Credit(ResourceStock.Meat,2);
                s.AtDepot(warehouse).Credit(ResourceStock.Bread,4);s.AtDepot(warehouse).Credit(ResourceStock.Meat,2);
                meal=s.ConsumeBalancedFood(9);Check(meal.Ordinary==3&&meal.Bread==3&&meal.Meat==3&&s.AvailableFood==3&&s.ExactUsed==3,"mixed meal across depots");
                var snapshot=new SettlementSnapshot{dietRecorded=true,demand="9",shortage="0",dietOrdinary="3",dietBread="3",dietMeat="3"};
                snapshot.buildings.Add(new SaveBuilding());snapshot.buildings.Add(new SaveBuilding());
                typeof(ResourceStock).GetMethod("Capture",flags).Invoke(s,new object[]{snapshot});
                typeof(ResourceStock).GetMethod("CaptureDepot",flags).Invoke(s,new object[]{hall,snapshot.buildings[0]});
                typeof(ResourceStock).GetMethod("CaptureDepot",flags).Invoke(s,new object[]{warehouse,snapshot.buildings[1]});
                var loaded=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));
                var restored=new ResourceStock();register.Invoke(restored,new object[]{hall,10,true});register.Invoke(restored,new object[]{warehouse,10,false});
                typeof(ResourceStock).GetMethod("Restore",flags).Invoke(restored,new object[]{loaded,new List<PlacedBuilding>{hall,warehouse}});
                Check(DietQuality.ValidSnapshot(loaded)&&restored.AvailableFood==3&&restored.Get(ResourceStock.Meat)==1&&restored.AtDepot(warehouse).Get(ResourceStock.Meat)==1,"meal and depot meat save round-trip");
                loaded.dietMeat="4";Check(!DietQuality.ValidSnapshot(loaded),"invalid meal total rejected");
            }
            finally{Object.DestroyImmediate(a);Object.DestroyImmediate(w);}
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1,\"demand\":\"4\",\"shortage\":\"0\"}");
            Check(!legacy.dietRecorded&&DietQuality.ValidSnapshot(legacy),"legacy save has no diet bonus history");
            var sheep=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_SheepFarm.asset");
            Check(sheep&&sheep.MaxLevel==5,"sheep farm definition");
            if(sheep)for(int level=1;level<=5;level++)
            {
                var s=new ResourceStock();int staff=sheep.workerSlots;
                Check(TextileProduction.ProduceForStaff(s,sheep,level,staff)==staff&&s.Get(ResourceStock.Food)==0&&s.Get(ResourceStock.Meat)==staff*(level+2)&&s.Get(ResourceStock.Wool)==staff*(level+1),"unchanged sheep output L"+level);
            }
            var offers=MerchantService.GenerateOffers(123,1);Check(offers.Count==ResourceStock.MaterialIds.Length&&offers.Exists(x=>x.Resource==ResourceStock.Meat),"meat trading");
            var old=new List<SaveAmount>();foreach(var offer in offers)if(offer.Resource!=ResourceStock.Meat)old.Add(new SaveAmount(offer.Resource,offer.Stock));
            var validOffers=typeof(MerchantService).GetMethod("ValidSavedOffers",BindingFlags.Static|BindingFlags.NonPublic);
            Check((bool)validOffers.Invoke(null,new object[]{old}),"2A merchant stock accepted");
            Debug.Log($"Diet quality: {pass} passed, {fail} failed.");
        }
    }
}

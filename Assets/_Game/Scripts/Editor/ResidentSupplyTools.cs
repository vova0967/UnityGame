using System;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class ResidentSupplyTools
    {
        [MenuItem("Tools/City Builder/Economy/Test individual resident supply")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            int cursor=0;
            var meal=ResidentSupply.AllocateMeals(4,1m,new MealComposition(1m,1m,1m),ref cursor);
            bool equal=true;foreach(var m in meal)equal&=m.Total==.75m&&m.Ordinary==.25m&&m.Bread==.25m&&m.Meat==.25m;
            Check(equal,"equal incomplete ration and three food types");
            cursor=0;
            var first=ResidentSupply.AllocateMeals(4,1m,new MealComposition(3.25m,0,0),ref cursor);
            var second=ResidentSupply.AllocateMeals(4,1m,new MealComposition(3.25m,0,0),ref cursor);
            Check(first[0].Total==1m&&first[1].Total==.75m&&second[1].Total==1m&&second[0].Total==.75m,"rotate extra portion");
            cursor=0;
            var eligible=new[]{true,true,true,true};
            var water=ResidentSupply.AllocateSlots(eligible,2,ref cursor);
            Check(water[0]&&water[1]&&!water[2]&&!water[3]&&cursor==2,"first water turn");
            water=ResidentSupply.AllocateSlots(eligible,2,ref cursor);
            Check(!water[0]&&!water[1]&&water[2]&&water[3]&&cursor==0,"second water turn");
            var clothing=ResidentSupply.AllocateSlots(new[]{false,true,false,true},10,ref cursor);
            Check(!clothing[0]&&clothing[1]&&!clothing[2]&&clothing[3],"only residents without clothes");
            Check(ResidentSupply.AllocateSlots(new bool[0],5,ref cursor).Length==0&&cursor==0,"empty settlement");
            foreach(var rate in new[]{.25m,.5m,1m,1.5m,2m})
            for(int n=1;n<=12;n++)for(int q=0;q<=n*rate*4;q++)
            {
                decimal total=q/4m,food=Math.Min(total,Math.Floor(q/3m)/4m),bread=Math.Min(total-food,Math.Floor(q/2m)/4m),meat=total-food-bread;
                var portions=ResidentSupply.AllocateMeals(n,rate,new MealComposition(food,bread,meat),ref cursor);
                decimal f=0,b=0,m=0,min=rate,max=0;bool valid=true;
                foreach(var portion in portions){f+=portion.Ordinary;b+=portion.Bread;m+=portion.Meat;min=Math.Min(min,portion.Total);max=Math.Max(max,portion.Total);valid&=portion.Total<=rate&&portion.Total>=0;}
                Check(valid&&f==food&&b==bread&&m==meat&&max-min<=.25m,"conservation and fairness "+n+"/"+q+"/"+rate);
            }
            var snap=new SettlementSnapshot{foodCursor=2,waterCursor=3,clothingCursor=4};
            snap.residents.Add(new SaveResident{mealRecorded=true,mealDemand="1",mealOrdinary="0.25",mealBread="0.5",mealMeat="0.25",waterRecorded=true,waterReceived=true,hasClothing=true});
            var restored=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snap));
            Check(ResidentSupply.ValidSnapshot(restored)&&restored.foodCursor==2&&restored.waterCursor==3&&restored.clothingCursor==4&&restored.residents[0].waterReceived&&restored.residents[0].mealBread=="0.5","save roundtrip");
            restored.residents[0].mealMeat="1";Check(!ResidentSupply.ValidSnapshot(restored),"reject excessive ration");
            var old=JsonUtility.FromJson<SaveResident>("{\"hasClothing\":true}");
            Check(old.hasClothing&&!old.mealRecorded&&!old.waterRecorded,"legacy no fabricated history");
            Debug.Log($"Resident supply: {pass} passed, {fail} failed.");
        }
    }
}

using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class SeasonalAgricultureTools
    {
        [MenuItem("Tools/City Builder/Economy/Test seasonal agriculture")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var tutorial=SettlementCalendar.FromClock(false,72,30);
            Check(SeasonalAgriculture.ApplyYield(12,tutorial)==12&&SeasonalAgriculture.FieldsOpen(tutorial),"tutorial unaffected");
            int[] percent={100,125,75,0};
            for(int minute=0;minute<192;minute++)
            {
                var date=SettlementCalendar.FromClock(true,minute,30);
                int p=percent[minute/24%4];
                Check(SeasonalAgriculture.YieldPercent(date)==p&&SeasonalAgriculture.FieldsOpen(date)==(p!=0),"season minute "+minute);
                for(int yield=0;yield<=32;yield++)
                    Check(SeasonalAgriculture.ApplyYield(yield,date)==(yield*p+50)/100,"yield "+minute+" / "+yield);
                int ticks=p==0?24-minute%24:24;
                Check(SeasonalAgriculture.WinterDemand(date,12.5m)==ticks*12.5m,"winter demand "+minute);
            }
            var winter=SettlementCalendar.FromClock(true,72,0);
            var summer=SettlementCalendar.FromClock(true,24,0);
            Check(SeasonalAgriculture.ApplyYield(int.MaxValue,summer)==int.MaxValue,"large yield saturates");
            Check(SeasonalAgriculture.ApplyYield(-1,summer)==0,"negative yield ignored");
            // The same old field snapshot fields remain sufficient, including a mature pending crop.
            var legacy=JsonUtility.FromJson<SaveBuilding>("{\"farmWork\":35.5,\"farmFood\":7.25,\"farmPending\":-1}");
            var restored=JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(legacy));
            Check(restored.farmWork==35.5&&restored.farmFood==7.25&&restored.farmPending==-1,"legacy partial field");
            var pending=JsonUtility.FromJson<SaveBuilding>("{\"farmWork\":60,\"farmFood\":12,\"farmPending\":12}");
            Check(pending.farmPending==12&&SeasonalAgriculture.ApplyYield(12,winter)==0,"mature harvest stored independently of winter yield");
            var stock=new ResourceStock();stock.Credit(ResourceStock.Grain,30);stock.Credit(ResourceStock.Flour,5);stock.Credit(ResourceStock.Food,10);
            Check(stock.AvailableFood==10&&SeasonalAgriculture.WinterDemand(winter,2m)==48m,"grain and flour are not edible reserves");
            Debug.Log($"Seasonal agriculture: {pass} passed, {fail} failed.");
        }
    }
}

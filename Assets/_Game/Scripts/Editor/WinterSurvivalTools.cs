using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class WinterSurvivalTools
    {
        [MenuItem("Tools/City Builder/Economy/Test winter survival")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var winter=SettlementCalendar.FromClock(true,3*SettlementCalendar.MinutesPerSeason,0);
            Check(WinterSurvival.Temperature(winter,WeatherKind.Clear)==-8,"winter clear");
            Check(WinterSurvival.Temperature(winter,WeatherKind.Blizzard)==-20,"blizzard");
            Check(WinterSurvival.FuelPercent(-8)==200&&WinterSurvival.FuelPercent(-20)==250,"fuel multipliers");
            Check(WinterSurvival.Temperature(SettlementCalendar.FromClock(false,72,0),WeatherKind.Blizzard)==12,"tutorial");
            Check(WinterSurvival.IllnessMultiplier(-8,false,false,true)==2.5f,"cold no supplies");
            Check(WinterSurvival.IllnessMultiplier(-20,false,false,true)==3.25f,"blizzard no supplies");
            Check(WinterSurvival.IllnessMultiplier(-20,true,true,true)==1f,"both protections");
            Check(WinterSurvival.IllnessMultiplier(-20,false,true,false)==1f,"heating grace");
            foreach(int percent in new[]{100,150,200,250})for(int level=1;level<=5;level++)for(int bonus=0;bonus<=2;bonus+=2)for(int people=0;people<=50;people++)
            {
                int need=HousingComfort.Fuel(people,level,bonus,percent);
                Check(HousingComfort.WarmedByFuel(need,level,bonus,percent)>=people,"full fuel");
                Check(need==0||HousingComfort.WarmedByFuel(need-1,level,bonus,percent)<people,"minimal fuel");
                var warmed=new int[2];int other=people/2;
                int total=need+HousingComfort.Fuel(other,level,bonus,percent);
                for(int budget=0;budget<=total+1;budget++)
                {
                    int used=HousingComfort.Allocate(new[]{people,other},new[]{level,level},budget,1,warmed,bonus,percent);
                    Check(used==Mathf.Min(budget,total)&&warmed[0]<=people&&warmed[1]<=other&&(used!=total||warmed[0]==people&&warmed[1]==other),"allocation");
                }
            }
            for(int m=0;m<SettlementCalendar.MinutesPerYear*10;m++)
            {
                var date=SettlementCalendar.FromClock(true,m,0);
                int start=WinterSurvival.WinterStartMinute(date);
                Check(start>=0&&start<SettlementCalendar.MinutesPerSeason,"winter range");
                for(int i=start;i<SettlementCalendar.MinutesPerSeason;i++)
                {
                    int percent=WinterSurvival.WinterFuelPercent(date,i);
                    var target=SettlementCalendar.FromClock(true,(date.Year-1)*SettlementCalendar.MinutesPerYear+3*SettlementCalendar.MinutesPerSeason+i,0);
                    Check(percent==WinterSurvival.FuelPercent(WinterSurvival.Temperature(target,SettlementWeather.FromDate(target).Kind))&&(percent==200||percent==250),"winter forecast");
                }
            }
            Debug.Log($"Winter survival: {pass} passed, {fail} failed.");
        }
    }
}

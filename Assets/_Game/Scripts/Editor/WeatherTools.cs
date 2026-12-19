using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class WeatherTools
    {
        [MenuItem("Tools/City Builder/World/Test dynamic weather")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool valid,string label){if(valid)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            for(int s=0;s<4;s++)
            {
                var counts=new int[7];
                for(int roll=0;roll<100;roll++)counts[(int)SettlementWeather.Pick((SettlementSeason)s,roll)]++;
                for(int k=0;k<7;k++)Check(counts[k]==SettlementWeather.Weight((SettlementSeason)s,(WeatherKind)k),"weights "+s+" / "+k);
            }
            for(int minute=0;minute<SettlementCalendar.MinutesPerYear*10;minute++)
            {
                var date=SettlementCalendar.FromClock(true,minute,0);
                var first=SettlementWeather.FromDate(date);
                var later=SettlementWeather.FromDate(SettlementCalendar.FromClock(true,minute,59));
                var next=SettlementWeather.FromDate(SettlementCalendar.FromClock(true,minute+SettlementWeather.WindowMinutes-minute%SettlementWeather.WindowMinutes,0));
                if(first.Kind==WeatherKind.Rain||first.Kind==WeatherKind.Thunderstorm)
                {
                    Check(first.SecondsUntilChange==45&&first.Next==WeatherKind.Clear&&later.Kind==WeatherKind.Clear&&later.Next==next.Kind,"short shower "+minute);
                }
                else{
                    Check(first.Kind==later.Kind&&first.Next==later.Next&&first.Next==next.Kind,"stable forecast "+minute);
                    Check(Mathf.Approximately(first.SecondsUntilChange-later.SecondsUntilChange,59),"countdown "+minute);
                }
                Check(SettlementWeather.Weight(date.Season,first.Kind)>0,"season eligibility "+minute);
                for(int k=0;k<7;k++)for(int y=0;y<=32;y++)
                {
                    var kind=(WeatherKind)k;
                    int expected=(y*SeasonalAgriculture.YieldPercent(date)*SettlementWeather.YieldPercent(kind)+5000)/10000;
                    Check(SettlementWeather.FarmYield(y,date,kind)==expected,"yield "+minute+" / "+k+" / "+y);
                }
            }
            var tutorial=SettlementCalendar.FromClock(false,400,40);
            Check(SettlementWeather.FromDate(tutorial).Kind==WeatherKind.Clear&&SettlementWeather.FarmYield(12,tutorial,WeatherKind.Drought)==12,"tutorial unchanged");
            Check(SettlementWeather.FromDate(SettlementCalendar.FromClock(true,0,0)).Kind==WeatherKind.Clear,"calm start");
            Check(SettlementWeather.FarmYield(int.MaxValue,SettlementCalendar.FromClock(true,24,0),WeatherKind.Rain)==int.MaxValue,"large yield saturates");
            Check(SettlementWeather.FarmYield(-1,SettlementCalendar.FromClock(true,24,0),WeatherKind.Rain)==0,"negative yield ignored");
            Check(Resources.Load<Shader>("WeatherParticles")!=null,"weather shader in Resources");
            Debug.Log($"Dynamic weather: {pass} passed, {fail} failed. Use the Play Mode preview commands to inspect rendering.");
        }
        static void Preview(WeatherKind? kind)
        {
            if(!EditorApplication.isPlaying){Debug.LogWarning("Enter Play Mode first.");return;}
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!grid){Debug.LogWarning("WorldGrid not found.");return;}
            grid.PreviewWeatherVisuals(kind);
            Debug.Log(kind.HasValue?"Visual weather preview: "+SettlementWeather.Name(kind.Value):"Visual preview disabled; calendar controls weather again.");
        }
        [MenuItem("Tools/City Builder/World/Weather preview/Clear (Play Mode)")] public static void Clear()=>Preview(WeatherKind.Clear);
        [MenuItem("Tools/City Builder/World/Weather preview/Rain (Play Mode)")] public static void Rain()=>Preview(WeatherKind.Rain);
        [MenuItem("Tools/City Builder/World/Weather preview/Thunderstorm (Play Mode)")] public static void Thunderstorm()=>Preview(WeatherKind.Thunderstorm);
        [MenuItem("Tools/City Builder/World/Weather preview/Fog (Play Mode)")] public static void Fog()=>Preview(WeatherKind.Fog);
        [MenuItem("Tools/City Builder/World/Weather preview/Drought (Play Mode)")] public static void Drought()=>Preview(WeatherKind.Drought);
        [MenuItem("Tools/City Builder/World/Weather preview/Snowfall (Play Mode)")] public static void Snowfall()=>Preview(WeatherKind.Snowfall);
        [MenuItem("Tools/City Builder/World/Weather preview/Blizzard (Play Mode)")] public static void Blizzard()=>Preview(WeatherKind.Blizzard);
        [MenuItem("Tools/City Builder/World/Weather preview/Return to calendar (Play Mode)")] public static void Calendar()=>Preview(null);
    }
}

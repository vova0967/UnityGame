using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SeasonalEventTools
    {
        [MenuItem("Tools/City Builder/World/Test seasonal events")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var tutorial=SettlementCalendar.FromClock(false,60,0);
            Check(SeasonalEvents.FromDate(tutorial).Active==SeasonalEventKind.None,"tutorial events off");
            Check(SeasonalEvents.ApplyYield(12,SeasonalEvents.ClimateScale(tutorial,WeatherKind.Drought,SeasonalEventKind.Pests))==12,"tutorial yield");
            for(int year=1;year<=100;year++)for(int season=0;season<4;season++)
            {
                int offset=(year-1)*SettlementCalendar.MinutesPerYear+season*SettlementCalendar.MinutesPerSeason;
                var scheduled=SeasonalEvents.FromDate(SettlementCalendar.FromClock(true,offset,0)).Scheduled;
                int start=SeasonalEvents.StartMinute((SettlementSeason)season);
                for(int minute=0;minute<SettlementCalendar.MinutesPerSeason;minute++)
                {
                    var date=SettlementCalendar.FromClock(true,offset+minute,0);
                    var state=SeasonalEvents.FromDate(date);
                    var expected=minute>=start&&minute<start+SeasonalEvents.DurationMinutes?scheduled:SeasonalEventKind.None;
                    Check(state.Scheduled==scheduled&&state.Active==expected,"stable schedule and duration");
                    Check(state.SecondsRemaining>=0&&state.SecondsRemaining<=240,"event countdown");
                    var weather=SettlementWeather.FromDate(date).Kind;
                    int scale=SeasonalEvents.ClimateScale(date,weather,state.Active);
                    int expectedScale=SeasonalAgriculture.YieldPercent(date)*SettlementWeather.YieldPercent(weather)*state.YieldPercent;
                    Check(scale==expectedScale,"combined multiplier");
                    for(int y=0;y<=32;y++)
                    {
                        int harvest=SeasonalEvents.ApplyYield(y,scale);
                        Check(harvest==(int)(((long)y*expectedScale+500000L)/1000000L),"yield rounding");
                        Check(season!=3||harvest==0,"winter closed");
                    }
                }
                var before=SeasonalEvents.FromDate(SettlementCalendar.FromClock(true,offset+start-1,59.9f));
                var after=SeasonalEvents.FromDate(SettlementCalendar.FromClock(true,offset+start+SeasonalEvents.DurationMinutes,0));
                Check(before.Active==SeasonalEventKind.None&&after.Active==SeasonalEventKind.None,"exact boundaries");
                Check(season!=2||scheduled==SeasonalEventKind.HarvestFestival,"annual festival");
                Check(year!=1||season!=0||scheduled==SeasonalEventKind.None,"first spring safe");
            }
            int[] summer=new int[6];int flood=0,epidemic=0;
            for(int roll=0;roll<100;roll++)
            {
                summer[(int)SeasonalEvents.Pick(2,SettlementSeason.Summer,roll)]++;
                if(SeasonalEvents.Pick(2,SettlementSeason.Spring,roll)==SeasonalEventKind.Flood)flood++;
                if(SeasonalEvents.Pick(2,SettlementSeason.Winter,roll)==SeasonalEventKind.Epidemic)epidemic++;
            }
            Check(summer[0]==40&&summer[2]==35&&summer[3]==25&&flood==35&&epidemic==35,"event weights");
            Check(SeasonalEvents.HappinessBonus(SeasonalEventKind.HarvestFestival)==8,"festival comfort");
            Check(SeasonalEvents.IllnessMultiplier(SeasonalEventKind.Epidemic)==2f,"epidemic risk");
            Check(SeasonalEvents.ApplyYield(int.MaxValue,1650000)==int.MaxValue,"saturation");
            Debug.Log($"Seasonal events: {pass} passed, {fail} failed.");
        }
    }
}

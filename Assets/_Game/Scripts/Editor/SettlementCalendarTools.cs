using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SettlementCalendarTools
    {
        [MenuItem("Tools/City Builder/World/Test settlement calendar")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            Check(SettlementCalendar.MinutesPerDay==2&&SettlementCalendar.MinutesPerSeason==24&&SettlementCalendar.MinutesPerYear==96,"calendar matches economic clock");
            var tutorial=SettlementCalendar.FromClock(false,400,59);
            Check(!tutorial.Started&&tutorial.Year==1&&tutorial.Season==SettlementSeason.Spring&&tutorial.Day==1&&tutorial.SeasonProgress==0,"tutorial never advances calendar");
            for(int minute=0;minute<960;minute++)
            {
                var d=SettlementCalendar.FromClock(true,minute,30f);
                Check(d.Year==1+minute/96&&(int)d.Season==minute/24%4&&d.Day==1+minute%24/2&&d.DayOfYear==1+minute%96/2,"date at minute "+minute);
                Check(d.SecondsUntilSeason>0&&d.SecondsUntilSeason<=1440&&d.SeasonProgress>=0&&d.SeasonProgress<1,"progress at minute "+minute);
                Check(SettlementEconomy.CompletedVisibleTicks(minute)==d.Day-1,"raid meter remains synchronized at minute "+minute);
                if(SettlementEconomy.IsMajorRaidMinute(minute))Check(d.Day==1&&d.MinuteOfSeason==0,"new season at major raid boundary");
            }
            var last=SettlementCalendar.FromClock(true,95,59.9f);var next=SettlementCalendar.FromClock(true,96,0);
            Check(last.Year==1&&last.Season==SettlementSeason.Winter&&last.Day==12&&last.NextSeason==SettlementSeason.Spring&&last.NextSeasonYear==2&&next.Year==2&&next.Season==SettlementSeason.Spring&&next.Day==1,"year rollover");
            Check(SettlementCalendar.FromClock(true,-1,float.NaN).SecondsIntoMinute==0&&SettlementCalendar.FromClock(true,0,100f).SecondsIntoMinute<60,"sanitize inputs");
            var far=SettlementCalendar.FromClock(true,int.MaxValue,59f);Check(far.Year>0&&far.Day>=1&&far.Day<=12&&far.SecondsUntilSeason>0,"large clock does not overflow");
            // The calendar is derived from exactly the same fields already saved in older versions.
            var old=JsonUtility.FromJson<SettlementSnapshot>("{\"startup\":true,\"mainCycles\":71,\"cycle\":100,\"elapsed\":17.5}");
            var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(old));
            var before=SettlementCalendar.FromClock(old.startup,old.mainCycles,old.elapsed);
            var after=SettlementCalendar.FromClock(copy.startup,copy.mainCycles,copy.elapsed);
            Check(before.Season==SettlementSeason.Autumn&&before.Day==12&&before.Year==1&&after.ShortLabel==before.ShortLabel&&after.SecondsUntilSeason==before.SecondsUntilSeason,"legacy save and JSON roundtrip");
            Check(before.Description(true,false,false).Contains("рейд")&&before.Description(false,true,false).Contains("пауза"),"pause status");
            Debug.Log($"Settlement calendar: {pass} passed, {fail} failed.");
        }
    }
}

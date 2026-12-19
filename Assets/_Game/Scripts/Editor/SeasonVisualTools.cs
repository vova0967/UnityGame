using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class SeasonVisualTools
    {
        [MenuItem("Tools/City Builder/World/Test seasonal visuals")]
        public static void Test()
        {
            int pass=0, fail=0;
            void Check(bool valid,string label) { if(valid) pass++; else { fail++; Debug.LogError("FAIL: "+label); } }
            bool Equal(Vector4 a,Vector4 b) => (a-b).sqrMagnitude < .000001f;
            var spring=SeasonAppearance.ForSeason(SettlementSeason.Spring);
            var winter=SeasonAppearance.ForSeason(SettlementSeason.Winter);
            Check(Equal(SeasonAppearance.FromDate(SettlementCalendar.FromClock(false,400,0)).Weights,spring.Weights),"tutorial spring");
            Check(Equal(SeasonAppearance.FromDate(SettlementCalendar.FromClock(true,0,0)).Weights,spring.Weights),"first spring has no melting snow");
            for(int year=0;year<4;year++) for(int season=0;season<4;season++)
            {
                int minute=year*SettlementCalendar.MinutesPerYear+season*SettlementCalendar.MinutesPerSeason;
                var target=SeasonAppearance.ForSeason((SettlementSeason)season);
                var previous=SeasonAppearance.ForSeason((SettlementSeason)((season+3)%4));
                bool initial=year==0&&season==0;
                Check(Equal(SeasonAppearance.FromDate(SettlementCalendar.FromClock(true,minute,0)).Weights,initial?target.Weights:previous.Weights),"boundary continuity "+minute);
                Check(Equal(SeasonAppearance.FromDate(SettlementCalendar.FromClock(true,minute+1,0)).Weights,initial?target.Weights:Vector4.Lerp(previous.Weights,target.Weights,.5f)),"mid-transition "+minute);
                Check(Equal(SeasonAppearance.FromDate(SettlementCalendar.FromClock(true,minute+2,0)).Weights,target.Weights),"end transition "+minute);
                for(int second=0;second<120;second++)
                {
                    var a=SeasonAppearance.FromDate(SettlementCalendar.FromClock(true,minute+second/60,second%60));
                    Check(Mathf.Abs(a.Weights.x+a.Weights.y+a.Weights.z+a.Weights.w-1f)<.00001f&&a.Snow>=0&&a.Snow<=1&&a.LeafRetention>=.019f&&a.LeafRetention<=1,"normalized state "+minute+":"+second);
                }
            }
            var original=new Color(.26f,.51f,.18f,.8f);
            Check(spring.Foliage(original,false,.3f)==original,"spring restores original foliage");
            Check(winter.LeafRetention<.03f&&winter.Foliage(original,true,.5f).g>original.g,"winter pine retains color under frost");
            Check(Resources.Load<Shader>("SeasonGroundBake")!=null,"ground bake shader in Resources");
            Check(Resources.Load<Shader>("SeasonRoofSnow")!=null,"roof snow shader in Resources");
            Debug.Log($"Seasonal visuals: {pass} passed, {fail} failed. Use the Play Mode preview commands to inspect rendering.");
        }
        static void Preview(SettlementSeason? season)
        {
            if(!EditorApplication.isPlaying){Debug.LogWarning("Enter Play Mode first.");return;}
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!grid){Debug.LogWarning("WorldGrid not found.");return;}
            grid.PreviewSeasonVisuals(season);
            Debug.Log(season.HasValue?"Visual season preview: "+SettlementCalendar.Name(season.Value):"Visual preview disabled; calendar controls season again.");
        }
        [MenuItem("Tools/City Builder/World/Season preview/Spring (Play Mode)")] public static void Spring()=>Preview(SettlementSeason.Spring);
        [MenuItem("Tools/City Builder/World/Season preview/Summer (Play Mode)")] public static void Summer()=>Preview(SettlementSeason.Summer);
        [MenuItem("Tools/City Builder/World/Season preview/Autumn (Play Mode)")] public static void Autumn()=>Preview(SettlementSeason.Autumn);
        [MenuItem("Tools/City Builder/World/Season preview/Winter (Play Mode)")] public static void Winter()=>Preview(SettlementSeason.Winter);
        [MenuItem("Tools/City Builder/World/Season preview/Return to calendar (Play Mode)")] public static void Calendar()=>Preview(null);
    }
}

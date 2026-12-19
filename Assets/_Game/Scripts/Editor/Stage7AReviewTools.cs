using UnityEngine;
using UnityEditor;
using System;
using System.Collections.Generic;
namespace CityBuilder.EditorTools
{
    public static class Stage7AReviewTools
    {
        [MenuItem("Tools/City Builder/Diagnostics/Test 7A review")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("7A FAIL: "+label);}}
            Check(WinterSurvival.FuelPercent(18)==0&&WinterSurvival.FuelPercent(17)==100,"warm threshold");
            Check(WinterSurvival.FuelPercent(-8)==200&&WinterSurvival.FuelPercent(-20)==250,"winter unchanged");
            for(int level=1;level<=5;level++)for(int people=0;people<=50;people++)for(int bonus=0;bonus<=2;bonus+=2)
            {
                Check(HousingComfort.Fuel(people,level,bonus,0)==0,"summer no fuel");
                int[] warmed=new int[2];int used=HousingComfort.Allocate(new[]{people,people/2},new[]{level,level},0,0,warmed,bonus,0);
                Check(used==0&&warmed[0]==people&&warmed[1]==people/2,"summer free warmth");
            }
            foreach(int first in new[]{1,5,10})foreach(int growth in new[]{0,1,3,6})
            {
                int old=0;for(int wave=1;wave<=200;wave++)
                {
                    int n=RaidService.RaidSize(wave,first,growth);Check(n>=old&&n>=1&&n<=80,"raid monotone/bounded");
                    if(wave<=12)Check(n==Mathf.Clamp(first+(wave-1)*growth,1,80),"early raid unchanged");old=n;
                }
            }
            Check(RaidService.RaidSize(int.MaxValue,5,int.MaxValue)==80,"raid overflow guard");
            Check(PointerUI.DragThreshold(480)==12&&Mathf.Approximately(PointerUI.DragThreshold(1080),19.44f),"mobile input slop");
            Check(GlobalWars.DispatchInterval==18,"NPC pacing");
            Check(Attribute.IsDefined(typeof(GlobalRouteGraphic),typeof(RequireComponent))&&Attribute.IsDefined(typeof(GlobalMapSurface),typeof(RequireComponent)),"map graphic requirements");
            Check(typeof(GlobalExpeditions).GetMethod("ValidSnapshot",new[]{typeof(SettlementSnapshot)})!=null,"public snapshot validator");
            var ids=new HashSet<string>();foreach(string guid in AssetDatabase.FindAssets("t:BuildingDefinition",new[]{"Assets/_Game/Data/Buildings"}))
            {
                var d=AssetDatabase.LoadAssetAtPath<BuildingDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                Check(d&&BuildingCatalog.IsValid(d),"building definition "+guid);if(d)Check(ids.Add(d.id),"unique building ID "+d.id);
            }
            Debug.Log($"WildTown 7A: {pass} passed, {fail} failed. Play Mode and Android tests still required.");
        }
    }
}

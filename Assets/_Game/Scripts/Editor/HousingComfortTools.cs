using UnityEditor;
using UnityEngine;
using CityBuilder;
namespace CityBuilder.EditorTools
{
    public static class HousingComfortTools
    {
        [MenuItem("Tools/City Builder/Economy/Test housing comfort and heating")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            for(int level=1;level<=5;level++)
            {
                int p=HousingComfort.PeoplePerWood(level);
                Check(p==level+3&&HousingComfort.Quality(level)==(level-1)*2&&HousingComfort.Fuel(0,level)==0&&HousingComfort.Fuel(p,level)==1&&HousingComfort.Fuel(p+1,level)==2,"level "+level);
            }
            var people=new[]{5,6,0};var levels=new[]{1,3,5};var warm=new int[3];
            Check(HousingComfort.Allocate(people,levels,3,0,warm)==3&&warm[0]==5&&warm[1]==6&&warm[2]==0,"full heating");
            Check(HousingComfort.Allocate(people,levels,1,0,warm)==1&&warm[0]==4&&warm[1]==0,"first house priority");
            Check(HousingComfort.Allocate(people,levels,1,1,warm)==1&&warm[0]==0&&warm[1]==6,"rotating priority");
            Check(HousingComfort.Allocate(people,levels,2,0,warm)==2&&warm[0]==4&&warm[1]==6,"one fuel per house per round");
            Check(HousingComfort.Allocate(people,levels,0,0,warm)==0&&warm[0]==0&&warm[1]==0,"no fuel");
            Check(HousingComfort.HeatBonus(10,10,true)==5&&HousingComfort.HeatBonus(10,5,true)==-8&&HousingComfort.HeatBonus(10,0,true)==-15&&HousingComfort.HeatBonus(10,0,false)==0&&HousingComfort.HeatBonus(0,0,true)==0,"heating comfort");
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1}");
            Check(legacy.heatMinutes==0&&legacy.heatDemand==0,"legacy grace");
            var saved=new SettlementSnapshot{heatMinutes=5,heatDemand=11,heatServed=10,heatFuelDemand=3,heatFuelUsed=2};saved.residents.Add(new SaveResident{heatedLastMinute=true});
            var loaded=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(saved));
            Check(loaded.heatMinutes==5&&loaded.heatDemand==11&&loaded.heatServed==10&&loaded.heatFuelDemand==3&&loaded.heatFuelUsed==2&&loaded.residents[0].heatedLastMinute,"heat save roundtrip");
            Debug.Log($"Housing comfort: {pass} passed, {fail} failed.");
        }
    }
}

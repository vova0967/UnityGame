using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class LeisureServiceTools
    {
        [MenuItem("Tools/City Builder/Economy/Test tavern and leisure L1-L5")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            var tavern=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Tavern.asset");
            bool found=false;if(catalog&&tavern)foreach(var d in catalog.Definitions)if(d==tavern)found=true;
            Check(found&&BuildingCatalog.IsValid(tavern)&&tavern.category==BuildingCategory.Entertainment&&tavern.MaxLevel==5&&tavern.requiredTownHallLevel==2&&tavern.workerSlots==2&&tavern.footprint==new Vector2Int(2,2)&&tavern.upkeepGold==2,"tavern definition");
            if(tavern)
            {
                Check(tavern.prefab&&BuildingModelFactory.TryBounds(tavern.prefab.transform,tavern.prefab.GetComponentsInChildren<Renderer>(true),out _),"visible prefab");
                for(int l=1;l<=5;l++)
                {
                    int capacity=8+4*(l-1);
                    Check(LeisureService.Capacity(tavern,l,0)==0&&LeisureService.Capacity(tavern,l,1)==capacity&&LeisureService.Capacity(tavern,l,2)==capacity*2&&LeisureService.Capacity(tavern,l,99)==capacity*2,"capacity L"+l);
                    if(l>1)Check(tavern.UpgradeFor(l).requiredTownHallLevel==l,"hall gate L"+l);
                }
            }
            var eligible=new[]{true,false,true,true,true};var rested=new bool[5];int cursor=0;
            Check(LeisureService.Allocate(eligible,2,ref cursor,rested)==2&&rested[0]&&rested[2]&&!rested[1]&&!rested[3]&&cursor==3,"first turn, skip sick");
            Check(LeisureService.Allocate(eligible,2,ref cursor,rested)==2&&rested[3]&&rested[4]&&!rested[0]&&cursor==0,"next residents, no stale flag");
            Check(LeisureService.Allocate(eligible,100,ref cursor,rested)==4&&!rested[1],"no double service");
            Check(LeisureService.Allocate(eligible,0,ref cursor,rested)==0&&System.Array.TrueForAll(rested,x=>!x),"no staff clears service");
            Check(LeisureService.Allocate(new bool[0],20,ref cursor,new bool[0])==0&&cursor==0,"empty settlement");
            Check(LeisureService.Comfort(40,0)==0&&LeisureService.Comfort(40,16)==4&&LeisureService.Comfort(40,40)==10&&LeisureService.Comfort(40,100)==10&&LeisureService.Comfort(0,0)==0,"bounded optional bonus");
            var snap=new SettlementSnapshot{leisureDemand=40,leisureServed=16,leisureCursor=16};snap.residents.Add(new SaveResident{restedLastMinute=true});
            var loaded=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snap));
            Check(loaded.leisureDemand==40&&loaded.leisureServed==16&&loaded.leisureCursor==16&&loaded.residents[0].restedLastMinute,"save roundtrip");
            var legacy=JsonUtility.FromJson<SettlementSnapshot>("{\"version\":1}");Check(legacy.leisureDemand==0&&legacy.leisureServed==0&&legacy.leisureCursor==0,"legacy defaults");
            Debug.Log($"Tavern / leisure: {pass} passed, {fail} failed.");
        }
    }
}

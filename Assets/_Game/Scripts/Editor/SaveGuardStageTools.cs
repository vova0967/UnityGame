using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SaveGuardStageTools
    {
        [MenuItem("Tools/City Builder/Army/Test guards, gates and save snapshot")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            Check(DefenseTopology.BlocksHostileEntry(DefenseKind.Gate),"enemy cannot enter an open or closed gate");
            Check(DefenseTopology.BlocksHostileEntry(DefenseKind.Wall)&&DefenseTopology.BlocksHostileEntry(DefenseKind.Tower),"enemy barriers");
            Check(!DefenseTopology.BlocksHostileEntry(DefenseKind.None),"normal cell is not a defense barrier");
            for(int q=0;q<4;q++)Check(DefenseTopology.AllowsPassage(DefenseKind.Gate,q,q%2==0?Vector2Int.up:Vector2Int.right),"friendly passage rotation "+q);
            var snapshot=new SettlementSnapshot{food="5.25",cycle=13,mainCycles=12,wave=1,startup=true};snapshot.stock.Add(new SaveAmount(ResourceStock.Wood,10));snapshot.Refund(ResourceStock.Wood,5);snapshot.Refund(ResourceStock.Food,1);
            snapshot.buildings.Add(new SaveBuilding{id="outpost",complete=true,health=125,anchor=new Vector2Int(80,81)});snapshot.guards.Add(new SaveGuard{source=0,post=0,unit=0,treatment=70,treating=true,clinic=0});
            var read=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(snapshot));
            Check(SettlementSnapshot.Parse(read.food)==6.25m&&SettlementSnapshot.Dictionary(read.stock)[ResourceStock.Wood]==15,"decimal food and refunds survive JSON");
            Check(read.buildings.Count==1&&read.buildings[0].health==125&&read.buildings[0].anchor==new Vector2Int(80,81)&&!read.buildings[0].hasRepair,"building snapshot and optional ledger flags");
            Check(read.guards.Count==1&&read.guards[0].treatment==70&&read.guards[0].treating,"warrior treatment survives JSON");
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&grid&&grid.Ready&&!grid.RaidActive&&!grid.Economy.GameOver)
            {
                try
                {
                    var capture=typeof(WorldGrid).GetMethod("CaptureSnapshot",BindingFlags.Instance|BindingFlags.NonPublic);
                    var validate=typeof(WorldGrid).GetMethod("ValidateSnapshot",BindingFlags.Instance|BindingFlags.NonPublic);
                    var data=(SettlementSnapshot)capture.Invoke(grid,null);var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(data));
                    var panel=Object.FindFirstObjectByType<BuildPanel>(FindObjectsInactive.Include);validate.Invoke(grid,new object[]{copy,panel?panel.catalog:null});
                    Check(copy.buildings.Count==grid.PlacedBuildings.Count&&copy.residents.Count==grid.Economy.Residents&&copy.wave==grid.Raids.Wave,"live save JSON validates without changing world");
                    foreach(var b in grid.PlacedBuildings)if(b&&b.Definition.defenseKind==DefenseKind.Gate)
                    {
                        foreach(var d in RoadNetwork.Directions)if(grid.Inside(b.Anchor+d))Check(!grid.Raids.CanEnter(b.Anchor+d,b.Anchor),"live hostile gate blocked "+d);
                    }
                    foreach(var b in grid.PlacedBuildings)if(b&&b.Roster!=null){int reserved=0;foreach(var u in b.Roster.Units)if(u.Assigned)reserved++;int recorded=copy.guards.FindAll(g=>g.source==grid.PlacedBuildingsIndexForTest(b)).Count;Check(recorded==reserved,"guard assignment ledger");}
                }
                catch(System.Exception e){Check(false,"live snapshot: "+e);}
            }
            Debug.Log($"Save/guard checks: {pass} passed, {fail} failed.");
        }
        static int PlacedBuildingsIndexForTest(this WorldGrid grid,PlacedBuilding b){for(int i=0;i<grid.PlacedBuildings.Count;i++)if(grid.PlacedBuildings[i]==b)return i;return -1;}
    }
}

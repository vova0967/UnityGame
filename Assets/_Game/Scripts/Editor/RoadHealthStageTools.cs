using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class RoadHealthStageTools
    {
        [MenuItem("Tools/City Builder/Settlement/Test roads, housing and health settings")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            BuildingDefinition Load(string n)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+n+".asset");
            var road=Load("Road");var gate=Load("WoodenGate");var wall=Load("Palisade");var clinic=Load("Clinic");var hall=Load("TownHall");var warehouse=Load("Warehouse");
            Check(road&&road.isRoad&&road.footprint==Vector2Int.one&&Mathf.Approximately(road.roadSpeedMultiplier,1.1f),"road definition");
            Check(WorldGrid.CanShareRoadAndGate(road,gate)&&WorldGrid.CanShareRoadAndGate(gate,road),"road/gate overlap allowed in both orders");
            Check(!WorldGrid.CanShareRoadAndGate(road,road)&&!WorldGrid.CanShareRoadAndGate(road,wall)&&!WorldGrid.CanShareRoadAndGate(road,hall)&&!WorldGrid.CanShareRoadAndGate(gate,gate),"other overlaps rejected");
            Check(WallExtensionControls.Supports(road)&&WallExtensionControls.Supports(wall)&&!WallExtensionControls.Supports(gate),"chain placement types");
            Check(clinic&&clinic.treatmentSlots==4&&clinic.footprint==new Vector2Int(2,2)&&clinic.workerRole==WorkerRole.Healer&&clinic.workerSlots==1,"clinic definition");
            foreach(WorkerRole role in System.Enum.GetValues(typeof(WorkerRole)))
                Check(WorkerService.CanFallIll(role)==(role!=WorkerRole.Healer),"illness eligibility: "+role);
            if(clinic&&clinic.TryGetCosts(out var costs))Check(costs[ResourceStock.Gold]==100&&costs[ResourceStock.Wood]==25&&costs[ResourceStock.Stone]==30,"clinic price");
            Check(clinic&&Mathf.Approximately(clinic.constructionSeconds,30),"clinic construction duration");
            Check(hall&&warehouse&&!hall.rearEntrance&&warehouse.rearEntrance,"single hall entrance, two warehouse entrances");
            foreach(var name in new[]{"Oak","Pine","Rock","Boulder"})
            {
                var d=AssetDatabase.LoadAssetAtPath<NatureDefinition>("Assets/_Game/Data/Environment/ND_"+name+".asset");
                Check(d&&d.minimumStock>0&&d.minimumStock<=d.stock&&(d.kind==NatureKind.Tree?d.minimumStock>=40&&d.stock<=90:d.minimumStock>=60&&d.stock<=200),"resource range "+name);
            }
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&grid&&grid.Ready)
            {
                Check(grid.Economy.Residents<=grid.Economy.HousingCapacity,"housing capacity");
                Check(grid.Economy.Employed<=grid.Economy.Residents,"employment capacity");
                Check(Mathf.Approximately(grid.unitSpeed,1.4f),"unit speed");
                foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete)
                {
                    if(b.Definition.isRoad)
                    {
                        Check(grid.RoadAt(b.Anchor)==b&&Mathf.Approximately(RoadNetwork.Speed(grid,b.Anchor),b.Definition.RoadSpeedAt(b.Level)),"road occupancy and speed");
                        Check(grid.CheckCells(b.Anchor,Vector2Int.one)==PlacementResult.Occupied,"road blocks generic placement");
                        var top=grid.BuildingAt(b.Anchor);
                        if(top!=b)
                        {
                            Check(top&&top.Definition.defenseKind==DefenseKind.Gate,"gate occupies independent layer");
                            if(top&&top.Definition.defenseKind==DefenseKind.Gate)
                            {
                                int mask=RoadNetwork.Mask(grid,b.Anchor);
                                for(int i=0;i<4;i++)if(!DefenseTopology.AllowsPassage(DefenseKind.Gate,top.QuarterTurns,RoadNetwork.Directions[i]))
                                    Check((mask&(1<<i))==0&&!grid.CanStep(b.Anchor,b.Anchor+RoadNetwork.Directions[i]),"gate sides block connections and walking");
                            }
                        }
                    }
                    if(b.Definition.treatmentSlots>0)
                    {
                        Check(grid.Workers.ClinicLoad(b)<=b.Definition.treatmentSlots,"clinic patient cap");
                        var healer=grid.Workers.ForBuilding(b);
                        if(healer!=null&&healer.Role==WorkerRole.Healer&&healer.Resident!=null)
                            Check(!healer.Resident.Sick&&healer.Resident.SickSeconds==0,"assigned healer is healthy");
                    }
                    if(!b.Definition.isRoad&&b.Definition.defenseKind==DefenseKind.None)Check(GridRoute.Adjacent(BuildingEntrances.Cell(b),b.Anchor,b.Footprint),"entrance adjacency");
                }
            }
            Debug.Log($"Road/health settings: {pass} passed, {fail} failed. Full behaviour requires Play Mode testing.");
        }
    }
}

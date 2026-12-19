using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class EntranceNavigationTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test entrances and diagonal navigation")]
        public static void Test()
        {
            if(EditorApplication.isPlaying){Debug.LogWarning("Run this isolated test outside Play Mode.");return;}
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var root=new GameObject("Entrance navigation isolated test"){hideFlags=HideFlags.HideAndDontSave};
            var definitions=new List<BuildingDefinition>();
            BuildingDefinition Def(string id,Vector2Int size,DefenseKind defense=DefenseKind.None,bool road=false,bool pit=false)
            {
                var d=ScriptableObject.CreateInstance<BuildingDefinition>();definitions.Add(d);d.id=id;d.footprint=size;d.defenseKind=defense;d.isRoad=road;d.isWolfPit=pit;return d;
            }
            try
            {
                var grid=root.AddComponent<WorldGrid>();
                var land=(bool[,])typeof(WorldGrid).GetField("unlocked",flags).GetValue(grid);
                for(int x=0;x<22;x++)for(int y=0;y<22;y++)land[x,y]=true;
                typeof(WorldGrid).GetProperty("Ready").GetSetMethod(true).Invoke(grid,new object[]{true});
                var placed=(List<PlacedBuilding>)typeof(WorldGrid).GetField("placed",flags).GetValue(grid);
                var setCells=typeof(WorldGrid).GetMethod("SetBuildingCells",flags);
                var checkCells=typeof(WorldGrid).GetMethod("CheckCellsFor",flags);
                PlacedBuilding Add(BuildingDefinition d,Vector2Int p,int q=0,bool complete=true)
                {
                    var go=new GameObject(d.id);go.transform.SetParent(root.transform,false);var b=go.AddComponent<PlacedBuilding>();
                    typeof(PlacedBuilding).GetMethod("Initialize",flags).Invoke(b,new object[]{d,p,q});
                    if(complete)typeof(PlacedBuilding).GetMethod("BeginConstruction",flags).Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                    setCells.Invoke(grid,new object[]{b,true});placed.Add(b);return b;
                }
                PlacementResult CheckFootprint(BuildingDefinition d,Vector2Int p)=>(PlacementResult)checkCells.Invoke(grid,new object[]{p,d.footprint,d});
                var house=Def("house",new Vector2Int(2,3));var road=Def("road",Vector2Int.one,road:true);var wall=Def("wall",Vector2Int.one,DefenseKind.Wall);var gate=Def("gate",Vector2Int.one,DefenseKind.Gate);var pit=Def("pit",Vector2Int.one,pit:true);
                var p0=new Vector2Int(8,8);
                var expected=new[]{new RectInt(8,7,2,1),new RectInt(7,8,1,2),new RectInt(8,11,2,1),new RectInt(11,8,1,2)};
                for(int q=0;q<4;q++)Check(BuildingEntrances.Row(house,p0,q)==expected[q],"row rotation "+q);
                var b0=Add(house,p0,complete:false);
                Check(grid.EntranceReserved(new Vector2Int(8,7))&&grid.EntranceReserved(new Vector2Int(9,7)),"whole entrance reserved before completion");
                Check(CheckFootprint(wall,new Vector2Int(8,7))==PlacementResult.EntranceBlocked,"walls forbidden in entrance");
                Check(CheckFootprint(road,new Vector2Int(8,7))==PlacementResult.Success,"road allowed in entrance");
                Add(road,new Vector2Int(8,7));
                Check(grid.EntrancesClear(house,p0,0,b0),"existing road does not obstruct entrance");
                Check(!grid.EntrancesClear(house,new Vector2Int(8,11),0),"new entrance may not cross existing footprint");
                Check(!grid.EntrancesClear(house,new Vector2Int(8,0),0),"entrance must be inside unlocked land");
                Check(!grid.Walkable(p0)&&grid.Walkable(new Vector2Int(8,7)),"construction blocks movement but road does not");
                Check(grid.CanApproach(new Vector2Int(9,7),p0,b0.Footprint)&&!grid.CanApproach(new Vector2Int(7,8),p0,b0.Footprint),"work approaches entrance only");
                var route=new GridRoute(grid);var start=new Vector2Int(4,4);var goal=new Vector2Int(5,5);
                var path=route.FindCell(start,goal);Check(path!=null&&path.Count==1&&Mathf.Abs(route.Cost(start,path)-1.41421356f)<.001f,"diagonal route and metric");
                Add(wall,new Vector2Int(5,4));path=route.FindCell(start,goal);
                Check(!grid.CanStep(start,goal)&&path!=null&&path.Count==2,"no diagonal corner cutting");
                Add(gate,new Vector2Int(14,14));Check(grid.CanStep(new Vector2Int(14,13),new Vector2Int(14,14))&&grid.CanStep(new Vector2Int(14,14),new Vector2Int(14,15)),"gate open axis");
                Check(!grid.CanStep(new Vector2Int(13,14),new Vector2Int(14,14))&&!grid.CanStep(new Vector2Int(13,13),new Vector2Int(14,14)),"gate side and diagonal blocked");
                Add(pit,new Vector2Int(17,17));Check(grid.CanStep(new Vector2Int(16,17),new Vector2Int(17,17)),"friendly units cross pit");
                setCells.Invoke(grid,new object[]{b0,false});placed.Remove(b0);
                Check(!grid.EntranceReserved(new Vector2Int(9,7)),"removal releases entrance");
                var farmDef=Def("farm_test",new Vector2Int(3,3));farmDef.workerRole=WorkerRole.Farmer;farmDef.workerSlots=4;
                var nature=ScriptableObject.CreateInstance<NatureCatalog>();
                try
                {
                    var service=new WorkerService(grid,nature);
                    var tick=typeof(WorkerService).GetMethod("TickFarmer",flags);
                    var walk=typeof(WorkerService).GetMethod("WalkTo",flags);
                    for(int q=0;q<4;q++)
                    {
                        var farm=Add(farmDef,new Vector2Int(8,8),q);
                        var entry=route.Exit(farm.Anchor,farm.Footprint);
                        Check(entry.HasValue,"farm entrance "+q);
                        if(!entry.HasValue){setCells.Invoke(grid,new object[]{farm,false});placed.Remove(farm);continue;}
                        var seen=new HashSet<Vector2Int>();
                        for(int i=0;i<8;i++)
                        {
                            bool valid=FarmField.TryWorkCell(grid,farm,i,out var cell);
                            Check(valid&&seen.Add(cell)&&!grid.Walkable(cell)&&cell!=FarmField.ShedCell(farm),"private field cell "+q+"/"+i);
                            var pathIn=FarmField.Find(grid,farm,entry.Value,cell);
                            var pathOut=FarmField.FindExit(grid,farm,cell);
                            Check(pathIn!=null&&pathIn.Count>0&&pathOut!=null&&pathOut.Count>0&&FarmField.IsEntrance(grid,farm,pathOut[pathOut.Count-1]),"field entry and exit "+q+"/"+i);
                            Check(route.FindCell(entry.Value,cell)==null,"public route excludes field "+q+"/"+i);
                        }
                        Check(!FarmField.Contains(grid,farm,FarmField.ShedCell(farm)),"solid shed excluded "+q);
                        var actor=new GameObject("Test farmer");actor.transform.SetParent(root.transform,false);
                        var w=new WorkerService.Worker{Home=farm,Role=WorkerRole.Farmer,Cell=entry.Value,Visual=actor,Resident=new Resident()};
                        actor.transform.position=grid.Center(w.Cell,Vector2Int.one)+Vector3.up*.38f*grid.cellSize;
                        var visited=new HashSet<Vector2Int>();
                        for(int i=0;i<400;i++){tick.Invoke(service,new object[]{w,.1f});if(FarmField.Contains(grid,farm,w.Cell))visited.Add(w.Cell);}
                        Check(visited.Count>=4,"farmer patrols field "+q);
                        // Any ordinary navigation request must leave via the entrance first.
                        for(int i=0;i<100&&FarmField.Contains(grid,farm,w.Cell);i++)walk.Invoke(service,new object[]{w,farm.Anchor,farm.Footprint,.1f,false,1f});
                        Check(FarmField.IsEntrance(grid,farm,w.Cell),"farmer evacuates through entrance "+q);
                        for(int i=0;i<100;i++)tick.Invoke(service,new object[]{w,.1f});
                        w.Enabled=false;
                        for(int i=0;i<100;i++)tick.Invoke(service,new object[]{w,.1f});
                        Check(!FarmField.Contains(grid,farm,w.Cell)&&!actor.activeSelf,"farmer rests outside field "+q);
                        w.Enabled=true;for(int i=0;i<100;i++)tick.Invoke(service,new object[]{w,.1f});
                        Check(actor.activeSelf&&FarmField.Contains(grid,farm,w.Cell),"farmer resumes field work "+q);
                        typeof(Resident).GetProperty("Sick").GetSetMethod(true).Invoke(w.Resident,new object[]{true});
                        for(int i=0;i<100;i++)tick.Invoke(service,new object[]{w,.1f});
                        Check(actor.activeSelf&&FarmField.IsEntrance(grid,farm,w.Cell),"sick farmer waits outside "+q);
                        Object.DestroyImmediate(actor);setCells.Invoke(grid,new object[]{farm,false});placed.Remove(farm);Object.DestroyImmediate(farm.gameObject);
                    }
                    // Isolated production/warehouse regression: drive real WorkerService ticks,
                    // not merely the IronProduction arithmetic in isolation.
                    var stock=new ResourceStock();
                    typeof(WorldGrid).GetProperty("Stock").GetSetMethod(true).Invoke(grid,new object[]{stock});
                    var capacity=typeof(ResourceStock).GetProperty("Capacity").GetSetMethod(true);
                    var mineDef=Def("mine_test",Vector2Int.one);mineDef.workerRole=WorkerRole.IronMiner;mineDef.workerSlots=2;mineDef.isIronMine=true;
                    var depotDef=Def("depot_test",new Vector2Int(2,2));depotDef.storageCapacity=500;
                    var smelterDef=Def("smelter_test",new Vector2Int(2,2));smelterDef.workerRole=WorkerRole.IronSmelter;smelterDef.workerSlots=1;smelterDef.isIronSmelter=true;
                    Add(depotDef,new Vector2Int(8,12));
                    var mine=Add(mineDef,new Vector2Int(3,12),1);
                    var smelter=Add(smelterDef,new Vector2Int(12,9),2);
                    var ironTick=typeof(WorkerService).GetMethod("TickIron",flags);
                    var inside=typeof(WorkerService.Worker).GetField("InsideHome",flags);
                    WorkerService.Worker Actor(PlacedBuilding home,WorkerRole role,int slot)
                    {
                        var exit=route.Exit(home.Anchor,home.Footprint);
                        if(!exit.HasValue)throw new System.Exception("No test entrance");
                        var body=new GameObject("Test actor "+role+" "+slot);body.transform.SetParent(root.transform,false);
                        var worker=new WorkerService.Worker{Home=home,Role=role,Cell=exit.Value,Visual=body,Resident=new Resident()};
                        typeof(WorkerService.Worker).GetField("Slot",flags).SetValue(worker,slot);
                        typeof(WorkerService.Worker).GetField("Assigned",flags).SetValue(worker,true);
                        body.transform.position=grid.Center(worker.Cell,Vector2Int.one)+Vector3.up*.38f*grid.cellSize;return worker;
                    }
                    void TickIron(WorkerService.Worker worker,float dt=.1f)=>ironTick.Invoke(service,new object[]{worker,dt});
                    var miner=Actor(mine,WorkerRole.IronMiner,0);var carrier=Actor(mine,WorkerRole.IronMiner,1);
                    mine.IronProduction.SetReserve(20);
                    capacity.Invoke(stock,new object[]{0});
                    for(int i=0;i<800;i++){TickIron(miner);TickIron(carrier);}
                    Check((bool)inside.GetValue(miner)&&!miner.Visual.activeSelf,"miner works inside, not at doorway");
                    Check(carrier.Cargo==5&&stock.Get(ResourceStock.IronOre)==0&&mine.IronProduction.Buffer==15,"full depot retains carrier load");
                    Check(!grid.Walkable(mine.Anchor)&&route.FindCell(carrier.Cell,mine.Anchor)==null,"mine remains blocked to public traffic");
                    capacity.Invoke(stock,new object[]{500});
                    for(int i=0;i<1000;i++){TickIron(miner);TickIron(carrier);}
                    Check(stock.Get(ResourceStock.IronOre)==20&&carrier.Cargo==0&&mine.IronProduction.Buffer==0&&mine.IronProduction.Reserve==0,"hauler delivers all 20 ore after storage frees");
                    var furnace=Actor(smelter,WorkerRole.IronSmelter,0);
                    bool workedInside=false;
                    for(int i=0;i<1800;i++){TickIron(furnace);workedInside|=(bool)inside.GetValue(furnace)&&smelter.IronProduction.Work>0;}
                    Check(workedInside&&stock.Get(ResourceStock.Iron)==2&&stock.Get(ResourceStock.IronOre)==0&&furnace.Cargo==0&&smelter.IronProduction.Buffer==0,"two complete smelting and delivery cycles");
                    Check(route.FindCell(furnace.Cell,smelter.Anchor)==null,"smelter remains blocked to public traffic");
                }
                finally{Object.DestroyImmediate(nature);}
                var hall=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_TownHall.asset");Check(hall&&!hall.rearEntrance,"hall has one entrance");
            }
            catch(System.Exception e){fail++;Debug.LogException(e);}
            finally{Object.DestroyImmediate(root);foreach(var d in definitions)Object.DestroyImmediate(d);}
            Debug.Log($"Entrance / navigation: {pass} passed, {fail} failed. Verify touch controls and worker logistics in Play Mode / Android.");
        }
    }
}

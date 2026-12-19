using UnityEditor;
using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class BuildingLifecycleTools
    {
        static BuildingDefinition Load(string name)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
        [MenuItem("Tools/City Builder/Buildings/Test starter and lifecycle rules")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string name){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+name);}}
            Check(PlacedBuilding.HalfRefund(0)==0&&PlacedBuilding.HalfRefund(1)==1&&PlacedBuilding.HalfRefund(5)==3&&PlacedBuilding.HalfRefund(7)==4&&PlacedBuilding.HalfRefund(10)==5&&PlacedBuilding.HalfRefund(int.MaxValue)==1073741824,"half-up rounding");
            string[] names={"WorkerHut","House","Farm","Lumberjack","Stonecutter","Barracks","Watchtower","Outpost"};int wood=0,stone=0,gold=0;
            foreach(var name in names){var d=Load(name);Check(WorldGrid.IsStarter(d),name+" is starter");if(d&&d.TryGetCosts(out var c)){c.TryGetValue(ResourceStock.Wood,out int w);c.TryGetValue(ResourceStock.Stone,out int s);c.TryGetValue(ResourceStock.Gold,out int g);wood+=w;stone+=s;gold+=g;}}
            Check(wood==150&&stone==50&&gold==150,"starter cost totals");
            foreach(var pair in new[]{("House",15f),("WorkerHut",0f),("Lumberjack",15f),("Stonecutter",15f),("Farm",15f),("Warehouse",20f),("Palisade",5f),("WoodenGate",10f),("Forester",15f),("Treasury",35f)})
            {var d=Load(pair.Item1);Check(d&&Mathf.Approximately(d.constructionSeconds,pair.Item2),pair.Item1+" construction duration");}
            var completed=new HashSet<string>();var existing=new HashSet<string>();
            bool Offer(string id)=>WorldGrid.CanOfferStarter(id,completed.Contains,existing.Contains);
            void Finish(string id){existing.Add(id);completed.Add(id);}
            Check(Offer("worker_hut")&&!Offer("house"),"only hut initially");
            Finish("worker_hut");Check(!Offer("worker_hut")&&Offer("house"),"hut disappears, house unlocks");
            existing.Add("house");Check(!Offer("house")&&!Offer("farm"),"placed house disappears; wait for completion");
            Finish("house");Check(Offer("farm")&&Offer("lumberjack")&&Offer("stonecutter")&&!Offer("barracks"),"three economic buildings together");
            existing.Add("farm");Check(!Offer("farm")&&Offer("lumberjack"),"hide placed site immediately");
            Finish("farm");Finish("lumberjack");Finish("stonecutter");
            Check(Offer("watchtower")&&Offer("barracks")&&Offer("outpost"),"three military buildings together");
            Finish("watchtower");Finish("outpost");existing.Add("barracks");
            Check(!Offer("barracks")&&WorldGrid.FindStarterStage(completed.Contains)==3,"wait for barracks completion");
            completed.Remove("house");existing.Remove("house");Check(Offer("house")&&WorldGrid.FindStarterStage(completed.Contains)==1,"destroyed earlier starter reappears");
            Finish("house");Finish("barracks");Check(WorldGrid.FindStarterStage(completed.Contains)==WorldGrid.StarterStageCount,"all eight complete");
            Check(!WorldGrid.IsStarter(Load("Palisade"))&&!WorldGrid.IsStarter(Load("Warehouse")),"nonstarter buildings locked");
            var hall=Load("TownHall");Check(hall&&hall.residentCapacity==8,"eight town hall beds; four initial residents");
            var ledger=new ConstructionMaterials(new Dictionary<string,int>{{ResourceStock.Wood,7},{ResourceStock.Gold,10},{ResourceStock.Stone,2}});
            Check(ledger.RequiredTotal==9&&!ledger.Ready,"gold excluded from material transport");
            var stock=new ResourceStock();stock.Credit(ResourceStock.Wood,6);
            bool claimA=ledger.TryClaim(stock,out var idA,out var loadA);bool claimB=ledger.TryClaim(stock,out var idB,out var loadB);
            Check(claimA&&claimB&&loadA==5&&loadB==1&&stock.Get(ResourceStock.Wood)==0,"partial stock reserved in batches 5 and 1 without stone");
            var otherSite=new ConstructionMaterials(new Dictionary<string,int>{{ResourceStock.Wood,5}});
            Check(!otherSite.TryClaim(stock,out _,out _)&&!ledger.TryClaim(stock,out _,out _)&&!ledger.Ready,"no double reservation across sites");
            Check(ledger.Release(stock,idB,loadB)&&stock.Get(ResourceStock.Wood)==1&&ledger.TryClaim(stock,out idB,out loadB),"cancelled claim returns stock and can be reassigned");
            Check(ledger.Deliver(idA,loadA)&&ledger.Deliver(idB,loadB)&&!ledger.Ready&&ledger.DeliveredTotal==6,"partial delivery does not start work");
            stock.Credit(ResourceStock.Stone,10);stock.Credit(ResourceStock.Wood,10);
            bool claimC=ledger.TryClaim(stock,out var idC,out var loadC);bool claimD=ledger.TryClaim(stock,out var idD,out var loadD);
            Check(claimC&&claimD&&loadC+loadD==3&&loadC<=5&&loadD<=5,"only outstanding amounts claimed after replenishment");
            Check(!ledger.TryClaim(stock,out _,out _)&&!ledger.Ready,"reserved is not delivered");
            Check(ledger.Deliver(idC,loadC)&&ledger.Deliver(idD,loadD)&&ledger.Ready&&ledger.DeliveredTotal==9,"all materials delivered exactly once");
            Check(!ledger.Deliver(idA,loadA)&&!ledger.TryClaim(stock,out _,out _)&&stock.Get(ResourceStock.Wood)==9&&stock.Get(ResourceStock.Stone)==8,"duplicate delivery rejected and surplus stock preserved");
            var empty=new ResourceStock();var houseDef=Load("House");var hutDef=Load("WorkerHut");var clinicDef=Load("Clinic");
            Check(houseDef&&houseDef.CanStartConstruction(empty)&&!houseDef.CanAfford(empty),"timed site may be placed without materials");
            Check(hutDef&&!hutDef.CanStartConstruction(empty),"instant hut still requires full payment");
            Check(clinicDef&&!clinicDef.CanStartConstruction(empty)&&empty.Credit(ResourceStock.Gold,100)&&clinicDef.CanStartConstruction(empty),"timed gold fee still required");
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&grid&&grid.Ready)
            {
                int open=0;for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)if(grid.IsUnlocked(new Vector2Int(x,y)))open++;
                Check(open==625+9*grid.Territory.PurchasedCount,"exact open cell count");
                if(!grid.StartupComplete&&grid.StarterCount==0){foreach(var name in names)Check(grid.StarterAvailable(Load(name))==(name=="WorkerHut"),name+" initial unlock");}
                Check(grid.Economy.Employed<=grid.Economy.Residents,"population invariant");
            }
            Debug.Log($"Lifecycle checks: {passed} passed, {failed} failed. Live checks require Play Mode.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test decoration approaches")]
        public static void TestDecorationApproaches()
        {
            int pass=0,fail=0,sites=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            foreach(var name in new[]{"Bench","Flowerbed","Statue"})
            {
                var d=Load(name);
                Check(d&&d.category==BuildingCategory.Decoration&&!BuildingEntrances.RequiresEntrance(d)&&d.constructionSeconds>0,name+" uses perimeter construction access");
                if(d&&d.TryGetCosts(out var cost))
                {
                    var materials=new ConstructionMaterials(cost);
                    Check(materials.RequiredTotal==(name=="Bench"?15:name=="Flowerbed"?30:50)&&!materials.Ready,name+" still requires material delivery");
                }
            }
            foreach(var name in new[]{"House","TownHall","Warehouse","WorkerHut"})
                Check(BuildingEntrances.RequiresEntrance(Load(name)),name+" still requires a doorway");
            foreach(var name in new[]{"Road","Palisade","WoodenGate","Watchtower"})
            {var d=Load(name);Check(d&&!BuildingEntrances.RequiresEntrance(d),name+" keeps perimeter access");}
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&grid&&grid.Ready)
            {
                var route=new GridRoute(grid);
                foreach(var b in grid.PlacedBuildings)
                {
                    if(!b||b.Definition.category!=BuildingCategory.Decoration)continue;
                    sites++;
                    for(int x=-1;x<=b.Footprint.x;x++)for(int y=-1;y<=b.Footprint.y;y++)
                    {
                        var cell=b.Anchor+new Vector2Int(x,y);
                        if(!GridRoute.Adjacent(cell,b.Anchor,b.Footprint))continue;
                        var nearest=new Vector2Int(Mathf.Clamp(cell.x,b.Anchor.x,b.Anchor.x+b.Footprint.x-1),Mathf.Clamp(cell.y,b.Anchor.y,b.Anchor.y+b.Footprint.y-1));
                        bool expected=grid.Walkable(cell)&&!grid.IsGate(cell);
                        Check(grid.CanApproach(cell,b.Anchor,b.Footprint)==expected,b.Definition.id+" perimeter "+cell);
                        if(expected)
                        {
                            var path=route.Find(cell,b.Anchor,b.Footprint);
                            Check(path!=null&&path.Count==0,b.Definition.id+" reachable at perimeter "+cell);
                        }
                    }
                }
            }
            Debug.Log($"Decoration approach tests: {pass} passed, {fail} failed; {sites} live decorations checked. Place decorations in Play Mode to test live routing.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test lifecycle in fresh Play Mode")]
        public static void TestLive()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||!grid.Ready||grid.PlacedBuildings.Count!=1){Debug.LogWarning("Enter fresh World Play Mode first.");return;}
            if(!EditorUtility.DisplayDialog("Lifecycle test","Builds the starter village and modifies this Play Mode session. Continue?","Test","Cancel"))return;
            bool Check(bool ok,string label){if(!ok)Debug.LogError("FAIL: "+label);return ok;}
            Vector2Int? Free(BuildingDefinition d)
            {for(int y=WorldGrid.Start;y<WorldGrid.Start+WorldGrid.StartingSize;y++)for(int x=WorldGrid.Start;x<WorldGrid.Start+WorldGrid.StartingSize;x++){var cell=new Vector2Int(x,y);if(grid.CheckPlacement(d,cell)==PlacementResult.Success)return cell;}return null;}
            var wall=Load("Palisade");
            if(!Check(grid.CheckPlacement(wall,new Vector2Int(WorldGrid.Start,WorldGrid.Start))==PlacementResult.StartupLocked,"wall locked at start"))return;
            if(!Check(grid.Economy.Residents==4&&grid.Workers.BuilderCount==0,"initial residents and no builders"))return;
            var hut=Load("WorkerHut");var hutCell=Free(hut);
            if(!Check(hutCell.HasValue&&grid.TryPlace(hut,hutCell.Value)==PlacementResult.Success,"place instant worker hut"))return;
            if(!Check(grid.BuildingAt(hutCell.Value).IsComplete&&grid.Workers.BuilderCount==2,"two builders from four residents"))return;
            var house=Load("House");var homeCell=Free(house);
            if(!Check(homeCell.HasValue&&grid.TryPlace(house,homeCell.Value)==PlacementResult.Success,"place initial house site"))return;
            var site=grid.BuildingAt(homeCell.Value);
            if(!Check(!site.IsComplete&&site.Materials.RequiredTotal==40&&site.Materials.DeliveredTotal==0&&grid.Economy.Residents==4,"house waits for materials and workers"))return;
            var placedHut=grid.BuildingAt(hutCell.Value);var staff=placedHut.DesiredStaff;var before=grid.PlacedBuildings.Count;
            int goldBefore=grid.Stock.Get(ResourceStock.Gold),woodBefore=grid.Stock.Get(ResourceStock.Wood),stoneBefore=grid.Stock.Get(ResourceStock.Stone);
            var originalEntrance=BuildingEntrances.Cell(placedHut);
            int rotation=0;for(int q=1;q<=3;q++)if(grid.CheckMove(placedHut,hutCell.Value,q)==PlacementResult.Success){rotation=q;break;}
            if(!Check(placedHut.QuarterTurns==0,"preview rotation does not mutate building"))return;
            if(rotation>0&&!Check(grid.TryMove(placedHut,hutCell.Value,rotation)==PlacementResult.Success&&placedHut.QuarterTurns==rotation&&BuildingEntrances.Cell(placedHut)!=originalEntrance,"rotate existing building and entrance in place"))return;
            Vector2Int? destination=null;
            for(int y=WorldGrid.Start;y<WorldGrid.Start+WorldGrid.StartingSize&&!destination.HasValue;y++)for(int x=WorldGrid.Start;x<WorldGrid.Start+WorldGrid.StartingSize;x++)
            {var p=new Vector2Int(x,y);if(!new RectInt(p,placedHut.Footprint).Overlaps(new RectInt(hutCell.Value,placedHut.Footprint))&&grid.CheckMove(placedHut,p,2)==PlacementResult.Success){destination=p;break;}}
            if(!Check(destination.HasValue&&grid.TryMove(placedHut,destination.Value,2)==PlacementResult.Success,"move existing building with new rotation"))return;
            if(!Check(grid.BuildingAt(destination.Value)==placedHut&&grid.BuildingAt(hutCell.Value)!=placedHut&&placedHut.IsComplete&&placedHut.DesiredStaff==staff&&grid.Workers.BuilderCount==2&&grid.PlacedBuildings.Count==before,"same building and staff; old cells released"))return;
            if(!Check(grid.Stock.Get(ResourceStock.Gold)==goldBefore&&grid.Stock.Get(ResourceStock.Wood)==woodBefore&&grid.Stock.Get(ResourceStock.Stone)==stoneBefore,"relocation is free"))return;
            if(!Check(grid.TryMove(placedHut,new Vector2Int(-1,-1),0)==PlacementResult.OutsideWorld&&placedHut.Anchor==destination.Value&&placedHut.QuarterTurns==2,"invalid move preserves original state"))return;
            if(!Check(!grid.StarterAvailable(Load("Farm")),"farm stays locked until house completion"))return;
            if(!Check(!grid.StartupComplete&&grid.Economy.Residents==4,"starter sites wait for real deliveries"))return;
            Debug.Log("PASS: initial state and starter job setup. Let Play Mode run: watch delivery counters, house completion (+4 beds, random immigration at minute ticks), and the next starter unlock. No test bypass of the construction timer remains.");
        }
    }
}

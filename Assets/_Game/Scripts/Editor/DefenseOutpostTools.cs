using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class DefenseOutpostTools
    {
        [MenuItem("Tools/City Builder/Army/Test watchtower and outpost")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var tower=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Watchtower.asset");
            var post=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Outpost.asset");
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            Check(BuildingCatalog.IsValid(tower)&&tower.defenseKind==DefenseKind.Tower&&tower.footprint==Vector2Int.one&&tower.upkeepGold==2,"tower definition");
            Check(tower&&tower.allowRotation&&tower.NormalizeRotation(1)==1&&tower.NormalizeRotation(-1)==3,"tower rotation");
            for(int q=0;q<4;q++)for(int mask=0;mask<16;mask++)
                Check(DefenseTopology.WorldToLocalMask(DefenseTopology.WorldToLocalMask(mask,q),-q)==mask,"mask round trip "+q+":"+mask);
            Check(DefenseTopology.WorldToLocalMask(1,1)==2&&DefenseTopology.WorldToLocalMask(2,1)==4,"world east/north correctly rotate to local north/west");
            Check(tower&&tower.prefab&&tower.prefab.transform.Find("Solid_Timber_Core")!=null,"closed timber base");
            Check(tower&&tower.TryGetCosts(out var tc)&&tc.Count==3&&tc[ResourceStock.Gold]==70&&tc[ResourceStock.Wood]==25&&tc[ResourceStock.Stone]==10,"tower cost");
            Check(BuildingCatalog.IsValid(post)&&post.footprint==new Vector2Int(2,2)&&post.outpostCapacity==10&&post.upkeepGold==2,"outpost definition");
            Check(post&&post.TryGetCosts(out var pc)&&pc.Count==2&&pc[ResourceStock.Gold]==10&&pc[ResourceStock.Wood]==35,"outpost cost");
            bool a=false,b=false;if(catalog)foreach(var d in catalog.Definitions){if(d==tower)a=true;if(d==post)b=true;}Check(a&&b,"catalog contains both buildings");
            foreach(var d in new[]{Vector2Int.up,Vector2Int.down,Vector2Int.left,Vector2Int.right})Check(DefenseTopology.Connects(DefenseKind.Tower,0,d)&&!DefenseTopology.AllowsPassage(DefenseKind.Tower,0,d),"tower joins and blocks "+d);
            var stock=new ResourceStock();stock.Credit(ResourceStock.Griffin,1);var roster=new BarracksRoster(2);roster.Recruitment.Begin(roster,stock,WarriorKind.Swordsman,n=>0);roster.Recruitment.Accept(roster,stock,out _,out _);
            Check(roster.Reserve(WarriorKind.Swordsman)&&roster.Reserve(WarriorKind.Swordsman)&&!roster.Reserve(WarriorKind.Swordsman)&&roster.Count==2&&roster.Available(WarriorKind.Swordsman)==0,"reserve without duplicating capacity");
            roster.Release(WarriorKind.Swordsman);Check(roster.Available(WarriorKind.Swordsman)==1&&roster.Count==2,"release alive");
            roster.Release(WarriorKind.Swordsman,true);Check(roster.Count==1&&roster.Available(WarriorKind.Swordsman)==1,"casualty frees one slot");
            if(EditorApplication.isPlaying)
            {
                var grid=Object.FindFirstObjectByType<WorldGrid>();
                if(grid)foreach(var placed in grid.PlacedBuildings)
                {
                    if(!placed)continue;
                    if(placed.Definition.defenseKind==DefenseKind.Wall&&placed.IsComplete)Check(WorldGrid.CanReplaceWall(tower,placed),"completed wall replaceable");
                    if(placed.Definition.defenseKind==DefenseKind.Tower)
                    {
                        Check(!grid.Walkable(placed.Anchor),"tower cell blocks navigation");
                        if(placed.IsComplete&&!grid.Economy.GameOver)
                        {
                            Check(grid.Economy.IsOperating(placed)&&grid.Economy.NextUpkeep>=placed.Definition.upkeepGold&&!grid.Walkable(placed.Anchor),"completed tower always operates and costs upkeep");
                        }
                    }
                }
            }
            Debug.Log($"Watchtower and outpost: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Army/Spawn test enemy in guard zone (Play Mode)")]
        static void Spawn()
        {
            if(!EditorApplication.isPlaying){Debug.LogWarning("Start Play Mode first.");return;}
            var grid=Object.FindFirstObjectByType<WorldGrid>();if(!grid||grid.Guards==null||grid.Economy.GameOver)return;
            var routes=new GridRoute(grid);
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Definition.outpostCapacity<=0||grid.Guards.Count(b)==0)continue;
                var zone=grid.Guards.Zone(b);var exit=routes.Exit(b.Anchor,b.Footprint);if(!zone.HasValue||!exit.HasValue)continue;
                Vector2Int? best=null;int length=-1;
                foreach(var c in zone.Value.allPositionsWithin)
                {
                    if(!grid.Walkable(c)||grid.BuildingAt(c)||(grid.Nature!=null&&grid.Nature.At(c)!=null))continue;
                    var route=routes.FindCell(exit.Value,c);if(route!=null&&route.Count>length){best=c;length=route.Count;}
                }
                if(!best.HasValue)continue;
                var go=GameObject.CreatePrimitive(PrimitiveType.Capsule);go.name="Test_Enemy";go.transform.SetParent(grid.transform,false);go.transform.localScale=Vector3.one*grid.cellSize*.32f;go.transform.position=grid.Center(best.Value,Vector2Int.one)+Vector3.up*grid.cellSize*.32f;
                var col=go.GetComponent<Collider>();col.enabled=false;Object.Destroy(col);var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",Color.red);block.SetColor("_Color",Color.red);renderer.SetPropertyBlock(block);
                go.AddComponent<GuardEnemy>().Initialize(grid);Debug.Log("Test enemy spawned inside guard zone.");return;
            }
            Debug.LogWarning("Build an outpost, assign soldiers, and select a reachable guard zone first.");
        }
    }
}

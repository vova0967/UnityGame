using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class RaidStageTools
    {
        [MenuItem("Tools/City Builder/Army/Test raid configuration")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            if(catalog)foreach(var d in catalog.Definitions)Check(d&&d.maxHealth>0,"positive health: "+(d?d.id:"missing"));
            var tower=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Watchtower.asset");
            var hall=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_TownHall.asset");
            Check(tower&&tower.attackRangeCells==8&&tower.attackDamage>0,"tower range and attack");
            Check(hall&&hall.maxHealth>tower.maxHealth&&hall.attackRangeCells>0,"hall durability and attack");
            if(tower)
            {
                var half=PlacedBuilding.RepairCost(tower,tower.maxHealth*.5f);
                Check(half.TryGetValue(ResourceStock.Wood,out int wood)&&wood==7,"discounted half tower repair wood");
                Check(half.TryGetValue(ResourceStock.Stone,out int stone)&&stone==3,"discounted half tower repair stone");
                Check(!half.ContainsKey(ResourceStock.Gold),"repair never costs gold");
                Check(PlacedBuilding.RepairCost(tower,0).Count==0,"undamaged tower needs no materials");
                var supply=new ResourceStock();supply.Credit(ResourceStock.Wood,2);var repair=new ConstructionMaterials(half);
                Check(repair.TryClaim(supply,out string resource,out int quantity)&&resource==ResourceStock.Wood&&quantity==2,"partial repair delivery");
                Check(repair.Deliver(resource,quantity)&&!repair.Ready,"partial materials do not complete repair");
            }
            var stock=new ResourceStock();stock.Credit(ResourceStock.Griffin,1);var roster=new BarracksRoster(3);
            Check(roster.Recruitment.Begin(roster,stock,WarriorKind.Swordsman,n=>0)&&roster.Recruitment.Accept(roster,stock,out _,out _)&&roster.Count==3,"recruit persistent warriors");
            Check(roster.Units[0].Health==roster.Units[0].MaxHealth,"new warrior starts healthy");
            Check(EnemyCombat.InfantryKindCount==7&&EnemyCombat.KindCount==9,"seven infantry and two siege kinds");
            float[] previousSpeeds={.85f,.90f,.85f,.85f,.78f,.75f,.60f};
            for(int i=0;i<previousSpeeds.Length;i++)Check(Mathf.Approximately(EnemyCombat.Get((EnemyKind)i).Speed,previousSpeeds[i]*.5f),"half enemy speed: "+i);
            Check(WarriorCombat.EffectiveRange(WarriorKind.Archer,true)==8&&WarriorCombat.EffectiveRange(WarriorKind.Crossbowman,true)==7,"mounted ranged bonus +2");
            Check(WarriorCombat.EffectiveRange(WarriorKind.Swordsman,true)==WarriorCombat.Range(WarriorKind.Swordsman),"no mounted melee bonus");
            for(int wave=1;wave<=6;wave++)
            {
                var kinds=new System.Collections.Generic.HashSet<EnemyKind>();int total=0;
                for(int k=0;k<EnemyCombat.InfantryKindCount;k++){var profile=EnemyCombat.Get((EnemyKind)k);if(profile.FirstWave<=wave)total+=profile.Weight;Check(profile.Health>0&&profile.Damage>0&&profile.Interval>0&&profile.Size<.5f,"valid raider profile: "+profile.Name);}
                for(int ticket=0;ticket<total;ticket++){int roll=ticket;var kind=EnemyCombat.Choose(wave,n=>roll);kinds.Add(kind);}
                Check(kinds.Count==Mathf.Min(7,wave+2),"eligible raider kinds, wave "+wave);
            }
            var archer=EnemyCombat.Get(EnemyKind.Archer);var crossbow=EnemyCombat.Get(EnemyKind.Crossbowman);
            Check(archer.Ranged&&crossbow.Ranged&&crossbow.Damage>archer.Damage&&crossbow.Interval>archer.Interval,"ranged raider profiles");
            Check(GuardService.CrossesDiagonal(Vector2Int.zero,Vector2Int.one,Vector2Int.right,Vector2Int.up),"crossing diagonal rejected");
            Check(!GuardService.CrossesDiagonal(Vector2Int.zero,Vector2Int.one,Vector2Int.one,Vector2Int.zero),"same edge is not a diagonal crossing (cell reservations handle it)");
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&grid&&grid.Ready)
            {
                var liveHall=grid.TownHall;
                if(liveHall)
                {
                    var a=liveHall.Anchor;var size=liveHall.Footprint;var left=a-Vector2Int.right;var right=a+new Vector2Int(size.x,0);
                    if(grid.Inside(left)&&grid.Inside(right))Check(!WarriorCombat.LineClear(grid,left,right),"ranged line blocked by town hall");
                    var routes=new GridRoute(grid);bool checkedOpen=false;
                    for(int x=0;x<WorldGrid.Size-5&&!checkedOpen;x++)for(int y=0;y<WorldGrid.Size&&!checkedOpen;y++)
                    {
                        var start=new Vector2Int(x,y);var end=start+new Vector2Int(5,0);
                        if(!grid.Walkable(start)||!grid.Walkable(end)||!WarriorCombat.LineClear(grid,start,end))continue;
                        var ranged=routes.FindAttack(start,end,WarriorKind.Archer);var melee=routes.FindAttack(start,end,WarriorKind.Swordsman);
                        Check(ranged!=null&&ranged.Count==0,"archer stays at firing distance");
                        Check(melee!=null&&melee.Count>0&&WarriorCombat.CanAttackCell(grid,WarriorKind.Swordsman,melee[melee.Count-1],end),"infantry closes distance");checkedOpen=true;
                    }
                }
                Check(grid.Guards.ValidateCombatSpacing(out string spacingIssue),"combat cells unique: "+spacingIssue);
                Check(grid.TownHall&&grid.TownHall.Health>0,"hall initialized");
                Check(grid.Economy.RaidCycle>=1&&grid.Economy.RaidCycle<=12,"cycle display range");
                if(grid.RaidActive)
                {
                    int cycle=grid.Economy.CycleNumber;float remaining=grid.Economy.SecondsUntilCycle;
                    grid.Economy.Tick(120);
                    Check(grid.Economy.CycleNumber==cycle&&Mathf.Approximately(grid.Economy.SecondsUntilCycle,remaining),"economic clock frozen during raid");
                }
                Check(grid.startingWood>=265&&grid.startingStone>=80&&grid.startingGold>=180&&grid.townHallStorage>=grid.startingWood+grid.startingStone+grid.startingFood,"starting construction supplies fit storage");
                if(grid.StarterCount==0)Check(grid.StarterAvailable(AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_WorkerHut.asset"))&&!grid.StarterAvailable(tower),"tutorial starts with hut only");
            }
            Debug.Log($"Raid checks: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Army/Test garrison evacuation (Play Mode)")]
        static void Evacuation()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||!grid.Ready||grid.RaidActive||grid.Economy.GameOver){Debug.LogWarning("Use a peaceful test settlement in Play Mode.");return;}
            PlacedBuilding target=null;
            foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&(b.GarrisonCapacity>0||b.Definition.outpostCapacity>0)&&grid.Guards.Count(b)>0){target=b;break;}
            if(!target){Debug.LogWarning("Assign warriors to a level 3 wall or an outpost first.");return;}
            if(!EditorUtility.DisplayDialog("Destructive evacuation test","The selected occupied defense building will be destroyed. Use a disposable save.","Test","Cancel"))return;
            int RosterCount(){int n=0;foreach(var b in grid.PlacedBuildings)if(b&&b.Roster!=null)n+=b.Roster.Count;return n;}
            int prior=RosterCount();var anchor=target.Anchor;
            grid.DamageBuilding(target,target.Health+1);
            bool ok=grid.BuildingAt(anchor)!=target&&RosterCount()==prior&&grid.Guards.ValidateCombatSpacing(out _);
            if(ok)Debug.Log("PASS: destroyed garrison retained all cards and has no overlapping fighter cells. Observe their return to barracks.");else Debug.LogError("FAIL: garrison evacuation.");
        }
        [MenuItem("Tools/City Builder/Army/Start test raid (Play Mode)")]
        static void Raid()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||grid.Raids==null||grid.Economy.GameOver){Debug.LogWarning("Start World in Play Mode first.");return;}
            grid.Raids.StartRaid();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Hostile routes may cross a defense cell only after its obstacle has been destroyed.
    public sealed class RaidService
    {
        readonly WorldGrid grid;
        readonly List<GuardEnemy> raiders=new List<GuardEnemy>();
        static readonly Unity.Profiling.ProfilerMarker RaidPathMarker=new Unity.Profiling.ProfilerMarker("WildTown.Raid.PathToHall");
        readonly HashSet<Vector2Int> combatScratch=new HashSet<Vector2Int>();
        readonly Dictionary<PlacedBuilding,float> cooldowns=new Dictionary<PlacedBuilding,float>();
        readonly List<Shot> shots=new List<Shot>();
        readonly List<Renderer> towerRenderers=new List<Renderer>();
        readonly RouteHeap heap=new RouteHeap();
        readonly int[] seen=new int[WorldGrid.Size*WorldGrid.Size],parent=new int[WorldGrid.Size*WorldGrid.Size];
        readonly float[] costs=new float[WorldGrid.Size*WorldGrid.Size];
        int stamp;int pending,waveTotal;float spawnRetry;
        readonly List<Vector2Int> spawnCells=new List<Vector2Int>();
        readonly Dictionary<Vector2Int,int> spawnGroups=new Dictionary<Vector2Int,int>();
        readonly Dictionary<int,PlacedBuilding> breachObjectives=new Dictionary<int,PlacedBuilding>();
        readonly Dictionary<int,float> breachSeen=new Dictionary<int,float>();
        readonly Dictionary<int,GuardService.Soldier> focusTargets=new Dictionary<int,GuardService.Soldier>();
        public RaidType CurrentType {get;private set;}
        internal PlacedBuilding GroupObjective(GuardEnemy e)
        {
            if(e.IsBandit||e.RaidGroup<=0||!breachObjectives.TryGetValue(e.RaidGroup,out var b)||!b||!b.gameObject.activeSelf||b.Health<=0)return null;
            if(!breachSeen.TryGetValue(e.RaidGroup,out var last)||Time.time-last>8f||Vector2Int.Distance(e.CurrentCell,b.Anchor)>12)return null;return b;
        }
        internal void ReportBreach(GuardEnemy e,PlacedBuilding b)
        {if(e.RaidGroup<=0||e.IsBandit||!b||!SiegeRules.Fortification(b.Definition.defenseKind))return;int group=e.RaidGroup;
            if(!breachObjectives.TryGetValue(group,out var old)||!old||!old.gameObject.activeSelf||old.Health<=0||old==b||!breachSeen.TryGetValue(group,out var seenAt)||Time.time-seenAt>8f){breachObjectives[group]=b;breachSeen[group]=Time.time;}}
        internal GuardService.Soldier GroupFocus(GuardEnemy e)=>!e.IsBandit&&e.RaidGroup>0&&focusTargets.TryGetValue(e.RaidGroup,out var target)&&grid.Guards.Attackable(target)?target:null;
        internal void ReportFocus(GuardEnemy e,GuardService.Soldier target){if(!e.IsBandit&&e.RaidGroup>0&&grid.Guards.Attackable(target))focusTargets[e.RaidGroup]=target;}

        readonly List<EnemyShot> enemyShots=new List<EnemyShot>();
        sealed class EnemyShot {public GameObject Body;public GuardService.Soldier Soldier;public PlacedBuilding Building;public Vector2Int TargetCell;public Vector3 From;public float Age,Duration,Damage;public bool Bolt,Bandit,Siege;public EnemyKind Attacker;}

        static readonly Vector2Int[] dirs={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
        sealed class Shot
        {
            public GameObject Body;public Vector3 From,To;public float Age,Duration,Arc,Damage,Splash;
            public GuardEnemy Target;public CombatDamageType Type;
        }
        public int Wave {get;private set;}
        public static int RaidSize(int wave,int first,int growth){long n=System.Math.Max(0L,(long)wave-1);long early=System.Math.Min(11L,n);long late=n-early;return (int)System.Math.Min(80L,System.Math.Max(1L,(long)first+early*System.Math.Max(0,growth)+late*System.Math.Max(0,growth)/2));}
        public int EnemyCount {get {int count=pending;foreach(var e in raiders)if(e&&e.IsAlive)count++;return count;}}
        public bool Active=>EnemyCount>0||enemyShots.Exists(s=>!s.Bandit);
        public bool Occupies(Vector2Int p)=>raiders.Exists(e=>e&&e.IsAlive&&e.Occupies(p))||grid.Bandits!=null&&grid.Bandits.Occupies(p);
        public RaidService(WorldGrid world){grid=world;}
        internal void Restore(int wave){Wave=Mathf.Max(0,wave);CurrentType=RaidDoctrine.TypeFor(Wave);}
        public void StartRaid()
        {
            if(grid.Economy.GameOver||grid.RaidActive)return;
            Wave++;CurrentType=RaidDoctrine.TypeFor(Wave);breachObjectives.Clear();breachSeen.Clear();focusTargets.Clear();waveTotal=RaidSize(Wave,grid.firstRaidEnemies,grid.raidEnemyGrowth);pending=waveTotal;
            PrepareSpawnCells();grid.Loot?.BeginMajor(Wave,pending);SpawnPending();if(Active){grid.Workers?.BeginShelter();grid.GetComponent<CombatHealthHUD>()?.ShowRaidNotice(true);}grid.Stock.Notify();
        }
        void PrepareSpawnCells()
        {
            spawnCells.Clear();spawnGroups.Clear();spawnRetry=0;
            // Gather edge cells on each cardinal side of the current open territory.
            var edges=new List<Vector2Int>[4];for(int i=0;i<4;i++)edges[i]=new List<Vector2Int>();
            for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)
            {
                var p=new Vector2Int(x,y);if(!grid.IsUnlocked(p))continue;
                for(int d=0;d<4;d++){var q=p+dirs[d];if(grid.Inside(q)&&!grid.IsUnlocked(q))edges[d].Add(q);else if(!grid.Inside(q)&&grid.Walkable(p)&&(!grid.BuildingAt(p)||!DefenseTopology.BlocksHostileEntry(grid.BuildingAt(p).Definition.defenseKind)))edges[d].Add(p);}
            }
            var sides=new List<int>();for(int i=0;i<4;i++)if(edges[i].Count>0)sides.Add(i);
            if(sides.Count==0){for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++){var p=new Vector2Int(x,y);if(grid.Walkable(p)&&(!grid.BuildingAt(p)||!DefenseTopology.BlocksHostileEntry(grid.BuildingAt(p).Definition.defenseKind))&&(x==0||y==0||x==WorldGrid.Size-1||y==WorldGrid.Size-1))edges[0].Add(p);}if(edges[0].Count==0){pending=0;return;}sides.Add(0);}
            int sideCount=RaidDoctrine.SideCount(CurrentType,sides.Count);
            for(int i=0;i<sideCount;i++){int j=Random.Range(i,sides.Count);int a=sides[i];sides[i]=sides[j];sides[j]=a;}
            // Keep the selected directions throughout this wave; deduplicate corners.
            var unique=new HashSet<Vector2Int>();
            for(int i=0;i<sideCount;i++)foreach(var cell in edges[sides[i]])if(unique.Add(cell)){spawnCells.Add(cell);spawnGroups[cell]=sides[i]+1;}
            var queues=new List<Vector2Int>[sideCount];for(int i=0;i<sideCount;i++)queues[i]=new List<Vector2Int>();
            foreach(var p in spawnCells)queues[sides.IndexOf(spawnGroups[p]-1)].Add(p);
            foreach(var q in queues)for(int i=q.Count-1;i>0;i--){int j=Random.Range(0,i+1);var a=q[i];q[i]=q[j];q[j]=a;}
            spawnCells.Clear();int max=0;foreach(var q in queues)max=Mathf.Max(max,q.Count);for(int i=0;i<max;i++)foreach(var q in queues)if(i<q.Count)spawnCells.Add(q[i]);
        }
        void SpawnPending()
        {
            if(pending<=0)return;
            foreach(var cell in spawnCells)
            {
                if(pending<=0)break;
                if(!grid.Guards.CombatCellFree(cell))continue;
                var kind=RaidDoctrine.ChooseSlot(Wave,CurrentType,waveTotal,waveTotal-pending,n=>Random.Range(0,n));var profile=EnemyCombat.Get(kind);
                var body=RuntimePrimitive.Create(PrimitiveType.Capsule);body.name="Raider_"+kind+"_"+Wave;body.transform.SetParent(grid.transform,false);
                body.transform.localScale=Vector3.one*grid.cellSize*profile.Size;body.transform.position=grid.Center(cell,Vector2Int.one)+Vector3.up*grid.cellSize*profile.Size;
                var r=body.GetComponent<Renderer>();r.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();
                var color=kind==EnemyKind.Knight?new Color(.47f,.27f,.25f):kind==EnemyKind.Archer?new Color(.62f,.40f,.18f):kind==EnemyKind.Crossbowman?new Color(.65f,.30f,.38f):kind==EnemyKind.Brute?new Color(.44f,.13f,.08f):new Color(.72f,.22f,.13f);
                block.SetColor("_BaseColor",color);block.SetColor("_Color",color);r.SetPropertyBlock(block);
                var enemy=body.AddComponent<GuardEnemy>();enemy.Initialize(grid);enemy.EnableRaid(this,cell,kind,Wave);enemy.AssignRaidGroup(spawnGroups[cell],Wave);raiders.Add(enemy);pending--;
            }
            // A crowded edge is a queue, not a reason to stack or discard enemies.
        }
        public bool CanEnter(Vector2Int from,Vector2Int to)
        {
            if(!grid.Inside(to)||!grid.IsUnlocked(to))return false;
            var delta=to-from;int dx=Mathf.Abs(delta.x),dy=Mathf.Abs(delta.y);if(dx>1||dy>1||dx+dy==0)return false;
            if(dx+dy==2)
            {
                if(!grid.IsUnlocked(from))return false;
                var x=from+new Vector2Int(delta.x,0);var y=from+new Vector2Int(0,delta.y);
                return !grid.IsGate(from)&&!grid.IsGate(to)&&!grid.IsGate(x)&&!grid.IsGate(y)&&grid.CanStep(from,to);
            }
            var gate=grid.BuildingAt(to);
            if(gate&&DefenseTopology.BlocksHostileEntry(gate.Definition.defenseKind))return false;
            if(!grid.IsUnlocked(from))
            {
                if(!grid.Walkable(to))return false;
                var b=grid.BuildingAt(to);return !b||b.Definition.defenseKind==DefenseKind.None||DefenseTopology.AllowsPassage(b.Definition.defenseKind,b.QuarterTurns,to-from);
            }
            return grid.CanStep(from,to);
        }
        internal PlacedBuilding Barrier(Vector2Int from,Vector2Int to)
        {
            if(GridRoute.StepLength(from,to)>1f)return null;
            var b=grid.BuildingAt(to);if(b&&WorldGrid.BlocksWalking(b.Definition)&&!CanEnter(from,to))return b;
            b=grid.BuildingAt(from);if(b&&b.Definition.defenseKind==DefenseKind.Gate&&!CanEnter(from,to))return b;return null;
        }
        static int Id(Vector2Int p)=>p.x*WorldGrid.Size+p.y;
        static Vector2Int Cell(int i)=>new Vector2Int(i/WorldGrid.Size,i%WorldGrid.Size);
        internal List<Vector2Int> PathToHall(Vector2Int start,PlacedBuilding hall,GuardEnemy enemy=null,bool bandit=false)
        {
            using var profile=RaidPathMarker.Auto();
            if(!grid.Inside(start)||!hall)return null;
            var navigation=grid.Navigation;navigation.BeginSearch();
            float Estimate(Vector2Int p){if(!bandit)return 0;var nearest=new Vector2Int(Mathf.Clamp(p.x,hall.Anchor.x,hall.Anchor.x+hall.Footprint.x-1),Mathf.Clamp(p.y,hall.Anchor.y,hall.Anchor.y+hall.Footprint.y-1));return Mathf.Max(0,Vector2Int.Distance(p,nearest)-(enemy?EnemyCombat.Get(enemy.Kind).Range:1f))*.1f;}
            var occupied=grid.Guards.CombatCells(combatScratch,null,enemy);
            if(stamp==int.MaxValue){System.Array.Clear(seen,0,seen.Length);stamp=0;}stamp++;heap.Clear();int first=Id(start);seen[first]=stamp;costs[first]=0;parent[first]=-1;heap.Push(first,Estimate(start));
            while(heap.Count>0)
            {
                int id=heap.Pop(out float priority);var p=Cell(id);float cost=costs[id];if(priority>cost+Estimate(p)+.0001f)continue;
                if(!occupied.Contains(p)&&grid.IsUnlocked(p)&&(enemy?EnemyCombat.BuildingTarget(grid,enemy.Kind,p,hall,out _):GridRoute.Adjacent(p,hall.Anchor,hall.Footprint)))
                {var result=new List<Vector2Int>();for(int k=id;k!=first;k=parent[k])result.Add(Cell(k));result.Reverse();return result;}
                foreach(var d in GridRoute.Directions)
                {
                    var n=p+d;if(!(bandit?grid.Inside(n):grid.IsUnlocked(n)))continue;
                    if(new RectInt(hall.Anchor,hall.Footprint).Contains(n))continue;
                    bool busy=occupied.Contains(n);
                    var barrier=Barrier(p,n);if(id==first&&busy&&!barrier)continue;
                    bool projectedExit=GridRoute.StepLength(p,n)==1f&&grid.IsUnlocked(p)&&!grid.Walkable(p)&&grid.Walkable(n)&&!grid.IsGate(n);
                    if(!(bandit?grid.CanStep(p,n,true)&&!grid.IsGate(n):CanEnter(p,n))&&!barrier&&!projectedExit)continue;
                    float next=cost+GridRoute.StepLength(p,n)/navigation.Speed(n)+(barrier?BreachCost(barrier,enemy):0)+(busy?4f:0f);int ni=Id(n);
                    if(seen[ni]==stamp&&next>=costs[ni]-.0001f)continue;seen[ni]=stamp;costs[ni]=next;parent[ni]=id;heap.Push(ni,next+Estimate(n));
                }
            }return null;
        }
        float BreachCost(PlacedBuilding barrier,GuardEnemy enemy)
        {
            float protection=grid.Economy.Research.BuildingDamageMultiplier(barrier.Definition.defenseKind);
            if(!enemy)return barrier.Health/(12f*protection);
            if(!SiegeRules.IsSiege(enemy.Kind))return barrier.Health/(enemy.AttackDamage*protection);
            float damage=SiegeRules.BuildingDamage(enemy.AttackDamage,enemy.Kind,barrier.Definition.defenseKind);
            return SiegeRules.BreachSeconds(barrier.Health,damage*protection,EnemyCombat.Get(enemy.Kind).Interval);
        }
        internal PlacedBuilding FindSiegeTarget(GuardEnemy enemy,Vector2Int cell)
        {
            int radius=Mathf.CeilToInt(EnemyCombat.Get(enemy.Kind).Range);PlacedBuilding best=null;float score=float.NegativeInfinity;
            for(int x=-radius;x<=radius;x++)for(int y=-radius;y<=radius;y++)
            {
                var p=cell+new Vector2Int(x,y);if(!grid.Inside(p))continue;
                var b=grid.BuildingAt(p);if(!b||!SiegeRules.Fortification(b.Definition.defenseKind)||b.Health<=0)continue;
                if(!EnemyCombat.BuildingTarget(grid,enemy.Kind,cell,b,out var aim))continue;
                float rank=SiegeRules.Priority(enemy.Kind,b.Definition.defenseKind,Vector2Int.Distance(cell,aim));
                if(rank>score){best=b;score=rank;}
            }
            return best;
        }
        GuardEnemy SiegePriorityTarget(PlacedBuilding b)
        {
            GuardEnemy best=null;float distance=b.AttackRange*grid.cellSize;
            foreach(var e in grid.Guards.Enemies)
            {
                if(!e||!e.IsAlive||!SiegeRules.IsSiege(e.Kind))continue;
                float d=WarriorCombat.HorizontalDistance(b.transform.position,e.transform.position);if(d<=distance){distance=d;best=e;}
            }
            return best?best:grid.Guards.ClosestEnemy(b.transform.position,b.AttackRange*grid.cellSize);
        }
        void ApplySiegeImpact(EnemyShot shot)
        {
            // Fixed landing cell, not a homing missile. The primary building is hit once.
            var primary=shot.Building;var victims=new HashSet<PlacedBuilding>();
            int radius=Mathf.CeilToInt(SiegeRules.SplashRadius);
            for(int x=-radius;x<=radius;x++)for(int y=-radius;y<=radius;y++)
            {
                if(x*x+y*y>SiegeRules.SplashRadius*SiegeRules.SplashRadius)continue;
                var p=shot.TargetCell+new Vector2Int(x,y);if(!grid.Inside(p))continue;
                var b=grid.BuildingAt(p);if(b&&b!=primary&&SiegeRules.Fortification(b.Definition.defenseKind))victims.Add(b);
            }
            if(primary&&primary.gameObject.activeSelf&&grid.BuildingAt(shot.TargetCell)==primary)
                grid.DamageBuilding(primary,SiegeRules.BuildingDamage(shot.Damage,shot.Attacker,primary.Definition.defenseKind));
            foreach(var b in victims)if(b&&b.gameObject.activeSelf)
                grid.DamageBuilding(b,SiegeRules.BuildingDamage(shot.Damage*SiegeRules.SplashFraction,shot.Attacker,b.Definition.defenseKind));
        }
        internal PlacedBuilding AdjacentDefense(Vector2Int cell)
        {
            PlacedBuilding best=null;int priority=0;
            foreach(var d in dirs){var b=grid.BuildingAt(cell+d);if(!b)continue;int rank=b.Definition.defenseKind==DefenseKind.Tower&&grid.Economy.IsOperating(b)?3:b.Definition.outpostCapacity>0&&grid.Guards.Deployed(b)?2:0;if(rank>priority){priority=rank;best=b;}}
            return best;
        }
        internal void BuildingRemoved(PlacedBuilding b)=>cooldowns.Remove(b);
        static readonly Unity.Profiling.ProfilerMarker TickMarker=new Unity.Profiling.ProfilerMarker("WildTown.Raid.Tick");
        public void Tick(float dt)
        {
            using var profile=TickMarker.Auto();
            bool was=Active;
            spawnRetry-=dt;if(pending>0&&spawnRetry<=0){spawnRetry=.5f;SpawnPending();}
            TickEnemyShots(dt);if(grid.Economy.GameOver)return;
            for(int i=raiders.Count-1;i>=0;i--){var e=raiders[i];if(!e||!e.IsAlive){raiders.RemoveAt(i);continue;}e.TickRaid(dt);if(grid.Economy.GameOver)return;}
            // Existing level 1/2 towers and town hall keep their old damage timing.
            // Specialized towers deliver damage on impact; catapult stones strike a fixed area.
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.AttackRange<=0||!grid.Economy.IsOperating(b))continue;
                cooldowns.TryGetValue(b,out float cd);cd-=dt;if(cd>0){cooldowns[b]=cd;continue;}
                var target=b.IsSpecialized&&b.Specialization==TowerBranch.Ballista?SiegePriorityTarget(b):grid.Guards.ClosestEnemy(b.transform.position,b.AttackRange*grid.cellSize);
                if(!target){cooldowns[b]=0;continue;}
                cooldowns[b]=Mathf.Max(.1f,b.AttackInterval);
                if(b.IsSpecialized)
                {
                    var turret=b.transform.childCount>0?b.transform.GetChild(0).Find("Turret"):null;
                    if(turret){var direction=target.transform.position-turret.position;direction.y=0;if(direction.sqrMagnitude>.0001f){
                        if(b.Specialization==TowerBranch.Ballista)TowerMotion.Launch(turret,direction);
                        else turret.rotation=Quaternion.LookRotation(direction);
                    }}
                }
                for(int arrow=0;arrow<b.ArrowsPerAttack;arrow++)Shoot(b,target,arrow,b.ArrowsPerAttack);
                if(!b.IsSpecialized)target.Damage(CombatRules.TowerDamage(b.AttackDamage*b.ArrowsPerAttack,CombatDamageType.Arrow,target.Kind));
            }
            TickTowerShots(dt);
            raiders.RemoveAll(e=>!e||!e.IsAlive);
            if(was&&!Active){breachObjectives.Clear();breachSeen.Clear();focusTargets.Clear();grid.Stock.Notify();}
        }
        internal void FireEnemy(GuardEnemy enemy,GuardService.Soldier soldier,PlacedBuilding building,Vector2Int targetCell)
        {
            bool bolt=enemy.Kind==EnemyKind.Crossbowman;
            bool siege=enemy.Kind==EnemyKind.Catapult;
            var from=enemy.transform.position+Vector3.up*.12f*grid.cellSize;
            var to=soldier!=null?soldier.Body.transform.position:grid.Center(targetCell,Vector2Int.one)+Vector3.up*.5f*grid.cellSize;
            var go=RuntimePrimitive.Create(siege?PrimitiveType.Sphere:PrimitiveType.Cube);go.name=siege?"EnemySiegeStone":bolt?"EnemyBolt":"EnemyArrow";go.transform.SetParent(grid.transform,false);go.transform.position=from;
            var direction=to-from;if(direction.sqrMagnitude>.000001f)go.transform.rotation=Quaternion.LookRotation(direction);
            go.transform.localScale=(siege?Vector3.one*.27f:new Vector3(.045f,.045f,bolt ? .22f : .34f))*grid.cellSize;var shotRenderer=go.GetComponent<Renderer>();shotRenderer.sharedMaterial=grid.fallbackBuildingMaterial;if(!grid.DetailShadows)shotRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            enemyShots.Add(new EnemyShot{Body=go,From=from,Soldier=soldier,Building=building,TargetCell=targetCell,Duration=Mathf.Max(.08f,Vector3.Distance(from,to)/(grid.cellSize*(siege?6f:bolt?18f:12f))),Damage=enemy.AttackDamage,Bolt=bolt,Siege=siege,Bandit=enemy.IsBandit,Attacker=enemy.Kind});
        }
        void TickEnemyShots(float dt)
        {
            for(int i=enemyShots.Count-1;i>=0;i--)
            {
                var shot=enemyShots[i];shot.Age+=dt;
                if(shot.Siege)
                {
                    var landing=grid.Center(shot.TargetCell,Vector2Int.one)+Vector3.up*.5f*grid.cellSize;
                    float progress=Mathf.Clamp01(shot.Age/shot.Duration);
                    if(shot.Body)shot.Body.transform.position=Vector3.Lerp(shot.From,landing,progress)+Vector3.up*Mathf.Sin(progress*Mathf.PI)*2f*grid.cellSize;
                    if(progress<1)continue;
                    ApplySiegeImpact(shot);
                    if(shot.Body)Object.Destroy(shot.Body);enemyShots.RemoveAt(i);continue;
                }
                bool alive=shot.Soldier!=null?grid.Guards.Attackable(shot.Soldier):shot.Building&&shot.Building.gameObject.activeSelf&&grid.BuildingAt(shot.TargetCell)==shot.Building;
                if(alive)
                {
                    var to=shot.Soldier!=null?shot.Soldier.Body.transform.position:grid.Center(shot.TargetCell,Vector2Int.one)+Vector3.up*.5f*grid.cellSize;
                    if(shot.Body&&shot.Age<shot.Duration)
                    {
                        float t=shot.Age/shot.Duration;var pos=Vector3.Lerp(shot.From,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*(shot.Bolt ? .08f : .35f)*grid.cellSize;
                        var d=pos-shot.Body.transform.position;if(d.sqrMagnitude>.000001f)shot.Body.transform.rotation=Quaternion.LookRotation(d);shot.Body.transform.position=pos;continue;
                    }
                    if(shot.Age>=shot.Duration&&WarriorCombat.LineClear(grid,grid.Cell(shot.From),grid.Cell(to),shot.Soldier!=null&&shot.Soldier.Mounted?shot.Soldier.Post:shot.Building))
                    {if(shot.Soldier!=null)grid.Guards.DamageSoldier(shot.Soldier,shot.Damage,shot.Attacker);else if(!shot.Bandit||grid.Bandits.CanDamageBuildings)grid.DamageBuilding(shot.Building,shot.Damage);}
                }
                if(shot.Body)Object.Destroy(shot.Body);enemyShots.RemoveAt(i);
            }
        }
        void TickTowerShots(float dt)
        {
            for(int i=shots.Count-1;i>=0;i--)
            {
                var shot=shots[i];shot.Age+=dt;
                if(shot.Splash<=0&&shot.Damage>0&&shot.Target&&shot.Target.IsAlive)shot.To=shot.Target.transform.position;
                float t=Mathf.Clamp01(shot.Age/shot.Duration);
                if(shot.Body)
                {
                    var pos=Vector3.Lerp(shot.From,shot.To,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*shot.Arc*grid.cellSize;
                    var d=pos-shot.Body.transform.position;if(shot.Splash<=0&&d.sqrMagnitude>.000001f)shot.Body.transform.rotation=Quaternion.LookRotation(d);
                    shot.Body.transform.position=pos;
                }
                if(t<1)continue;
                if(shot.Splash>0)
                {
                    // Damage unregisters dead enemies immediately. Snapshot before applying it.
                    var victims=new List<GuardEnemy>();float radius=shot.Splash*grid.cellSize;
                    foreach(var enemy in grid.Guards.Enemies)
                        if(enemy&&enemy.IsAlive&&WarriorCombat.HorizontalDistance(enemy.transform.position,shot.To)<=radius)victims.Add(enemy);
                    foreach(var enemy in victims)if(enemy&&enemy.IsAlive)enemy.Damage(CombatRules.TowerDamage(shot.Damage,shot.Type,enemy.Kind));
                }
                else if(shot.Damage>0&&shot.Target&&shot.Target.IsAlive)shot.Target.Damage(CombatRules.TowerDamage(shot.Damage,shot.Type,shot.Target.Kind));
                if(shot.Body)Object.Destroy(shot.Body);shots.RemoveAt(i);
            }
        }
        void Shoot(PlacedBuilding b,GuardEnemy target,int index,int count)
        {
            bool ballista=b.IsSpecialized&&b.Specialization==TowerBranch.Ballista,catapult=b.IsSpecialized&&b.Specialization==TowerBranch.Catapult;
            var from=b.transform.position+Vector3.up*grid.cellSize;
            towerRenderers.Clear();b.GetComponentsInChildren<Renderer>(false,towerRenderers);
            foreach(var r in towerRenderers)if(r&&r.enabled)from.y=Mathf.Max(from.y,r.bounds.max.y-.15f*grid.cellSize);towerRenderers.Clear();
            var to=target.transform.position;if(catapult)to.y=grid.Center(grid.Cell(to),Vector2Int.one).y+.12f*grid.cellSize;
            from+=Vector3.Cross(Vector3.up,(to-from).normalized)*((index-(count-1)*.5f)*.16f*grid.cellSize);
            var go=RuntimePrimitive.Create(catapult?PrimitiveType.Sphere:PrimitiveType.Cube);go.name=catapult?"CatapultStone":ballista?"BallistaBolt":"Arrow";go.transform.SetParent(grid.transform,false);go.transform.position=from;
            if((to-from).sqrMagnitude>.000001f)go.transform.rotation=Quaternion.LookRotation(to-from);
            go.transform.localScale=(catapult?Vector3.one*.27f:ballista?new Vector3(.085f,.085f,.65f):new Vector3(.045f,.045f,.3f))*grid.cellSize;
            var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=grid.fallbackBuildingMaterial;if(!grid.DetailShadows)renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var color=catapult?new Color(.42f,.43f,.45f):ballista?new Color(.43f,.30f,.17f):new Color(.72f,.60f,.39f);var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);renderer.SetPropertyBlock(block);
            float duration=!b.IsSpecialized ? .25f :Mathf.Max(.12f,Vector3.Distance(from,to)/(grid.cellSize*(catapult?7f:ballista?18f:14f)));
            shots.Add(new Shot{Body=go,From=from,To=to,Target=target,Duration=duration,Arc=catapult?1.8f:ballista ? .08f : .25f,Damage=b.IsSpecialized?b.AttackDamage*grid.Economy.Research.TowerDamageMultiplier(b.Specialization):0,Type=catapult?CombatDamageType.Blunt:ballista?CombatDamageType.Bolt:CombatDamageType.Arrow,Splash=catapult?TowerCombat.Splash(b.Specialization):0});
        }
    }
}

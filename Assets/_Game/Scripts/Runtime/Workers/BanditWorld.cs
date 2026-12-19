using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // One world scheduler owns all camp patrols and the single rotating bandit raid.
    public sealed class BanditWorld
    {
        sealed class Camp
        {
            public NatureNode Node;public bool HadExpedition;
            public readonly List<GuardEnemy> Patrol=new List<GuardEnemy>();
            public readonly Dictionary<GuardEnemy,Vector2Int> Goals=new Dictionary<GuardEnemy,Vector2Int>();
        }
        readonly WorldGrid grid; readonly GridRoute routes;
        readonly HashSet<Vector2Int> combatScratch=new HashSet<Vector2Int>();
        readonly List<Camp> camps=new List<Camp>();
        readonly List<GuardEnemy> raiders=new List<GuardEnemy>();
        readonly Dictionary<GuardEnemy,Vector2Int> retreatGoals=new Dictionary<GuardEnemy,Vector2Int>();
        readonly Dictionary<GuardEnemy,PlacedBuilding> targets=new Dictionary<GuardEnemy,PlacedBuilding>();
        public static bool IsRaidCycle(int cycle)=>cycle>SettlementEconomy.BanditGraceCycles*SettlementEconomy.RaidPeriod&&cycle%SettlementEconomy.RaidPeriod==SettlementEconomy.BanditRaidMinute;
        int turn,quota,destroyed;Camp source;bool retreat;float poll,stagnation;
        int lastDestroyed;readonly Dictionary<GuardEnemy,Vector2Int> lastRaidCells=new Dictionary<GuardEnemy,Vector2Int>();
        public bool RaidActive=>source!=null;
        internal bool CanDamageBuildings=>source!=null&&!retreat;
        internal bool Occupies(Vector2Int p)=>raiders.Exists(e=>e&&e.IsAlive&&e.Occupies(p))||camps.Exists(c=>c.Patrol.Exists(e=>e&&e.IsAlive&&e.Occupies(p)));
        public BanditWorld(WorldGrid world){grid=world;routes=new GridRoute(world);}
        Camp Find(NatureNode node)=>camps.Find(c=>c.Node==node);
        internal int PatrolCount(NatureNode node){var c=Find(node);if(c==null)return 0;int count=0;foreach(var e in c.Patrol)if(e&&e.IsAlive)count++;return count;}
        internal bool ValidateLaunch(NatureNode node,IReadOnlyList<BanditExpedition.Member> members)
        {
            var checkedHomes=new HashSet<PlacedBuilding>();foreach(var m in members)if(checkedHomes.Add(m.Source))
            {var exit=routes.Exit(m.Source.Anchor,m.Source.Footprint);if(!exit.HasValue||routes.Find(exit.Value,node.Anchor,node.Footprint,true)==null)return false;}return true;
        }
        internal void Restore(SettlementSnapshot s)
        {
            if(grid.Nature==null)return;
            foreach(var n in grid.Nature.Nodes)if(n.Definition.kind==NatureKind.BanditCamp)camps.Add(new Camp{Node=n});
            camps.Sort((a,b)=>{int x=a.Node.Anchor.x.CompareTo(b.Node.Anchor.x);return x!=0?x:a.Node.Anchor.y.CompareTo(b.Node.Anchor.y);});
            turn=s!=null?Mathf.Max(0,s.banditTurn):0;
            foreach(var c in camps)
            {
                if(s!=null&&s.banditPatrolSchema==1&&s.bandits!=null)
                {
                    foreach(var d in s.bandits)if(d.camp==c.Node.Anchor&&d.kind>=0&&d.kind<EnemyCombat.InfantryKindCount&&d.health>0)
                    {var e=Spawn(c,(EnemyKind)d.kind,true,d.cell,d.health);if(e)c.Patrol.Add(e);}
                }
                else foreach(var kind in BanditExpedition.Enemies(BanditExpedition.Strength(c.Node)))
                {var e=Spawn(c,kind,true);if(e)c.Patrol.Add(e);}
            }
        }
        internal void Capture(SettlementSnapshot s)
        {
            s.banditPatrolSchema=1;s.banditTurn=turn;
            foreach(var c in camps)foreach(var e in c.Patrol)if(e&&e.IsAlive)s.bandits.Add(new SaveBandit{camp=c.Node.Anchor,cell=e.CurrentCell,kind=(int)e.Kind,health=e.Health});
        }
        Vector2Int? FreeNear(Camp c,int radius=4)
        {
            var center=c.Node.Anchor+c.Node.Footprint/2;var cells=new List<Vector2Int>();
            for(int x=-radius;x<=radius;x++)for(int y=-radius;y<=radius;y++)
            {var p=center+new Vector2Int(x,y);if(grid.Walkable(p,true)&&!grid.IsGate(p)&&grid.Guards.CombatCellFree(p))cells.Add(p);}
            return cells.Count>0?cells[Random.Range(0,cells.Count)]:(Vector2Int?)null;
        }
        GuardEnemy Spawn(Camp camp,EnemyKind kind,bool patrol,Vector2Int? preferred=null,float health=-1)
        {
            var p=preferred.HasValue&&grid.Walkable(preferred.Value,true)&&grid.Guards.CombatCellFree(preferred.Value)?preferred:FreeNear(camp,6);if(!p.HasValue)return null;
            var profile=EnemyCombat.Get(kind);var body=RuntimePrimitive.Create(PrimitiveType.Capsule);body.name=(patrol?"BanditPatrol_":"BanditRaider_")+kind;body.transform.SetParent(grid.transform,false);
            body.transform.localScale=Vector3.one*grid.cellSize*profile.Size;body.transform.position=grid.Center(p.Value,Vector2Int.one)+Vector3.up*grid.cellSize*profile.Size;
            var rend=body.GetComponent<Renderer>();rend.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();var color=patrol?new Color(.42f,.27f,.15f):new Color(.63f,.19f,.12f);block.SetColor("_BaseColor",color);block.SetColor("_Color",color);rend.SetPropertyBlock(block);
            var e=body.AddComponent<GuardEnemy>();e.Initialize(grid);e.EnableBandit(grid.Raids,p.Value,kind,patrol,health);e.RefreshBanditVisibility();return e;
        }
        internal List<Vector2Int> Route(GuardEnemy e,Vector2Int goal,bool retreating)=>routes.FindOpenCell(e.CurrentCell,goal,grid.Guards.CombatCells(combatScratch,null,e),true);
        internal GuardEnemy ExpeditionTarget(NatureNode camp,Vector3 position,System.Func<GuardEnemy,float> rank=null)
        {
            var c=Find(camp);if(c==null)return null;GuardEnemy best=null;float d=float.PositiveInfinity;
            foreach(var e in c.Patrol)if(e&&e.IsAlive){float n=rank!=null?-rank(e):(position-e.transform.position).sqrMagnitude;if(n<d){best=e;d=n;}}return best;
        }
        internal bool ThreatNear(Vector2Int p,int radius)
        {foreach(var e in grid.Guards.Enemies)if(e&&e.IsAlive&&(e.CurrentCell-p).sqrMagnitude<=radius*radius)return true;return false;}
        internal System.Func<Vector2Int,Vector2Int,bool> ScoutSafety(Vector2Int start)
        {
            var threats=new List<Vector2Int>();foreach(var e in grid.Guards.Enemies)if(e&&e.IsAlive&&(e.CurrentCell-start).sqrMagnitude<=WorldGrid.ScoutSight*WorldGrid.ScoutSight)threats.Add(e.CurrentCell);
            if(threats.Count==0)return null;
            return (a,b)=>{foreach(var p in threats){int before=(a-p).sqrMagnitude,after=(b-p).sqrMagnitude;if(after<WorldGrid.ScoutSight*WorldGrid.ScoutSight&&after<before)return false;}return true;};
        }
        internal void TryConquer(NatureNode camp,Vector2Int soldier)
        {
            var c=Find(camp);if(c==null||!grid.Nature.Contains(camp)||c.Patrol.Exists(e=>e&&e.IsAlive)||!GridRoute.Adjacent(soldier,camp.Anchor,camp.Footprint))return;
            int level=BanditExpedition.Strength(camp);if(!grid.Nature.Remove(camp))return;grid.Guards.HoldCapturedCamp(camp);
            grid.Loot.Queue(BanditExpedition.Rewards(level));
            grid.GetComponent<CombatHealthHUD>()?.ShowBanditNotice("Лагерь разбойников уничтожен!\nТрофеи ожидают доставки");
            if(c==source)retreat=true;
        }
        internal void OnCycle(int cycle)
        {
            if(!IsRaidCycle(cycle)||RaidActive||grid.Raids.Active)return;
            var eligible=camps.FindAll(c=>grid.Nature.Contains(c.Node));if(eligible.Count==0)return;
            // Monotonic sorted anchor key ensures rotation remains stable after camp destruction.
            source=eligible.Find(c=>Key(c)>=turn)??eligible[0];turn=Key(source)+1;quota=Random.Range(5,9);destroyed=0;lastDestroyed=0;stagnation=0;lastRaidCells.Clear();retreat=false;retreatGoals.Clear();targets.Clear();
            var kinds=BanditExpedition.Enemies(BanditExpedition.Strength(source.Node));int count=Random.Range(2,7);
            for(int i=0;i<count;i++){var e=Spawn(source,kinds[Random.Range(0,kinds.Length)],false);if(e)raiders.Add(e);}
            if(raiders.Count==0){source=null;return;}grid.Workers?.BeginShelter();grid.GetComponent<CombatHealthHUD>()?.ShowRaidNotice(true);grid.Stock.Notify();
        }
        static int Key(Camp c)=>c.Node.Anchor.x*WorldGrid.Size+c.Node.Anchor.y;
        internal void BuildingDestroyed(PlacedBuilding b){if(RaidActive&&!retreat&&!b.Definition.isRoad){destroyed++;if(destroyed>=quota)retreat=true;}}
        PlacedBuilding Target(GuardEnemy e)
        {
            if(targets.TryGetValue(e,out var old)&&old&&old.gameObject.activeSelf)return old;
            PlacedBuilding best=null;float d=float.PositiveInfinity;
            foreach(var b in grid.PlacedBuildings)if(b&&b!=grid.TownHall&&!b.Definition.isRoad){var nearest=new Vector2Int(Mathf.Clamp(e.CurrentCell.x,b.Anchor.x,b.Anchor.x+b.Footprint.x-1),Mathf.Clamp(e.CurrentCell.y,b.Anchor.y,b.Anchor.y+b.Footprint.y-1));float n=(nearest-e.CurrentCell).sqrMagnitude;if(n<d){d=n;best=b;}}
            targets[e]=best;return best;
        }
        void Patrol(Camp c,GuardEnemy e,float dt)
        {
            if(e.MoveReservation.HasValue){e.TickBandit(dt,null,null,false,true);return;}
            var center=c.Node.Anchor+c.Node.Footprint/2;Vector2Int goal;
            // Patrol targets are bounded around camp. A nearby exposed worker or soldier attracts the patrol.
            var worker=grid.Workers?.BanditCivilian(e.CurrentCell,6);GuardService.Soldier soldier=null;float distance=36;
            foreach(var s in grid.Guards.Soldiers)if(grid.Guards.Attackable(s)&&(s.Cell-center).sqrMagnitude<=100){float d=(s.Cell-e.CurrentCell).sqrMagnitude;if(d<distance){distance=d;soldier=s;}}
            if(soldier!=null)goal=soldier.Cell;else if(worker!=null&&(worker.Cell-center).sqrMagnitude<=100)goal=worker.Cell;
            else if(!c.Goals.TryGetValue(e,out goal)||goal==e.CurrentCell||!grid.Walkable(goal,true)){goal=FreeNear(c,5)??e.CurrentCell;c.Goals[e]=goal;}
            // Pursue toward a free neighbour instead of occupying another combatant's cell.
            if(!grid.Guards.CombatCellFree(goal,null,e)){foreach(var d in GridRoute.Directions){var p=goal+d;if(grid.Walkable(p,true)&&grid.Guards.CombatCellFree(p,null,e)){goal=p;break;}}}
            e.TickBandit(dt,goal,null,false,true);
        }
        public void Tick(float dt)
        {
            poll-=dt;bool refresh=poll<=0;if(refresh)poll=.35f;
            foreach(var c in camps)
            {
                if(!grid.Nature.Contains(c.Node))continue;
                c.Patrol.RemoveAll(e=>!e||!e.IsAlive);
                bool expedition=grid.Guards.ExpeditionPresent(c.Node);
                if(c.HadExpedition&&!expedition){grid.GetComponent<CombatHealthHUD>()?.ShowBanditNotice("Отряд покинул лагерь или погиб. Лагерь не захвачен.");c.HadExpedition=false;}
                if(expedition)c.HadExpedition=true;
                foreach(var e in c.Patrol){if(c.Node.Visual||e.IsVisible||expedition)Patrol(c,e,dt);if(refresh)e.RefreshBanditVisibility();}
            }
            if(source==null)return;
            // If all paths are physically blocked, don't hold the economic clock indefinitely.
            stagnation+=dt;if(refresh){bool progress=lastDestroyed!=destroyed;lastDestroyed=destroyed;foreach(var e in raiders)if(e&&e.IsAlive){if(!lastRaidCells.TryGetValue(e,out var old)||old!=e.CurrentCell)progress=true;lastRaidCells[e]=e.CurrentCell;}if(progress)stagnation=0;}
            if(!retreat&&stagnation>90){retreat=true;stagnation=0;}
            if(retreat&&stagnation>90){foreach(var e in raiders)if(e&&e.IsAlive)e.Despawn();raiders.Clear();}
            for(int i=raiders.Count-1;i>=0;i--)
            {
                var e=raiders[i];if(!e||!e.IsAlive){raiders.RemoveAt(i);continue;}
                if(refresh)e.RefreshBanditVisibility();var b=retreat?null:Target(e);if(!retreat&&!b)retreat=true;
                if(retreat)
                {
                    if((e.CurrentCell-source.Node.Anchor).sqrMagnitude<=36){e.Despawn();raiders.RemoveAt(i);continue;}
                    if(!retreatGoals.TryGetValue(e,out var goal)){goal=FreeNear(source,6)??source.Node.Anchor;retreatGoals[e]=goal;}
                    if(e.CurrentCell==goal){e.Despawn();raiders.RemoveAt(i);continue;}
                    e.TickBandit(dt,goal,null,true,false);
                }
                else e.TickBandit(dt,null,b,false,false);
            }
            if(raiders.Count==0){source=null;targets.Clear();retreatGoals.Clear();grid.Stock.Notify();}
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Soldiers remain on the payroll/roster of their source barracks while assigned to an outpost.
    public sealed class GuardService
    {
        internal sealed class Soldier
        {
            public PlacedBuilding Source,Post;public NatureNode Expedition;public bool ExpeditionReturning;public int FieldOrder;public FieldFormation Formation;public long FormationGroup;public Vector2Int OrderCenter,OrderStation,PreferredStation,FormationForward;public bool FollowingEnemy;public WarriorKind Kind;public GameObject Body;public GameObject WoundMarker;public Transform Weapon;
            public Vector2Int Cell, Goal;public bool EvacuationPending;public Vector2Int EvacuationAnchor,EvacuationSize;public List<Vector2Int> Path;public int Step;public float Retry,Attack,Swing;public Vector2Int? MoveReservation;
            public BarracksRoster.Warrior Unit;
            public GuardEnemy Focus,Unreachable;public float AvoidTime,KiteTime,RetreatRetry,ProtectionRefresh;public Dictionary<GuardEnemy,bool> ProtectionCache;public bool TacticalRetreat,Regrouping,Intercepting;
            public PlacedBuilding Clinic;public WorkerService.Worker Doctor;public bool InTreatment,Escorted,Returning,RouteBlocked;public float TreatmentTime;
            public bool Wounded=>Unit.NeedsTreatment;
            public bool Mounted=>Post&&Post.GarrisonCapacity>0&&Post.Definition.defenseKind==DefenseKind.Wall&&Post.Level>=3;
        }
        readonly WorldGrid grid;readonly GridRoute routes;long nextFormationGroup=1;
        readonly List<Soldier> soldiers=new List<Soldier>();
        readonly HashSet<Vector2Int> combatScratch=new HashSet<Vector2Int>();
        readonly List<GuardEnemy> enemies=new List<GuardEnemy>();
        readonly List<Projectile> projectiles=new List<Projectile>();
        sealed class Projectile {public GameObject Body;public GuardEnemy Target;public BarracksRoster.Warrior Unit;public Vector3 From;public float Age,Duration,Damage;public bool Bolt,Elevated;}
        readonly Dictionary<PlacedBuilding,RectInt> zones=new Dictionary<PlacedBuilding,RectInt>();
        internal IReadOnlyList<Soldier> Soldiers=>soldiers;
        internal IReadOnlyList<GuardEnemy> Enemies=>enemies;
        public GuardService(WorldGrid world){grid=world;routes=new GridRoute(world);}
        internal void Capture(SettlementSnapshot data,List<PlacedBuilding> buildings)
        {
            foreach(var pair in zones)if(pair.Key)data.zones.Add(new SaveZone{building=buildings.IndexOf(pair.Key),position=pair.Value.position,size=pair.Value.size});
            foreach(var s in soldiers)if(s.Source&&s.Post&&s.Source.Roster!=null)data.guards.Add(new SaveGuard{source=buildings.IndexOf(s.Source),post=buildings.IndexOf(s.Post),unit=s.Source.Roster.IndexOf(s.Unit),clinic=s.InTreatment?buildings.IndexOf(s.Clinic):-1,treating=s.InTreatment,deployed=s.Body!=null,cell=s.Cell,treatment=s.TreatmentTime,evacuationPending=s.EvacuationPending,evacuationAnchor=s.EvacuationAnchor,evacuationSize=s.EvacuationSize,expedition=s.Expedition!=null||s.ExpeditionReturning,expeditionReturning=s.ExpeditionReturning,camp=s.Expedition?.Anchor??default,fieldOrder=s.FieldOrder,orderCenter=s.OrderCenter,orderStation=s.OrderStation,formation=(int)s.Formation,preferredStation=s.PreferredStation,formationGroup=s.FormationGroup,formationForward=s.FormationForward});
        }
        internal void Restore(SettlementSnapshot data,List<PlacedBuilding> buildings)
        {
            foreach(var d in data.zones)SetZone(buildings[d.building],new RectInt(d.position,d.size));
            foreach(var d in data.guards)
            {
                var source=buildings[d.source];var post=buildings[d.post];var u=source.Roster.Units[d.unit];if(u.Assigned)continue;u.Assigned=true;
                var soldier=new Soldier{Source=source,Post=post,Kind=u.Kind,Unit=u,Clinic=d.clinic>=0?buildings[d.clinic]:null,InTreatment=d.clinic>=0&&d.treating,TreatmentTime=d.treatment,EvacuationPending=d.evacuationPending,EvacuationAnchor=d.evacuationAnchor,EvacuationSize=d.evacuationSize};soldier.Expedition=d.expedition?grid.Nature?.At(d.camp):null;if(soldier.Expedition!=null&&soldier.Expedition.Definition.kind!=NatureKind.BanditCamp)soldier.Expedition=null;soldier.ExpeditionReturning=d.expeditionReturning||d.expedition&&soldier.Expedition==null;soldier.FieldOrder=d.fieldOrder==4?1:d.fieldOrder;soldier.OrderCenter=d.orderCenter;soldier.OrderStation=d.orderStation;soldier.Formation=d.formation>=0&&d.formation<=3?(FieldFormation)d.formation:FieldFormation.Free;soldier.PreferredStation=soldier.Formation==FieldFormation.Free?d.orderStation:d.preferredStation;soldier.FormationGroup=d.formationGroup>0&&d.formationGroup<long.MaxValue?d.formationGroup:0;soldier.FormationForward=d.formationForward.sqrMagnitude==1?d.formationForward:FormationLayout.Forward(source.Anchor,d.orderCenter);if(soldier.FormationGroup>=nextFormationGroup)nextFormationGroup=soldier.FormationGroup+1;soldiers.Add(soldier);
                if(soldier.Mounted&&!soldier.InTreatment)SpawnMounted(soldier);
                else if(d.deployed&&!soldier.InTreatment&&grid.Walkable(d.cell,d.expedition||d.fieldOrder!=0)&&CombatCellFree(d.cell,soldier))Spawn(soldier,d.cell);
                else if(d.deployed&&!soldier.InTreatment){soldier.EvacuationPending=true;soldier.EvacuationAnchor=d.cell;soldier.EvacuationSize=Vector2Int.one;}
            }
            // Legacy free formations and expeditions had no persistent identifier.
            foreach(var s in soldiers)if(s.FormationGroup==0&&(IsFieldActive(s)||s.Expedition!=null&&!s.ExpeditionReturning))
            {
                var match=soldiers.Find(o=>o!=s&&o.FormationGroup>0&&(s.Expedition!=null?o.Expedition==s.Expedition: IsFieldActive(o)&&o.Formation==s.Formation&&o.Source==s.Source&&o.OrderCenter==s.OrderCenter&&o.FieldOrder==s.FieldOrder));
                s.FormationGroup=match!=null?match.FormationGroup:nextFormationGroup++;
            }
        }
        internal bool SendExpedition(NatureNode camp,IReadOnlyList<BanditExpedition.Member> members)
        {
            foreach(var m in members)if(!m.Available)return false;
            long group=nextFormationGroup++;foreach(var m in members){m.Unit.Assigned=true;soldiers.Add(new Soldier{Source=m.Source,Post=m.Source,Kind=m.Unit.Kind,Unit=m.Unit,Expedition=camp,FormationGroup=group,OrderCenter=camp.Anchor,OrderStation=camp.Anchor});}return true;
        }
        // A deployed expedition fighter provides sight on the way out, in combat and on return.
        internal void CollectExpeditionVision(List<Vector2Int> centers)
        {
            foreach(var s in soldiers)
                if((s.Expedition!=null||s.ExpeditionReturning||s.FieldOrder!=0)&&s.Body&&s.Body.activeSelf&&!s.InTreatment&&s.Unit!=null&&s.Unit.Health>0)
                    centers.Add(s.Cell);
        }
        internal int ExpeditionCount(NatureNode camp){int count=0;foreach(var s in soldiers)if(s.Expedition==camp&&!s.ExpeditionReturning)count++;return count;}
        internal bool ExpeditionPresent(NatureNode camp)=>soldiers.Exists(s=>s.Expedition==camp);
        internal void RecallExpedition(NatureNode camp){foreach(var s in soldiers)if(s.Expedition==camp){s.ExpeditionReturning=true;s.Path=null;s.Retry=0;s.Step=0;}}
        internal void HoldCapturedCamp(NatureNode camp)
        {
            var groups=new HashSet<long>();foreach(var s in soldiers)if(s.Expedition==camp&&!s.ExpeditionReturning&&!s.Wounded)groups.Add(s.FormationGroup);
            foreach(long id in groups)
            {
                var group=Squad(id);if(group.Count==0)continue;
                if(!RedirectSquad(id,camp.Anchor,2,group[0].Formation,out _))RecallSquad(id);
            }
            // Wounded and already returning members keep the medical return behavior.
            RecallExpedition(camp);
        }
        void TickExpedition(Soldier s,int i,float dt)
        {
            if(s.Expedition==null||!grid.Nature.Contains(s.Expedition)||s.Wounded){if(!s.ExpeditionReturning){s.ExpeditionReturning=true;s.Returning=false;s.Path=null;s.Retry=0;s.Step=0;}}
            if(s.ExpeditionReturning)
            {
                s.Focus=null;s.Intercepting=false;
                if(!s.Body){Release(i,false);return;}
                if(s.MoveReservation.HasValue){Walk(s,dt);return;}
                if(grid.CanApproach(s.Cell,s.Source.Anchor,s.Source.Footprint)){if(s.Wounded){s.Expedition=null;s.ExpeditionReturning=false;s.Path=null;if(grid.RaidActive)Hide(s);}else Release(i,false);return;}
                ReturnHome(s,dt);if(s.RouteBlocked&&!s.MoveReservation.HasValue)DefendWhileBlocked(s);return;
            }
            if(!s.Body){if(s.Retry>0)return;var exit=FreeExit(s.Source,s);if(!exit.HasValue){s.Retry=.5f;return;}Spawn(s,exit.Value);}
            if(s.MoveReservation.HasValue){Walk(s,dt);return;}
            var enemy=grid.Bandits.ExpeditionTarget(s.Expedition,s.Body.transform.position,e=>Rank(s,e,CanAttack(s,e)));
            if(enemy)
            {
                TrackFocus(s,enemy);
                if(CanAttack(s,enemy)){if(TryKite(s,enemy,dt))return;s.Path=null;s.Step=0;Face(s,enemy.transform.position);if(s.Attack<=0){s.Attack=grid.Economy.Research.AttackInterval(s.Kind);if(WarriorCombat.Ranged(s.Kind))Fire(s,enemy);else{s.Swing=.24f;SunvaleMotion.Act(s.Body,false);Hit(s.Unit,enemy,s.Unit.Damage);}}return;}
                var goal=grid.Cell(enemy.transform.position);
                if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count||s.Goal!=goal)){s.Retry=.8f;s.Goal=goal;s.Path=routes.FindAttack(s.Cell,enemy.transform.position,s.Kind,CombatCells(combatScratch,s),true);s.Step=0;s.RouteBlocked=s.Path==null;if(s.Path==null)RouteFailed(s,enemy);}
            }
            else {if(!ReferenceEquals(s.Focus,null)){s.Path=null;s.Step=0;s.Retry=0;}s.Focus=null;s.Intercepting=false;grid.Bandits.TryConquer(s.Expedition,s.Cell);if(s.ExpeditionReturning||s.Expedition==null||s.FieldOrder!=0)return;if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count)){s.Retry=.8f;s.Path=routes.FindCombatReturn(s.Cell,s.Expedition.Anchor,s.Expedition.Footprint,CombatCells(combatScratch,s),true);s.Step=0;}}
            Walk(s,dt);
        }
        // Field orders use the same physical soldiers, routes, weapons and roster reservations.
        internal int FieldCount(PlacedBuilding source){int count=0;foreach(var s in soldiers)if(s.Source==source&&(IsFieldActive(s)||s.Expedition!=null&&!s.ExpeditionReturning))count++;return count;}
        internal int RecallField(PlacedBuilding source)
        {
            int count=0;foreach(var s in soldiers)if(s.Source==source)
            {
                if(IsFieldActive(s)){StartFieldReturn(s);count++;}
                else if(s.Expedition!=null&&!s.ExpeditionReturning){s.ExpeditionReturning=true;s.Returning=false;s.Path=null;s.Step=0;s.Retry=0;count++;}
            }return count;
        }
        internal bool SendFieldOrder(PlacedBuilding source,IReadOnlyList<BarracksRoster.Warrior> units,Vector2Int center,bool defend,out string report,FieldFormation formation=FieldFormation.Free)
        {
            report="Выберите доступных воинов.";
            if(!source||!source.IsComplete||source.Roster==null||units==null||units.Count==0||grid.IsPaused||grid.Economy.GameOver)return false;
            var unique=new HashSet<BarracksRoster.Warrior>();foreach(var u in units)if(u==null||source.Roster.IndexOf(u)<0||u.Assigned||u.NeedsTreatment||!unique.Add(u))return false;
            if(!grid.IsExplored(center)){report="Выберите разведанную клетку.";return false;}
            var camp=grid.Nature.At(center);
            if(!defend&&camp!=null&&camp.Definition.kind==NatureKind.BanditCamp)
            {
                var members=new List<BanditExpedition.Member>();foreach(var u in units)members.Add(new BanditExpedition.Member{Source=source,Unit=u});
                return BanditExpedition.Attack(grid,camp,members,out report);
            }
            if(!PlanFieldFormation(source,units,center,formation,out var stations,out var ideal,out report))return false;
            var exit=routes.Exit(source.Anchor,source.Footprint);var forward=FormationLayout.Forward(exit??source.Anchor,center);
            long group=nextFormationGroup++;
            var sequence=new List<int>();for(int j=0;j<units.Count;j++)sequence.Add(j);
            // Tick walks the list backwards. Add rear ranks first so the front ranks leave first.
            if(formation!=FieldFormation.Free)sequence.Sort((a,b)=>{int c=Depth(stations[a],forward).CompareTo(Depth(stations[b],forward));return c!=0?c:b.CompareTo(a);});
            foreach(int j in sequence){var u=units[j];u.Assigned=true;soldiers.Add(new Soldier{Source=source,Post=source,Kind=u.Kind,Unit=u,FieldOrder=defend?2:1,OrderCenter=center,OrderStation=stations[j],PreferredStation=formation==FieldFormation.Free?stations[j]:ideal[j],Formation=formation,FormationGroup=group,FormationForward=forward});}
            report="Отряд в пути";return true;
        }
        static int Depth(Vector2Int p,Vector2Int forward)=>p.x*forward.x+p.y*forward.y;
        bool FormationCell(Vector2Int center,Vector2Int p)
        {
            if(!WorldGrid.WithinScoutSight(center,p)||!grid.IsExplored(p)||!grid.Walkable(p,true)||grid.IsGate(p))return false;
            var b=grid.BuildingAt(p);return (!b||b.Definition.isRoad)&&grid.Nature.At(p)==null;
        }
        internal bool PlanFieldFormation(PlacedBuilding source,IReadOnlyList<BarracksRoster.Warrior> units,Vector2Int center,FieldFormation formation,out Vector2Int[] stations,out Vector2Int[] ideal,out string report)
        {
            stations=null;ideal=null;report="Выберите доступных воинов и разведанную точку.";
            if(!source||!source.IsComplete||source.Roster==null||units==null||units.Count==0||!grid.IsExplored(center))return false;
            var exit=routes.Exit(source.Anchor,source.Footprint);if(!exit.HasValue){report="Выход из казармы перекрыт.";return false;}
            var reserved=new HashSet<Vector2Int>();foreach(var s in soldiers){if(IsFieldActive(s))reserved.Add(s.OrderStation);if(s.Body&&s.Body.activeSelf&&!s.MoveReservation.HasValue&&s.FieldOrder==0)reserved.Add(s.Cell);}
            var kinds=new List<WarriorKind>();foreach(var u in units)if(u==null||u.Assigned||u.NeedsTreatment||source.Roster.IndexOf(u)<0)return false;else kinds.Add(u.Kind);
            var forward=FormationLayout.Forward(exit.Value,center);ideal=FormationLayout.Ideal(kinds,formation,center,forward);
            var candidates=new List<Vector2Int>();
            for(int x=-WorldGrid.ScoutSight;x<=WorldGrid.ScoutSight;x++)for(int y=-WorldGrid.ScoutSight;y<=WorldGrid.ScoutSight;y++)
            {var p=center+new Vector2Int(x,y);if(FormationCell(center,p)&&!reserved.Contains(p))candidates.Add(p);}
            // One flood fill per confirmed/previewed point instead of one A* per candidate.
            if(candidates.Count<units.Count){report="Недостаточно свободных позиций для строя.";return false;}
            var reachable=new HashSet<Vector2Int>{exit.Value};var pending=new HashSet<Vector2Int>(candidates);pending.Remove(exit.Value);
            var queue=new Queue<Vector2Int>();queue.Enqueue(exit.Value);
            while(queue.Count>0&&pending.Count>0){var p=queue.Dequeue();foreach(var dir in GridRoute.Directions){var n=p+dir;if(!reachable.Contains(n)&&grid.CanStep(p,n,true)){reachable.Add(n);pending.Remove(n);queue.Enqueue(n);}}}
            candidates.RemoveAll(p=>!reachable.Contains(p));
            if(!FormationLayout.Assign(ideal,candidates,forward,formation,out stations)){report="Недостаточно доступных позиций. Выберите другую точку или уменьшите отряд.";return false;}
            report="Строй: "+FormationLayout.Name(formation);return true;
        }
        internal static bool IsFieldActive(Soldier s)=>s.FieldOrder==1||s.FieldOrder==2||s.FieldOrder==4;
        internal static bool IsCommandable(Soldier s)=>s.FormationGroup>0&&!s.Wounded&&!s.InTreatment&&(IsFieldActive(s)||s.Expedition!=null&&!s.ExpeditionReturning);
        internal List<Soldier> Squad(long id)=>soldiers.FindAll(s=>s.FormationGroup==id&&IsCommandable(s));
        internal bool RecallSquad(long id)
        {
            var members=Squad(id);if(grid.IsPaused||grid.Economy.GameOver||members.Count==0)return false;
            foreach(var s in members){if(s.Expedition!=null)s.OrderCenter=s.OrderStation=s.Expedition.Anchor;s.Expedition=null;s.ExpeditionReturning=false;StartFieldReturn(s);}return true;
        }
        internal bool PlanSquad(long id,Vector2Int center,FieldFormation formation,out Vector2Int[] stations,out Vector2Int[] ideal,out Vector2Int forward,out string report)
        {
            stations=null;ideal=null;forward=Vector2Int.up;report="Отряд недоступен.";
            var members=Squad(id);if(members.Count==0||grid.IsPaused||grid.Economy.GameOver)return false;
            if(!grid.IsExplored(center)){report="Выберите разведанную клетку.";return false;}
            var reserved=new HashSet<Vector2Int>();foreach(var s in soldiers)if(!members.Contains(s)){if(IsFieldActive(s))reserved.Add(s.OrderStation);if(s.Body&&s.Body.activeSelf){reserved.Add(s.Cell);if(s.MoveReservation.HasValue)reserved.Add(s.MoveReservation.Value);}}
            foreach(var e in enemies)if(e&&e.IsAlive){reserved.Add(e.CurrentCell);if(e.MoveReservation.HasValue)reserved.Add(e.MoveReservation.Value);}
            var kinds=new List<WarriorKind>();var starts=new List<Vector2Int>();Vector2 sum=Vector2.zero;
            foreach(var s in members){if(!s.Source){report="Казарма недоступна.";return false;}var start=s.Body?(Vector2Int?)(s.MoveReservation??s.Cell):routes.Exit(s.Source.Anchor,s.Source.Footprint);if(!start.HasValue){report="Выход из казармы перекрыт.";return false;}starts.Add(start.Value);sum+=(Vector2)start.Value;kinds.Add(s.Kind);}
            var origin=Vector2Int.RoundToInt(sum/members.Count);forward=center==origin&&members[0].FormationForward.sqrMagnitude==1?members[0].FormationForward:FormationLayout.Forward(origin,center);
            ideal=FormationLayout.Ideal(kinds,formation,center,forward);
            var candidates=new List<Vector2Int>();for(int x=-WorldGrid.ScoutSight;x<=WorldGrid.ScoutSight;x++)for(int y=-WorldGrid.ScoutSight;y<=WorldGrid.ScoutSight;y++){var p=center+new Vector2Int(x,y);if(FormationCell(center,p)&&!reserved.Contains(p))candidates.Add(p);}
            if(!FormationLayout.Assign(ideal,candidates,forward,formation,out stations)){report="Недостаточно свободных клеток.";return false;}
            for(int i=0;i<members.Count;i++)if(starts[i]!=stations[i]&&routes.FindCell(starts[i],stations[i],true)==null){report="Не все бойцы могут дойти до выбранного строя.";return false;}
            report="Строй: "+FormationLayout.Name(formation);return true;
        }
        internal bool RedirectSquad(long id,Vector2Int center,int order,FieldFormation formation,out string report)
        {
            report="Некорректный приказ.";if(order!=1&&order!=2&&order!=4)return false;
            var members=Squad(id);if(members.Count==0||grid.IsPaused||grid.Economy.GameOver||!grid.IsExplored(center))return false;
            var camp=grid.Nature.At(center);
            if(order==1&&camp!=null&&camp.Definition.kind==NatureKind.BanditCamp)
            {
                if(grid.RaidActive||!grid.StartupComplete||!grid.Nature.CampDiscovered(camp)||soldiers.Exists(s=>s.Expedition==camp&&s.FormationGroup!=id)){report="Лагерь сейчас недоступен для этого отряда.";return false;}
                foreach(var s in members){if(!s.Source){report="Казарма недоступна.";return false;}var start=s.Body?(Vector2Int?)(s.MoveReservation??s.Cell):routes.Exit(s.Source.Anchor,s.Source.Footprint);if(!start.HasValue||routes.Find(start.Value,camp.Anchor,camp.Footprint,true)==null){report="Нет прохода к лагерю для всех бойцов.";return false;}}
                foreach(var s in members){ResetSquadRoute(s);s.FieldOrder=0;s.Expedition=camp;s.ExpeditionReturning=false;s.OrderCenter=s.OrderStation=center;s.Formation=formation;}report="Отряд направлен к лагерю.";return true;
            }
            if(!PlanSquad(id,center,formation,out var stations,out var ideal,out var forward,out report))return false;
            for(int i=0;i<members.Count;i++){var s=members[i];ResetSquadRoute(s);s.Expedition=null;s.ExpeditionReturning=false;s.FieldOrder=order;s.OrderCenter=center;s.OrderStation=stations[i];s.PreferredStation=formation==FieldFormation.Free?stations[i]:ideal[i];s.FormationForward=forward;s.Formation=formation;}
            return true;
        }
        static void ResetSquadRoute(Soldier s){s.Focus=null;s.Unreachable=null;s.AvoidTime=0;s.ProtectionCache?.Clear();s.ProtectionRefresh=0;s.Intercepting=false;s.Regrouping=false;s.FollowingEnemy=false;s.Returning=false;s.Path=null;s.Step=0;s.Retry=0;s.RouteBlocked=false;}
        void StartFieldReturn(Soldier s){s.Focus=null;s.Intercepting=false;s.Regrouping=false;s.FieldOrder=3;s.FollowingEnemy=false;s.Returning=false;s.Path=null;s.Step=0;s.Retry=0;}
        bool SameDetachment(Soldier a,Soldier b)
        {
            if(a.Expedition!=null)return a.Expedition==b.Expedition&&!b.ExpeditionReturning;
            if(IsFieldActive(a))return IsFieldActive(b)&&(a.FormationGroup>0?a.FormationGroup==b.FormationGroup:b.FormationGroup==0&&a.Source==b.Source&&a.OrderCenter==b.OrderCenter);
            return b.FieldOrder==0&&b.Expedition==null&&!b.ExpeditionReturning&&a.Post==b.Post;
        }
        bool ProtectsArcher(Soldier s,GuardEnemy enemy)
        {
            if(!s.Body||WarriorCombat.Ranged(s.Kind)||SiegeRules.IsSiege(enemy.Kind)||EnemyCombat.Get(enemy.Kind).Ranged||(s.Cell-enemy.CurrentCell).sqrMagnitude>36)return false;
            if(s.ProtectionCache==null)s.ProtectionCache=new Dictionary<GuardEnemy,bool>();
            if(s.ProtectionRefresh<=0){s.ProtectionCache.Clear();s.ProtectionRefresh=.3f;}
            if(s.ProtectionCache.TryGetValue(enemy,out bool cached))return cached;
            foreach(var ally in soldiers)
                if(ally!=s&&WarriorCombat.Ranged(ally.Kind)&&!ally.Mounted&&!ally.Wounded&&Attackable(ally)&&SameDetachment(s,ally)
                    &&(ally.Cell-s.Cell).sqrMagnitude<=TacticalAI.EscortRadius*TacticalAI.EscortRadius
                    &&(ally.Cell-enemy.CurrentCell).sqrMagnitude<=TacticalAI.ProtectionRadius*TacticalAI.ProtectionRadius
                    &&WarriorCombat.LineClear(grid,enemy.CurrentCell,ally.Cell)){s.ProtectionCache[enemy]=true;return true;}
            s.ProtectionCache[enemy]=false;return false;
        }
        float Rank(Soldier s,GuardEnemy e,bool ready)
        {
            var pos=s.Body?s.Body.transform.position:s.Post.transform.position;
            return TacticalAI.TargetScore(CombatRules.ClassOf(s.Kind),CombatRules.ClassOf(e.Kind),false,e.Health,e.MaxHealth,
                WarriorCombat.HorizontalDistance(pos,e.transform.position)/grid.cellSize,ready,ProtectsArcher(s,e),s.Focus==e,s.AvoidTime>0&&s.Unreachable==e);
        }
        void TrackFocus(Soldier s,GuardEnemy e)
        {
            if(s.Focus!=e){s.Focus=e;s.Path=null;s.Step=0;s.Retry=s.RouteBlocked?Mathf.Max(s.Retry,.25f):0;}
            s.Intercepting=e&&ProtectsArcher(s,e);s.Regrouping=false;
        }
        void RouteFailed(Soldier s,GuardEnemy e)
        {s.Unreachable=e;s.AvoidTime=2f;}
        System.Func<Vector2Int,Vector2Int,bool> DefenseLeash(Soldier s)
        {
            if(s.FieldOrder!=2)return null;
            var anchor=s.Formation==FieldFormation.Guard?s.OrderStation:s.OrderCenter;
            int radius=s.Formation==FieldFormation.Guard?TacticalAI.GuardLeash:WorldGrid.ScoutSight;
            return (a,b)=>TacticalAI.WithinLeash(anchor,a,b,radius)&&TacticalAI.WithinLeash(s.OrderCenter,a,b,WorldGrid.ScoutSight);
        }
        bool TryKite(Soldier s,GuardEnemy target,float dt)
        {
            if(Holding(s)||!WarriorCombat.Ranged(s.Kind)||s.Mounted||s.Formation!=FieldFormation.Free&&s.FieldOrder!=0||s.KiteTime>0||s.Attack<=0||!s.Body)return false;
            // Only step away from a nearby melee enemy, never through an occupied edge.
            GuardEnemy threat=null;int nearest=5;
            foreach(var e in enemies)if(e&&e.IsAlive&&!SiegeRules.IsSiege(e.Kind)&&!EnemyCombat.Get(e.Kind).Ranged)
            {int d=(s.Cell-e.CurrentCell).sqrMagnitude;if(d<nearest&&WarriorCombat.LineClear(grid,s.Cell,e.CurrentCell)){nearest=d;threat=e;}}
            if(!threat)return false;
            bool scouting=s.FieldOrder!=0||s.Expedition!=null;var leash=DefenseLeash(s);
            Vector2Int? best=null;int clearance=nearest;
            foreach(var dir in GridRoute.Directions)
            {
                var p=s.Cell+dir;if(!grid.CanStep(s.Cell,p,scouting)||!CanReserveStep(s.Cell,p,s)||leash!=null&&!leash(s.Cell,p)||grid.IsGate(p))continue;
                if(s.Expedition==null&&s.FieldOrder==0&&zones.TryGetValue(s.Post,out var zone)&&!zone.Contains(p))continue;
                if(!WarriorCombat.CanAttackCell(grid,s.Kind,p,target.CurrentCell))continue;
                int d=(p-threat.CurrentCell).sqrMagnitude;
                foreach(var e in enemies)if(e&&e.IsAlive&&!SiegeRules.IsSiege(e.Kind)&&!EnemyCombat.Get(e.Kind).Ranged&&(p-e.CurrentCell).sqrMagnitude<d)d=(p-e.CurrentCell).sqrMagnitude;
                if(d>clearance){clearance=d;best=p;}
            }
            if(!best.HasValue)return false;
            s.KiteTime=TacticalAI.KiteCooldown;s.Path=null;s.Step=0;s.MoveReservation=best.Value;Walk(s,dt);return true;
        }
        bool DefendWhileBlocked(Soldier s)
        {
            if(!s.Body||s.MoveReservation.HasValue)return false;
            GuardEnemy best=null;float score=float.NegativeInfinity;
            foreach(var e in enemies)if(e&&e.IsAlive&&CanAttack(s,e)){float rank=Rank(s,e,true);if(rank>score){score=rank;best=e;}}
            if(!best)return false;Face(s,best.transform.position);
            if(s.Attack<=0){s.Attack=grid.Economy.Research.AttackInterval(s.Kind);if(WarriorCombat.Ranged(s.Kind))Fire(s,best);else{s.Swing=.24f;SunvaleMotion.Act(s.Body,false);Hit(s.Unit,best,s.Unit.Damage);}}
            return true;
        }
        // Critical garrison soldiers retreat to their own post, not through a closed gate.
        // If no route exists, they keep fighting rather than freezing in place.
        bool TryRaidRetreat(Soldier s,float dt)
        {
            if(!grid.RaidActive||!TacticalAI.Critical(s.Unit.Health,s.Unit.MaxHealth)) {s.TacticalRetreat=false;return false;}
            if(!s.Body)return true;
            if(grid.CanApproach(s.Cell,s.Post.Anchor,s.Post.Footprint))
            {s.TacticalRetreat=true;Hide(s);return true;}
            if(!s.TacticalRetreat&&s.RetreatRetry>0)return false;
            if(!s.TacticalRetreat||s.Path==null||s.Step>=s.Path.Count)
            {
                if(s.RetreatRetry>0){DefendWhileBlocked(s);return true;}
                s.RetreatRetry=1f;
                var path=routes.FindCombatReturn(s.Cell,s.Post.Anchor,s.Post.Footprint,CombatCells(combatScratch,s));
                if(path==null){s.TacticalRetreat=false;s.Returning=false;s.Path=null;s.Step=0;s.Retry=0;return false;}
                s.TacticalRetreat=true;s.Returning=true;s.Focus=null;s.Intercepting=false;s.Path=path;s.Step=0;s.Goal=s.Post.Anchor;
            }
            Walk(s,dt);return true;
        }
        bool Holding(Soldier s)=>IsFieldActive(s)&&!grid.IsUnlocked(s.OrderCenter)&&
            TerritoryService.AlignedAnchor(s.Cell)==TerritoryService.AlignedAnchor(s.OrderCenter)&&
            (grid.Valley?.Owns(s.OrderCenter)!=true||grid.Valley.state.war);
        GuardEnemy FieldTarget(Soldier s)
        {
            GuardEnemy best=null;float score=float.NegativeInfinity;
            foreach(var e in enemies)if(e&&e.IsAlive)
            {
                var cell=e.CurrentCell;
                // Defenders engage detected enemies inside the assigned zone, not distant enemies elsewhere.
                bool eligible=s.FieldOrder==2?WorldGrid.WithinScoutSight(s.OrderCenter,cell)&&(WorldGrid.WithinScoutSight(s.OrderCenter,s.Cell)||WorldGrid.WithinScoutSight(s.Cell,cell)):WorldGrid.WithinScoutSight(s.Cell,cell);
                if(!eligible||(s.FieldOrder==4||Holding(s))&&!CanAttack(s,e))continue;
                if(s.FieldOrder==1&&s.Formation!=FieldFormation.Free&&(s.Cell-s.OrderStation).sqrMagnitude>4&&!CanAttack(s,e))continue;
                // Defending ranged units hold their assigned rank; close combat guards
                // can intercept nearby threats but must not chase across the whole zone.
                if(s.FieldOrder==2&&s.Formation!=FieldFormation.Free)
                {
                    if(WarriorCombat.Ranged(s.Kind)&&!CanAttack(s,e))continue;
                    if(s.Formation==FieldFormation.Guard&&!WarriorCombat.Ranged(s.Kind)&&(cell-s.OrderStation).sqrMagnitude>9&&!CanAttack(s,e))continue;
                }
                float rank=Rank(s,e,CanAttack(s,e));
                if(rank>score){best=e;score=rank;}
            }return best;
        }
        void CompleteFieldAttack(Soldier s)
        {
            if(s.FormationGroup<=0){s.FieldOrder=2;return;}
            // Do not switch to defense before all surviving ranks arrive. Wounded/returning/dead
            // soldiers do not prevent the surviving formation from completing its order.
            foreach(var other in soldiers)if(other.FieldOrder==1&&other.FormationGroup==s.FormationGroup)
            {
                if(!other.Body||other.Cell!=other.OrderStation||other.MoveReservation.HasValue||other.FollowingEnemy||FieldTarget(other))return;
            }
            foreach(var other in soldiers)if(other.FieldOrder==1&&other.FormationGroup==s.FormationGroup){other.FieldOrder=2;other.Focus=null;other.FollowingEnemy=false;}
        }
        bool ReplaceFormationStation(Soldier s)
        {
            var occupied=CombatCells(combatScratch,s);foreach(var other in soldiers)if(other!=s&&(IsFieldActive(other)))occupied.Add(other.OrderStation);
            var candidates=new List<Vector2Int>();for(int x=-WorldGrid.ScoutSight;x<=WorldGrid.ScoutSight;x++)for(int y=-WorldGrid.ScoutSight;y<=WorldGrid.ScoutSight;y++)
            {var p=s.OrderCenter+new Vector2Int(x,y);if(p!=s.OrderStation&&FormationCell(s.OrderCenter,p)&&!occupied.Contains(p))candidates.Add(p);}
            int Cost(Vector2Int p){var d=p-s.PreferredStation;int depth=Depth(d,s.FormationForward);return d.sqrMagnitude+(s.Formation==FieldFormation.Free?0:depth*depth*3);}
            candidates.Sort((a,b)=>{int c=Cost(a).CompareTo(Cost(b));if(c!=0)return c;c=a.x.CompareTo(b.x);return c!=0?c:a.y.CompareTo(b.y);});
            CombatCells(occupied,s);
            foreach(var p in candidates)
            {
                var path=routes.FindOpenCell(s.Cell,p,occupied);if(path==null)continue;
                s.OrderStation=p;s.Goal=p;s.Path=path;s.Step=0;s.Retry=0;s.RouteBlocked=false;return true;
            }
            return false;
        }
        void TickFieldOrder(Soldier s,int i,float dt)
        {
            if(s.Wounded&&s.FieldOrder!=3)StartFieldReturn(s);
            if(s.FieldOrder==3)
            {
                s.Focus=null;s.Intercepting=false;s.Regrouping=false;
                if(!s.Body){Release(i,false);return;}
                if(s.MoveReservation.HasValue){Walk(s,dt);return;}
                if(grid.CanApproach(s.Cell,s.Source.Anchor,s.Source.Footprint)){if(s.Wounded){s.FieldOrder=0;s.Path=null;s.Returning=false;if(grid.RaidActive)Hide(s);}else Release(i,false);return;}
                ReturnHome(s,dt);if(s.RouteBlocked&&!s.MoveReservation.HasValue)DefendWhileBlocked(s);return;
            }
            if(!s.Body){if(s.Retry>0)return;var exit=FreeExit(s.Source,s);if(!exit.HasValue){s.Retry=.5f;return;}Spawn(s,exit.Value);}
            if(s.MoveReservation.HasValue){Walk(s,dt);return;}
            if(!FormationCell(s.OrderCenter,s.OrderStation))
            {
                if(s.Retry>0)return;
                s.Retry=.8f;if(!ReplaceFormationStation(s)){s.RouteBlocked=true;return;}
            }
            var enemy=FieldTarget(s);
            if(enemy)
            {
                TrackFocus(s,enemy);
                if(!s.FollowingEnemy){s.FollowingEnemy=true;s.Path=null;s.Step=0;s.Retry=0;}
                if(CanAttack(s,enemy)){if(TryKite(s,enemy,dt))return;s.Path=null;s.Step=0;Face(s,enemy.transform.position);if(s.Attack<=0){s.Attack=grid.Economy.Research.AttackInterval(s.Kind);if(WarriorCombat.Ranged(s.Kind))Fire(s,enemy);else{s.Swing=.24f;SunvaleMotion.Act(s.Body,false);Hit(s.Unit,enemy,s.Unit.Damage);}}return;}
                var goal=enemy.CurrentCell;
                if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count||s.Goal!=goal)){s.Retry=.6f;s.Goal=goal;s.Path=routes.FindAttack(s.Cell,enemy.transform.position,s.Kind,CombatCells(combatScratch,s),true,DefenseLeash(s));s.Step=0;s.RouteBlocked=s.Path==null;if(s.Path==null){RouteFailed(s,enemy);if(s.Cell!=s.OrderStation){s.Path=routes.FindOpenCell(s.Cell,s.OrderStation,CombatCells(combatScratch,s));s.Step=0;}}}
            }
            else
            {
                if(s.FollowingEnemy){s.FollowingEnemy=false;s.Path=null;s.Step=0;s.Retry=0;}
                s.Focus=null;s.Intercepting=false;s.Regrouping=s.Cell!=s.OrderStation;
                if(s.Cell==s.OrderStation){s.Path=null;s.Step=0;s.RouteBlocked=false;if(s.Formation!=FieldFormation.Free)Face(s,Position(s.Cell+s.FormationForward));if(s.FieldOrder==1)CompleteFieldAttack(s);return;}
                if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count||s.Goal!=s.OrderStation)){s.Retry=.7f;s.Goal=s.OrderStation;s.Path=routes.FindOpenCell(s.Cell,s.OrderStation,CombatCells(combatScratch,s));s.Step=0;s.RouteBlocked=s.Path==null;if(s.RouteBlocked&&routes.FindCell(s.Cell,s.OrderStation,true)==null)ReplaceFormationStation(s);}
            }
            Walk(s,dt);
        }
        public RectInt? Zone(PlacedBuilding post)=>zones.TryGetValue(post,out var z)?z:(RectInt?)null;
        public bool SetZone(PlacedBuilding post,RectInt z)
        {if(!post||!post.IsComplete||post.Definition.outpostCapacity<=0||!grid.FootprintOpen(z.position,z.size))return false;zones[post]=z;return true;}
        public int Count(PlacedBuilding post){int n=0;foreach(var s in soldiers)if(s.Post==post)n++;return n;}
        public int Count(PlacedBuilding post,WarriorKind kind){int n=0;foreach(var s in soldiers)if(s.Post==post&&s.Kind==kind)n++;return n;}
        public int Available(WarriorKind kind){int n=0;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Roster!=null)n+=b.Roster.Available(kind);return n;}
        public bool Deployed(PlacedBuilding post)=>soldiers.Exists(s=>s.Post==post&&s.Body);
        public bool Occupies(Vector2Int cell)=>soldiers.Exists(s=>s.Body&&(s.Cell==cell||grid.Cell(s.Body.transform.position)==cell||s.MoveReservation==cell));
        // A moving unit only reserves against the other side. Formation destinations
        // are assigned separately. Queries without a mover still see both sides.
        internal HashSet<Vector2Int> CombatCells(HashSet<Vector2Int> cells,Soldier ignore=null,GuardEnemy ignoreEnemy=null)
        {
            cells.Clear();
            if(ignore==null)foreach(var s in soldiers)if(s.Body&&s.Body.activeSelf){cells.Add(s.Cell);if(s.MoveReservation.HasValue)cells.Add(s.MoveReservation.Value);}
            if(!ignoreEnemy)foreach(var e in enemies)if(e&&e.IsAlive){cells.Add(e.CurrentCell);if(e.MoveReservation.HasValue)cells.Add(e.MoveReservation.Value);}
            return cells;
        }
        internal bool CombatCellFree(Vector2Int cell,Soldier ignore=null,GuardEnemy ignoreEnemy=null)
        {
            if(ignore==null)foreach(var s in soldiers)if(s.Body&&s.Body.activeSelf&&(s.Cell==cell||s.MoveReservation==cell))return false;
            if(!ignoreEnemy)foreach(var e in enemies)if(e&&e.IsAlive&&(e.CurrentCell==cell||e.MoveReservation==cell))return false;
            return true;
        }
        public static bool CrossesDiagonal(Vector2Int from,Vector2Int to,Vector2Int otherFrom,Vector2Int otherTo)
        {
            return from.x!=to.x&&from.y!=to.y&&otherFrom.x!=otherTo.x&&otherFrom.y!=otherTo.y&&from+to==otherFrom+otherTo&&from!=otherFrom&&from!=otherTo;
        }
        internal bool CanReserveStep(Vector2Int from,Vector2Int to,Soldier ignore=null,GuardEnemy ignoreEnemy=null)
        {
            if(!CombatCellFree(to,ignore,ignoreEnemy))return false;
            if(from.x==to.x||from.y==to.y)return true;
            if(ignore==null)foreach(var s in soldiers)if(s.Body&&s.MoveReservation.HasValue&&CrossesDiagonal(from,to,s.Cell,s.MoveReservation.Value))return false;
            if(!ignoreEnemy)foreach(var e in enemies)if(e&&e.IsAlive&&e.MoveReservation.HasValue&&CrossesDiagonal(from,to,e.CurrentCell,e.MoveReservation.Value))return false;
            return true;
        }
        Vector2Int? FreeExit(PlacedBuilding b,Soldier s)
        {
            if(!b)return null;var preferred=routes.Exit(b.Anchor,b.Footprint);
            if(preferred.HasValue&&CombatCellFree(preferred.Value,s))return preferred;
            for(int x=-1;x<=b.Footprint.x;x++)for(int y=-1;y<=b.Footprint.y;y++)
            {var cell=b.Anchor+new Vector2Int(x,y);if(grid.CanApproach(cell,b.Anchor,b.Footprint)&&CombatCellFree(cell,s))return cell;}
            return null;
        }
        public bool ValidateCombatSpacing(out string issue)
        {
            foreach(var s in soldiers)
            {
                if(!s.Body||!s.Body.activeSelf)continue;
                if(!CombatCellFree(s.Cell,s)||s.MoveReservation.HasValue&&!CanReserveStep(s.Cell,s.MoveReservation.Value,s))
                {issue="Opposing units overlap at "+s.Cell;return false;}
            }
            issue=null;return true;
        }
        public int DeployedCount(PlacedBuilding post){int count=0;foreach(var s in soldiers)if(s.Post==post&&s.Body)count++;return count;}
        public bool Assign(PlacedBuilding post,WarriorKind kind)
        {
            if(grid.RaidActive||!post||!post.IsComplete)return false;
            bool wall=post.Definition.defenseKind==DefenseKind.Wall&&post.GarrisonCapacity>0;
            int capacity=wall?post.GarrisonCapacity:post.PostCapacity;
            if(capacity<=Count(post)||wall&&!WarriorCombat.Ranged(kind))return false;
            PlacedBuilding best=null;float distance=float.PositiveInfinity;
            // Require a route from the barracks entrance to the outpost entrance.
            var exit=routes.Exit(post.Anchor,post.Footprint);
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Roster==null||b.Roster.Available(kind)<=0)continue;
                var path=exit.HasValue?routes.Find(exit.Value,b.Anchor,b.Footprint):null;
                // Assignment is administrative (no travel on assignment); prefer reachable barracks.
                float d=path!=null?routes.Cost(exit.Value,path):100000f+Vector2Int.Distance(post.Anchor,b.Anchor);
                if(d<distance){best=b;distance=d;}
            }
            if(!best)return false;var unit=best.Roster.ReserveUnit(kind);if(unit==null)return false;
            var assigned=new Soldier{Source=best,Post=post,Kind=kind,Unit=unit};soldiers.Add(assigned);if(wall)SpawnMounted(assigned);return true;
        }
        public bool Unassign(PlacedBuilding post,WarriorKind kind)
        {
            if(grid.RaidActive)return false;
            for(int i=soldiers.Count-1;i>=0;i--){var s=soldiers[i];if(s.Post!=post||s.Kind!=kind||s.Post==s.Source)continue;
                if(s.Mounted){Dismount(s);return true;}
                if(!s.Body&&!s.Wounded&&!s.Clinic&&!s.EvacuationPending){Release(i,false);return true;}
                s.Post=s.Source;s.Path=null;s.Step=0;s.Retry=0;return true;
            }return false;
        }
        public bool CanUnassign(PlacedBuilding post,WarriorKind kind)=>!grid.RaidActive&&soldiers.Exists(s=>s.Post==post&&s.Kind==kind&&s.Post!=s.Source);
        void Hide(Soldier s){if(s.Body){s.Body.SetActive(false);Object.Destroy(s.Body);}s.Body=null;s.WoundMarker=null;s.Weapon=null;s.Path=null;s.MoveReservation=null;s.ProtectionCache?.Clear();s.ProtectionRefresh=0;s.Focus=null;s.Intercepting=false;s.Regrouping=false;}
        void Release(int i,bool dead){var s=soldiers[i];CancelMedical(s);if(s.Source&&s.Source.Roster!=null)s.Source.Roster.ReleaseUnit(s.Unit,dead);Hide(s);soldiers.RemoveAt(i);}
        public int WoundedCount(PlacedBuilding b){int count=0;foreach(var s in soldiers)if(s.Post==b&&s.Wounded)count++;return count;}
        public int ClinicLoad(PlacedBuilding b){int count=0;foreach(var s in soldiers)if(s.Clinic==b)count++;return count;}
        public int ClinicTreating(PlacedBuilding b){int count=0;foreach(var s in soldiers)if(s.Clinic==b&&s.InTreatment)count++;return count;}
        internal void CancelMedical(Soldier s){if(s.Doctor!=null){s.Doctor.GuardPatient=null;s.Doctor.Path=null;s.Doctor.Step=0;}s.Doctor=null;s.Clinic=null;s.Escorted=false;s.InTreatment=false;s.TreatmentTime=0;s.Path=null;s.Step=0;s.Retry=0;s.Returning=false;}
        internal void CancelMedical(WorkerService.Worker w){if(w.GuardPatient!=null)CancelMedical(w.GuardPatient);}
        internal Soldier ReservePatient(WorkerService.Worker doctor,GridRoute route)
        {
            if(grid.RaidActive)return null;
            foreach(var s in soldiers)
            {
                if(!s.Wounded||s.Clinic||!s.Post||!s.Body||s.MoveReservation.HasValue||s.Expedition!=null||s.ExpeditionReturning||s.FieldOrder!=0)continue;
                if(route.FindCell(doctor.Cell,s.Cell)==null||route.Find(s.Cell,doctor.Home.Anchor,doctor.Home.Footprint)==null)continue;
                s.Clinic=doctor.Home;s.Doctor=doctor;return s;
            }return null;
        }
        internal void Admit(Soldier s){s.InTreatment=true;s.Escorted=false;s.Doctor=null;s.TreatmentTime=0;Hide(s);}
        public GuardEnemy ClosestEnemy(Vector3 pos,float range)
        {
            GuardEnemy best=null;float bestD=range*range;
            foreach(var e in enemies)if(e&&e.IsAlive){var d=e.transform.position-pos;d.y=0;float sq=d.sqrMagnitude;if(sq<=bestD){best=e;bestD=sq;}}return best;
        }
        internal bool Attackable(Soldier s)=>s!=null&&s.Body&&s.Body.activeSelf&&!s.InTreatment&&!s.Escorted&&s.Unit.Health>0;
        internal Soldier EnemyTarget(GuardEnemy enemy)
        {
            Soldier best=null;float score=float.NegativeInfinity;
            foreach(var s in soldiers)if(Attackable(s)&&enemy.CanAttackSoldier(s))
            {float rank=TacticalAI.TargetScore(CombatRules.ClassOf(enemy.Kind),CombatRules.ClassOf(s.Kind),s.Unit.HasArmor,s.Unit.Health,s.Unit.MaxHealth,WarriorCombat.HorizontalDistance(enemy.transform.position,s.Body.transform.position)/grid.cellSize,true,false,s==enemy.RaidFocus,extraArmor:grid.Economy.Research.ExtraArmor(s.Unit.HasArmor));if(rank>score){score=rank;best=s;}}
            return best;
        }
        internal void DamageSoldier(Soldier s,float damage,EnemyKind attacker)
        {
            if(!Attackable(s))return;int i=soldiers.IndexOf(s);if(i<0)return;
            s.Unit.Health=Mathf.Max(0,s.Unit.Health-CombatRules.AgainstWarrior(damage,attacker,s.Kind,s.Unit.HasArmor,grid.Economy.Research.ExtraArmor(s.Unit.HasArmor)));if(s.Unit.Health<=0)Release(i,true);
        }
        public void Remove(PlacedBuilding b)
        {
            zones.Remove(b);for(int i=soldiers.Count-1;i>=0;i--){var s=soldiers[i];
                if(s.Source==b){Release(i,true);continue;}
                if(s.Clinic==b)
                {
                    // A patient inside the clinic must emerge; an escorted soldier is already outside.
                    bool hidden=!s.Body||!s.Body.activeSelf;
                    CancelMedical(s);
                    if(hidden){Hide(s);s.EvacuationPending=true;s.EvacuationAnchor=b.Anchor;s.EvacuationSize=b.Footprint;TryEvacuate(s);}
                }
                if(s.Post==b)
                {
                    // A destroyed post releases its garrison into the vacated footprint.
                    // Field fighters keep their actual location and current health/experience.
                    bool needsExit=s.Mounted||!s.Body&&!s.InTreatment&&!s.Clinic;
                    if(needsExit){Hide(s);s.EvacuationPending=true;s.EvacuationAnchor=b.Anchor;s.EvacuationSize=b.Footprint;}
                    s.Post=s.Source;s.Path=null;s.Step=0;s.Retry=0;s.Returning=false;
                    if(s.EvacuationPending)TryEvacuate(s);
                }
            }
        }
        void SpawnMounted(Soldier s)
        {
            if(!s.Mounted||s.Body)return;
            Spawn(s,s.Post.Anchor);s.Body.transform.position=Position(s.Post.Anchor)+Vector3.up*1.30f*grid.cellSize;
        }
        void Dismount(Soldier s)
        {
            var wall=s.Post;Hide(s);s.Post=s.Source;s.EvacuationPending=true;s.EvacuationAnchor=wall.Anchor;s.EvacuationSize=wall.Footprint;s.Retry=0;s.Returning=false;TryEvacuate(s);
        }
        bool TryEvacuate(Soldier s)
        {
            // Prefer a free cell of the destroyed building, then nearest surrounding cells.
            // Wait if terrain or the opposing side blocks every exit.
            var a=s.EvacuationAnchor;var size=s.EvacuationSize;
            if(size.x<=0||size.y<=0)size=Vector2Int.one;
            for(int radius=0;radius<=6;radius++)for(int x=-radius;x<size.x+radius;x++)for(int y=-radius;y<size.y+radius;y++)
            {
                if(radius>0&&x> -radius&&y> -radius&&x<size.x+radius-1&&y<size.y+radius-1)continue;
                var cell=a+new Vector2Int(x,y);if(!grid.Walkable(cell,s.FieldOrder!=0||s.Expedition!=null||s.ExpeditionReturning)||grid.IsGate(cell)||!CombatCellFree(cell,s))continue;
                s.EvacuationPending=false;Spawn(s,cell);return true;
            }
            return false;
        }
        void TickMounted(Soldier s,float dt)
        {
            if(s.Wounded&&!grid.RaidActive){Dismount(s);return;}
            if(!s.Body)SpawnMounted(s);if(!s.Body)return;
            s.Attack-=dt;
            var target=Target(s,null,true);
            if(!target){s.Focus=null;return;}
            s.Focus=target;Face(s,target.transform.position);
            if(s.Attack<=0){s.Attack=grid.Economy.Research.AttackInterval(s.Kind);Fire(s,target);}
        }
        public string Summary(PlacedBuilding post)
        {var t=new System.Text.StringBuilder();for(int i=0;i<BarracksRoster.KindCount;i++){if(i>0)t.Append(" · ");t.Append(BarracksRoster.Name((WarriorKind)i)).Append(": ").Append(Count(post,(WarriorKind)i));}return t.ToString();}
        public void RegisterEnemy(GuardEnemy e){if(e&&!enemies.Contains(e))enemies.Add(e);}
        public void UnregisterEnemy(GuardEnemy e)=>enemies.Remove(e);
        GuardEnemy Target(Soldier s,RectInt? z,bool inRangeOnly=false)
        {
            GuardEnemy best=null;float score=float.NegativeInfinity;
            foreach(var e in enemies)if(e&&e.IsAlive&&(!e.IsCampPatrol||grid.IsUnlocked(e.CurrentCell))&&(!z.HasValue||z.Value.Contains(grid.Cell(e.transform.position)))){bool can=s.Body&&CanAttack(s,e);if(inRangeOnly&&!can)continue;float rank=Rank(s,e,can);if(rank>score){best=e;score=rank;}}
            return best;
        }
        void Spawn(Soldier s,Vector2Int exit)
        {
            s.Body=RuntimePrimitive.Create(PrimitiveType.Capsule);s.Body.name="Guard_"+s.Kind;s.Body.transform.SetParent(grid.transform,false);
            s.Body.transform.localScale=Vector3.one*grid.cellSize*.28f;s.Body.transform.position=Position(exit);s.Cell=exit;
            var r=s.Body.GetComponent<Renderer>();r.sharedMaterial=grid.fallbackBuildingMaterial;
            var block=new MaterialPropertyBlock();var color=s.Kind==WarriorKind.Archer?new Color(.25f,.55f,.26f):s.Kind==WarriorKind.Crossbowman?new Color(.58f,.33f,.18f):new Color(.22f,.38f,.65f);block.SetColor("_BaseColor",color);block.SetColor("_Color",color);r.SetPropertyBlock(block);
            if(!SunvaleMotion.Attach(s.Body,"Guard_"+s.Kind,false,grid.DetailShadows)) CreateWeapon(s);
            s.Swing=0;
            s.Path=null;s.MoveReservation=null;s.Retry=0;s.Step=0;s.Returning=false;s.RouteBlocked=false;
        }
        bool CanAttack(Soldier s,GuardEnemy enemy)
        {
            var pos=s.Body.transform.position;var target=enemy.transform.position;
            float distance=WarriorCombat.HorizontalDistance(pos,target)/grid.cellSize;
            if(s.Mounted)return distance<=WarriorCombat.EffectiveRange(s.Kind,true)+.0001f&&WarriorCombat.LineClear(grid,s.Cell,grid.Cell(target),null,true);
            return WarriorCombat.InRange(s.Kind,distance)&&(WarriorCombat.LegalAttack(grid,s.Kind,grid.Cell(pos),grid.Cell(target))||(s.Expedition!=null||s.FieldOrder!=0)&&!WarriorCombat.Ranged(s.Kind)&&grid.CanStep(grid.Cell(pos),grid.Cell(target),true));
        }
        static void Face(Soldier s,Vector3 target){var d=target-s.Body.transform.position;d.y=0;if(d.sqrMagnitude>.0001f)s.Body.transform.rotation=Quaternion.LookRotation(d);}
        void Part(Transform root,string name,Vector3 pos,Vector3 size,Color color,float angle=0)
        {
            var go=RuntimePrimitive.Create(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=pos;go.transform.localScale=size;go.transform.localRotation=Quaternion.Euler(0,0,angle);
            var r=go.GetComponent<Renderer>();r.sharedMaterial=grid.fallbackBuildingMaterial;if(!grid.DetailShadows)r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);r.SetPropertyBlock(block);
        }
        void CreateWeapon(Soldier s)
        {
            var weapon=new GameObject("Weapon");weapon.transform.SetParent(s.Body.transform,false);weapon.transform.localPosition=new Vector3(.65f,.1f,.35f);s.Weapon=weapon.transform;
            var wood=new Color(.53f,.30f,.13f);var metal=new Color(.72f,.78f,.81f);
            if(s.Kind==WarriorKind.Archer)
            {
                Part(s.Weapon,"BowGrip",Vector3.zero,new Vector3(.12f,.58f,.14f),wood);
                Part(s.Weapon,"BowUpper",new Vector3(.15f,.46f,0),new Vector3(.10f,.48f,.12f),wood,-34);
                Part(s.Weapon,"BowLower",new Vector3(.15f,-.46f,0),new Vector3(.10f,.48f,.12f),wood,34);
                Part(s.Weapon,"String",new Vector3(.28f,0,0),new Vector3(.025f,1.14f,.025f),Color.white);
            }
            else if(s.Kind==WarriorKind.Crossbowman)
            {
                Part(s.Weapon,"CrossbowStock",new Vector3(0,0,.24f),new Vector3(.18f,.18f,.95f),wood);
                Part(s.Weapon,"CrossbowLimb",new Vector3(0,.05f,.52f),new Vector3(1.05f,.10f,.16f),wood);
                Part(s.Weapon,"CrossbowString",new Vector3(0,.06f,.38f),new Vector3(.98f,.025f,.025f),Color.white);
            }
            else if(s.Kind==WarriorKind.Spearman)
            {
                Part(s.Weapon,"SpearShaft",new Vector3(0,.22f,0),new Vector3(.10f,1.45f,.10f),wood);
                Part(s.Weapon,"SpearHead",new Vector3(0,1.05f,0),new Vector3(.20f,.34f,.09f),metal);
            }
            else
            {
                Part(s.Weapon,"SwordHilt",Vector3.zero,new Vector3(.12f,.36f,.12f),wood);
                Part(s.Weapon,"SwordGuard",new Vector3(0,.18f,0),new Vector3(.46f,.10f,.14f),metal);
                Part(s.Weapon,"SwordBlade",new Vector3(0,.64f,0),new Vector3(.18f,.86f,.08f),metal);
                if(s.Kind==WarriorKind.Knight)Part(s.Body.transform,"Shield",new Vector3(-.58f,0,.4f),new Vector3(.56f,.76f,.15f),metal);
            }
        }
        void Hit(BarracksRoster.Warrior unit,GuardEnemy enemy,float damage)
        {
            if(!enemy||!enemy.IsAlive)return;float actual=CombatRules.AgainstEnemy(damage*grid.Economy.Research.DamageMultiplier(unit.HasWeapon),unit.Kind,enemy.Kind);if(actual<=0)return;enemy.Damage(actual);unit.AddExperience(enemy.IsAlive?1:10);
        }
        void Fire(Soldier s,GuardEnemy enemy)
        {
            SunvaleMotion.Act(s.Body,true);
            bool bolt=s.Kind==WarriorKind.Crossbowman;var from=s.Body.transform.position+Vector3.up*.12f*grid.cellSize;
            var go=RuntimePrimitive.Create(PrimitiveType.Cube);go.name=bolt?"CrossbowBolt":"ArcherArrow";go.transform.SetParent(grid.transform,false);go.transform.position=from;
            var direction=enemy.transform.position-from;if(direction.sqrMagnitude>.000001f)go.transform.rotation=Quaternion.LookRotation(direction);
            go.transform.localScale=new Vector3(.045f,.045f,bolt ? .22f : .34f)*grid.cellSize;
            var arrowRenderer=go.GetComponent<Renderer>();arrowRenderer.sharedMaterial=grid.fallbackBuildingMaterial;if(!grid.DetailShadows)arrowRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            float speed=bolt?18f:12f;float duration=Mathf.Max(.08f,Vector3.Distance(from,enemy.transform.position)/(grid.cellSize*speed));
            projectiles.Add(new Projectile{Body=go,Target=enemy,Unit=s.Unit,From=from,Duration=duration,Damage=s.Unit.Damage,Bolt=bolt,Elevated=s.Mounted});
        }
        void TickProjectiles(float dt)
        {
            for(int i=projectiles.Count-1;i>=0;i--)
            {
                var shot=projectiles[i];shot.Age+=dt;
                bool alive=shot.Target&&shot.Target.IsAlive;
                if(alive&&shot.Body&&shot.Age<shot.Duration)
                {
                    float t=shot.Age/shot.Duration;var end=shot.Target.transform.position;var next=Vector3.Lerp(shot.From,end,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*(shot.Bolt ? .08f : .35f)*grid.cellSize;
                    var d=next-shot.Body.transform.position;if(d.sqrMagnitude>.000001f)shot.Body.transform.rotation=Quaternion.LookRotation(d);shot.Body.transform.position=next;continue;
                }
                if(alive&&shot.Age>=shot.Duration&&WarriorCombat.LineClear(grid,grid.Cell(shot.From),grid.Cell(shot.Target.transform.position),null,shot.Elevated))Hit(shot.Unit,shot.Target,shot.Damage);
                if(shot.Body)Object.Destroy(shot.Body);projectiles.RemoveAt(i);
            }
        }
        Vector3 Position(Vector2Int cell)=>grid.Center(cell,Vector2Int.one)+Vector3.up*grid.cellSize*.28f;
        void Walk(Soldier s,float dt)
        {
            if(!s.MoveReservation.HasValue)
            {
                if(s.Path==null||s.Step>=s.Path.Count)return;var next=s.Path[s.Step];
                if(!grid.CanStep(s.Cell,next,(s.Expedition!=null||s.ExpeditionReturning||s.FieldOrder!=0))||!CanReserveStep(s.Cell,next,s)){s.RouteBlocked=true;s.Path=null;s.Step=0;s.Retry=Mathf.Max(s.Retry,.25f);return;}
                s.MoveReservation=next;
            }
            var destination=s.MoveReservation.Value;
            if(!grid.CanStep(s.Cell,destination,s.Expedition!=null||s.ExpeditionReturning||s.FieldOrder!=0)){s.MoveReservation=null;s.Path=null;s.Step=0;s.Retry=0;s.Body.transform.position=Position(s.Cell);return;}
            s.RouteBlocked=false;var target=Position(destination);Face(s,target);
            s.Body.transform.position=Vector3.MoveTowards(s.Body.transform.position,target,grid.unitSpeed*RoadNetwork.Speed(grid,destination)*grid.cellSize*dt);
            if((s.Body.transform.position-target).sqrMagnitude<.000001f){s.Cell=destination;s.MoveReservation=null;if(s.Path!=null)s.Step++;}
        }
        void ReturnHome(Soldier s,float dt)
        {
            // Return paths are separate from chase paths, even when the last enemy died on the post cell.
            if(!s.Returning){s.Returning=true;s.Path=null;s.Step=0;s.Retry=0;if(s.Body)s.Body.transform.position=Position(s.Cell);}
            if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count||s.Goal!=s.Post.Anchor))
            {s.Retry=.6f;s.Goal=s.Post.Anchor;s.Body.transform.position=Position(s.Cell);s.Path=routes.FindCombatReturn(s.Cell,s.Post.Anchor,s.Post.Footprint,CombatCells(combatScratch,s),s.Expedition!=null||s.ExpeditionReturning||s.FieldOrder!=0);s.Step=0;s.RouteBlocked=s.Path==null;}
            Walk(s,dt);
        }
        public void BuildingMoved(PlacedBuilding b)
        {
            foreach(var s in soldiers){s.Path=null;s.Step=0;s.Retry=0;s.Returning=false;if(s.Mounted&&s.Post==b&&s.Body){s.Cell=b.Anchor;s.Body.transform.position=Position(b.Anchor)+Vector3.up*1.30f*grid.cellSize;}}
        }
        static readonly Unity.Profiling.ProfilerMarker TickMarker=new Unity.Profiling.ProfilerMarker("WildTown.Guards.Tick");
        public void Tick(float dt)
        {
            using var profile=TickMarker.Auto();
            TickProjectiles(dt);
            enemies.RemoveAll(e=>!e||!e.IsAlive);
            if(!grid.RaidActive)foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Roster!=null)b.Roster.RecoverIdle(dt*grid.Economy.Research.MilitaryRecoverySpeed);
            for(int i=soldiers.Count-1;i>=0;i--)
            {
                var s=soldiers[i];if(!s.Post||!s.Source){Release(i,false);continue;}
                if(s.InTreatment)
                {
                    if(!s.Clinic){CancelMedical(s);continue;}
                    if(!grid.RaidActive&&grid.Workers!=null&&grid.Workers.ClinicOperating(s.Clinic))s.TreatmentTime+=dt*s.Clinic.Definition.WorkSpeedAt(s.Clinic.Level)*grid.Economy.Research.MilitaryRecoverySpeed;
                    if(s.TreatmentTime>=grid.treatmentSeconds){var exit=FreeExit(s.Clinic,s);if(!exit.HasValue)continue;CancelMedical(s);s.Unit.Health=s.Unit.MaxHealth;Spawn(s,exit.Value);}
                    continue;
                }
                if(s.Doctor!=null)continue;
                if(s.EvacuationPending){s.Retry-=dt;if(s.Retry<=0){if(!TryEvacuate(s))s.Retry=.5f;}if(s.EvacuationPending)continue;}
                s.AvoidTime=Mathf.Max(0,s.AvoidTime-dt);s.KiteTime=Mathf.Max(0,s.KiteTime-dt);s.RetreatRetry=Mathf.Max(0,s.RetreatRetry-dt);s.ProtectionRefresh-=dt;
                if(s.Mounted){TickMounted(s,dt);continue;}
                s.Attack-=dt;s.Retry-=dt;s.Swing=Mathf.Max(0,s.Swing-dt);
                if(s.Weapon)s.Weapon.localRotation=Quaternion.Euler(0,0,s.Swing>0?Mathf.Sin(s.Swing/.24f*Mathf.PI)*65f:0);
                if(s.FieldOrder!=0){TickFieldOrder(s,i,dt);continue;}
                if(s.Expedition!=null||s.ExpeditionReturning){TickExpedition(s,i,dt);continue;}
                // Do not stop or change destinations half-way through an occupied edge.
                if(s.Body&&s.MoveReservation.HasValue){Walk(s,dt);continue;}
                if(TryRaidRetreat(s,dt)||grid.RaidActive&&s.Wounded&&!s.Body)continue;
                if(s.Wounded&&!grid.RaidActive)
                {
                    // Injured fighters wait visibly at the last location or at the home entrance.
                    if(!s.Body){var exit=FreeExit(s.Post,s);if(exit.HasValue)Spawn(s,exit.Value);}
                    if(!s.Body)continue;
                    if(!grid.CanApproach(s.Cell,s.Post.Anchor,s.Post.Footprint)){ReturnHome(s,dt);continue;}
                    s.Path=null;
                    if(s.Body&&!s.WoundMarker){s.WoundMarker=RuntimePrimitive.Create(PrimitiveType.Sphere);s.WoundMarker.name="Wounded_Marker";s.WoundMarker.transform.SetParent(s.Body.transform,false);s.WoundMarker.transform.localPosition=Vector3.up*1.6f;s.WoundMarker.transform.localScale=Vector3.one*.36f;var rend=s.WoundMarker.GetComponent<Renderer>();rend.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",Color.red);block.SetColor("_Color",Color.red);rend.SetPropertyBlock(block);}
                    continue;
                }
                // The guard zone starts a sortie; it does not end a sortie on every kill.
                // Deployed troops remain engaged until the raid ends or critical wounds trigger withdrawal.
                GuardEnemy enemy=null;
                if(!s.Wounded||grid.RaidActive)
                {
                    if(zones.TryGetValue(s.Post,out var zone))enemy=Target(s,zone);
                    if(!enemy&&s.Body&&(grid.RaidActive||s.Post==s.Source))enemy=Target(s,null);
                }
                if(!s.Body&&!enemy&&!s.Wounded){
                    if(s.Post==s.Source){Release(i,false);continue;}
                    if(!grid.RaidActive)s.Unit.Health=Mathf.Min(s.Unit.MaxHealth,s.Unit.Health+dt*grid.Economy.Research.MilitaryRecoverySpeed);
                }
                if(!s.Body){if(!enemy||s.Retry>0)continue;var exit=FreeExit(s.Post,s);if(!exit.HasValue){s.Retry=.25f;continue;}var path=routes.FindAttack(exit.Value,enemy.transform.position,s.Kind,CombatCells(combatScratch,s));if(path==null){s.Retry=.6f;RouteFailed(s,enemy);continue;}Spawn(s,exit.Value);s.Focus=enemy;s.Path=path;s.Goal=grid.Cell(enemy.transform.position);}
                if(enemy)
                {
                    TrackFocus(s,enemy);
                    if(s.Returning){s.Returning=false;s.Path=null;s.Step=0;s.Retry=0;}
                    var enemyCell=grid.Cell(enemy.transform.position);
                    if(CanAttack(s,enemy))
                    {
                        if(TryKite(s,enemy,dt))continue;
                        s.Cell=grid.Cell(s.Body.transform.position);s.Path=null;s.Step=0;s.RouteBlocked=false;Face(s,enemy.transform.position);
                        if(s.Attack<=0){s.Attack=grid.Economy.Research.AttackInterval(s.Kind);if(WarriorCombat.Ranged(s.Kind))Fire(s,enemy);else{s.Swing=.24f;SunvaleMotion.Act(s.Body,false);Hit(s.Unit,enemy,s.Unit.Damage);}}continue;
                    }
                    if(s.Retry<=0&&(s.Path==null||s.Step>=s.Path.Count||s.Goal!=enemyCell)){s.Retry=.45f;s.Goal=enemyCell;s.Path=routes.FindAttack(s.Cell,enemy.transform.position,s.Kind,CombatCells(combatScratch,s));s.Step=0;s.RouteBlocked=s.Path==null;if(s.Path==null)RouteFailed(s,enemy);}
                }
                else
                {
                    s.Focus=null;s.Intercepting=false;
                    if(grid.RaidActive){s.Path=null;s.Step=0;continue;}
                    if(grid.CanApproach(s.Cell,s.Post.Anchor,s.Post.Footprint)){Hide(s);if(s.Post==s.Source&&!s.Wounded)Release(i,false);continue;}
                    ReturnHome(s,dt);continue;
                }
                Walk(s,dt);
            }
        }
    }
}

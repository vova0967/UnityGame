using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public sealed partial class WorkerService
    {
        public sealed class Worker
        {
            public PlacedBuilding Home;
            public Resident Resident;
            internal Resident Patient;
            internal GuardService.Soldier GuardPatient;
            internal bool Temporary, RawMaterial, AtFarm, Sheltered, ReturningToClinic, ReturningToDwelling;
            internal NatureNode CargoOrigin;
            internal float ProcessTime;
            internal GameObject SickMarker;
            public WorkerRole Role;
            public bool Builder, Enabled=true;
            public Vector2Int Cell;
            public NatureNode Target;
            public Vector2Int? PlantCell;
            internal Vector2Int? ScoutGoal;
            internal Vector2Int? LastReveal;
            public RectInt? Zone;
            public GameObject Visual;
            internal GameObject CargoVisual;
            internal List<Vector2Int> Path;
            internal int Step, Slot;
            internal float Progress, Retry, HomeRetry;
            internal bool Spawned, Assigned, Returning, InsideHome;
            internal bool RouteBlocked;
            internal Vector2Int? FieldTarget;
            internal int FieldVisit;
            internal float FieldPause;
            internal float RouteRetryAt;
            internal int FailedRevision=-1;
            internal Vector2Int FailedStart,FailedGoal,FailedSize;
            internal bool FailedExact;
            internal PlacedBuilding Depot;
            internal PlacedBuilding Site;
            internal PlacedBuilding SupplyDepot;
            internal string BuildResource;
            internal int BuildAmount;
            internal bool BuildPickedUp;
            public int Cargo {get;internal set;}
            internal string CargoResource;
            internal bool Wanted => Home&&Slot < Home.DesiredStaff;
            public bool Busy=>ScoutGoal.HasValue||Target!=null||PlantCell.HasValue||Cargo>0||Site!=null;
        }
        readonly WorldGrid grid;
        readonly NatureCatalog catalog;
        readonly GridRoute route;
        readonly List<Worker> workers=new List<Worker>();
        readonly List<NatureNode> harvestCandidates=new List<NatureNode>();
        internal IReadOnlyList<Worker> AllWorkers=>workers;
        readonly HashSet<Vector2Int> planting=new HashSet<Vector2Int>();
        readonly Transform root;
        readonly System.Random random;
        internal void Capture(SettlementSnapshot s,List<PlacedBuilding> buildings)
        {
            foreach(var w in workers)if(!w.Temporary&&w.Home)
                s.workers.Add(new SaveWorker{building=buildings.IndexOf(w.Home),slot=w.Slot,resident=grid.Economy.IndexOf(w.Resident),enabled=w.Enabled,spawned=w.Spawned,inside=w.InsideHome,cell=w.Cell,cargo=w.Cargo,resource=w.CargoResource,raw=w.RawMaterial,process=w.ProcessTime,zone=w.Zone.HasValue,zonePosition=w.Zone?.position??default,zoneSize=w.Zone?.size??default,scouting=w.ScoutGoal.HasValue,scoutGoal=w.ScoutGoal??default});
        }
        internal void Restore(SettlementSnapshot s,List<PlacedBuilding> buildings)
        {
            // Register created empty slots while loading. Restore jobs before normal allocation resumes.
            foreach(var w in workers){if(w.Resident!=null)w.Resident.Job=null;w.Resident=null;w.Assigned=false;}
            foreach(var d in s.workers)
            {
                var w=workers.Find(x=>x.Home==buildings[d.building]&&x.Slot==d.slot&&!x.Temporary);
                if(w==null)
                {
                    // A legacy 2-worker well now has one slot; the second resident stays free.
                    if(WaterSupply.IsRole(buildings[d.building].Definition.workerRole)&&d.cargo>0)grid.Stock.CreditRefund(new Dictionary<string,int>{{d.resource,d.cargo}});
                    continue;
                }
                w.Enabled=d.enabled;w.ScoutGoal=w.Role==WorkerRole.Scout&&d.scouting&&grid.Inside(d.scoutGoal)?d.scoutGoal:(Vector2Int?)null;w.Zone=d.zone?new RectInt(d.zonePosition,d.zoneSize):(RectInt?)null;
                if(d.resident<0){w.ScoutGoal=null;if(d.cargo>0)grid.Stock.CreditRefund(new Dictionary<string,int>{{d.resource,d.cargo}});continue;}
                var resident=grid.Economy.People[d.resident];if(resident.Job!=null)continue;
                w.Resident=resident;resident.Job=w;w.Assigned=true;w.Cargo=d.cargo;w.CargoResource=d.resource;w.RawMaterial=d.raw;w.ProcessTime=d.process;
                if(Spawn(w)){
                    if(d.spawned&&!d.inside&&(grid.Walkable(d.cell,w.Role==WorkerRole.Scout)||w.Role==WorkerRole.Farmer&&FarmField.Contains(grid,w.Home,d.cell))){w.Cell=d.cell;w.Visual.transform.position=WorkerPosition(w,w.Cell);}
                    if(w.CargoVisual)w.CargoVisual.SetActive(w.Cargo>0);
                    if(resident.InTreatment){w.ReturningToClinic=true;}
                    else if(d.inside){if(grid.CanApproach(d.cell,w.Home.Anchor,w.Home.Footprint))w.Cell=d.cell;w.InsideHome=true;w.Visual.transform.position=InteriorPosition(w);w.Visual.SetActive(false);}
                }
            }
            RestoreHealerHealth();
        }
        public bool OccupiesCell(Vector2Int p)
        {
            foreach(var w in workers)if(w.Spawned&&!w.InsideHome&&!w.Sheltered&&(w.Cell==p||(w.Visual&&grid.Cell(w.Visual.transform.position)==p)||(w.Path!=null&&w.Step<w.Path.Count&&w.Path[w.Step]==p)))return true;
            return false;
        }
        public int BuilderCount {get {int n=0;foreach(var w in workers)if(w.Builder&&w.Assigned&&w.Resident!=null&&!w.Resident.Sick)n++;return n;}}
        public int FreeBuilderCount {get {if(grid.RaidActive)return 0;int n=0;foreach(var w in workers)if(w.Builder&&w.Assigned&&w.Resident!=null&&!w.Resident.Sick&&w.Wanted&&w.Spawned&&!w.Busy)n++;return n;}}
        public int EmployedCount {get {int n=0;foreach(var w in workers)if(w.Assigned&&!w.Temporary)n++;return n;}}
        public int SpawnedCount {get {int n=0;foreach(var w in workers)if(w.Spawned)n++;return n;}}
        public bool HasWorkerHut {get {foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Definition.workerRole==WorkerRole.Builder)return true;return false;}}
        public string BuilderSummary => BuilderCount==0 ? (HasWorkerHut?"Нет назначенных строителей":"Постройте хижину рабочих") : $"Свободные строители: {FreeBuilderCount}/{BuilderCount}\nГруз: до {grid.Economy.Research.BuilderCarry} ед. · скорость работ: {grid.Economy.Research.ConstructionSpeed*100:0}%";
        public string LastEvent {get;private set;}="Постройте хижину рабочих";
        public WorkerService(WorldGrid grid,NatureCatalog catalog)
        { this.grid=grid;this.catalog=catalog;route=new GridRoute(grid);random=new System.Random(catalog.seed^93173);root=new GameObject("Workers_Runtime").transform;root.SetParent(grid.transform,false); }
        public void Register(PlacedBuilding b)
        {
            bool builder=b.Definition.workerRole==WorkerRole.Builder;
            if(!builder&&b.Definition.workerRole==WorkerRole.None)return;
            if(ForBuilding(b)!=null)return;
            for(int i=0;i<Mathf.Max(0,b.Definition.workerSlots);i++)workers.Add(new Worker{Home=b,Role=b.Definition.workerRole,Builder=builder,Slot=i});
            if(!grid.RestoringSave)Allocate();
            if(builder)LastEvent="Хижина рабочих построена";
        }
        public bool HasBusyStaff(PlacedBuilding b){foreach(var w in workers)if(w.Home==b&&(w.Busy||w.Patient!=null||w.GuardPatient!=null||w.Resident!=null&&w.Resident.Sick))return true;return false;}
        public bool HasOtherAssigned(PlacedBuilding b){foreach(var w in workers)if(w.Home!=b&&w.Assigned&&!w.Temporary)return true;return false;}
        public void Unregister(PlacedBuilding b)
        {
            EvacuateClinicPatients(b);
            for(int i=workers.Count-1;i>=0;i--)if(workers[i].Home==b){var w=workers[i];if(w.Cargo>0&&!string.IsNullOrEmpty(w.CargoResource)){grid.Stock.CreditRefund(new Dictionary<string,int>{{w.CargoResource,w.Cargo}});w.Cargo=0;}Release(w);workers.RemoveAt(i);}
            foreach(var w in workers)
            {
                if(w.Depot==b){w.Depot=null;w.Path=null;w.Retry=0;}
                if(w.SupplyDepot==b){w.SupplyDepot=null;w.Path=null;w.Retry=0;}
            }
        }
        public void BuildingMoved(PlacedBuilding b)
        {
            foreach(var w in workers)
            {
                if(w.Home==b&&(w.Role==WorkerRole.Farmer||w.Role==WorkerRole.GriffinMiner||w.Role==WorkerRole.GriffinPresser||(RefinedProduction.IsRole(w.Role)||FoodProduction.IsWorkshop(w.Role)||SmithingProduction.IsRole(w.Role)||WaterSupply.IsRole(w.Role)||LeisureService.IsRole(w.Role)||ResearchService.IsRole(w.Role)))){ResetFieldTask(w);w.Path=null;w.Step=0;if(w.Visual&&!w.InsideHome)w.Visual.transform.position=WorkerPosition(w,w.Cell);}
                if(w.Home==b&&w.InsideHome){var exit=route.Exit(b.Anchor,b.Footprint);if(exit.HasValue){w.Cell=exit.Value;if(w.Visual){w.Visual.transform.position=InteriorPosition(w);w.Visual.SetActive(false);}}}
                if(w.Depot==b||w.SupplyDepot==b||w.Home==b||b.Definition.isRoad||b.Definition.defenseKind!=DefenseKind.None){w.Path=null;w.Step=0;w.Retry=0;}
            }
        }
        public Worker ForBuilding(PlacedBuilding b){foreach(var w in workers)if(w.Home==b&&!w.Temporary)return w;return null;}
        public int Staff(PlacedBuilding b){int count=0;foreach(var w in workers)if(w.Home==b&&w.Assigned&&!w.Temporary)count++;return count;}
        static bool MinuteWorkplace(WorkerRole role)=>TextileProduction.IsRole(role)||RefinedProduction.IsRole(role)||FoodProduction.IsWorkshop(role)||SmithingProduction.IsRole(role)||WaterSupply.IsRole(role)||LeisureService.IsRole(role)||ResearchService.IsRole(role);
        public int ActiveStaff(PlacedBuilding b){if(grid.RaidActive||(b&&b.Definition.workerRole==WorkerRole.Farmer&&!grid.Economy.FieldsOpen))return 0;int count=0;foreach(var w in workers)if(w.Home==b&&w.Assigned&&!w.Temporary&&w.Wanted&&w.Enabled&&w.Resident!=null&&!Suspended(w.Resident)&&((w.Role!=WorkerRole.Farmer&&w.Role!=WorkerRole.GriffinMiner&&!MinuteWorkplace(w.Role))||w.AtFarm)&& (w.Role!=WorkerRole.Farmer||!w.Resident.Sick&&InOwnField(w))&&(!MinuteWorkplace(w.Role)||!w.Resident.Sick))count++;return count;}
        public bool SetDesiredStaff(PlacedBuilding b,int count)
        {
            if(!b||ForBuilding(b)==null)return false;
            count=Mathf.Clamp(count,0,b.Definition.workerSlots);
            if(count==b.DesiredStaff)return false;
            b.DesiredStaff=count;
            Allocate();grid.Stock.Notify();return true;
        }
        void Release(Worker w)
        {
            Cancel(w);DropEscort(w);grid.Guards?.CancelMedical(w);if(w.Resident!=null){if(w.Resident.Job==w)w.Resident.Job=null;if(w.Resident.PatientActor==w)w.Resident.PatientActor=null;}
            w.Resident=null;w.ScoutGoal=null;w.LastReveal=null;w.RouteBlocked=false;ResetFieldTask(w);w.FieldVisit=0;w.CargoOrigin=null;w.RawMaterial=false;w.ProcessTime=0;w.Assigned=false;w.Spawned=false;w.InsideHome=false;w.Sheltered=false;w.ReturningToClinic=false;w.ReturningToDwelling=false;
            if(w.Visual)Object.Destroy(w.Visual);
            if(w.SickMarker)Object.Destroy(w.SickMarker);
            w.Visual=null;w.CargoVisual=null;w.SickMarker=null;
        }
        void Allocate()
        {
            if(grid.RaidActive)return;
            // A departing hauler keeps its cargo; an assigned builder finishes the job.
            foreach(var w in workers)
            {
                if(!w.Assigned||w.Temporary||w.Wanted||w.Cargo>0||w.Builder&&w.Busy||w.Patient!=null||w.GuardPatient!=null||w.Resident!=null&&w.Resident.Sick)continue;
                if(w.Busy)Cancel(w);
                if(!w.Spawned||w.InsideHome)Release(w);
            }
            // All releases are complete; within this pass a free resident can only become assigned.
            // Preserve the original ordering and builder priority, without rescanning the prefix for each vacancy.
            int cursor=0;
            foreach(var w in workers)if(w.Builder&&w.Wanted&&!w.Assigned)AssignResident(w,ref cursor);
            if(!HasWorkerHut)return;
            foreach(var w in workers)if(!w.Temporary&&w.Wanted&&!w.Assigned)AssignResident(w,ref cursor);
        }
        void AssignResident(Worker w,ref int cursor)
        {
            var people=grid.Economy.People;
            while(cursor<people.Count){var r=people[cursor++];if(!r.Sick&&r.Job==null&&r.PatientActor==null){w.Resident=r;r.Job=w;w.Assigned=true;return;}}
        }
        bool Spawn(Worker w)
        {
            if(w.Spawned)return true;
            if(!w.Assigned||!w.Temporary&&!HasWorkerHut)return false;
            var exit=route.Exit(w.Home.Anchor,w.Home.Footprint);if(!exit.HasValue){w.RouteBlocked=true;return false;}
            w.RouteBlocked=false;w.Cell=exit.Value;w.Visual=RuntimePrimitive.Create(PrimitiveType.Capsule);w.Visual.name=w.Builder?"Builder":w.Role.ToString();w.Visual.transform.SetParent(root,false);
            if(catalog.workerMaterial)w.Visual.GetComponent<Renderer>().sharedMaterial=catalog.workerMaterial;
            w.Visual.transform.localScale=new Vector3(.25f,.38f,.25f)*grid.cellSize;w.Visual.transform.position=Position(w.Cell);
            if(!SunvaleMotion.Attach(w.Visual,"Worker_"+(w.Builder?WorkerRole.Builder:w.Role),true,grid.DetailShadows)) WorkerAppearance.Apply(w.Visual,w.Role,w.Slot,catalog.workerMaterial?catalog.workerMaterial:grid.fallbackBuildingMaterial,grid.DetailShadows);
            if(w.Builder||w.Role==WorkerRole.Lumberjack||w.Role==WorkerRole.Stonecutter||w.Role==WorkerRole.GriffinPresser||w.Role==WorkerRole.IronMiner||w.Role==WorkerRole.IronSmelter)
            {
                w.CargoVisual=RuntimePrimitive.Create(PrimitiveType.Cube);w.CargoVisual.name="Carried_Resources";w.CargoVisual.transform.SetParent(w.Visual.transform,false);
                w.CargoVisual.transform.localPosition=new Vector3(0,.12f,-.75f);w.CargoVisual.transform.localScale=new Vector3(.85f,.65f,.65f);
                if(catalog.workerMaterial)w.CargoVisual.GetComponent<Renderer>().sharedMaterial=catalog.workerMaterial;
                var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",w.Role==WorkerRole.Lumberjack?new Color(.55f,.31f,.13f):w.Role==WorkerRole.GriffinPresser?new Color(.85f,.68f,.24f):new Color(.55f,.56f,.58f));w.CargoVisual.GetComponent<Renderer>().SetPropertyBlock(block);
                w.CargoVisual.SetActive(w.Cargo>0||w.BuildPickedUp);
            }
            w.Spawned=true;return true;
        }
        Vector3 Position(Vector2Int cell)=>grid.Center(cell,Vector2Int.one)+Vector3.up*.38f*grid.cellSize;
        public string Status(Worker w)
        {
            if(w==null)return "Нет рабочего";
            if(grid.RaidActive)return w.Sheltered?"В укрытии":"Бежит в ратушу";
            if(!w.Assigned)return "Нет свободных жителей";
            if(w.Resident!=null&&w.Resident.Sick)return "Болен / лечение";
            if(w.Role==WorkerRole.Scout)return ScoutStatus(w);
            if(w.Role==WorkerRole.Healer)return !w.Enabled||!w.Wanted?"Работа приостановлена":w.Patient!=null?(w.BuildPickedUp?"Сопровождает больного":"Идёт к больному"):w.GuardPatient!=null?(w.GuardPatient.Escorted?"Сопровождает раненого":"Идёт к раненому"):w.Returning?"Возвращается к лекарскому дому":"Ожидает больных";
            if(w.RawMaterial)return w.Role==WorkerRole.Stonecutter?(w.InsideHome?"Обрабатывает камень":"Несёт камень на обработку"):(w.InsideHome?"Обрабатывает брёвна":"Несёт брёвна на переработку");
            if(w.Site!=null)
                return w.BuildAmount>0?(w.BuildPickedUp?$"Несёт {w.BuildAmount} ед. на стройку":"Идёт за материалами"):(w.Site.IsUpgrading?"Улучшает: ":w.Site.IsComplete?"Ремонтирует: ":"Строит: ")+w.Site.Definition.displayName;
            if(w.Role==WorkerRole.IronMiner||w.Role==WorkerRole.IronSmelter)return IronWorkerStatus(w);
            if(w.Role==WorkerRole.GriffinPresser)
            {
                if(w.Cargo>0)return $"Несёт {w.Cargo} ед. порошка к прессу";
                if(!w.Wanted||!w.Enabled)return "Работа приостановлена";
                if(w.Depot)return "Идёт за порошком";
                var production=w.Home.GriffinProduction;
                if(production.Ready>=production.Capacity)return "Пресс заполнен";
                if(production.MissingPowder==0)return w.AtFarm?"Прессует грифон":"Идёт к прессу";
                return "Ожидает доступный порошок";
            }
            if(w.Cargo>0)return $"Несёт {w.Cargo} ед. ресурса";
            if(w.Role==WorkerRole.Farmer&&w.Wanted&&w.Enabled&&!grid.Economy.FieldsOpen)return w.InsideHome?"Зимний покой":"Уходит с поля на зиму";
            if(w.Returning)return "Возвращается домой";
            if(!HasWorkerHut)return "Нужна хижина рабочих";
            if(!w.Wanted)return "Завершает работу и освобождает место";
            if(!w.Enabled)return "Работа приостановлена";
            if(w.Role==WorkerRole.GriffinMiner)return w.AtFarm?"Добывает грифовый порошок":"Идёт к шахте";
            if(w.Role==WorkerRole.Farmer)return w.AtFarm&&InOwnField(w)?"Работает на поле":"Идёт на поле";
            if(ResearchService.IsRole(w.Role))return w.AtFarm?"Проводит исследования":"Идёт в академию";
            if(LeisureService.IsRole(w.Role))return w.AtFarm?"Обслуживает таверну":"Идёт в таверну";
            if(WaterSupply.IsRole(w.Role))return w.AtFarm?"Добывает воду":"Идёт к колодцу";
            if(MinuteWorkplace(w.Role))return w.AtFarm?"Работает в мастерской / на ферме":"Идёт к месту работы";
            if(w.Role==WorkerRole.Storekeeper)return "На рабочем месте";
            if(!w.Spawned)return "Нет свободного выхода";
            if(w.Busy&&w.Path!=null&&w.Step<w.Path.Count)return "Идёт к цели";
            if(w.Target!=null)return $"Работает: {w.Target.DisplayName}";

            if(w.PlantCell.HasValue)return "Сажает дерево";
            if(w.Role==WorkerRole.Forester&&!w.Zone.HasValue)return "Выберите зону посадки";
            return "Ожидает задания";
        }
        string IronWorkerStatus(Worker w)
        {
            if(w.Cargo>0)
            {
                bool output=w.Role==WorkerRole.IronMiner||w.CargoResource==ResourceStock.Iron;
                if(output&&grid.Stock.Free<=0)return $"Склад заполнен · груз {w.Cargo}";
                if(w.RouteBlocked)return $"Нет пути · груз {w.Cargo}";
                return w.InsideHome?$"Выходит с грузом {w.Cargo}":$"Несёт {w.Cargo} ед.";
            }
            if(!w.Enabled||!w.Wanted)return "Пауза";
            if(w.RouteBlocked)return "Нет пути";
            var p=w.Home.IronProduction;
            if(w.Role==WorkerRole.IronMiner)
            {
                if(!w.InsideHome)return "Идёт в шахту";
                if(w.Slot==0)return p.Reserve<=0?"Руда исчерпана":p.Buffer>p.BufferCapacity-Mathf.Min(IronProduction.MineBatch,p.Reserve)?"Буфер заполнен":"Добывает внутри";
                return p.Buffer==0?"Ждёт добычи внутри":"Забирает руду";
            }
            if(p.Missing==0)return w.InsideHome?"Плавит внутри":"Идёт в плавильню";
            return grid.Stock.Get(ResourceStock.IronOre)<=0?"Ждёт руду":"Идёт за рудой";
        }
        public string IronStaffSummary(PlacedBuilding b)
        {
            var result=new System.Text.StringBuilder();
            foreach(var w in workers)if(w.Home==b&&!w.Temporary)
            {
                if(result.Length>0)result.AppendLine();
                result.Append(w.Role==WorkerRole.IronSmelter?"Плавильщик: ":w.Slot==0?"Шахтёр: ":"Возчик: ");
                result.Append(w.Cargo>0?Status(w):!w.Wanted?"Не назначен":!w.Assigned?"Нет жителя":Status(w));
            }
            return result.ToString();
        }
        internal float GatherSpeed(BuildingDefinition d,bool pile)
            =>.60f*grid.Economy.Research.HarvestSpeed*(pile?1f:grid.Relics.Speed(d.workerRole==WorkerRole.Lumberjack?RelicBonusKind.Woodcutting:RelicBonusKind.Stonecutting));
        public static bool IsHarvestable(NatureNode n)=>n!=null&&(n.Definition.kind==NatureKind.Tree||n.Definition.kind==NatureKind.Stone);
        public static float BuilderDuration(NatureNode n)=>Mathf.Max(.1f,n.Definition.workSeconds);
        public float WorkRemaining(NatureNode n)
        {foreach(var w in workers)if(w.Builder&&w.Target==n)return Mathf.Max(0,BuilderDuration(n)-w.Progress);return BuilderDuration(n);}
        public bool BuilderAssigned(NatureNode n)
        {foreach(var w in workers)if(w.Builder&&w.Target==n)return true;return false;}
        static WorkerRole HarvestRole(NatureNode n)=>n.Definition.kind==NatureKind.Tree?WorkerRole.Lumberjack:WorkerRole.Stonecutter;
        public string TogglePriority(NatureNode n)
        {
            if(!IsHarvestable(n)||!grid.Nature.EntirelyOpen(n))return "Недоступная цель";
            n.Priority=!n.Priority;
            if(n.Priority)
            {
                // Interrupt ordinary work only if the priority target is reachable.
                // A hauler already carrying materials always unloads first.
                if(!n.Reserved&&n.GrowthRemaining<=0)
                foreach(var w in workers)
                {
                    if(w.Role!=HarvestRole(n)||!w.Assigned||w.Resident==null||w.Resident.Sick||!w.Wanted||!w.Enabled||!w.Spawned||w.Cargo>0)continue;
                    if(w.Target!=null&&!w.Target.Priority&&route.Find(w.Cell,n.Anchor,n.Footprint)!=null)
                    {Cancel(w);w.Retry=0;break;}
                    if(!w.Busy)w.Retry=0;
                }
            }
            LastEvent=n.Priority?"Приоритетная цель: "+n.DisplayName:"Приоритет снят: "+n.DisplayName;return LastEvent;
        }
        public string SendBuilder(NatureNode n)
        {
            if(grid.RaidActive)return "Рабочие в укрытии";
            if(n==null||!grid.Nature.EntirelyOpen(n))return "Территория закрыта";
            if(n.Definition.kind==NatureKind.BanditCamp)return "Для нападения нужны воины";
            if(n.Definition.kind==NatureKind.IronDeposit)return "Постройте железную шахту на месторождении";
            if(IsHarvestable(n))return "Назначьте приоритетную цель для профильного рабочего";
            if(BuilderCount==0)return "Нужны хижина и свободные жители";
            if(n.Reserved)return "Объект уже занят";
            bool free=false;
            foreach(var w in workers)
            {
                if(!w.Builder||!w.Assigned||w.Resident==null||w.Resident.Sick||!w.Wanted||!w.Enabled||w.Busy||!Spawn(w))continue;
                var start=w.InsideHome?route.Exit(w.Home.Anchor,w.Home.Footprint):(Vector2Int?)w.Cell;
                if(!start.HasValue)continue;
                free=true;var path=route.Find(start.Value,n.Anchor,n.Footprint);if(path==null||!LeaveHome(w))continue;
                w.Visual.transform.position=Position(w.Cell);n.Reserved=true;w.Target=n;w.Path=path;w.Step=0;w.Progress=0;w.Returning=false;w.InsideHome=false;w.Visual.SetActive(true);
                LastEvent="Строитель отправлен: "+n.DisplayName;return LastEvent;
            }
            return free?"Нет свободного пути":"Нет свободного строителя";
        }
        public bool SetZone(Worker w,RectInt zone)
        {
            if(w==null||w.Role!=WorkerRole.Forester||zone.width<1||zone.height<1||zone.width>10||zone.height>10||!grid.FootprintOpen(zone.position,zone.size))return false;
            foreach(var member in workers)if(member.Home==w.Home){Cancel(member);member.Zone=zone;member.Enabled=true;}return true;
        }
        public void Toggle(Worker w){if(w==null||w.Builder)return;bool enable=!w.Enabled;foreach(var member in workers)if(member.Home==w.Home){member.Enabled=enable;if(!enable)Cancel(member);}}
        bool Assign(Worker w,NatureNode node)
        {
            if(node.Reserved||node.GrowthRemaining>0||!grid.Nature.EntirelyOpen(node))return false;
            var path=route.Find(w.Cell,node.Anchor,node.Footprint);if(path==null)return false;
            w.Visual.transform.position=Position(w.Cell);node.Reserved=true;w.Target=node;w.Path=path;w.Step=0;w.Progress=0;w.Returning=false;w.InsideHome=false;w.Visual.SetActive(true);return true;
        }
        void Cancel(Worker w)
        {
            ResetFieldTask(w);
            EndSite(w,true);
            if(w.Target!=null)w.Target.Reserved=false;
            if(w.PlantCell.HasValue)planting.Remove(w.PlantCell.Value);
            w.Target=null;w.PlantCell=null;w.ScoutGoal=null;w.Path=null;w.Depot=null;w.Returning=false;w.Progress=0;w.Step=0;w.Retry=.5f;
            if(w.Visual)w.Visual.transform.position=WorkerPosition(w,w.Cell);
        }
        void FindJob(Worker w)
        {
            if(w.Builder||!w.Wanted||!w.Enabled||w.Role==WorkerRole.Farmer||w.Role==WorkerRole.Storekeeper||w.Role==WorkerRole.GriffinMiner||w.Role==WorkerRole.GriffinPresser||MinuteWorkplace(w.Role))return;
            if(w.Role==WorkerRole.Forester)
            {
                if(!w.Zone.HasValue||!grid.Nature.PlantType())return;var z=w.Zone.Value;
                for(int x=z.xMin;x<z.xMax;x++)for(int y=z.yMin;y<z.yMax;y++)
                {
                    var p=new Vector2Int(x,y);if(planting.Contains(p)||!grid.Nature.Free(p,Vector2Int.one)||p==w.Cell)continue;
                    var path=route.Find(w.Cell,p,Vector2Int.one);if(path==null)continue;
                    w.Visual.transform.position=Position(w.Cell);planting.Add(p);w.PlantCell=p;w.Path=path;w.Step=0;w.Progress=0;w.Returning=false;w.InsideHome=false;w.Visual.SetActive(true);return;
                }return;
            }
            var kind=w.Role==WorkerRole.Lumberjack?NatureKind.Tree:NatureKind.Stone;
            var candidates=harvestCandidates;candidates.Clear();
            foreach(var n in grid.Nature.Nodes)
                if(n.Definition.kind==kind&&!n.Reserved&&n.Remaining>0&&n.GrowthRemaining<=0&&grid.Nature.EntirelyOpen(n)
                    &&(grid.Stock.Free>0||n.Priority&&!n.IsPile))candidates.Add(n);
            candidates.Sort((a,b)=>{
                int priority=b.Priority.CompareTo(a.Priority);if(priority!=0)return priority;
                int pile=b.IsPile.CompareTo(a.IsPile);if(pile!=0)return pile;
                return (a.Anchor-w.Cell).sqrMagnitude.CompareTo((b.Anchor-w.Cell).sqrMagnitude);
            });
            foreach(var n in candidates)if(Assign(w,n))break;
            candidates.Clear();
        }
        List<Vector2Int> FindWorkerRoute(Worker w,Vector2Int goal,Vector2Int size,bool exact)
        {
            if(w.FailedRevision==grid.NavigationRevision&&w.FailedStart==w.Cell&&w.FailedGoal==goal&&w.FailedSize==size&&w.FailedExact==exact&&Time.time<w.RouteRetryAt)return null;
            bool scouting=w.Role==WorkerRole.Scout;var safety=scouting?grid.Bandits?.ScoutSafety(w.Cell):null;var path=exact?route.FindCell(w.Cell,goal,scouting,safety):route.Find(w.Cell,goal,size,scouting,safety);
            if(path==null){w.FailedRevision=grid.NavigationRevision;w.FailedStart=w.Cell;w.FailedGoal=goal;w.FailedSize=size;w.FailedExact=exact;w.RouteRetryAt=Time.time+.75f;}
            else w.FailedRevision=-1;
            return path;
        }
        // A path ends at the reserved entrance strip or an accessible perimeter cell.
        bool WalkTo(Worker w,Vector2Int anchor,Vector2Int size,float dt,out bool unreachable,float speedMultiplier=1f)
        {
            unreachable=false;
            if(InOwnField(w)){ExitFarm(w,dt,speedMultiplier);unreachable=w.RouteBlocked;return false;}
            if(w.Path==null||w.Path.Count>0&&!grid.CanApproach(w.Path[w.Path.Count-1],anchor,size)||w.Step<w.Path.Count&&!grid.CanStep(w.Cell,w.Path[w.Step],w.Role==WorkerRole.Scout)||w.Step>=w.Path.Count&&!grid.CanApproach(w.Cell,anchor,size))
            {
                w.Visual.transform.position=Position(w.Cell);w.Path=FindWorkerRoute(w,anchor,size,false);w.Step=0;
                w.RouteBlocked=w.Path==null;
                if(w.RouteBlocked){unreachable=true;return false;}
            }
            w.RouteBlocked=false;
            if(w.Step>=w.Path.Count)return true;
            var next=w.Path[w.Step];var pos=Position(next);
            w.Visual.transform.position=Vector3.MoveTowards(w.Visual.transform.position,pos,grid.unitSpeed*RoadNetwork.Speed(grid,next)*grid.cellSize*dt*speedMultiplier);
            if((w.Visual.transform.position-pos).sqrMagnitude<.000001f){w.Cell=next;w.Step++;SunvaleAudio.Play("step",.34f);}
            return false;
        }
        bool ValidHomeEntrance(Worker w)=>w.Home&&grid.CanApproach(w.Cell,w.Home.Anchor,w.Home.Footprint);
        Vector3 InteriorPosition(Worker w)
        {
            var p=Position(w.Cell);
            if(!w.Home||!BuildingEntrances.RequiresEntrance(w.Home.Definition))return p;
            bool rear=!BuildingEntrances.Row(w.Home).Contains(w.Cell)&&w.Home.Definition.rearEntrance;
            var outward=BuildingEntrances.Direction(w.Home,rear);
            var normal=new Vector3(outward.x,0,outward.y);
            // Align with the middle of the facade when using the designated door.
            if(w.Cell==BuildingEntrances.Cell(w.Home,rear))
            {
                var center=grid.Center(w.Home.Anchor,w.Home.Footprint);var lateral=center-p;
                lateral.y=0;lateral-=Vector3.Dot(lateral,normal)*normal;p+=lateral;
            }
            return p-normal*grid.cellSize*.82f;
        }
        // Private workplace access: no change to Walkable or the public A* graph.
        // The logical location remains at the door; the visual disappears inside.
        bool EnterWorkplace(Worker w,float dt,out bool blocked)
        {
            blocked=false;
            if(w.InsideHome){if(w.Visual.activeSelf){w.Visual.transform.position=InteriorPosition(w);w.Visual.SetActive(false);}return true;}
            if(!WalkTo(w,w.Home.Anchor,w.Home.Footprint,dt,out blocked))return false;
            if(BuildingEntrances.RequiresEntrance(w.Home.Definition))
            {
                bool rear=!BuildingEntrances.Row(w.Home).Contains(w.Cell)&&w.Home.Definition.rearEntrance;
                var door=BuildingEntrances.Cell(w.Home,rear);
                if(w.Cell!=door&&grid.CanApproach(door,w.Home.Anchor,w.Home.Footprint))
                {
                    // The public strip can be shared, but entry uses the actual door.
                    if(!WalkExact(w,door,dt)){blocked=w.RouteBlocked;return false;}
                }
            }
            var target=InteriorPosition(w);
            w.Visual.transform.position=Vector3.MoveTowards(w.Visual.transform.position,target,grid.unitSpeed*grid.cellSize*dt);
            if((w.Visual.transform.position-target).sqrMagnitude>.000001f)return false;
            w.InsideHome=true;w.Returning=false;w.RouteBlocked=false;w.Path=null;w.Step=0;w.Visual.SetActive(false);return true;
        }
        bool ResolveHomeExit(Worker w)
        {
            if(ValidHomeEntrance(w))return true;
            var exit=route.Exit(w.Home.Anchor,w.Home.Footprint);
            if(!exit.HasValue){w.RouteBlocked=true;return false;}
            w.Cell=exit.Value;w.Visual.transform.position=InteriorPosition(w);return true;
        }
        bool LeaveHome(Worker w)
        {
            if(!w.InsideHome)return true;
            if(!ResolveHomeExit(w))return false;
            w.RouteBlocked=false;w.Visual.transform.position=Position(w.Cell);w.InsideHome=false;w.Visual.SetActive(true);w.Path=null;w.Step=0;return true;
        }
        // Production haulers visibly emerge before choosing a public delivery route.
        bool ExitWorkplace(Worker w,float dt)
        {
            if(!w.InsideHome)return true;
            if(!ResolveHomeExit(w))return false;
            w.RouteBlocked=false;w.Visual.SetActive(true);
            var target=Position(w.Cell);
            w.Visual.transform.position=Vector3.MoveTowards(w.Visual.transform.position,target,grid.unitSpeed*grid.cellSize*dt);
            if((w.Visual.transform.position-target).sqrMagnitude>.000001f)return false;
            w.InsideHome=false;w.Path=null;w.Step=0;return true;
        }
        void GoHome(Worker w,float dt)
        {
            if(w.InsideHome){w.Visual.SetActive(false);return;}
            if(w.HomeRetry>0){w.HomeRetry-=dt;return;}
            if(!w.Returning){w.Returning=true;w.Path=null;w.Step=0;}
            if(w.Role==WorkerRole.Farmer)
            {
                if(WalkTo(w,w.Home.Anchor,w.Home.Footprint,dt,out bool fieldBlocked))
                {w.Returning=false;w.InsideHome=true;w.Path=null;w.Visual.SetActive(false);}
                else if(fieldBlocked)w.HomeRetry=1f;
                return;
            }
            if(!EnterWorkplace(w,dt,out bool unreachable)&&unreachable)w.HomeRetry=1f;
        }
        void TickPress(Worker w,float dt)
        {
            var production=w.Home.GriffinProduction;
            if(production==null)return;
            // Finish a picked-up load even if the player pauses the workplace or removes the slot.
            if(w.Cargo>0)
            {
                w.AtFarm=false;
                w.Returning=false;w.Depot=null;
                if(w.Retry>0){w.Retry-=dt;return;}
                if(!EnterWorkplace(w,dt,out bool blocked))
                {if(blocked)w.Retry=1f;return;}
                int delivered=production.DeliverPowder(w.Cargo);
                int surplus=w.Cargo-delivered;
                // Normally zero: one worker per press. Refund safely if a definition changes.
                if(surplus>0&&!grid.Stock.CreditRefund(new Dictionary<string,int>{{ResourceStock.GriffinPowder,surplus}}))
                {w.Cargo=surplus;return;}
                w.Cargo=0;w.CargoResource=null;w.Path=null;w.Step=0;w.Retry=0;
                if(w.CargoVisual)w.CargoVisual.SetActive(false);
                grid.Stock.Notify();return;
            }
            if(!w.Wanted||!w.Enabled||production.Ready>=production.Capacity)
            {
                w.AtFarm=false;w.Depot=null;GoHome(w,dt);return;
            }
            if(production.MissingPowder==0)
            {
                w.Depot=null;
                w.Returning=false;
                if(w.Retry>0){w.Retry-=dt;return;}
                if(!EnterWorkplace(w,dt,out bool pressUnreachable)){w.AtFarm=false;if(pressUnreachable)w.Retry=1f;return;}
                w.AtFarm=true;
                if(production.WorkPress(dt)){w.AtFarm=false;grid.Stock.Notify();}
                return;
            }
            w.AtFarm=false;
            if(!grid.IsDepot(w.Depot))
            {
                if(grid.Stock.Get(ResourceStock.GriffinPowder)<=0){GoHome(w,dt);return;}
                if(!ExitWorkplace(w,dt))return;
                w.Retry-=dt;if(w.Retry>0)return;w.Retry=1f;
                if(!SupplyRoute(w.Cell,w.Home,out var depot,out var path,w.Role==WorkerRole.GriffinPresser?ResourceStock.GriffinPowder:ResourceStock.IronOre)){w.RouteBlocked=true;return;}
                w.Depot=depot;w.Path=path;w.Step=0;w.Returning=false;
            }
            if(!WalkTo(w,w.Depot.Anchor,w.Depot.Footprint,dt,out bool unreachable))
            {if(unreachable){w.Depot=null;w.Path=null;w.Retry=1f;}return;}
            // Atomic debit at arrival: competing presses cannot take the same powder.
            w.Cargo=production.PickupPowder(grid.Stock.AtDepot(w.Depot));
            w.Depot=null;w.Path=null;w.Step=0;w.Retry=0;
            if(w.Cargo<=0)return;
            w.CargoResource=ResourceStock.GriffinPowder;w.CargoOrigin=null;
            if(w.CargoVisual)w.CargoVisual.SetActive(true);
        }
        void TickIron(Worker w,float dt)
        {
            var p=w.Home.IronProduction;if(p==null)return;
            bool mine=w.Role==WorkerRole.IronMiner;
            if(w.Cargo>0)
            {
                if(mine||w.CargoResource==ResourceStock.Iron)
                {
                    if(ExitWorkplace(w,dt))Deliver(w,dt);
                    return;
                }
                w.Depot=null;w.Returning=false;
                if(!EnterWorkplace(w,dt,out _))return;
                int accepted=p.AcceptOre(w.Cargo);w.Cargo-=accepted;
                if(w.Cargo>0){if(!grid.Stock.CreditRefund(new Dictionary<string,int>{{ResourceStock.IronOre,w.Cargo}}))return;w.Cargo=0;}
                ClearIronLoad(w);grid.Stock.Notify();return;
            }
            if(!w.Wanted||!w.Enabled){w.Depot=null;w.AtFarm=false;GoHome(w,dt);return;}
            if(mine||p.Missing==0)
            {
                w.Depot=null;w.Returning=false;
                if(!EnterWorkplace(w,dt,out _))return;
                if(mine&&w.Slot==0){p.Dig(dt);return;}
                // Do not remove ore until the hauler is present. Retain the load until credited.
                int amount=mine?p.TakeOre():p.Smelt(dt)?1:0;
                if(amount>0)SetIronLoad(w,mine?ResourceStock.IronOre:ResourceStock.Iron,amount);
                return;
            }
            if(grid.Stock.Get(ResourceStock.IronOre)<=0){w.Depot=null;GoHome(w,dt);return;}
            if(!ExitWorkplace(w,dt))return;
            if(!grid.IsDepot(w.Depot))
            {
                w.Depot=null;w.Retry-=dt;if(w.Retry>0)return;w.Retry=1;
                if(!SupplyRoute(w.Cell,w.Home,out var depot,out var path,w.Role==WorkerRole.GriffinPresser?ResourceStock.GriffinPowder:ResourceStock.IronOre)){w.RouteBlocked=true;return;}
                w.Depot=depot;w.Path=path;w.Step=0;w.Returning=false;w.RouteBlocked=false;
            }
            if(!WalkTo(w,w.Depot.Anchor,w.Depot.Footprint,dt,out bool blocked)){if(blocked){w.Depot=null;w.Path=null;w.Retry=1;}return;}
            var local=grid.Stock.AtDepot(w.Depot);
            int pickup=Mathf.Min(p.CarryCapacity,Mathf.Min(p.Missing,local.Get(ResourceStock.IronOre)));
            w.Depot=null;w.Path=null;w.Step=0;w.Retry=0;
            if(pickup>0&&local.Debit(ResourceStock.IronOre,pickup))SetIronLoad(w,ResourceStock.IronOre,pickup);
        }
        void SetIronLoad(Worker w,string resource,int amount)
        {w.Cargo=amount;w.CargoResource=resource;w.CargoOrigin=null;w.RawMaterial=false;w.Depot=null;w.Path=null;w.Step=0;w.Retry=0;if(w.CargoVisual)w.CargoVisual.SetActive(true);}
        void ClearIronLoad(Worker w)
        {w.CargoResource=null;w.CargoOrigin=null;w.Depot=null;w.Path=null;w.Step=0;w.Retry=0;if(w.CargoVisual)w.CargoVisual.SetActive(false);}
        void Deliver(Worker w,float dt)
        {
            if(w.RawMaterial)
            {
                if(!EnterWorkplace(w,dt,out bool blocked)){if(blocked)w.Path=null;return;}
                w.ProcessTime+=dt*grid.Economy.Research.HarvestSpeed;if(w.ProcessTime<w.Home.Definition.ProcessingSecondsAt(w.Home.Level))return;
                w.RawMaterial=false;w.ProcessTime=0;w.Path=null;w.Step=0;w.Retry=0;return;
            }
            if(!ExitWorkplace(w,dt))return;
            if(!grid.IsDepot(w.Depot)||grid.Stock.AtDepot(w.Depot).Free<=0)
            {
                w.Depot=null;w.Path=null;w.Step=0;w.Retry-=dt;if(w.Retry>0)return;w.Retry=1;
                List<Vector2Int> best=null;
                foreach(var b in grid.PlacedBuildings)if(grid.IsDepot(b)&&grid.Stock.AtDepot(b).Free>0)
                {var path=route.Find(w.Cell,b.Anchor,b.Footprint);if(path!=null&&(best==null||route.Cost(w.Cell,path)<route.Cost(w.Cell,best))){best=path;w.Depot=b;}}
                if(w.Depot==null){w.RouteBlocked=true;return;}
                w.RouteBlocked=false;w.Path=best;w.Step=0;
            }
            if(!WalkTo(w,w.Depot.Anchor,w.Depot.Footprint,dt,out bool unreachable))
            {if(unreachable){w.Depot=null;w.Path=null;}return;}
            var local=grid.Stock.AtDepot(w.Depot);
            int amount=Mathf.Min(w.Cargo,local.Free);
            if(amount<=0)return; // Retain undelivered cargo when the shared storage is full.
            if(!local.Credit(w.CargoResource,amount))return;
            w.Cargo-=amount;if(w.Cargo>0)return;
            if(w.CargoVisual)w.CargoVisual.SetActive(false);
            w.CargoResource=null;w.CargoOrigin=null;w.Depot=null;w.Path=null;w.Step=0;w.Retry=0;
        }
        // Each shipment is reserved from current stock, up to the site's unmet demand.
        // All construction sites compete for the same actual stock and builder pool.
        public int SiteStaff(PlacedBuilding site)
        {int n=0;foreach(var w in workers)if(w.Site==site)n++;return n;}
        public void CancelSite(PlacedBuilding site)
        {foreach(var w in workers)if(w.Site==site)EndSite(w,true);}
        void EndSite(Worker w,bool release)
        {
            if(ReferenceEquals(w.Site,null))return;
            if(release&&w.Site&&w.BuildAmount>0&&w.Site.WorkMaterials!=null&&!w.Site.WorkMaterials.Release(grid.Stock,w.BuildResource,w.BuildAmount))Debug.LogError("Could not return reserved construction cargo");
            w.Site=null;w.SupplyDepot=null;w.BuildResource=null;w.BuildAmount=0;w.BuildPickedUp=false;
            w.Path=null;w.Step=0;w.Returning=false;w.Retry=0;
            if(w.CargoVisual)w.CargoVisual.SetActive(false);
            if(w.Visual)w.Visual.transform.position=Position(w.Cell);
        }
        bool SupplyRoute(Vector2Int start,PlacedBuilding site,out PlacedBuilding depot,out List<Vector2Int> path,string resource=null,ConstructionMaterials materials=null)
        {
            depot=null;path=null;float best=float.MaxValue;
            foreach(var b in grid.PlacedBuildings)if(grid.IsDepot(b)&&(resource==null||grid.Stock.AtDepot(b).Get(resource)>0)&&(materials==null||materials.HasAvailable(grid.Stock.AtDepot(b))))
            {
                var first=route.Find(start,b.Anchor,b.Footprint);if(first==null)continue;
                var exit=first.Count==0?start:first[first.Count-1];
                var second=route.Find(exit,site.Anchor,site.Footprint);if(second==null)continue;
                float score=route.Cost(start,first)+route.Cost(exit,second);if(score>=best)continue;
                best=score;depot=b;path=first;
            }
            return depot!=null;
        }
        void FindConstruction(Worker w)
        {
            var start=w.InsideHome?route.Exit(w.Home.Anchor,w.Home.Footprint):(Vector2Int?)w.Cell;
            if(!start.HasValue)return;
            // Existing construction jobs first; free builders then repair damaged structures.
            foreach(var site in grid.ConstructionSites)if(TryAssignSite(w,start.Value,site))return;
            foreach(var site in grid.PlacedBuildings)if(site&&site.IsUpgrading&&TryAssignSite(w,start.Value,site))return;
            foreach(var site in grid.PlacedBuildings)
            {
                if(!site||!site.NeedsRepair||site.IsUpgrading)continue;
                site.PrepareRepair();if(TryAssignSite(w,start.Value,site))return;
            }
        }
        bool TryAssignSite(Worker w,Vector2Int start,PlacedBuilding site)
        {
            if(!site||site.WorkMaterials==null||site.IsComplete&&!site.NeedsRepair&&!site.IsUpgrading)return false;
            var materials=site.WorkMaterials;
            if(materials.Ready)
            {
                if(SiteStaff(site)>0)return false;
                var path=route.Find(start,site.Anchor,site.Footprint);if(path==null||!LeaveHome(w))return false;
                w.Visual.transform.position=Position(w.Cell);w.Site=site;w.Path=path;w.Step=0;w.Returning=false;w.Retry=0;return true;
            }
            if(!materials.HasAvailable(grid.Stock))return false;
            if(!SupplyRoute(start,site,out var depot,out var supplyPath,null,materials)||!LeaveHome(w))return false;
            if(!materials.TryClaim(grid.Stock.AtDepot(depot),out var resource,out int amount,grid.Economy.Research.BuilderCarry))return false;
            w.Site=site;w.SupplyDepot=depot;w.BuildResource=resource;w.BuildAmount=amount;
            w.Visual.transform.position=Position(w.Cell);w.BuildPickedUp=false;w.Path=supplyPath;w.Step=0;w.Returning=false;w.Retry=0;return true;
        }
        void TickSite(Worker w,float dt)
        {
            var site=w.Site;
            if(!site||site.WorkMaterials==null||site.IsComplete&&!site.NeedsRepair&&!site.IsUpgrading){EndSite(w,true);return;}
            if(w.BuildAmount>0&&!w.BuildPickedUp)
            {
                if(!grid.IsDepot(w.SupplyDepot))
                {
                    EndSite(w,true);return;
                }
                if(!WalkTo(w,w.SupplyDepot.Anchor,w.SupplyDepot.Footprint,dt,out bool blocked))
                {if(blocked)EndSite(w,true);return;}
                // Recheck the second leg before taking the load.
                var next=route.Find(w.Cell,site.Anchor,site.Footprint);
                if(next==null){EndSite(w,true);return;}
                w.BuildPickedUp=true;w.SupplyDepot=null;w.Path=next;w.Step=0;
                if(w.CargoVisual)
                {
                    var block=new MaterialPropertyBlock();var tint=(w.BuildResource==ResourceStock.Wood||w.BuildResource==ResourceStock.Planks)?new Color(.55f,.31f,.13f):new Color(.55f,.56f,.58f);
                    block.SetColor("_BaseColor",tint);block.SetColor("_Color",tint);w.CargoVisual.GetComponent<Renderer>().SetPropertyBlock(block);w.CargoVisual.SetActive(true);
                }
                return;
            }
            if(w.Retry>0){w.Retry-=dt;return;}
            if(!WalkTo(w,site.Anchor,site.Footprint,dt,out bool unreachable))
            {
                if(unreachable)
                {
                    // Keep a picked-up load reserved until a route reopens or the site is cancelled.
                    if(w.BuildPickedUp)w.Retry=1;else EndSite(w,true);
                }
                return;
            }
            if(w.BuildAmount>0)
            {
                if(!site.WorkMaterials.Deliver(w.BuildResource,w.BuildAmount))
                {Debug.LogError("Invalid construction delivery reservation");EndSite(w,true);return;}
                EndSite(w,false);return;
            }
            if(!site.WorkMaterials.Ready){EndSite(w,true);return;}
            SunvaleMotion.Work(w.Visual);
            dt*=grid.Economy.Research.ConstructionSpeed*(w.Home?w.Home.Definition.WorkSpeedAt(w.Home.Level):1f);
            if(site.IsUpgrading){if(grid.AdvanceUpgrade(site,dt)){LastEvent="Улучшено: "+site.Definition.displayName;EndSite(w,false);SettlementSave.Write(grid,out _);}}
            else if(site.IsComplete){if(site.AdvanceRepair(dt)){LastEvent="Отремонтировано: "+site.Definition.displayName;EndSite(w,false);grid.Stock.Notify();}}
            else site.QueueConstructionWork(dt);
        }
        static readonly Unity.Profiling.ProfilerMarker TickMarker=new Unity.Profiling.ProfilerMarker("WildTown.Workers.Tick");
        public void Tick(float dt)
        {
            using var profile=TickMarker.Auto();
            if(dt<=0)return;
            if(grid.RaidActive){TickShelter(dt);return;}
            FinishShelter();TickHealth(dt);ReturnIdleResidents(dt);Allocate();
            foreach(var w in workers)
            {
                if(!w.Assigned)continue;
                if(Suspended(w.Resident)||w.ReturningToClinic)continue;
                if(w.Temporary)continue;
                if(!w.Spawned){w.Retry-=dt;if(w.Retry<=0){w.Retry=1;Spawn(w);}continue;}
                if(w.Role==WorkerRole.Healer){TickDoctor(w,dt);continue;}
                if(w.Role==WorkerRole.Scout){TickScout(w,dt);continue;}
                // Interior work must not re-hide a patient just revealed by TickHealth.
                if(w.Resident!=null&&w.Resident.Sick&&(w.RawMaterial||w.Role==WorkerRole.IronMiner||w.Role==WorkerRole.IronSmelter||w.Role==WorkerRole.GriffinMiner||w.Role==WorkerRole.GriffinPresser||w.Role==WorkerRole.Storekeeper||MinuteWorkplace(w.Role))){w.AtFarm=false;continue;}
                if(w.Role==WorkerRole.GriffinPresser){TickPress(w,dt);continue;}
                if(w.Role==WorkerRole.IronMiner||w.Role==WorkerRole.IronSmelter){TickIron(w,dt);continue;}
                if(w.Role==WorkerRole.Farmer){TickFarmer(w,dt);continue;}
                if(w.Role==WorkerRole.Storekeeper||w.Role==WorkerRole.GriffinMiner||MinuteWorkplace(w.Role))
                {
                    if(!w.Wanted||!w.Enabled){w.AtFarm=false;GoHome(w,dt);}
                    else {w.Returning=false;w.AtFarm=EnterWorkplace(w,dt,out _);}
                    continue;
                }
                if(w.Site!=null){TickSite(w,dt);continue;}
                if(w.Cargo>0){Deliver(w,dt);continue;}
                if(w.Builder&&!w.Busy&&w.Wanted&&w.Enabled)
                {
                    w.Retry-=dt;
                    if(w.Retry<=0){w.Retry=.65f;FindConstruction(w);}
                    if(w.Site!=null)continue;
                }
                if(!w.Busy)
                {
                    if(!w.Builder)w.Retry-=dt;
                    if(w.Retry<=0&&w.Wanted&&w.Enabled&&!w.Builder){w.Retry=1;
                        if(w.InsideHome){var exit=route.Exit(w.Home.Anchor,w.Home.Footprint);if(exit.HasValue){w.Cell=exit.Value;FindJob(w);if(w.Busy){w.Visual.transform.position=Position(w.Cell);}}}
                        else FindJob(w);
                    }
                    if(!w.Busy&&!(w.Resident!=null&&w.Resident.Sick))GoHome(w,dt);
                    continue;
                }
                if(w.Target!=null&&!grid.Nature.EntirelyOpen(w.Target)||w.PlantCell.HasValue&&(!grid.IsUnlocked(w.PlantCell.Value)||!grid.Nature.Free(w.PlantCell.Value,Vector2Int.one))){Cancel(w);continue;}
                var anchor=w.Target!=null?w.Target.Anchor:w.PlantCell.Value;var size=w.Target!=null?w.Target.Footprint:Vector2Int.one;
                if(!WalkTo(w,anchor,size,dt,out bool unreachable)){if(unreachable)Cancel(w);continue;}
                SunvaleMotion.Work(w.Visual);Work(w,dt);
            }
        }
        void Work(Worker w,float dt)
        {
            if(w.PlantCell.HasValue)
            {
                w.Progress+=dt*w.Home.Definition.WorkSpeedAt(w.Home.Level)*grid.Relics.Speed(RelicBonusKind.Forestry);
                if(w.Progress>=6){if(grid.Nature.Plant(w.PlantCell.Value))LastEvent="Посажено дерево: рост 30 сек.";Cancel(w);}return;
            }
            var n=w.Target;if(!grid.Nature.EntirelyOpen(n)){Cancel(w);return;}var kind=n.Definition.kind;
            if(kind==NatureKind.IronDeposit){Cancel(w);return;}
            if(IsHarvestable(n))
            {
                if(w.Role!=HarvestRole(n)){Cancel(w);return;}
                bool wood=kind==NatureKind.Tree;
                // First fell/crush the intact object, then collect batches from the pile.
                // Pile loading has its own duration; relics accelerate felling/crushing only.
                if(n.IsPile&&grid.Stock.Free<=0){Cancel(w);return;}
                w.Progress+=dt*GatherSpeed(w.Home.Definition,n.IsPile);
                float duration=n.IsPile?w.Home.Definition.PileCollectionSecondsAt(w.Home.Level):w.Home.Definition.HarvestSecondsAt(w.Home.Level);
                if(w.Progress<duration)return;w.Progress=0;
                if(!n.IsPile)
                {
                    if(!grid.Nature.BreakIntoPile(n)){Cancel(w);return;}
                    LastEvent=wood?"Дерево срублено: образовались брёвна":"Камень разбит: образовалась куча камней";
                    return;
                }
                int amount=n.TakeFromPile(w.Home!=null ? w.Home.Definition.WorkerCarryLimitAt(w.Home.Level)+grid.Economy.Research.HarvestCarryBonus : 5);
                if(amount<=0){Cancel(w);return;}
                w.Cargo=amount;w.CargoOrigin=n;w.RawMaterial=true;w.ProcessTime=0;w.CargoResource=wood?ResourceStock.Wood:ResourceStock.Stone;
                if(w.CargoVisual)w.CargoVisual.SetActive(true);
                grid.Nature.UpdatePile(n);
                if(n.Remaining==0)LastEvent=wood?"Все брёвна собраны":"Все камни собраны";
                // Release the node immediately so another worker can take the next batch.
                // Cargo remains with this worker until a successful depot credit.
                Cancel(w);w.Retry=0;return;
            }
            w.Progress+=dt;if(w.Progress<BuilderDuration(n))return;
            if(kind==NatureKind.Chest)
            {
                var rewards=new Dictionary<string,int>();var text=new System.Text.StringBuilder("Сундук:");
                foreach(var r in n.Definition.rewards ?? System.Array.Empty<ResourceReward>())
                {
                    if(!r.resource||string.IsNullOrWhiteSpace(r.resource.id))continue;
                    int lo=Mathf.Clamp(r.min,0,1000000),hi=Mathf.Clamp(r.max,lo,1000000);int amount=random.Next(lo,hi+1);
                    if(rewards.TryGetValue(r.resource.id,out int previous))amount+=previous;
                    rewards[r.resource.id]=amount;text.Append($" +{amount} {r.resource.displayName};");
                }
                if(!grid.Nature.TryCollectChest(n,rewards)){LastEvent=grid.Nature.Contains(n)?"Склад переполнен":"Сундук уже открыт";Cancel(w);return;}
                LastEvent=text.ToString();Cancel(w);return;
            }
            else if(kind==NatureKind.Ruin)
            {
                LastEvent="Руины: все известные реликвии уже найдены";
                foreach(var relic in catalog.relics)if(grid.Relics.Discover(relic)){LastEvent="Найдена реликвия: "+relic.displayName;TownShell.Toast(LastEvent);break;}
            }
            else LastEvent="Куст расчищен";
            grid.Nature.Remove(n);Cancel(w);
        }
    }
}

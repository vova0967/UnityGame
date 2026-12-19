using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public sealed class WorldGrid : MonoBehaviour
    {
        public const int Size = 150, StartingSize = 27, ChunkSize = 15, FrontierWidth = 2;
        public const int PlotSize = 3;
        [Header("World generation")]
        [SerializeField] int globalMapSeed=GlobalWorld.DefaultSeed;
        int currentGlobalMapSeed;
        GlobalWorld globalMap;
        public GlobalWorld GlobalMap=>globalMap??(globalMap=new GlobalWorld(currentGlobalMapSeed));
        public GlobalSettlements ExternalSettlements {get;private set;}
        public GlobalExpeditions Expeditions {get;private set;}
        public GlobalTrade Trade {get;private set;}
        public CityCouncil Council {get;private set;}
        public GlobalWars Wars {get;private set;}
        internal Valley Valley {get;private set;}
        public int WorldSeed=>currentGlobalMapSeed;
        // Globally aligned plots. The entire 150x150 map is tiled by 3x3 blocks.
        public const int Start = ((Size - StartingSize) / 2 / PlotSize) * PlotSize;
        [Min(0)] public int plotPrice = 100;
        public TerritoryService Territory { get; private set; }
        public MerchantService Merchant {get;private set;}
        readonly bool[,] explored=new bool[Size,Size];
        public const int ScoutSight=9;
        public static bool WithinScoutSight(Vector2Int center,Vector2Int cell)=>(center-cell).sqrMagnitude<=ScoutSight*ScoutSight;
        public bool IsExplored(Vector2Int p)=>Inside(p)&&Visibility(p.x,p.y)!=2;
        public bool FootprintExplored(Vector2Int p,Vector2Int s)
        {if(!FootprintInside(p,s))return false;for(int x=0;x<s.x;x++)for(int y=0;y<s.y;y++)if(!IsExplored(p+new Vector2Int(x,y)))return false;return true;}
        readonly HashSet<Vector2Int> liveUnitSight=new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> lastVisionCenters=new HashSet<Vector2Int>();
        internal void RevealScout(Vector2Int p)
        {
            if(!Inside(p))return;
            for(int x=Mathf.Max(0,p.x-ScoutSight);x<=Mathf.Min(Size-1,p.x+ScoutSight);x++)for(int y=Mathf.Max(0,p.y-ScoutSight);y<=Mathf.Min(Size-1,p.y+ScoutSight);y++)if(WithinScoutSight(p,new Vector2Int(x,y)))explored[x,y]=true;
        }
        readonly List<Vector2Int> visionCenters=new List<Vector2Int>();
        readonly HashSet<Vector2Int> visionScratch=new HashSet<Vector2Int>(),visionDirty=new HashSet<Vector2Int>();
        void RefreshUnitVision()
        {
            using var profile=VisionMarker.Auto();
            visionCenters.Clear();
            Workers?.CollectScoutVision(visionCenters);
            Guards?.CollectExpeditionVision(visionCenters);
            UpdateUnitSight(visionCenters);
        }
        // Apply the union once, so multiple units never overwrite one another's sight.
        void UpdateUnitSight(IEnumerable<Vector2Int> centers)
        {
            if(lastVisionCenters.SetEquals(centers))return;lastVisionCenters.Clear();lastVisionCenters.UnionWith(centers);
            var next=visionScratch;next.Clear();foreach(var p in lastVisionCenters)for(int x=Mathf.Max(0,p.x-ScoutSight);x<=Mathf.Min(Size-1,p.x+ScoutSight);x++)for(int y=Mathf.Max(0,p.y-ScoutSight);y<=Mathf.Min(Size-1,p.y+ScoutSight);y++)if(WithinScoutSight(p,new Vector2Int(x,y)))next.Add(new Vector2Int(x,y));
            if(liveUnitSight.SetEquals(next))return;
            var dirty=visionDirty;dirty.Clear();foreach(var p in liveUnitSight)if(!next.Contains(p))dirty.Add(new Vector2Int(p.x/ChunkSize,p.y/ChunkSize));
            foreach(var p in next){explored[p.x,p.y]=true;if(!liveUnitSight.Contains(p))dirty.Add(new Vector2Int(p.x/ChunkSize,p.y/ChunkSize));}
            liveUnitSight.Clear();liveUnitSight.UnionWith(next);
            foreach(var c in dirty){RefreshGroundChunk(c.x,c.y);Nature?.RefreshVisibility(new RectInt(c*ChunkSize,new Vector2Int(ChunkSize,ChunkSize)));}
        }
        readonly Mesh[,] groundMeshes = new Mesh[Size/ChunkSize, Size/ChunkSize];
        Mesh gridMesh;
        int minX=Start, minY=Start, maxX=Start+StartingSize, maxY=Start+StartingSize;
        [Min(.1f)] public float cellSize = 1;
        public BuildingDefinition townHall;
        [Min(0)] public int startingGold = 1000;
        [Min(0)] public int startingGriffins = 10;
        public GoldWallet Wallet { get; private set; }
        public ResourceStock Stock { get; private set; }
        public SettlementEconomy Economy { get; private set; }
        public QuestProgress Quests {get;private set;}
        [Range(0,100)] public int baseHappiness=50;
        [Range(0,1)] public float illnessChancePerMinute=.01f;
        [Range(0,1)] public float untreatedDeathChance=.7f;
        [Min(1)] public float untreatedLimitSeconds=300f;
        [Min(1)] public float treatmentSeconds=2f*SettlementEconomy.CycleSeconds;
        [Min(.1f)] public float unitSpeed=1.4f;
        [Min(0)] public int startingFood=100;
        [Min(0)] public int startingWood=265;
        [Min(0)] public int startingStone=230;
        [Min(0)] public int townHallStorage=650;
        public bool StartupComplete { get; private set; }
        public static readonly string[] StarterIds={"worker_hut","house","farm","lumberjack","stonecutter","watchtower","barracks","outpost"};
        static readonly string[][] StarterStages={new[]{"worker_hut"},new[]{"house"},new[]{"farm","lumberjack","stonecutter"},new[]{"watchtower","barracks","outpost"}};
        public static int StarterStageCount=>StarterStages.Length;
        public static bool IsStarter(BuildingDefinition d)=>d && System.Array.IndexOf(StarterIds,d.id)>=0;
        bool HasStarter(string id,bool completeOnly)
        {
            foreach(var b in placed)if(b&&b.Definition.id==id&&(!completeOnly||b.IsComplete))return true;
            return false;
        }
        // Evaluate actual buildings, not a history of completions. A lost building reopens its stage.
        public static int FindStarterStage(System.Func<string,bool> complete)
        {
            for(int i=0;i<StarterStages.Length;i++)foreach(var id in StarterStages[i])if(!complete(id))return i;
            return StarterStages.Length;
        }
        public static bool CanOfferStarter(string id,System.Func<string,bool> complete,System.Func<string,bool> exists)
        {
            int stage=FindStarterStage(complete);
            return stage<StarterStages.Length&&System.Array.IndexOf(StarterStages[stage],id)>=0&&!exists(id);
        }
        public int StarterStage=>FindStarterStage(id=>HasStarter(id,true));
        public bool StarterAvailable(BuildingDefinition d)
        {
            if(!d)return false;if(StartupComplete)return true;
            return CanOfferStarter(d.id,id=>HasStarter(id,true),id=>HasStarter(id,false));
        }
        public int StarterCount {get {int count=0;foreach(var id in StarterIds)if(HasStarter(id,true))count++;return count;}}
        public string StarterProgress
        {
            get
            {
                int stage=StarterStage;
                if(stage>=StarterStages.Length)return "Стартовые здания готовы";
                var pending=new List<string>();
                foreach(var id in StarterStages[stage])foreach(var b in placed)
                    if(b&&b.Definition.id==id&&!b.IsComplete)
                    {
                        string state=b.Materials!=null&&!b.Materials.Ready?$"материалы {b.Materials.DeliveredTotal}/{b.Materials.RequiredTotal}":$"{Mathf.CeilToInt(b.ConstructionRemaining)} сек.";
                        pending.Add(b.Definition.displayName+": "+state);break;
                    }
                return $"Этап {stage+1}/{StarterStages.Length} · готово {StarterCount}/{StarterIds.Length}"+(pending.Count>0?"\n"+string.Join("\n",pending):"");
            }
        }
        // Completion is latched: losses in the main game never restart the tutorial.
        void CheckStartupCompletion()
        {
            if(RestoringSave||StartupComplete||StarterCount!=StarterIds.Length)return;
            StartupComplete=true;Economy?.BeginMainGame();
        }
        public RaidService Raids {get;private set;}
        public BanditWorld Bandits {get;private set;}
        public WarLoot Loot {get;private set;}
        public PlacedBuilding TownHall=>placed.Find(b=>b&&b.Definition==townHall);
        public int TownHallLevel=>TownHall?TownHall.Level:1;
        public int BuildingLimit(BuildingDefinition d)=>d?d.InstanceLimit(TownHallLevel):0;
        public bool CanAddBuilding(BuildingDefinition d)
        {int limit=BuildingLimit(d);return d&&(limit<=0||CountBuildings(d)<limit);}
        public bool RaidActive=>Raids!=null&&(Raids.Active||Bandits!=null&&Bandits.RaidActive);
        [Min(1)] public int firstRaidEnemies=5;
        [Min(0)] public int raidEnemyGrowth=3;
        public event System.Action<PlacedBuilding> BuildingPlaced;
        readonly List<LostBuilding> lostBuildings=new List<LostBuilding>();
        public IReadOnlyList<LostBuilding> LostBuildings=>lostBuildings;
        public int LostRevision {get;private set;}
        public bool IsPaused {get;private set;}
        float previousTimeScale=1f;
        public void SetPaused(bool paused)
        {
            if(IsPaused==paused)return;
            if(paused){previousTimeScale=Time.timeScale>0?Time.timeScale:1f;Time.timeScale=0f;}
            else Time.timeScale=previousTimeScale;
            IsPaused=paused;
        }
        public BuildingDefinition LostDefinition(LostBuilding item,BuildingCatalog catalog)=>item==null?null:Resolve(catalog,item.id);
        public string RebuildBlock(LostBuilding item,BuildingCatalog catalog)
        {
            if(item==null||!lostBuildings.Contains(item))return "Уведомление устарело";
            if(IsPaused)return "Сначала снимите паузу";
            if(RaidActive)return "Восстановление после рейда";
            var d=LostDefinition(item,catalog);if(!d)return "Здание не найдено";
            var old=BuildingAt(item.anchor);
            if(CanReplaceWall(d,old))return "На месте здания уже построена стена";
            var result=CheckPlacement(d,item.anchor,item.turns);
            return result==PlacementResult.Success?null:BuildingDrag.Message(result);
        }
        public bool TryRebuild(LostBuilding item,BuildingCatalog catalog,out string message)
        {
            message=RebuildBlock(item,catalog);if(message!=null)return false;
            var result=TryPlace(LostDefinition(item,catalog),item.anchor,item.turns);
            if(result!=PlacementResult.Success){message=BuildingDrag.Message(result);return false;}
            message="Восстановление начато";return true;
        }
        public event System.Action<PlacedBuilding> BuildingCompleted;
        readonly List<PlacedBuilding> constructionSites=new List<PlacedBuilding>();
        public IReadOnlyList<PlacedBuilding> ConstructionSites=>constructionSites;
        public int CountBuildings(BuildingDefinition d) { int count=0;foreach(var b in placed)if(b&&b.Definition==d)count++;return count; }
        public bool IsDepot(PlacedBuilding b)=>b && b.IsComplete && (b.Definition==townHall || b.StorageCapacity>0);
        // Upgrade in place: no replacement of the building, occupants or active jobs.
        public string UpgradeBlock(PlacedBuilding b)
        {
            if(!Ready||Economy==null||Economy.GameOver)return "Улучшение недоступно";
            if(!b||!placed.Contains(b)||!b.IsComplete||b.Health<=0)return "Здание не готово";
            if(b.IsUpgrading)return "Улучшение уже выполняется";
            if(b.RepairMaterials!=null)return "Дождитесь завершения ремонта";
            var next=b.NextUpgrade;
            if(next==null||!next.Valid)return "Максимальный уровень";
            if(RaidActive)return "Улучшение после рейда";
            if(TownHallLevel<next.requiredTownHallLevel)return "Требуется ратуша ур. "+next.requiredTownHallLevel;
            if(b.Definition==townHall)
            {
                string researchBlock=Economy.Research.HallUpgradeBlock(b.Level+1);
                if(researchBlock!=null)return researchBlock;
            }
            if(Economy.Residents<next.residents)return "Недостаточно жителей";
            if(!Stock.CanAfford(next.Costs()))return "Недостаточно ресурсов";
            return null;
        }
        public bool TryUpgrade(PlacedBuilding b,out string message,TowerBranch branch=TowerBranch.None)
        {
            message=UpgradeBlock(b);if(message!=null)return false;
            if(b.NeedsTowerChoice&&!TowerCombat.IsChoice(branch)){message="Выберите специализацию вышки";return false;}
            var next=b.NextUpgrade;
            if(!Stock.Spend(new Dictionary<string,int>{{ResourceStock.Gold,next.gold}},false)){message="Недостаточно золота";return false;}
            b.PendingSpecialization=b.NeedsTowerChoice?branch:TowerBranch.None;
            SunvaleAudio.Play("build");b.BeginUpgrade(cellSize,fallbackBuildingMaterial);TownShell.Toast("Улучшение начато · "+b.Definition.displayName);
            Stock.Notify();message=b.Definition.displayName+": начато улучшение до ур. "+(b.Level+1);return true;
        }
        internal bool AdvanceUpgrade(PlacedBuilding b,float dt)
        {
            if(RaidActive||Economy.GameOver||!b||!b.IsUpgrading)return false;
            if(!b.AdvanceUpgrade(dt,cellSize,fallbackBuildingMaterial))return false;
            if(b.StorageCapacity>0&&Stock.AtDepot(b)==null)Stock.RegisterDepot(b,b.StorageCapacity,false);
            TownShell.Toast("Улучшение завершено · "+b.Definition.displayName+"  "+b.Level);SunvaleAudio.Play("rise");Stock.ResizeDepot(b,b.StorageCapacity+(b.Definition==townHall?townHallStorage:0));
            Seasons?.BuildingChanged(b);
            if(b.Definition.defenseKind!=DefenseKind.None)DefenseTopology.RefreshAround(this,b.Anchor);
            if(b.Definition.isRoad){NavigationRevision++;b.RoadMask=-1;RoadNetwork.RefreshAll(this);}
            Stock.Notify();return true;
        }
        public NatureCatalog natureCatalog;
        public NatureWorld Nature { get; private set; }
        public WorkerService Workers { get; private set; }
        public GuardService Guards { get; private set; }
        public RelicCollection Relics { get; private set; }
        readonly PlacedBuilding[,] buildingCells=new PlacedBuilding[Size,Size];
        // Roads have their own occupancy layer; a gate can coexist with a road.
        readonly PlacedBuilding[,] roadCells=new PlacedBuilding[Size,Size];
        public PlacedBuilding RoadAt(Vector2Int p)=>Inside(p)?roadCells[p.x,p.y]:null;
        public PlacedBuilding BuildingAt(Vector2Int p)=>Inside(p)?(buildingCells[p.x,p.y]?buildingCells[p.x,p.y]:roadCells[p.x,p.y]):null;
        public static bool CanShareRoadAndGate(BuildingDefinition a,BuildingDefinition b)
        {
            return a&&b&&a.footprint==Vector2Int.one&&b.footprint==Vector2Int.one&&
                ((a.isRoad&&b.defenseKind==DefenseKind.Gate)||(b.isRoad&&a.defenseKind==DefenseKind.Gate));
        }
        public static bool CanReplaceWall(BuildingDefinition definition,PlacedBuilding old)=>definition&&definition.defenseKind==DefenseKind.Tower&&old&&old.IsComplete&&old.Definition.defenseKind==DefenseKind.Wall;
        readonly int[,] entranceClaims=new int[Size,Size];
        public int NavigationRevision {get;private set;}
        GridNavigationCache navigation;
        internal GridNavigationCache Navigation=>navigation??(navigation=new GridNavigationCache(this));
        internal void NavigationChanged(){NavigationRevision++;}
        [Header("Mobile performance")]
        [SerializeField] bool mobileDetailShadows=false;
        internal bool DetailShadows=>!Application.isMobilePlatform||mobileDetailShadows;
        readonly List<int>[] groundIndices={new List<int>(ChunkSize*ChunkSize*6),new List<int>(ChunkSize*ChunkSize*6),new List<int>(ChunkSize*ChunkSize*6)};
        readonly List<Vector3> gridVertices=new List<Vector3>();
        readonly List<int> gridIndices=new List<int>();
        static void QuadIndices(List<int> t,int i){t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);}
        void ClearGroundIndices(){for(int i=0;i<groundIndices.Length;i++)groundIndices[i].Clear();}
        // Adjacent cells share vertices, including cells assigned to different visibility submeshes.
        static void GroundCellIndices(List<int> t,int x,int y)
        {
            int stride=ChunkSize+1,i=x*stride+y;
            t.Add(i);t.Add(i+1);t.Add(i+stride+1);t.Add(i);t.Add(i+stride+1);t.Add(i+stride);
        }
        static readonly Unity.Profiling.ProfilerMarker VisionMarker=new Unity.Profiling.ProfilerMarker("WildTown.UnitVision");
        static readonly Unity.Profiling.ProfilerMarker GroundMarker=new Unity.Profiling.ProfilerMarker("WildTown.GroundChunk");
        public bool EntranceReserved(Vector2Int cell,PlacedBuilding ignore=null)
        {
            if(!Inside(cell))return false;
            int count=entranceClaims[cell.x,cell.y];
            if(ignore&&BuildingEntrances.HasEntrance(ignore,cell))count--;
            return count>0;
        }
        void ChangeEntranceClaims(PlacedBuilding b,int delta)
        {
            if(!BuildingEntrances.RequiresEntrance(b.Definition))return;
            for(int i=0;i<(b.Definition.rearEntrance?2:1);i++)
                foreach(var c in BuildingEntrances.Row(b,i==1).allPositionsWithin)
                    if(Inside(c))entranceClaims[c.x,c.y]=Mathf.Max(0,entranceClaims[c.x,c.y]+delta);
        }
        public bool EntranceRowClear(BuildingDefinition d,Vector2Int anchor,int turns,bool back=false,PlacedBuilding ignore=null)
        {
            if(!BuildingEntrances.RequiresEntrance(d))return true;
            var row=BuildingEntrances.Row(d,anchor,turns,back);
            if(!FootprintOpen(row.position,row.size))return false;
            foreach(var cell in row.allPositionsWithin)
            {
                var b=buildingCells[cell.x,cell.y];if(b&&b!=ignore)return false;
                if(Nature?.At(cell)!=null)return false;
            }
            return true;
        }
        public bool EntrancesClear(BuildingDefinition d,Vector2Int anchor,int turns,PlacedBuilding ignore=null)=>EntranceRowClear(d,anchor,turns,false,ignore)&&(!d.rearEntrance||EntranceRowClear(d,anchor,turns,true,ignore));
        public static bool BlocksWalking(BuildingDefinition d)=>d&&!d.isRoad&&!d.isWolfPit;
        bool ActorOccupies(Vector2Int c)=>(Workers!=null&&Workers.OccupiesCell(c))||(Guards!=null&&Guards.Occupies(c))||(Raids!=null&&Raids.Occupies(c));
        bool CellAvailable(Vector2Int cell,BuildingDefinition definition,PlacedBuilding ignore=null)
        {
            if((!definition||!definition.isRoad)&&EntranceReserved(cell,ignore))return false;
            var building=buildingCells[cell.x,cell.y];var road=roadCells[cell.x,cell.y];
            if(building&&building!=ignore&&!CanShareRoadAndGate(definition,building.Definition)&&!(ignore==null&&CanReplaceWall(definition,building)))return false;
            if(road&&road!=ignore&&!CanShareRoadAndGate(definition,road.Definition))return false;
            var node=Nature?.At(cell);
            return node==null||definition&&definition.isIronMine&&node.Definition.kind==NatureKind.IronDeposit&&node.Remaining>0;
        }
        public bool IsUnlocked(Vector2Int p)=>Inside(p)&&unlocked[p.x,p.y];
        public bool FootprintInside(Vector2Int p,Vector2Int s)=>Inside(p)&&s.x>0&&s.y>0&&s.x<=Size-p.x&&s.y<=Size-p.y;
        public bool FootprintOpen(Vector2Int p,Vector2Int s)
        { if(!FootprintInside(p,s))return false; for(int x=0;x<s.x;x++)for(int y=0;y<s.y;y++)if(!unlocked[p.x+x,p.y+y])return false;return true; }
        public bool Walkable(Vector2Int p,bool scouting=false)
        {
            if(!Inside(p)||!scouting&&!IsUnlocked(p))return false;
            if(scouting&&Nature?.At(p)?.Definition.kind==NatureKind.BanditCamp)return false;
            var b=BuildingAt(p);return !b||!BlocksWalking(b.Definition)||(b.IsComplete&&b.Definition.defenseKind==DefenseKind.Gate);
        }
        // Shared navigation rules for current workers and future military units.
        public bool CanStep(Vector2Int from,Vector2Int to,bool scouting=false)
        {
            var d=to-from;int dx=Mathf.Abs(d.x),dy=Mathf.Abs(d.y);
            if(!Walkable(from,scouting)||!Walkable(to,scouting)||dx>1||dy>1||dx+dy==0)return false;
            if(dx+dy==1)return GateAllows(from,d)&&GateAllows(to,d);
            // No diagonal squeezing through corners or cutting across a gate axis.
            var x=from+new Vector2Int(d.x,0);var y=from+new Vector2Int(0,d.y);
            return Walkable(x,scouting)&&Walkable(y,scouting)&&!IsGate(from)&&!IsGate(to)&&!IsGate(x)&&!IsGate(y);
        }
        public bool IsGate(Vector2Int p){var b=BuildingAt(p);return b&&b.Definition.defenseKind==DefenseKind.Gate;}
        bool GateAllows(Vector2Int cell,Vector2Int direction)
        {
            var b=BuildingAt(cell);return !b||b.Definition.defenseKind==DefenseKind.None||(b.IsComplete&&DefenseTopology.AllowsPassage(b.Definition.defenseKind,b.QuarterTurns,direction));
        }
        public bool CanApproach(Vector2Int cell,Vector2Int anchor,Vector2Int size)
        {
            if(!Walkable(cell)||!GridRoute.Adjacent(cell,anchor,size)||IsGate(cell))return false;
            var nearest=new Vector2Int(Mathf.Clamp(cell.x,anchor.x,anchor.x+size.x-1),Mathf.Clamp(cell.y,anchor.y,anchor.y+size.y-1));
            var building=BuildingAt(anchor);
            if(building&&building.Anchor==anchor&&building.Footprint==size&&BuildingEntrances.RequiresEntrance(building.Definition))
                return BuildingEntrances.HasEntrance(building,cell)&&GateAllows(cell,nearest-cell);
            return GateAllows(cell,nearest-cell);
        }
        readonly List<PlacedBuilding> placed = new List<PlacedBuilding>();
        public IReadOnlyList<PlacedBuilding> PlacedBuildings => placed;
        public Material openMaterial, frontierMaterial, hiddenMaterial, fallbackBuildingMaterial;
        [Header("Seasonal visuals")]
        [SerializeField] bool seasonalVisuals = true;
        [SerializeField] bool seasonalRoofSnow = true;
        [SerializeField, Range(256,2048)] int seasonalGroundResolution = 1024;
        internal SeasonVisuals Seasons { get; private set; }
        [Header("Weather visuals")]
        [SerializeField] bool weatherVisuals = true;
        [SerializeField, Range(128,1400)] int weatherParticleBudget = 900;
        WeatherVisuals weatherEffects;
#if UNITY_EDITOR
        public void PreviewSeasonVisuals(SettlementSeason? season) { Seasons?.Preview(season); }
        public void PreviewWeatherVisuals(WeatherKind? kind) { weatherEffects?.Preview(kind); }
#endif
        readonly bool[,] unlocked = new bool[Size, Size];
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
        Transform buildings;
        Material gridMaterial;
        GameObject gridLines;
        public bool Ready { get; private set; }
        public Vector3 VillageCenter => Center(new Vector2Int(Start, Start), new Vector2Int(StartingSize, StartingSize));
        public Vector3 Center(Vector2Int p, Vector2Int s) => transform.position + new Vector3((p.x + s.x * .5f) * cellSize, 0, (p.y + s.y * .5f) * cellSize);
        public Vector2Int Cell(Vector3 p)
        {
            p -= transform.position;
            return new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
        }
        // Nearest footprint centre; works for odd and even building dimensions.
        public Vector2Int AnchorForCenter(Vector3 p, Vector2Int s)
        {
            p -= transform.position;
            return new Vector2Int(Mathf.FloorToInt(p.x / cellSize - s.x * .5f + .5f), Mathf.FloorToInt(p.z / cellSize - s.y * .5f + .5f));
        }
        public bool Inside(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < Size && p.y < Size;
        public PlacementResult CheckCells(Vector2Int p, Vector2Int s)=>CheckCellsFor(p,s,null);
        PlacementResult CheckCellsFor(Vector2Int p,Vector2Int s,BuildingDefinition definition)
        {
            if (!Ready) return PlacementResult.NotReady;
            if (s.x < 1 || s.y < 1 || !Inside(p) || s.x > Size - p.x || s.y > Size - p.y) return PlacementResult.OutsideWorld;
            for (int x = 0; x < s.x; x++) for (int y = 0; y < s.y; y++)
                if (!unlocked[p.x + x, p.y + y]) return PlacementResult.Locked;
            for (int x = 0; x < s.x; x++) for (int y = 0; y < s.y; y++)
            {
                var c=p+new Vector2Int(x,y);
                if(definition&&!definition.isRoad&&EntranceReserved(c))return PlacementResult.EntranceBlocked;
                if(!CellAvailable(c,definition))return PlacementResult.Occupied;
            }
            return PlacementResult.Success;
        }
        public bool CanPlace(Vector2Int p, Vector2Int s) => CheckCells(p,s) == PlacementResult.Success;
        public PlacementResult CheckPlacement(BuildingDefinition d, Vector2Int p, int turns = 0)
        {
            if(Economy!=null&&Economy.GameOver)return PlacementResult.NotReady;
            if (!BuildingCatalog.IsValid(d) || !d.showInCatalog || d == townHall) return PlacementResult.InvalidDefinition;
            if(!StarterAvailable(d))return PlacementResult.StartupLocked;
            if(TownHallLevel<d.requiredTownHallLevel)return PlacementResult.HallLocked;
            if(!CanAddBuilding(d))return PlacementResult.BuildingLimit;
            if(d.isIronMine&&Inside(p)&&(Nature?.At(p)==null||Nature.At(p).Definition.kind!=NatureKind.IronDeposit||Nature.At(p).Remaining<=0))return PlacementResult.NeedsIronDeposit;
            var result = CheckCellsFor(p, d.RotatedFootprint(turns),d);
            if (result != PlacementResult.Success) return result;
            if(!EntrancesClear(d,p,turns))return PlacementResult.EntranceBlocked;
            var footprint=d.RotatedFootprint(turns);
            if(BlocksWalking(d))for(int x=0;x<footprint.x;x++)for(int y=0;y<footprint.y;y++)if(ActorOccupies(p+new Vector2Int(x,y)))return PlacementResult.Occupied;
            return d.CanStartConstruction(Stock) ? PlacementResult.Success : PlacementResult.InsufficientResources;
        }
        public bool Place(BuildingDefinition d, Vector2Int p, int turns = 0) => TryPlace(d,p,turns) == PlacementResult.Success;
        public PlacementResult TryPlace(BuildingDefinition d, Vector2Int p, int turns = 0) => Commit(d,p,turns,false);
        PlacementResult Commit(BuildingDefinition d, Vector2Int p, int turns, bool initial)
        {
            if (!BuildingCatalog.IsValid(d)) return PlacementResult.InvalidDefinition;
            turns = d.NormalizeRotation(turns);
            var size = d.RotatedFootprint(turns);
            var result = initial ? CheckCells(p,size) : CheckPlacement(d,p,turns);
            if (result != PlacementResult.Success) return result;
            if(initial&&!EntrancesClear(d,p,turns))return PlacementResult.EntranceBlocked;
            var instance = BuildingModelFactory.Create(d, Center(p,size), cellSize, buildings, fallbackBuildingMaterial, false, false);
            if (!instance) return PlacementResult.ModelFailed;
            instance.transform.rotation = Quaternion.Euler(0, turns * 90f, 0);
            var entry = instance.AddComponent<PlacedBuilding>(); entry.Initialize(d,p,turns);
            Dictionary<string,int> costs=null;
            if (!initial)
            {
                if(!d.TryGetCosts(out costs)||!d.TryGetInitialCosts(out var payment)||!Stock.Spend(payment,false)){Destroy(instance);return PlacementResult.InsufficientResources;}
                entry.RecordPayment(payment);
                var old=BuildingAt(p);
                if(CanReplaceWall(d,old))
                {
                    var refund=old.Refund();
                    if(!Stock.CreditRefund(refund)){Stock.CreditRefund(payment);Destroy(instance);return PlacementResult.InsufficientResources;}
                    RemoveBuilding(old);
                }
            }
            if(d.isIronMine){var deposit=Nature.At(p);entry.IronProduction.SetReserve(deposit.Remaining);Nature.Remove(deposit);}
            SetBuildingCells(entry,true);
            placed.Add(entry);
            entry.BeginConstruction(initial?0:d.constructionSeconds,cellSize,fallbackBuildingMaterial,costs);
            instance.SetActive(true);
            if(entry.IsComplete) ActivateCompleted(entry); else constructionSites.Add(entry);
            if(d.defenseKind!=DefenseKind.None){DefenseTopology.RefreshAround(this,p);if(d.defenseKind==DefenseKind.Gate)RoadNetwork.RefreshAll(this);}
            if (!initial)
            {
                if(lostBuildings.RemoveAll(n=>n.id==d.id&&n.anchor==p)>0)LostRevision++;
                SunvaleAudio.Play("build");Wallet.NotifyChanged();BuildingPlaced?.Invoke(entry);
            }
            return PlacementResult.Success;
        }
        void ActivateCompleted(PlacedBuilding entry)
        {
            NavigationRevision++;
            Economy?.Register(entry); Workers?.Register(entry);
            BuildingEntrances.RefreshMarker(entry,this);RoadNetwork.RefreshAll(this);
            if(entry.Definition.defenseKind!=DefenseKind.None)DefenseTopology.RefreshAround(this,entry.Anchor);
            DefenseTopology.SetGateClosed(entry,RaidActive);entry.RefreshTrap();CheckStartupCompletion();Seasons?.BuildingChanged(entry);
        }
        void TickConstruction()
        {
            for(int i=constructionSites.Count-1;i>=0;i--)
            {
                var b=constructionSites[i];
                if(!b){constructionSites.RemoveAt(i);continue;}
                if(!b.ConsumeConstructionWork())continue;
                constructionSites.RemoveAt(i);Workers?.CancelSite(b);ActivateCompleted(b);SunvaleAudio.Play("rise",.32f);Wallet.NotifyChanged();BuildingCompleted?.Invoke(b);
            }
        }
        public PlacementResult CheckMove(PlacedBuilding b,Vector2Int p)=>b?CheckMove(b,p,b.QuarterTurns):PlacementResult.InvalidDefinition;
        public PlacementResult CheckMove(PlacedBuilding b,Vector2Int p,int turns)
        {
            if(Economy!=null&&Economy.GameOver)return PlacementResult.NotReady;
            if(!b||!placed.Contains(b)||!b.IsComplete||b.IsUpgrading||b.Definition.isIronMine)return PlacementResult.InvalidDefinition;
            turns=b.Definition.NormalizeRotation(turns);
            if(b.Anchor==p&&b.QuarterTurns==turns)return PlacementResult.Success;
            if(RaidActive)return PlacementResult.Occupied;
            var s=b.Definition.RotatedFootprint(turns);if(!FootprintInside(p,s))return PlacementResult.OutsideWorld;
            if(!FootprintOpen(p,s))return PlacementResult.Locked;
            for(int x=0;x<s.x;x++)for(int y=0;y<s.y;y++)
            {
                var c=p+new Vector2Int(x,y);
                if(!b.Definition.isRoad&&EntranceReserved(c,b))return PlacementResult.EntranceBlocked;
                if(!CellAvailable(c,b.Definition,b)||(BlocksWalking(b.Definition)&&ActorOccupies(c)))return PlacementResult.Occupied;
            }
            if(!EntrancesClear(b.Definition,p,turns,b))return PlacementResult.EntranceBlocked;
            return PlacementResult.Success;
        }
        void SetBuildingCells(PlacedBuilding b, bool occupy)
        {
            ChangeEntranceClaims(b,occupy?1:-1);NavigationRevision++;
            var cells=b.Definition.isRoad?roadCells:buildingCells;
            var s=b.Footprint;for(int x=0;x<s.x;x++)for(int y=0;y<s.y;y++)
            {
                int a=b.Anchor.x+x,c=b.Anchor.y+y;
                if(occupy)cells[a,c]=b;else if(cells[a,c]==b)cells[a,c]=null;
            }
        }
        public PlacementResult TryMove(PlacedBuilding b,Vector2Int p)=>b?TryMove(b,p,b.QuarterTurns):PlacementResult.InvalidDefinition;
        public PlacementResult TryMove(PlacedBuilding b,Vector2Int p,int turns)
        {
            var result=CheckMove(b,p,turns);if(result!=PlacementResult.Success)return result;
            turns=b.Definition.NormalizeRotation(turns);
            if(b.Anchor==p&&b.QuarterTurns==turns)return PlacementResult.Success;
            var old=b.Anchor;SetBuildingCells(b,false);b.Relocate(p,turns);
            b.transform.SetPositionAndRotation(Center(p,b.Footprint),Quaternion.Euler(0,turns*90f,0));SetBuildingCells(b,true);
            b.RoadMask=-1;
            Workers?.BuildingMoved(b);Guards?.BuildingMoved(b);BuildingEntrances.RefreshMarker(b,this);RoadNetwork.RefreshAll(this);
            if(b.Definition.defenseKind!=DefenseKind.None){DefenseTopology.RefreshAround(this,old);DefenseTopology.RefreshAround(this,p);}
            return PlacementResult.Success;
        }
        public string DemolitionBlock(PlacedBuilding b)
        {
            if(!b||!placed.Contains(b))return "Здание не найдено";
            if(b.Definition==townHall)return "Ратушу нельзя снести";
            if(RaidActive)return "Снос недоступен во время рейда";
            if(b.Roster!=null&&b.Roster.Count>0)return "Казарма занята воинами";
            if(b.Roster!=null&&(b.Roster.Recruitment.Active||b.Roster.Recruitment.PendingResources.Count>0||b.Roster.Recruitment.PendingCardCount>0))return "Сначала завершите найм и заберите награды";
            if(b.GriffinProduction!=null&&b.GriffinProduction.Ready>0)return "Сначала заберите готовые грифоны";
            if(Guards!=null&&Guards.Count(b)>0)return "Сначала верните гарнизон в казармы";
            // Starter buildings may be removed; the catalogue will offer replacements.
            if(!StartupComplete&&IsStarter(b.Definition))return null;
            if(b.IsComplete&&Workers!=null)
            {
                if(Workers.HasBusyStaff(b))return "Дождитесь завершения заданий и доставки груза (приостановите работу здания)";
                if(b.HousingCapacity>0&&!Economy.CanRemoveHousing(b))return "Недостаточно свободных мест для переселения жителей";
                if(Workers.HasPatients(b))return "Дождитесь окончания лечения";
                if(b.Definition.workerRole==WorkerRole.Builder&&CountBuildings(b.Definition)==1&&Workers.HasOtherAssigned(b))return "Сначала освободите работников других зданий";
            }
            return null;
        }
        public Dictionary<string,int> DemolitionRefund(PlacedBuilding b)
        {
            var refund=b.Refund(!StartupComplete&&IsStarter(b.Definition));
            if(b.GriffinProduction!=null&&b.GriffinProduction.BufferedPowder>0)
            {
                refund.TryGetValue(ResourceStock.GriffinPowder,out int previous);
                refund[ResourceStock.GriffinPowder]=previous+b.GriffinProduction.BufferedPowder;
            }
            if(b.IronProduction!=null&&b.IronProduction.Buffer>0){refund.TryGetValue(ResourceStock.IronOre,out int oldOre);refund[ResourceStock.IronOre]=oldOre+b.IronProduction.Buffer;}
            return refund;
        }
        public bool TryDemolish(PlacedBuilding b,out string message)
        {
            if(Economy!=null&&Economy.GameOver){message="Игра завершена";return false;}
            message=DemolitionBlock(b);if(message!=null)return false;
            var refund=DemolitionRefund(b);if(!Stock.CreditRefund(refund)){message="Невозможно вернуть ресурсы";return false;}
            RemoveBuilding(b);
            Wallet.NotifyChanged();message="Здание снесено. Возвращено: "+PlacedBuilding.RefundLabel(refund);return true;
        }
        public void DamageBuilding(PlacedBuilding b,float amount)
        {
            if(!b||!placed.Contains(b)||Economy.GameOver||amount<=0)return;
            if(!b.TakeDamage(amount*Economy.Research.BuildingDamageMultiplier(b.Definition.defenseKind))){b.RefreshTrap();return;}
            if(b.Definition==townHall){Economy.Lose("Ратуша разрушена");return;}
            var lost=new LostBuilding{id=b.Definition.id,anchor=b.Anchor,turns=b.QuarterTurns,level=b.Level};
            Bandits?.BuildingDestroyed(b);RemoveBuilding(b);
            lostBuildings.RemoveAll(n=>n.id==lost.id&&n.anchor==lost.anchor);lostBuildings.Add(lost);LostRevision++;Stock.Notify();
        }
        void RemoveBuilding(PlacedBuilding b)
        {
            var old=b.Anchor;bool defense=b.Definition.defenseKind!=DefenseKind.None;
            Seasons?.ForgetBuilding(b);
            Raids?.BuildingRemoved(b);Workers?.CancelSite(b);constructionSites.Remove(b);SetBuildingCells(b,false);Guards?.Remove(b);placed.Remove(b);if(b.IsComplete){Workers?.Unregister(b);Economy.Unregister(b);}
            if(b.Definition.isIronMine&&b.IronProduction.Reserve>0)Nature?.ReturnIronDeposit(old,b.IronProduction.Reserve);
            b.gameObject.SetActive(false);Destroy(b.gameObject);
            if(defense)DefenseTopology.RefreshAround(this,old);RoadNetwork.RefreshAll(this);
        }
        public bool TryGroundPoint(Camera camera, Vector2 screen, out Vector3 point)
        {
            var ray = camera.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, transform.position);
            if (plane.Raycast(ray, out float d)) { point = ray.GetPoint(d); return true; }
            point = default; return false;
        }
        public Vector3 ClampFocus(Vector3 focus, float extraCells)
        {
            var origin = transform.position;
            // Once scouting is unlocked, the camera can inspect the whole fog-covered world.
            if(StartupComplete||TownHallLevel>=2)return new Vector3(Mathf.Clamp(focus.x,origin.x,origin.x+Size*cellSize),origin.y,Mathf.Clamp(focus.z,origin.z,origin.z+Size*cellSize));
            return new Vector3(
                Mathf.Clamp(focus.x, origin.x+Mathf.Max(0,minX-FrontierWidth-extraCells)*cellSize, origin.x+Mathf.Min(Size,maxX+FrontierWidth+extraCells)*cellSize),
                origin.y,
                Mathf.Clamp(focus.z, origin.z+Mathf.Max(0,minY-FrontierWidth-extraCells)*cellSize, origin.z+Mathf.Min(Size,maxY+FrontierWidth+extraCells)*cellSize));
        }
        public void ShowGrid(bool show) { if (gridLines) gridLines.SetActive(show); }
        internal bool RestoringSave {get;private set;}
        float autosaveElapsed;bool wasRaiding;
        BuildingDefinition Resolve(BuildingCatalog catalog,string id)
        {if(townHall&&townHall.id==id)return townHall;if(catalog)foreach(var d in catalog.Definitions)if(d&&d.id==id)return d;return null;}
        internal SettlementSnapshot CaptureSnapshot()
        {
            var s=new SettlementSnapshot{globalMapSchema=GlobalWorld.GenerationVersion,globalMapSeed=currentGlobalMapSeed,ironSchema=1,stoneSchema=1,banditSchema=1,startup=StartupComplete,plots=Territory.PurchasedCount,wave=Raids.Wave};Stock.Capture(s);Quests.Capture(s);s.lostBuildings.AddRange(lostBuildings);
            for(int x=0;x<Size;x++)for(int y=0;y<Size;y++){if(unlocked[x,y])s.land.Add(x*Size+y);if(explored[x,y])s.explored.Add(x*Size+y);}
            foreach(var b in placed){var data=b.Capture(s);Stock.CaptureDepot(b,data);s.buildings.Add(data);}Economy.Capture(s,placed);s.vale=Valley?.Save();if(Expeditions!=null&&Expeditions.Parties.Count>0)Expeditions.Capture(s);Workers?.Capture(s,placed);Guards.Capture(s,placed);Nature?.Capture(s);Bandits?.Capture(s);Loot?.Capture(s);Merchant?.Capture(s);foreach(var relic in Relics.Items)s.relics.Add(relic.id);return s;
        }
        internal void ValidateSnapshot(SettlementSnapshot s,BuildingCatalog catalog)
        {
            if(s==null||s.version!=1||s.buildings==null||s.land==null||s.land.Count==0||s.land.Count>Size*Size||s.buildings.Count>Size*Size*2)throw new System.Exception("Invalid version or map");
            if(s.globalMapSchema<0||s.globalMapSchema>GlobalWorld.GenerationVersion)throw new System.Exception("Unknown global map generation");
            if(!CityCouncil.Valid(s))throw new System.Exception("Invalid city contacts");
            if(!GlobalWars.ValidSnapshot(s))throw new System.Exception("Invalid global wars");
            if(!GlobalTrade.ValidSnapshot(s))throw new System.Exception("Invalid global diplomacy");
            if(!GlobalExpeditions.ValidSnapshot(s))throw new System.Exception("Invalid global expeditions");
            if(!GlobalSettlements.ValidSnapshot(s))throw new System.Exception("Invalid global settlements");
            if(!QuestProgress.ValidSnapshot(s))throw new System.Exception("Invalid quest progress");
            if(s.explored!=null){if(s.explored.Count>Size*Size)throw new System.Exception("Invalid exploration");foreach(int i in s.explored)if(i<0||i>=Size*Size)throw new System.Exception("Invalid explored cell");}
            var land=new HashSet<int>(s.land);if(!Valley.Valid(s.vale,land))throw new System.Exception("Invalid valley state");foreach(int i in land)if(i<0||i>=Size*Size)throw new System.Exception("Invalid land");
            if(SettlementSnapshot.Parse(s.food)<0||SettlementSnapshot.Parse(s.demand)<0||SettlementSnapshot.Parse(s.shortage)<0)throw new System.Exception("Invalid food");
            if(!ResearchService.ValidSnapshot(s))throw new System.Exception("Invalid research state");
            if(!LeisureService.ValidSnapshot(s))throw new System.Exception("Invalid leisure service");
            if(!HousingComfort.ValidSnapshot(s))throw new System.Exception("Invalid housing heat");
            if(!DietQuality.ValidSnapshot(s))throw new System.Exception("Invalid diet composition");
            if(!ResidentSupply.ValidSnapshot(s))throw new System.Exception("Invalid resident supply");
            if(!WarLoot.ValidSnapshot(s))throw new System.Exception("Invalid war loot");
            if(s.waterMinutes<0||s.waterMinutes>WaterSupply.GraceMinutes+1||s.waterDemand<0||s.waterShortage<0||s.waterShortage>s.waterDemand||s.waterProduction<0)throw new System.Exception("Invalid water supply");
            if(!RationPolicy.Valid((RationLevel)s.rations)||!RationPolicy.Valid((RationLevel)s.lastRequested)||!RationPolicy.Valid((RationLevel)s.lastServed)||!TaxPolicy.Valid((TaxLevel)s.taxes)||s.cycle<0||s.mainCycles<0||s.wave<0)throw new System.Exception("Invalid economy");
            var stock=SettlementSnapshot.Dictionary(s.stock);foreach(var p in stock)if(p.Key!=ResourceStock.Gold&&p.Value<0)throw new System.Exception("Negative stock");
            if(s.storageSchema<0||s.storageSchema>1||s.banditSchema<0||s.banditSchema>1)throw new System.Exception("Invalid storage / bandit schema");
            var localTotals=new Dictionary<string,long>();decimal localFood=0;
            if(s.storageSchema==1)foreach(var b in s.buildings)
            {
                foreach(var p in SettlementSnapshot.Dictionary(b.depotStock))
                {if(string.IsNullOrEmpty(p.Key)||p.Value<0||p.Key==ResourceStock.Gold||p.Key==ResourceStock.Griffin||p.Key==ResourceStock.Food)throw new System.Exception("Invalid local stock");localTotals.TryGetValue(p.Key,out long n);localTotals[p.Key]=n+p.Value;}
                decimal f=SettlementSnapshot.Parse(b.depotFood??"0");if(f<0)throw new System.Exception("Negative local food");localFood+=f;
            }
            foreach(var p in localTotals)if(!stock.TryGetValue(p.Key,out int total)||p.Value>total)throw new System.Exception("Local stock exceeds settlement total");
            if(localFood>SettlementSnapshot.Parse(s.food))throw new System.Exception("Local food exceeds settlement total");
            var occupied=new Dictionary<Vector2Int,BuildingDefinition>();var roads=new HashSet<Vector2Int>();int halls=0;
            foreach(var b in s.buildings)
            {
                var d=Resolve(catalog,b.id);if(!BuildingCatalog.IsValid(d)||b.health<=0||float.IsNaN(b.health)||b.remaining<0||!b.complete&&(!b.hasMaterials||b.materials==null)||b.hasRepair&&b.repair==null)throw new System.Exception("Invalid building "+b.id);
                if(!d.ValidLevel(b.level==0?d.BaseLevel:b.level)||!b.complete&&b.level!=0&&b.level!=d.BaseLevel)throw new System.Exception("Invalid building level "+b.id);
                if(b.hasUpgrade)
                {
                    var u=d.UpgradeFor((b.level==0?d.BaseLevel:b.level)+1);
                    if(!b.complete||b.hasRepair||b.upgrade==null||u==null||b.upgradeDuration<=0||float.IsNaN(b.upgradeDuration)||float.IsInfinity(b.upgradeDuration)||b.upgradeRemaining<0||b.upgradeRemaining>b.upgradeDuration||float.IsNaN(b.upgradeRemaining))throw new System.Exception("Invalid upgrade "+b.id);
                    var req=SettlementSnapshot.Dictionary(b.upgrade.required);var del=SettlementSnapshot.Dictionary(b.upgrade.delivered);
                    var costs=u.Costs();costs.Remove(ResourceStock.Gold);foreach(var key in new[]{ResourceStock.Wood,ResourceStock.Stone})if(costs[key]==0)costs.Remove(key);
                    if(req.Count!=costs.Count)throw new System.Exception("Invalid upgrade requirements");
                    foreach(var pair in costs)if(!req.TryGetValue(pair.Key,out int amount)||amount!=pair.Value)throw new System.Exception("Invalid upgrade requirements");
                    foreach(var pair in del)if(pair.Value<0||!req.TryGetValue(pair.Key,out int requiredAmount)||pair.Value>requiredAmount)throw new System.Exception("Invalid upgrade delivery");
                }
                if(b.oreReserve<0||b.oreBuffer<0||b.oreBuffer>(d.isIronMine?IronProduction.BufferAt(d,b.level==0?d.BaseLevel:b.level):d.isIronSmelter?IronProduction.OreCost:0)||b.oreReserve>0&&!d.isIronMine||float.IsNaN(b.ironWork)||float.IsInfinity(b.ironWork)||b.ironWork<0||b.ironWork>(d.isIronMine?60:20))throw new System.Exception("Invalid iron production");
                if(d==townHall){halls++;if(!b.complete)throw new System.Exception("Invalid hall");}
                var size=d.RotatedFootprint(b.turns);if(!FootprintInside(b.anchor,size))throw new System.Exception("Outside map");
                for(int x=0;x<size.x;x++)for(int y=0;y<size.y;y++){var p=b.anchor+new Vector2Int(x,y);if(!land.Contains(p.x*Size+p.y))throw new System.Exception("Locked building");if(d.isRoad){if(!roads.Add(p)||occupied.TryGetValue(p,out var other)&&!CanShareRoadAndGate(d,other))throw new System.Exception("Road overlap");}else{if(occupied.ContainsKey(p)||roads.Contains(p)&&d.defenseKind!=DefenseKind.Gate)throw new System.Exception("Building overlap");occupied.Add(p,d);}}
                SettlementSnapshot.Dictionary(b.paid);foreach(var ledger in new[]{b.hasMaterials?b.materials:null,b.hasRepair?b.repair:null})if(ledger!=null){SettlementSnapshot.Dictionary(ledger.required);SettlementSnapshot.Dictionary(ledger.delivered);}
                if(b.roster.Count>d.BarracksAt(b.level)||b.kind<0||b.kind>=BarracksRoster.KindCount)throw new System.Exception("Invalid roster");foreach(var u in b.roster)if(u.kind<0||u.kind>=BarracksRoster.KindCount||u.health<=0||float.IsNaN(u.health)||float.IsInfinity(u.health)||u.level<0||u.level>BarracksRoster.Warrior.MaxLevel||u.experience<0||u.experience>BarracksRoster.Warrior.MaxExperience)throw new System.Exception("Invalid warrior");
                if(b.pendingCards!=null&&b.pendingCards.Length!=0&&((b.pendingCards.Length!=4&&b.pendingCards.Length!=BarracksRoster.KindCount)||System.Array.Exists(b.pendingCards,n=>n<0||n>0&&d.barracksCapacity<=0)))throw new System.Exception("Invalid pending cards");
                if(b.round&&(b.symbols==null||b.symbols.Length!=RecruitmentGame.Columns))throw new System.Exception("Invalid round");if(b.symbols!=null)foreach(int v in b.symbols)if(v<0||v>=RecruitmentGame.SymbolCount)throw new System.Exception("Invalid symbol");SettlementSnapshot.Dictionary(b.prizes);
            }
            if(halls!=1)throw new System.Exception("Missing hall");
            if(s.lostBuildings!=null)foreach(var n in s.lostBuildings)
            {
                var d=n==null?null:Resolve(catalog,n.id);
                if(!d||d==townHall||!d.ValidLevel(n.level)||!FootprintInside(n.anchor,d.RotatedFootprint(n.turns)))throw new System.Exception("Invalid lost building");
            }
            bool Valid(int index)=>index>=0&&index<s.buildings.Count;
            foreach(var d in s.residents)if(!Valid(d.dwelling)||!s.buildings[d.dwelling].complete||d.clinic!=-1&&(!Valid(d.clinic)||!s.buildings[d.clinic].complete))throw new System.Exception("Invalid resident reference");
            foreach(var d in s.workers)if(!Valid(d.building)||d.resident < -1||d.resident>=s.residents.Count||d.cargo<0||d.cargo>0&&string.IsNullOrEmpty(d.resource))throw new System.Exception("Invalid worker reference");
            var wallSlots=new HashSet<int>();
            foreach(var d in s.guards)
            {
                if(!Valid(d.source)||!Valid(d.post)||d.unit<0||d.unit>=s.buildings[d.source].roster.Count||d.clinic!=-1&&!Valid(d.clinic))throw new System.Exception("Invalid guard reference");
                var post=Resolve(catalog,s.buildings[d.post].id);
                if(post.defenseKind==DefenseKind.Wall&&(!s.buildings[d.post].complete||s.buildings[d.post].level<3||!WarriorCombat.Ranged((WarriorKind)s.buildings[d.source].roster[d.unit].kind)||!wallSlots.Add(d.post)))throw new System.Exception("Invalid wall garrison");
                if(d.fieldOrder<0||d.fieldOrder>4||d.fieldOrder!=0&&(d.source!=d.post||!Inside(d.orderCenter)||!Inside(d.orderStation)))throw new System.Exception("Invalid field order");
                if(d.evacuationPending&&(!FootprintInside(d.evacuationAnchor,d.evacuationSize)||d.evacuationSize.x>10||d.evacuationSize.y>10))throw new System.Exception("Invalid evacuation area");
            }
            foreach(var d in s.zones)if(!Valid(d.building))throw new System.Exception("Invalid zone reference");
            if(natureCatalog)foreach(var n in s.nature){var def=System.Array.Find(natureCatalog.definitions,d=>d&&d.id==n.id);if(!def)throw new System.Exception("Unknown nature definition");if(def.kind==NatureKind.BanditCamp&&(n.initial<1||n.initial>3||n.pile||n.remaining!=n.initial))throw new System.Exception("Invalid bandit camp");}
        }
        void RestoreSnapshot(SettlementSnapshot s,BuildingCatalog catalog)
        {
            StartupComplete=s.startup;Territory.Restore(s.plots);if(s.lostBuildings!=null)lostBuildings.AddRange(s.lostBuildings);LostRevision++;
            foreach(var d in s.buildings)
            {
                var def=Resolve(catalog,d.id);var instance=BuildingModelFactory.Create(def,Center(d.anchor,def.RotatedFootprint(d.turns)),cellSize,buildings,fallbackBuildingMaterial,false,false);
                if(!instance)throw new System.Exception("Could not instantiate "+d.id);
                instance.transform.rotation=Quaternion.Euler(0,d.turns*90f,0);var b=instance.AddComponent<PlacedBuilding>();b.Initialize(def,d.anchor,d.turns);b.Restore(d,cellSize,fallbackBuildingMaterial);SetBuildingCells(b,true);placed.Add(b);instance.SetActive(true);
                if(b.IsComplete){Economy.Register(b);BuildingEntrances.RefreshMarker(b,this);}else constructionSites.Add(b);
            }
            Stock.Restore(s,placed);Economy.Restore(s,placed);
            if(natureCatalog){Nature=new NatureWorld(this,natureCatalog);Nature.Restore(s);if(s.ironSchema==0)Nature.GenerateIronDeposits();if(s.banditSchema==0)Nature.GenerateBanditCamps();else if(s.banditPatrolSchema==0)Nature.RelocateLegacyStartingCamps();foreach(var id in s.relics)foreach(var relic in natureCatalog.relics)if(relic&&relic.id==id)Relics.Discover(relic);Workers=new WorkerService(this,natureCatalog);foreach(var b in placed)if(b.IsComplete)Workers.Register(b);Workers.Restore(s,placed);}
            Guards.Restore(s,placed);Raids.Restore(s.wave);foreach(var b in placed)if(b.Definition.defenseKind!=DefenseKind.None)DefenseTopology.RefreshAround(this,b.Anchor);RoadNetwork.RefreshAll(this);
        }
        void Awake()
        {
            cellSize = Mathf.Max(.1f, cellSize);
            Stock = new ResourceStock(); Stock.Capacity=Mathf.Max(0,townHallStorage); Wallet = new GoldWallet(Stock,startingGold); Stock.Credit(ResourceStock.Griffin,Mathf.Max(0,startingGriffins)); Stock.Credit(ResourceStock.Food,Mathf.Min(startingFood,Stock.Capacity)); Stock.Credit(ResourceStock.Wood,Mathf.Min(Mathf.Max(0,startingWood),Stock.Free)); Stock.Credit(ResourceStock.Stone,Mathf.Min(Mathf.Max(0,startingStone),Stock.Free)); Relics=new RelicCollection(); Economy=new SettlementEconomy(this);
            var panel=FindFirstObjectByType<BuildPanel>(FindObjectsInactive.Include);var catalog=panel?panel.catalog:null;
            var saved=SettlementSave.Read(this,catalog);RestoringSave=saved!=null;
            bool fresh=SettlementSave.TakeFreshSeed(out int freshSeed);
            currentGlobalMapSeed=fresh?freshSeed:saved!=null&&saved.globalMapSchema==GlobalWorld.GenerationVersion?saved.globalMapSeed:globalMapSeed;
            if(saved==null){for(int x=Start;x<Start+StartingSize;x++)for(int y=Start;y<Start+StartingSize;y++)unlocked[x,y]=true;}
            else
            {
                // Complete all partially owned legacy blocks for free; retain every existing building coordinate.
                foreach(int i in saved.land)
                {
                    var a=TerritoryService.AlignedAnchor(new Vector2Int(i/Size,i%Size));
                    for(int dx=0;dx<PlotSize;dx++)for(int dy=0;dy<PlotSize;dy++)unlocked[a.x+dx,a.y+dy]=true;
                }
                minX=minY=Size;maxX=maxY=0;
                for(int x=0;x<Size;x++)for(int y=0;y<Size;y++)if(unlocked[x,y]){minX=Mathf.Min(minX,x);minY=Mathf.Min(minY,y);maxX=Mathf.Max(maxX,x+1);maxY=Mathf.Max(maxY,y+1);}
            }
            buildings=new GameObject("Buildings_Runtime").transform;buildings.SetParent(transform,false);
            if(saved?.explored!=null)foreach(int i in saved.explored)explored[i/Size,i%Size]=true;
            Territory=new TerritoryService(this);Seasons=new SeasonVisuals(this,seasonalVisuals,seasonalRoofSnow,seasonalGroundResolution);BuildGround();BuildGridLines();Ready=true;
            Guards=new GuardService(this);Raids=new RaidService(this);
            if(saved!=null)RestoreSnapshot(saved,catalog);
            else
            {
                if(townHall&&Commit(townHall,new Vector2Int(Start+(StartingSize-townHall.footprint.x)/2,Start+(StartingSize-townHall.footprint.y)/2),0,true)!=PlacementResult.Success)Debug.LogError("CityBuilder: cannot place Town Hall.",this);
                if(natureCatalog){Nature=new NatureWorld(this,natureCatalog);Nature.Generate();Workers=new WorkerService(this,natureCatalog);foreach(var building in placed)Workers.Register(building);}
                else Debug.LogError("CityBuilder: Nature Catalog not assigned.",this);
            }
            Loot=new WarLoot(this);Loot.Restore(saved);
            if(saved?.globalExpeditions?.Count>0){
                Expeditions=new GlobalExpeditions(this);Expeditions.Restore(saved);Expeditions.Homecoming();
            }
            Bandits=new BanditWorld(this);Bandits.Restore(saved);
            RestoringSave=false;
            Merchant=new MerchantService(this);if(saved!=null)Merchant.Restore(saved);
            Quests=new QuestProgress(Stock,id=>HasStarter(id,true),Economy.Research.MeetsGoal);if(saved!=null)Quests.Restore(saved);
            Valley=new Valley(this,catalog,saved?.vale);
            if(saved!=null)Nature?.EnsureRuins(Relics.Items.Count);
            gameObject.AddComponent<TownShell>().Init(this,saved!=null,fresh);
            gameObject.AddComponent<MeadowLife>();
            BankruptcyOverlay.Ensure(this);
            var healthHud=gameObject.AddComponent<CombatHealthHUD>();healthHud.Initialize(this);
            gameObject.AddComponent<GriffinCollectHUD>().Initialize(this);
            if(!GetComponent<SunvaleAudio>())gameObject.AddComponent<SunvaleAudio>();
            if(weatherVisuals){weatherEffects=new WeatherVisuals(this,weatherParticleBudget);gameObject.AddComponent<WeatherFollow>().Grid=this;}
            if(fresh&&!SettlementSave.Write(this,out string freshMessage))Debug.LogWarning(freshMessage);
        }
        // Derived visual transitions also finish their bounded work queues while the economic clock is frozen.
        void LateUpdate()
        {
            if(!Ready||Economy==null)return;
            Seasons?.Tick(Economy.Calendar);
        }
        internal void RenderWeather()
        {
            if(Ready&&Economy!=null)weatherEffects?.Tick(Economy.Weather.Kind,Time.deltaTime);
        }
        void OnDisable(){weatherEffects?.Suspend();}
        bool gateRaidState;
        void Update()
        {
            if(!Ready||Economy==null||Economy.GameOver||IsPaused)return;
            float dt=Time.deltaTime;
            if(!RaidActive){Nature?.Tick(dt);Economy.Tick(dt);}
            if(RaidActive)wasRaiding=true;
            if(Economy.GameOver)return;
            Workers?.Tick(dt);
            if(!RaidActive)
            {
                TickConstruction();
                foreach(var b in placed)if(b&&b.IsComplete&&b.GriffinProduction!=null&&b.Definition.powderPerWorkerCycle>0)
                    b.GriffinProduction.Tick(Stock,Workers?.ActiveStaff(b)??0,dt);
            }
            Valley?.Tick(dt);if(IsPaused||Economy.GameOver)return;Bandits?.Tick(dt);Raids?.Tick(dt);if(!Economy.GameOver)Guards?.Tick(dt);RefreshUnitVision();Merchant?.Tick();
            if(gateRaidState!=RaidActive){gateRaidState=RaidActive;foreach(var b in placed)DefenseTopology.SetGateClosed(b,gateRaidState);}
            if(RaidActive&&!Economy.GameOver)Loot?.Tick(dt);
            if(!RaidActive&&!Economy.GameOver)
            {
                int reward=Loot!=null?Loot.FinishMajor():0;
                if(wasRaiding){Loot?.FlushPeace();Quests.RecordVictory();GetComponent<CombatHealthHUD>()?.ShowVictoryNotice(reward);}
                else Loot?.Tick(dt);
                bool questAdvanced=Quests.Tick();
                autosaveElapsed+=dt;if(wasRaiding||questAdvanced||autosaveElapsed>=60){wasRaiding=false;autosaveElapsed=SettlementSave.Write(this,out _)?0:50;}
            }
        }
        public int Visibility(int x, int y)
        {
            if (unlocked[x,y]||liveUnitSight.Contains(new Vector2Int(x,y))) return 0;
            if(explored[x,y])return 1;
            for (int a = Mathf.Max(0,x-FrontierWidth); a <= Mathf.Min(Size-1,x+FrontierWidth); a++)
                for (int b = Mathf.Max(0,y-FrontierWidth); b <= Mathf.Min(Size-1,y+FrontierWidth); b++) if (unlocked[a,b]) return 1;
            return 2;
        }
        // A seamless baked meadow uses continuous grid-space UVs, not an atlas tile per cell.
        // Repeat wrapping is configured on the texture importer. Never wrap individual vertex UVs.
        const float GrassRepeatCells = 12f;
        internal static void GrassTileUV(int x,int y,out Vector2 lo,out Vector2 hi)
        {
            lo=new Vector2(x/GrassRepeatCells,y/GrassRepeatCells);
            hi=new Vector2((x+1)/GrassRepeatCells,(y+1)/GrassRepeatCells);
        }
        void BuildGround()
        {
            var parent = new GameObject("Ground_Chunks").transform; parent.SetParent(transform,false);
            for (int cx=0; cx<Size; cx+=ChunkSize) for (int cy=0; cy<Size; cy+=ChunkSize)
            {
                var go = new GameObject($"Ground_{cx}_{cy}"); go.transform.SetParent(parent,false);
                go.transform.localPosition = new Vector3(cx*cellSize,0,cy*cellSize);
                var mesh = new Mesh {name=go.name}; mesh.MarkDynamic(); ownedMeshes.Add(mesh); groundMeshes[cx/ChunkSize,cy/ChunkSize]=mesh;
                int vertexCount=(ChunkSize+1)*(ChunkSize+1);
                var v=new List<Vector3>(vertexCount);var uv=new List<Vector2>(vertexCount);ClearGroundIndices();var tris=groundIndices;
                for(int x=0;x<=ChunkSize;x++)for(int y=0;y<=ChunkSize;y++)
                {
                    v.Add(new Vector3(x*cellSize,0,y*cellSize));
                    // Continuous UVs across chunk borders and visibility submeshes.
                    GrassTileUV(cx+x,cy+y,out var lo,out _);uv.Add(lo);
                }
                for(int x=0;x<ChunkSize;x++)for(int y=0;y<ChunkSize;y++)
                    GroundCellIndices(tris[Visibility(cx+x,cy+y)],x,y);
                mesh.SetVertices(v); mesh.SetUVs(0,uv); mesh.subMeshCount=3;
                for (int k=0;k<3;k++) mesh.SetTriangles(tris[k],k);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>(); r.sharedMaterials=Seasons.GroundMaterials;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        void BuildGridLines()
        {
            gridLines = new GameObject("Build_Grid_Lines"); gridLines.transform.SetParent(transform,false);
            gridMesh = new Mesh {name="Build grid", indexFormat=UnityEngine.Rendering.IndexFormat.UInt32}; ownedMeshes.Add(gridMesh);gridMesh.MarkDynamic();
            RefreshGridLines();
            gridLines.AddComponent<MeshFilter>().sharedMesh=gridMesh;
            var r=gridLines.AddComponent<MeshRenderer>(); r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows=false;
            var shader=Shader.Find("Universal Render Pipeline/Unlit"); if(!shader) shader=Shader.Find("Unlit/Color");
            if(shader) { gridMaterial=new Material(shader); gridMaterial.color=new Color(.31f,.43f,.25f,1); r.sharedMaterial=gridMaterial; }
            else r.sharedMaterial=frontierMaterial;
            gridLines.SetActive(false);
        }
        // Only TerritoryService commits an already validated plot.
        internal void RevealDistrict(Vector2Int p)
        {
            RevealScout(p);
            for(int i=Mathf.Max(0,p.x-ScoutSight)/ChunkSize;i<=Mathf.Min(Size-1,p.x+ScoutSight)/ChunkSize;i++)
            for(int j=Mathf.Max(0,p.y-ScoutSight)/ChunkSize;j<=Mathf.Min(Size-1,p.y+ScoutSight)/ChunkSize;j++)RefreshGroundChunk(i,j);
            Nature?.RefreshVisibility(new RectInt(p-Vector2Int.one*ScoutSight,Vector2Int.one*(2*ScoutSight+1)));
        }
        internal void UnlockPlot(Vector2Int anchor)
        {
            NavigationRevision++;
            for(int x=anchor.x;x<anchor.x+PlotSize;x++)for(int y=anchor.y;y<anchor.y+PlotSize;y++)unlocked[x,y]=true;
            minX=Mathf.Min(minX,anchor.x);minY=Mathf.Min(minY,anchor.y);
            maxX=Mathf.Max(maxX,anchor.x+PlotSize);maxY=Mathf.Max(maxY,anchor.y+PlotSize);
            int cx0=Mathf.Max(0,anchor.x-FrontierWidth)/ChunkSize, cy0=Mathf.Max(0,anchor.y-FrontierWidth)/ChunkSize;
            int cx1=Mathf.Min(Size-1,anchor.x+PlotSize-1+FrontierWidth)/ChunkSize,cy1=Mathf.Min(Size-1,anchor.y+PlotSize-1+FrontierWidth)/ChunkSize;
            for(int cx=cx0;cx<=cx1;cx++)for(int cy=cy0;cy<=cy1;cy++)RefreshGroundChunk(cx,cy);
            RefreshGridLines();Nature?.RefreshVisibility(new RectInt(anchor-new Vector2Int(FrontierWidth,FrontierWidth),new Vector2Int(PlotSize+2*FrontierWidth,PlotSize+2*FrontierWidth)));
        }
        void RefreshGroundChunk(int cx,int cy)
        {
            var mesh=groundMeshes[cx,cy]; if(!mesh)return;
            using var profile=GroundMarker.Auto();
            ClearGroundIndices();var tris=groundIndices;
            for(int x=0;x<ChunkSize;x++)for(int y=0;y<ChunkSize;y++)
                GroundCellIndices(tris[Visibility(cx*ChunkSize+x,cy*ChunkSize+y)],x,y);
            for(int k=0;k<3;k++)mesh.SetTriangles(tris[k],k,false);
        }
        void RefreshGridLines()
        {
            if(!gridMesh)return;
            var v=gridVertices;var t=gridIndices;v.Clear();t.Clear();float w=.012f*cellSize,h=.018f*cellSize;
            // Merge contiguous edges; no lines over unrevealed land.
            for(int axis=0;axis<2;axis++)for(int line=0;line<=Size;line++)
            {
                int begin=-1;
                for(int offset=0;offset<=Size;offset++)
                {
                    bool edge=false;
                    if(offset<Size)edge=axis==0?(IsUnlocked(new Vector2Int(line-1,offset))||IsUnlocked(new Vector2Int(line,offset))):(IsUnlocked(new Vector2Int(offset,line-1))||IsUnlocked(new Vector2Int(offset,line)));
                    if(edge&&begin<0)begin=offset;
                    if(!edge&&begin>=0)
                    {
                        float a=begin*cellSize,b=offset*cellSize,c=line*cellSize;
                        if(axis==0)AddQuad(v,t,c-w,a,c+w,b,h);else AddQuad(v,t,a,c-w,b,c+w,h);
                        begin=-1;
                    }
                }
            }
            gridMesh.Clear();gridMesh.SetVertices(v);gridMesh.SetTriangles(t,0);gridMesh.RecalculateNormals();gridMesh.RecalculateBounds();
        }
        static void AddQuad(List<Vector3> v,List<int> t,float x0,float z0,float x1,float z1,float h)
        {
            int i=v.Count; v.Add(new Vector3(x0,h,z0));v.Add(new Vector3(x0,h,z1));v.Add(new Vector3(x1,h,z1));v.Add(new Vector3(x1,h,z0));QuadIndices(t,i);
        }
        void OnApplicationPause(bool paused){if(paused&&Ready)SettlementSave.Write(this,out _);}
        void OnApplicationQuit(){if(Ready)SettlementSave.Write(this,out _);}
        void OnDestroy() { if(IsPaused)SetPaused(false);Workers?.DisposeHealth();weatherEffects?.Dispose();Seasons?.Dispose();foreach(var m in ownedMeshes) if(m) Destroy(m); if(gridMaterial) Destroy(gridMaterial); }
    }
}

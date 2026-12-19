using UnityEngine;
using System.Collections.Generic;
namespace CityBuilder
{
    public sealed class PlacedBuilding : MonoBehaviour
    {
        public BuildingDefinition Definition { get; private set; }
        public Vector2Int Anchor { get; private set; }
        public int QuarterTurns { get; private set; }
        public BarracksRoster Roster { get; private set; }
        public GriffinProduction GriffinProduction {get;private set;}
        public IronProduction IronProduction {get;private set;}
        public bool TrapArmed=>Definition.isWolfPit&&IsComplete&&Health>=MaxHealth-.001f&&RepairMaterials==null;
        internal void RefreshTrap(){if(!Definition.isWolfPit||transform.childCount==0)return;var cover=transform.GetChild(0).Find("Trap_Armed");if(cover)cover.gameObject.SetActive(TrapArmed);var spent=transform.GetChild(0).Find("Trap_Spent");if(spent)spent.gameObject.SetActive(!TrapArmed);}
        public int GarrisonCapacity => Definition.defenseKind==DefenseKind.Wall&&Level>=3 ? 1 : Mathf.Max(0, Definition.garrisonSlots);
        public bool IsComplete { get; private set; }
        public int Level {get;private set;}
        public BuildingUpgrade NextUpgrade => Definition.UpgradeFor(Level+1);
        public TowerBranch Specialization {get;private set;}
        public TowerBranch PendingSpecialization {get;internal set;}
        public bool IsSpecialized=>Definition.UpgradeFor(Level)?.HasTowerBranches==true;
        public bool NeedsTowerChoice=>!IsSpecialized&&NextUpgrade?.HasTowerBranches==true;
        public int ArrowsPerAttack=>IsSpecialized?TowerCombat.Count(Specialization):1+(Definition.UpgradeFor(Level)?.extraArrows??0);
        public float AttackDamage=>IsSpecialized?TowerCombat.Damage(Specialization):Definition.attackDamage;
        public float AttackInterval=>IsSpecialized?TowerCombat.Interval(Specialization):Definition.attackInterval;
        public float AttackRange=>IsSpecialized?TowerCombat.Range(Specialization):Definition.attackRangeCells;
        public ConstructionMaterials UpgradeMaterials {get;private set;}
        public bool IsUpgrading=>UpgradeMaterials!=null;
        public float UpgradeRemaining {get;private set;}
        public float UpgradeDuration {get;private set;}
        ConstructionVisual upgradeVisual;
        internal void BeginUpgrade(float cellSize,Material material)
        {
            PendingSpecialization=IsSpecialized?Specialization:NeedsTowerChoice?TowerCombat.Normalize(PendingSpecialization):TowerBranch.None;
            UpgradeMaterials=new ConstructionMaterials(NextUpgrade.Costs());
            UpgradeDuration=UpgradeRemaining=Mathf.Max(1,NextUpgrade.seconds);
            if(transform.childCount>0)upgradeVisual=new ConstructionVisual(this,cellSize,material,true);
        }
        internal bool AdvanceUpgrade(float dt,float cellSize,Material material)
        {
            if(!IsUpgrading||!UpgradeMaterials.Ready)return false;
            UpgradeRemaining=Mathf.Max(0,UpgradeRemaining-Mathf.Max(0,dt));
            if(UpgradeRemaining>0)return false;
            upgradeVisual?.Finish();upgradeVisual=null;UpgradeMaterials=null;
            ApplyUpgrade();BuildingModelFactory.RefreshLevelModel(this,cellSize,material);return true;
        }
        public int PostCapacity=>Definition.outpostCapacity>0?Definition.outpostCapacity+Level-1:0;
        public int Comfort=>Definition.happinessBonus+(Definition.category==BuildingCategory.Decoration?Level-1:0);
        public int HousingCapacity => Definition.HousingAt(Level);
        public int StorageCapacity => Mathf.Max(0,Definition.storageCapacity)+Definition.StorageBonus(Level);
        public float MaxHealth=>Mathf.Max(1,Definition.maxHealth)+Definition.HealthBonus(Level);
        // Preserve the actual amount of damage and any existing repair ledger.
        internal void ApplyUpgrade()
        {
            float oldMax=MaxHealth;
            Level++;
            if(Roster!=null)Roster.Capacity=Definition.BarracksAt(Level);
            Specialization=IsSpecialized?TowerCombat.Normalize(PendingSpecialization):TowerBranch.None;
            PendingSpecialization=TowerBranch.None;
            Health=Mathf.Min(MaxHealth,Health+MaxHealth-oldMax);
        }
        public float Health {get;private set;}
        internal bool TakeDamage(float amount){Health=Mathf.Max(0,Health-Mathf.Max(0,amount));return Health<=0;}
        public ConstructionMaterials RepairMaterials {get;private set;}
        public float RepairRemaining {get;private set;}
        float repairDamage;
        internal ConstructionMaterials WorkMaterials=>IsComplete?(UpgradeMaterials??RepairMaterials):Materials;
        public bool NeedsRepair=>IsComplete&&Health>0&&Health<MaxHealth-.001f;
        public static Dictionary<string,int> RepairCost(BuildingDefinition definition,float damage)
        {
            var result=new Dictionary<string,int>();
            if(!definition||!definition.TryGetCosts(out var cost))return result;
            float fraction=Mathf.Clamp01(damage/Mathf.Max(1,definition.maxHealth));
            foreach(var pair in cost)if(pair.Key!=ResourceStock.Gold&&pair.Value>0&&fraction>0)
                result[pair.Key]=Mathf.CeilToInt(pair.Value*fraction*.5f-.00001f);
            return result;
        }
        internal void PrepareRepair()
        {
            if(!NeedsRepair||RepairMaterials!=null||IsUpgrading)return;
            repairDamage=MaxHealth-Health;
            var repairCost=new Dictionary<string,int>();
            Definition.TryGetCosts(out var total);
            for(int i=Definition.BaseLevel+1;i<=Level;i++)foreach(var pair in Definition.UpgradeFor(i).Costs())
            {total.TryGetValue(pair.Key,out int prior);total[pair.Key]=prior+pair.Value;}
            foreach(var pair in total)if(pair.Key!=ResourceStock.Gold&&pair.Value>0)
                repairCost[pair.Key]=Mathf.CeilToInt(pair.Value*repairDamage/MaxHealth*.5f-.00001f);
            RepairMaterials=new ConstructionMaterials(repairCost);
            RepairRemaining=Mathf.Max(2,Definition.constructionSeconds*repairDamage/MaxHealth);
        }
        internal bool AdvanceRepair(float dt)
        {
            if(!NeedsRepair||RepairMaterials==null||!RepairMaterials.Ready)return false;
            RepairRemaining=Mathf.Max(0,RepairRemaining-Mathf.Max(0,dt));
            if(RepairRemaining>0)return false;
            Health=Mathf.Min(MaxHealth,Health+repairDamage);RepairMaterials=null;repairDamage=0;RefreshTrap();return true;
        }
        public float ConstructionRemaining { get; private set; }
        public float ConstructionDuration { get; private set; }
        ConstructionVisual constructionVisual;
        public ConstructionMaterials Materials { get; private set; }
        float pendingWork;
        internal void QueueConstructionWork(float dt)
        {
            if(!IsComplete&&Materials!=null&&Materials.Ready)pendingWork=Mathf.Max(pendingWork,Mathf.Max(0,dt));
        }
        internal bool ConsumeConstructionWork()
        {
            float dt=pendingWork;pendingWork=0;
            return dt>0&&Materials!=null&&Materials.Ready&&AdvanceConstruction(dt);
        }
        internal void BeginConstruction(float duration, float cellSize, Material material,IReadOnlyDictionary<string,int> costs)
        {
            ConstructionDuration=ConstructionRemaining=Mathf.Max(0,duration);
            IsComplete=ConstructionDuration<=0;
            if(!IsComplete){Materials=new ConstructionMaterials(costs);constructionVisual=new ConstructionVisual(this,cellSize,material);}
        }
        bool AdvanceConstruction(float dt)
        {
            if(IsComplete)return false;
            ConstructionRemaining=Mathf.Max(0,ConstructionRemaining-Mathf.Max(0,dt));
            if(ConstructionRemaining>0){constructionVisual?.Update(1-ConstructionRemaining/ConstructionDuration);return false;}
            IsComplete=true;constructionVisual?.Finish();constructionVisual=null;return true;
        }
        internal int RoadMask=-1;
        public int DesiredStaff { get; internal set; }
        public Vector2Int Footprint => Definition.RotatedFootprint(QuarterTurns);
        readonly Dictionary<string,int> paid=new Dictionary<string,int>(System.StringComparer.Ordinal);
        internal void RecordPayment(IReadOnlyDictionary<string,int> costs){paid.Clear();foreach(var pair in costs)paid.Add(pair.Key,pair.Value);}
        internal void Relocate(Vector2Int p,int turns){Anchor=p;QuarterTurns=Definition.NormalizeRotation(turns);}
        public static int HalfRefund(int amount)=>amount<=0?0:amount/2+amount%2;
        public Dictionary<string,int> Refund(bool full=false)
        {
            var result=new Dictionary<string,int>();foreach(var pair in paid)result.Add(pair.Key,full?pair.Value:HalfRefund(pair.Value));
            // Only actually delivered materials qualify for the demolition refund.
            // Outstanding claims are returned separately by CancelSite.
            Materials?.AddDeliveredRefund(result,full);
            for(int i=Definition.BaseLevel+1;i<=Level;i++)foreach(var pair in Definition.UpgradeFor(i).Costs())
            {result.TryGetValue(pair.Key,out int n);int amount=full?pair.Value:HalfRefund(pair.Value);if(amount>0)result[pair.Key]=n+amount;}
            if(IsUpgrading){int gold=NextUpgrade.gold;result.TryGetValue(ResourceStock.Gold,out int n);if(gold>0)result[ResourceStock.Gold]=n+(full?gold:HalfRefund(gold));UpgradeMaterials.AddDeliveredRefund(result,full);}
            return result;
        }
        public static string RefundLabel(IReadOnlyDictionary<string,int> amounts){var parts=new List<string>();foreach(var pair in amounts){var name=pair.Key==ResourceStock.Gold?"зол.":pair.Key==ResourceStock.Wood?"дер.":pair.Key==ResourceStock.Stone?"кам.":pair.Key==ResourceStock.Food?"еда":pair.Key==ResourceStock.IronOre?"руда":pair.Key==ResourceStock.Iron?"железо":ResourceStock.Name(pair.Key);parts.Add(pair.Value+" "+name);}return parts.Count==0?"нет":string.Join(" · ",parts);}
        internal SaveBuilding Capture(SettlementSnapshot s)
        {
            var data=new SaveBuilding{id=Definition.id,level=Level,towerBranch=(int)Specialization,pendingTowerBranch=(int)PendingSpecialization,anchor=Anchor,turns=QuarterTurns,staff=DesiredStaff,complete=IsComplete,hasMaterials=Materials!=null,hasRepair=RepairMaterials!=null,hasUpgrade=IsUpgrading,health=Health,duration=ConstructionDuration,remaining=ConstructionRemaining,repairDamage=repairDamage,repairRemaining=RepairRemaining,paid=SettlementSnapshot.Amounts(paid),materials=Materials?.Capture(s),repair=RepairMaterials?.Capture(s),upgrade=UpgradeMaterials?.Capture(s),upgradeDuration=UpgradeDuration,upgradeRemaining=UpgradeRemaining};
            Roster?.Capture(data);GriffinProduction?.Capture(data);IronProduction?.Capture(data);return data;
        }
        internal void Restore(SaveBuilding data,float cellSize,Material material)
        {
            Level=data.level==0?Definition.BaseLevel:data.level;
            Specialization=IsSpecialized?TowerCombat.Normalize((TowerBranch)data.towerBranch):TowerBranch.None;
            PendingSpecialization=data.hasUpgrade&&IsSpecialized?Specialization:data.hasUpgrade&&NeedsTowerChoice?TowerCombat.Normalize((TowerBranch)data.pendingTowerBranch):TowerBranch.None;
            Health=Mathf.Clamp(data.health,1,MaxHealth);DesiredStaff=Mathf.Clamp(data.staff,0,Definition.workerSlots);
            RecordPayment(SettlementSnapshot.Dictionary(data.paid));ConstructionDuration=data.duration;ConstructionRemaining=data.remaining;IsComplete=data.complete;
            Materials=data.hasMaterials?ConstructionMaterials.Restore(data.materials):null;RepairMaterials=data.hasRepair?ConstructionMaterials.Restore(data.repair):null;repairDamage=data.repairDamage;RepairRemaining=data.repairRemaining;
            if(IsComplete)BuildingModelFactory.RefreshLevelModel(this,cellSize,material);
            UpgradeMaterials=data.hasUpgrade?ConstructionMaterials.Restore(data.upgrade):null;UpgradeDuration=data.upgradeDuration;UpgradeRemaining=data.upgradeRemaining;
            if(IsUpgrading&&transform.childCount>0)upgradeVisual=new ConstructionVisual(this,cellSize,material,true);
            if(!IsComplete){constructionVisual=new ConstructionVisual(this,cellSize,material);constructionVisual.Update(1-ConstructionRemaining/Mathf.Max(.01f,ConstructionDuration));}
            if(Roster!=null)Roster.Capacity=Definition.BarracksAt(Level);
            Roster?.Restore(data);GriffinProduction?.Restore(data);IronProduction?.Restore(data);RefreshTrap();
        }
        internal void Initialize(BuildingDefinition definition, Vector2Int anchor, int turns)
        { Definition = definition; Level=definition.BaseLevel; Health=MaxHealth; Anchor = anchor; QuarterTurns = turns; DesiredStaff = Mathf.Max(0,definition.workerSlots); if(definition.isIronMine||definition.isIronSmelter)IronProduction=new IronProduction(definition.isIronMine,definition,()=>Level); if(definition.barracksCapacity>0)Roster=new BarracksRoster(definition.barracksCapacity); if(definition.powderPerWorkerCycle>0||definition.griffinPressCapacity>0)GriffinProduction=new GriffinProduction(definition,()=>Level); }
    }
    public enum PlacementResult { Success, NotReady, InvalidDefinition, OutsideWorld, Locked, Occupied, InsufficientGold, ModelFailed, BuildingLimit, InsufficientResources, StartupLocked, HallLocked, NeedsIronDeposit, EntranceBlocked }
}

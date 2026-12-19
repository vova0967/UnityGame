using UnityEngine;
using System.Collections.Generic;
using System.Text;

namespace CityBuilder
{
    public enum WorkerRole { None, Lumberjack, Stonecutter, Forester, Builder, Farmer, Storekeeper, Healer, GriffinMiner, GriffinPresser, IronMiner, IronSmelter, Shepherd, Spinner, Weaver, Scout, Sawyer, BlockMason, Miller, Baker, Blacksmith, Weaponsmith, Armorsmith, WaterCarrier, TavernKeeper, Scholar }
    public enum BuildingCategory { Housing, Production, Services, Entertainment, Decoration, Administration, Defense, Roads }
    public enum DefenseKind { None, Wall, Gate, Tower }

    [System.Serializable]
    public struct BuildingResourceCost
    {
        public ResourceDefinition resource;
        [Min(0)] public int amount;
    }

    [CreateAssetMenu(menuName = "City Builder/Building")]
    public sealed class BuildingDefinition : ScriptableObject
    {
        public string id, displayName;
        [TextArea] public string description;
        public Sprite icon;
        public GameObject prefab;
        public Vector2Int footprint = Vector2Int.one;
        public BuildingCategory category;
        public WorkerRole workerRole;
        public DefenseKind defenseKind;
        [Min(0)] public int treatmentSlots;
        [Min(1)] public float maxHealth=100;
        [Min(0)] public float attackRangeCells;
        [Min(0)] public float attackDamage=8;
        [Min(.1f)] public float attackInterval=1.5f;
        [Min(0)] public int upkeepGold;
        public int happinessBonus;
        public bool isRoad;
        [Min(0)] public int requiredTownHallLevel;
        public bool isIronMine, isIronSmelter, isWolfPit;
        public float RoadSpeedAt(int level)=>Mathf.Max(1,roadSpeedMultiplier+(UpgradeFor(level)?.extraRoadSpeed??0));
        [Min(1)] public float roadSpeedMultiplier=1.1f;
        public bool rearEntrance;
        [Tooltip("Front entrance along local -Z; change for custom models.")]
        public int entranceQuarterTurns;
        [Min(.1f)] public float woodProcessingSeconds=2f;
        [Min(.1f)] public float stoneProcessingSeconds=4f;
        [Min(0)] public int powderPerWorkerCycle;
        [Min(0)] public int griffinPressCapacity;
        [Min(1)] public int powderPerGriffin=100;
        [Min(.1f)] public float griffinPressSeconds=60;
        public bool providesTaxOffice;
        [Min(1)] public int buildingLevel = 1;
        public BuildingUpgrade[] upgrades = System.Array.Empty<BuildingUpgrade>();
        public int BaseLevel => Mathf.Max(1,buildingLevel);
        public int MaxLevel => BaseLevel+(upgrades?.Length??0);
        public BuildingUpgrade UpgradeFor(int level)
        {
            int index=level-BaseLevel-1;
            return upgrades!=null&&index>=0&&index<upgrades.Length?upgrades[index]:null;
        }
        public int StorageBonus(int level)=>UpgradeFor(level)?.extraStorage??0;
        public int HousingBonus(int level)=>UpgradeFor(level)?.extraHousing??0;
        public int CarryBonus(int level)=>UpgradeFor(level)?.extraCarryCapacity??0;
        public int ExtraFoodPerWorker(int level)=>UpgradeFor(level)?.extraFoodPerWorker??0;
        public int ProductionBonus(int level)=>UpgradeFor(level)?.extraProductionPerWorker??0;
        public int OutputCapacityBonus(int level)=>UpgradeFor(level)?.extraOutputCapacity??0;
        public int PowderPerWorkerAt(int level)=>powderPerWorkerCycle+ProductionBonus(level);
        public int GriffinCapacityAt(int level)=>griffinPressCapacity+OutputCapacityBonus(level);
        public float WorkSpeedAt(int level)=>1f+(UpgradeFor(level)?.extraWorkSpeed??0f);
        public float HarvestSecondsAt(int level)=>Mathf.Max(.1f,harvestSeconds/WorkSpeedAt(level));
        public float PileCollectionSecondsAt(int level)=>Mathf.Max(.1f,pileCollectionSeconds/WorkSpeedAt(level));
        public float ProcessingSecondsAt(int level)=>Mathf.Max(.1f,(workerRole==WorkerRole.Stonecutter?stoneProcessingSeconds:woodProcessingSeconds)/WorkSpeedAt(level));
        public int HousingAt(int level)=>Mathf.Max(0,residentCapacity)+HousingBonus(level);
        public int WorkerCarryLimitAt(int level)=>Mathf.Max(1,5+CarryBonus(level));
        public float HealthBonus(int level)=>UpgradeFor(level)?.extraHealth??0;
        public bool ValidLevel(int level)=>level==BaseLevel || (level>BaseLevel&&level<=MaxLevel&&UpgradeFor(level)!=null&&UpgradeFor(level).Valid);
        public bool ValidUpgrades()
        {
            int storage=0,housing=0,hallLevel=0,arrows=0,carry=0,food=0,production=0,outputCapacity=0;float health=0,workSpeed=0;
            foreach(var u in upgrades??System.Array.Empty<BuildingUpgrade>())
            {
                if(u==null||!u.Valid||((u.ballistaModel||u.catapultModel)&&(!u.HasTowerBranches||!u.model||defenseKind!=DefenseKind.Tower))||u.extraStorage<storage||u.extraHousing<housing||u.requiredTownHallLevel<hallLevel||u.extraHealth<health||u.extraArrows<arrows||u.extraCarryCapacity<carry||u.extraFoodPerWorker<food||u.extraWorkSpeed<workSpeed||u.extraProductionPerWorker<production||u.extraOutputCapacity<outputCapacity)return false;
                storage=u.extraStorage;housing=u.extraHousing;hallLevel=u.requiredTownHallLevel;health=u.extraHealth;arrows=u.extraArrows;carry=u.extraCarryCapacity;food=u.extraFoodPerWorker;workSpeed=u.extraWorkSpeed;production=u.extraProductionPerWorker;outputCapacity=u.extraOutputCapacity;
            }
            return true;
        }
        [Min(0)] public int garrisonSlots; // Wall/gate garrison capacity.
        [Min(0)] public int outpostCapacity;
        public int BarracksAt(int level)=>barracksCapacity>0?barracksCapacity+5*Mathf.Max(0,level-BaseLevel):0;
        [Min(0)] public int barracksCapacity; // Recruited army, separate from civilian workers.
        [Min(0)] public float constructionSeconds = 30f;
        [Tooltip("Optional construction models in chronological order. Empty = procedural scaffolding.")]
        public GameObject[] constructionStages = System.Array.Empty<GameObject>();
        [Min(0)] public int buildCost; // Gold (legacy serialized field).
        public BuildingResourceCost[] materialCosts = System.Array.Empty<BuildingResourceCost>();
        [Tooltip("Seconds to fell a tree or break a stone deposit.")]
        [Min(.1f)] public float harvestSeconds = 12f;
        [Tooltip("Seconds to collect one batch up to the worker carry limit from an existing pile.")]
        [Min(.1f)] public float pileCollectionSeconds = 2f;
        [Tooltip("Food per minute for 0, 1, 2, ... active workers.")]
        public int[] foodByStaff = {0,3,6,8,12};
        public int FoodForStaff(int staff,int level=1)
        {
            staff = Mathf.Clamp(staff,0,Mathf.Max(0,workerSlots));
            if (staff==0) return 0;
            int baseFood = (foodByStaff!=null && staff<foodByStaff.Length) ? Mathf.Max(0,foodByStaff[staff]) : Mathf.Max(0,foodPerCycle);
            return Mathf.Max(0,baseFood + staff*ExtraFoodPerWorker(level));
        }
        public bool TryGetCosts(out Dictionary<string,int> costs)
        {
            costs=new Dictionary<string,int>(System.StringComparer.Ordinal);
            if(buildCost<0)return false;
            if(buildCost>0)costs.Add(ResourceStock.Gold,buildCost);
            foreach(var item in materialCosts ?? System.Array.Empty<BuildingResourceCost>())
            {
                if(!item.resource || string.IsNullOrWhiteSpace(item.resource.id) || item.amount<0)return false;
                if(item.amount==0)continue;
                costs.TryGetValue(item.resource.id,out int old);
                if(item.amount>int.MaxValue-old)return false;
                costs[item.resource.id]=old+item.amount;
            }
            return true;
        }
        public bool CanAfford(ResourceStock stock)
        {
            return stock!=null && TryGetCosts(out var costs) && stock.CanAfford(costs);
        }
        // Timed sites only pay their gold fee at placement. Materials are drawn
        // from stock as builders reserve each shipment. Instant buildings pay in full.
        public bool TryGetInitialCosts(out Dictionary<string,int> costs)
        {
            if(!TryGetCosts(out costs))return false;
            if(constructionSeconds<=0)return true;
            costs.TryGetValue(ResourceStock.Gold,out int gold);
            costs.Clear();if(gold>0)costs.Add(ResourceStock.Gold,gold);
            return true;
        }
        public bool CanStartConstruction(ResourceStock stock)
        {
            return stock!=null&&TryGetInitialCosts(out var costs)&&stock.CanAfford(costs);
        }
        public string CostLabel()
        {
            if(!TryGetCosts(out var costs))return "Ошибка цены";
            if(costs.Count==0)return "Бесплатно";
            var label=new StringBuilder();
            foreach(var item in costs)
            {
                if(label.Length>0)label.Append(" · ");
                string name=item.Key==ResourceStock.Gold?"зол.":item.Key==ResourceStock.Wood?"дер.":item.Key==ResourceStock.Stone?"кам.":item.Key==ResourceStock.Food?"еда":ResourceStock.Name(item.Key);
                label.Append(item.Value).Append(' ').Append(name);
            }
            return label.ToString();
        }
        [Min(0)] public int residentCapacity;
        [Min(0)] public int workerSlots = 2;
        [Min(0)] public int storageCapacity;
        [Min(0)] public int maxInstances;
        [Tooltip("Optional instance limits by town hall level, including construction sites. Empty uses maxInstances.")]
        public int[] maxInstancesByTownHallLevel=System.Array.Empty<int>();
        public int InstanceLimit(int hallLevel)
        {
            var limits=maxInstancesByTownHallLevel;
            return limits!=null&&limits.Length>0?Mathf.Max(0,limits[Mathf.Clamp(hallLevel-1,0,limits.Length-1)]):Mathf.Max(0,maxInstances);
        }
        public bool ValidInstanceLimits()
        {
            int previous=0;
            foreach(int limit in maxInstancesByTownHallLevel??System.Array.Empty<int>())
            {if(limit<=0||limit<previous)return false;previous=limit;}
            return maxInstances>=0;
        }
        [Min(0)] public int foodPerCycle = 6;
        public bool showInCatalog = true, allowRotation = true;
        [Tooltip("Fit the visible model inside the footprint without changing proportions.")]
        public bool fitModel = true;
        [Range(0.1f, 1f)] public float footprintFill = 1f;
        public int NormalizeRotation(int quarterTurns) => allowRotation ? ((quarterTurns % 4) + 4) % 4 : 0;
        public Vector2Int RotatedFootprint(int quarterTurns) => NormalizeRotation(quarterTurns) % 2 == 0 ? footprint : new Vector2Int(footprint.y, footprint.x);
        private void OnValidate()
        {
            footprint = new Vector2Int(Mathf.Clamp(footprint.x, 1, WorldGrid.Size), Mathf.Clamp(footprint.y, 1, WorldGrid.Size));
            buildCost = Mathf.Max(0, buildCost);
        }
    }
}

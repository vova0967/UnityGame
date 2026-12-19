using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace CityBuilder
{
    [Serializable] public sealed class SaveAmount { public string id; public int value; public SaveAmount(){} public SaveAmount(string id,int value){this.id=id;this.value=value;} }
    [Serializable] public sealed class SaveLedger { public List<SaveAmount> required=new List<SaveAmount>(), delivered=new List<SaveAmount>(); }
    [Serializable] public sealed class SaveBuilding
    {
        public string id; public Vector2Int anchor; public int turns,staff,level,towerBranch,pendingTowerBranch; // 0 in legacy saves means the definition base level.
        public bool complete,hasMaterials,hasRepair,hasUpgrade; public float health,duration,remaining,repairDamage,repairRemaining;
        public List<SaveAmount> paid=new List<SaveAmount>(); public SaveLedger materials,repair,upgrade; public float upgradeDuration,upgradeRemaining;
        public int oreReserve, oreBuffer; public float ironWork;
        public int ready,powder; public float press; public double mine;
        public List<SaveWarrior> roster=new List<SaveWarrior>(); public bool round,rerolled; public int kind; public int[] symbols,pendingCards; public List<SaveAmount> prizes=new List<SaveAmount>();
        public List<SaveAmount> depotStock=new List<SaveAmount>(); public string depotFood="0";
        public double farmWork,farmFood; public int farmPending=-1;
    }
    [Serializable] public sealed class SaveWarrior { public int kind,level,experience;public float health;public bool weapon,armor; }
    [Serializable] public sealed class SaveGuard { public int source,post,unit,clinic=-1; public bool treating,deployed,evacuationPending,expedition,expeditionReturning; public Vector2Int camp; public int fieldOrder,formation; public long formationGroup; public Vector2Int orderCenter,orderStation,preferredStation,formationForward; public Vector2Int cell,evacuationAnchor,evacuationSize; public float treatment; }
    [Serializable] public sealed class SaveZone { public int building; public Vector2Int position,size; }
    [Serializable] public sealed class SaveResident { public int dwelling,clinic=-1;public bool sick,treating,hasClothing,heatedLastMinute,restedLastMinute;public float sickSeconds,treatment,banditHealth=50; public bool mealRecorded,waterRecorded,waterReceived; public string mealDemand="0",mealOrdinary="0",mealBread="0",mealMeat="0"; }
    [Serializable] public sealed class SaveWorker { public int building,slot,resident=-1,cargo;public bool enabled,raw,zone,spawned,inside,scouting;public Vector2Int scoutGoal;public Vector2Int zonePosition,zoneSize,cell;public string resource;public float process; }
    [Serializable] public sealed class SaveBandit {public Vector2Int camp,cell;public int kind;public float health;}
    [Serializable] public sealed class SaveNature { public string id;public Vector2Int anchor;public int remaining,initial;public float scale,growth;public bool pile,priority; }
    [Serializable] public sealed class LostBuilding { public string id; public Vector2Int anchor; public int turns,level; }
    [Serializable] public sealed class SaveWarLoot {public Vector2Int cell;public List<SaveAmount> goods=new List<SaveAmount>();}
    [Serializable] public sealed class SettlementSnapshot
    {
        public int globalMapSchema,globalMapSeed;
        public int globalTradeSchema,globalTradeAgreements;
        public int councilSchema; public List<CityContact> contacts; public string councilReport;
        public int globalWarSchema,globalWarMinute,globalWarMask,globalAllianceMask,globalArmyNext;
        public int[] globalTruceUntil;
        public string globalWarReport;
        public List<SaveWorldArmy> globalArmies=new List<SaveWorldArmy>();
        public int[] globalRelations;
        public int globalExpeditionSchema,globalExpeditionNext;
        public List<SaveGlobalExpedition> globalExpeditions=new List<SaveGlobalExpedition>();
        public List<int> globalRuinsExplored=new List<int>();
        public int globalSettlementSchema,globalSettlementStep;
        public List<SaveGlobalSettlement> globalSettlements=new List<SaveGlobalSettlement>();
        public int version=1,cycle,mainCycles,wave,plots,rations,taxes,lastRequested,lastServed,lastTax,lastUpkeep,lastArrivals,lastDepartures;
        public int waterMinutes,waterDemand,waterShortage,waterProduction;
        public int foodCursor,waterCursor,clothingCursor;
        public int leisureDemand,leisureServed,leisureCursor;
        public int researchPoints,researchProgress,researchActive,researchCompleted;
        public int heatMinutes,heatDemand,heatServed,heatFuelDemand,heatFuelUsed;
        public bool dietRecorded;public string dietOrdinary="0",dietBread="0",dietMeat="0";
        public int ironSchema,stoneSchema,storageSchema,banditSchema,banditPatrolSchema,banditTurn;
        public List<SaveBandit> bandits=new List<SaveBandit>();public List<int> banditLoot=new List<int>();
        public int lootSchema,lootLastWave,lootLastGold;public List<SaveWarLoot> warLoot=new List<SaveWarLoot>();public List<SaveAmount> lootPending=new List<SaveAmount>();
        public List<LostBuilding> lostBuildings=new List<LostBuilding>();
        public ValeState vale;
        public int questSchema,questIndex; public bool questIntroSeen,questDefenseWon;
        public bool startup; public float elapsed; public string food="0",demand="0",shortage="0";
        public List<int> land=new List<int>(),deathExpiry=new List<int>(),explored=new List<int>();
        public int merchantSeed,merchantVisit=-1; public List<SaveAmount> merchantStock=new List<SaveAmount>();
        public List<SaveAmount> stock=new List<SaveAmount>(); public List<SaveBuilding> buildings=new List<SaveBuilding>();
        public List<SaveResident> residents=new List<SaveResident>();public List<SaveWorker> workers=new List<SaveWorker>();
        public List<SaveGuard> guards=new List<SaveGuard>();public List<SaveZone> zones=new List<SaveZone>();public List<SaveNature> nature=new List<SaveNature>();public List<string> relics=new List<string>();
        public static List<SaveAmount> Amounts(IReadOnlyDictionary<string,int> values){var list=new List<SaveAmount>();foreach(var p in values)list.Add(new SaveAmount(p.Key,p.Value));return list;}
        public static Dictionary<string,int> Dictionary(List<SaveAmount> values){var result=new Dictionary<string,int>();if(values!=null)foreach(var p in values)result.Add(p.id,p.value);return result;}
        public void Refund(string id,int value){if(value<=0||string.IsNullOrEmpty(id))return;if(id==ResourceStock.Food){food=Decimal(Parse(food)+value);return;}var p=stock.Find(x=>x.id==id);if(p==null)stock.Add(new SaveAmount(id,value));else p.value=checked(p.value+value);}
        public static string Decimal(decimal n)=>n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public static decimal Parse(string n)=>decimal.Parse(n,System.Globalization.CultureInfo.InvariantCulture);
    }
    public static class SettlementSave
    {
        static string PathName=>Path.Combine(Application.persistentDataPath,"citybuilder-v1.json");
        static bool skipOnce, changingScene;
        static int? freshSeed;
        public static bool Exists=>File.Exists(PathName)||File.Exists(PathName+".tmp")||File.Exists(PathName+".bak");
        public static void StartFreshOnce(){skipOnce=true;freshSeed=Guid.NewGuid().GetHashCode();changingScene=true;}
        internal static bool TakeFreshSeed(out int seed){seed=freshSeed.GetValueOrDefault();bool fresh=freshSeed.HasValue;freshSeed=null;return fresh;}
        public static bool NewGame(WorldGrid grid,out string message)
        {
            var scene=SceneManager.GetActiveScene();message="Новая игра доступна только в мирное время";
            if(!grid||!grid.Ready||grid.RaidActive||grid.Economy.GameOver||changingScene)return false;
            if(scene.buildIndex<0){message="Сцена не добавлена в Build Profiles";return false;}
            // Preserve a separate recovery copy before overwriting the single active save slot.
            if(!Write(grid,out message))return false;
            try{File.Copy(PathName,PathName+".previous-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".json");}
            catch(Exception e){Debug.LogWarning(e);message="Не удалось создать резервную копию";return false;}
            StartFreshOnce();while(freshSeed==grid.WorldSeed)freshSeed=Guid.NewGuid().GetHashCode();
            float oldScale=Time.timeScale;Time.timeScale=1f;
            try{SceneManager.LoadScene(scene.buildIndex);return true;}
            catch(Exception e){Debug.LogException(e);skipOnce=false;freshSeed=null;changingScene=false;Time.timeScale=oldScale;message="Не удалось запустить новую игру";return false;}
        }
        internal static SettlementSnapshot Read(WorldGrid grid,BuildingCatalog catalog)
        {
            changingScene=false;
            if(skipOnce){skipOnce=false;return null;}
            foreach(var path in new[]{PathName,PathName+".tmp",PathName+".bak"})
            {
                if(!File.Exists(path))continue;
                try {var s=JsonUtility.FromJson<SettlementSnapshot>(File.ReadAllText(path));grid.ValidateSnapshot(s,catalog);return s;}
                catch(Exception e){Debug.LogWarning("CityBuilder save rejected: "+e.Message);}
            }return null;
        }
        public static bool Write(WorldGrid grid,out string message)
        {
            if(changingScene||!grid||!grid.Ready||grid.Economy.GameOver||grid.RaidActive){message="Сохранение доступно только в мирное время";return false;}
            try
            {
                var snapshot=grid.CaptureSnapshot();var panel=UnityEngine.Object.FindFirstObjectByType<BuildPanel>(FindObjectsInactive.Include);grid.ValidateSnapshot(snapshot,panel?panel.catalog:null);
                var json=JsonUtility.ToJson(snapshot);var path=PathName;Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".tmp",json);
                if(File.Exists(path))
                {
                    try {var old=JsonUtility.FromJson<SettlementSnapshot>(File.ReadAllText(path));grid.ValidateSnapshot(old,panel?panel.catalog:null);File.Copy(path,path+".bak",true);}
                    catch(Exception){/* Keep the previous backup when the primary is not valid. */}
                }
                // The backup remains available even if the application stops during the rename.
                if(File.Exists(path))
                {
                    // A completed temporary save is also recoverable if replacement is interrupted.
                    File.Delete(path);
                }
                File.Move(path+".tmp",path);
                message="Поселение сохранено";return true;
            }catch(Exception e){Debug.LogWarning("CityBuilder save failed: "+e);message="Не удалось сохранить поселение";return false;}
        }
        public static bool Reload(){var scene=SceneManager.GetActiveScene();if(changingScene||!Exists||scene.buildIndex<0)return false;float old=Time.timeScale;changingScene=true;Time.timeScale=1f;try{SceneManager.LoadScene(scene.buildIndex);return true;}catch(Exception e){changingScene=false;Time.timeScale=old;Debug.LogWarning(e);return false;}}
    }
}

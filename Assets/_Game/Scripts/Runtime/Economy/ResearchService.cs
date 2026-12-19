using System;
using UnityEngine;
namespace CityBuilder
{
    // Stable numeric IDs: append new technologies, never renumber saved IDs.
    public enum Technology { None=0, Literacy=1, MaterialEfficiency=2, MilitaryTheory=3, Hygiene=4, MasonryPlanning=5, Logistics=6, TradeAgreements=7, ImprovedTools=8, WorkshopOrganization=9, CropRotation=10, WeaponCraft=11, ArmorCraft=12, MarksmanTraining=13, FieldMedicine=14, FortificationEngineering=15, SiegeDefense=16, WaterEngineering=17, CivilMedicine=18, ThermalInsulation=19, ClothingQuality=20, PublicEducation=21, PublicLeisure=22, IndustrySpecialization=23, TradeSpecialization=24, MilitarySpecialization=25, WelfareSpecialization=26 }
    public sealed class TechnologyDefinition
    {
        public readonly Technology Id, Requires;
        public readonly string Name, Branch, Effect;
        public readonly int Cost, HallLevel;
        public TechnologyDefinition(Technology id,Technology requires,string name,string branch,string effect,int cost,int hall)
        {Id=id;Requires=requires;Name=name;Branch=branch;Effect=effect;Cost=cost;HallLevel=hall;}
    }
    public sealed class ResearchService
    {
        public const int BankLimit=2000;
        public static readonly TechnologyDefinition[] Tree={
            new TechnologyDefinition(Technology.Literacy,Technology.None,"Письменность","Основы","+1 очко исследований в минуту на учёного",24,2),
            new TechnologyDefinition(Technology.MaterialEfficiency,Technology.Literacy,"Рациональный раскрой","Экономика","Лесопилка и камнеобработка: −1 сырья на партию",60,3),
            new TechnologyDefinition(Technology.MilitaryTheory,Technology.Literacy,"Военная теория","Армия","+5% урона воинов игрока по противникам",60,3),
            new TechnologyDefinition(Technology.Hygiene,Technology.Literacy,"Гигиена","Население","−20% относительной вероятности заболевания",60,3),
            new TechnologyDefinition(Technology.MasonryPlanning,Technology.Literacy,"Планирование работ","Экономика","+25% скорости строительства, улучшения и ремонта",45,2),
            new TechnologyDefinition(Technology.Logistics,Technology.MasonryPlanning,"Грузовые тележки","Экономика","Строители: 8 вместо 5 ед. за рейс; лесорубы и каменотёсы: +2 ед.",90,3),
            new TechnologyDefinition(Technology.TradeAgreements,Technology.Logistics,"Торговые соглашения","Экономика","До 10% скидки на покупку у торговца",140,4),
            new TechnologyDefinition(Technology.ImprovedTools,Technology.MaterialEfficiency,"Улучшенные инструменты","Экономика","+25% скорости добычи, сбора и обработки дерева и камня",90,3),
            new TechnologyDefinition(Technology.WorkshopOrganization,Technology.ImprovedTools,"Организация мастерских","Экономика","+1 партия на рабочего в лесопилке и камнеобработке",140,4),
            new TechnologyDefinition(Technology.CropRotation,Technology.Literacy,"Севооборот","Экономика","+1 еда или зерно в минуту на работника поля",45,2),
            new TechnologyDefinition(Technology.WeaponCraft,Technology.MilitaryTheory,"Закалённое оружие","Армия","+10% урона воинов с выданным оружием",90,3),
            new TechnologyDefinition(Technology.ArmorCraft,Technology.WeaponCraft,"Усиленные доспехи","Армия","+5 п.п. брони воинов с выданными доспехами",140,4),
            new TechnologyDefinition(Technology.MarksmanTraining,Technology.MilitaryTheory,"Стрелковая подготовка","Армия","+20% частоты атак лучников и арбалетчиков",90,3),
            new TechnologyDefinition(Technology.FieldMedicine,Technology.MilitaryTheory,"Военная медицина","Армия","+25% скорости лечения и восстановления воинов",100,3),
            new TechnologyDefinition(Technology.FortificationEngineering,Technology.MilitaryTheory,"Инженерия укреплений","Армия","−15% получаемого урона стенами, воротами и башнями",120,4),
            new TechnologyDefinition(Technology.SiegeDefense,Technology.FortificationEngineering,"Осадная оборона","Армия","+15% урона оборонительных баллист и катапульт",180,5),
            new TechnologyDefinition(Technology.WaterEngineering,Technology.Hygiene,"Водоснабжение","Население","+4 воды в минуту на водоноса",90,3),
            new TechnologyDefinition(Technology.CivilMedicine,Technology.Hygiene,"Лекарское дело","Население","+25% скорости лечения больных жителей",100,3),
            new TechnologyDefinition(Technology.ThermalInsulation,Technology.Literacy,"Теплоизоляция","Население","Одна единица дерева обогревает на 2 жителей больше",80,3),
            new TechnologyDefinition(Technology.ClothingQuality,Technology.ThermalInsulation,"Качественная одежда","Население","Бонус одежды при полном обеспечении: +5 вместо +3",120,4),
            new TechnologyDefinition(Technology.PublicEducation,Technology.Literacy,"Образование","Население","+1 очко исследований в минуту на учёного",100,3),
            new TechnologyDefinition(Technology.PublicLeisure,Technology.PublicEducation,"Культура и отдых","Население","+4 места отдыха в минуту на трактирщика",140,4),
            new TechnologyDefinition(Technology.IndustrySpecialization,Technology.WorkshopOrganization,"Промышленный город","Специализация","+10% скорости строительства и добычи дерева/камня",180,4),
            new TechnologyDefinition(Technology.TradeSpecialization,Technology.TradeAgreements,"Торговый город","Специализация","Скидка на покупку у торговца до 15% вместо 10%",180,4),
            new TechnologyDefinition(Technology.MilitarySpecialization,Technology.ArmorCraft,"Военный город","Специализация","+10% урона воинов и скорости их восстановления",180,4),
            new TechnologyDefinition(Technology.WelfareSpecialization,Technology.PublicLeisure,"Город благополучия","Специализация","+4 воды на водоноса; +2 места отдыха на трактирщика",180,4)
        };
        static readonly int KnownMask=BuildMask();
        static int BuildMask(){int mask=0;foreach(var d in Tree)mask|=Bit(d.Id);return mask;}
        public static bool IsSpecialization(Technology t)=>(int)t>=(int)Technology.IndustrySpecialization&&(int)t<=(int)Technology.WelfareSpecialization;
        static readonly int SpecializationMask=Bit(Technology.IndustrySpecialization)|Bit(Technology.TradeSpecialization)|Bit(Technology.MilitarySpecialization)|Bit(Technology.WelfareSpecialization);
        public Technology Specialization {get {foreach(var d in Tree)if(IsSpecialization(d.Id)&&Has(d.Id))return d.Id;return Technology.None;}}
        public string SpecializationName=>Find(Specialization)?.Name??"Не выбрана";
        public int OrdinaryCount=>CountOrdinaryMask(completed);
        public static int CountOrdinaryMask(int mask)
        {
            uint bits=(uint)(mask&KnownMask&~SpecializationMask);int count=0;
            while(bits!=0){bits&=bits-1;count++;}return count;
        }
        public static int OrdinaryTotal {get {int count=0;foreach(var d in Tree)if(!IsSpecialization(d.Id))count++;return count;}}
        // Only new Town Hall upgrades use these gates; no retroactive save restriction.
        public static string HallRequirement(int targetLevel)
        {
            switch(targetLevel)
            {
                case 3:return "Письменность";
                case 4:return "Рациональный раскрой, военная теория или гигиена (любая одна)";
                case 5:return "Любая специализация города";
                default:return null;
            }
        }
        public static bool HallRequirementMet(int targetLevel,Func<Technology,bool> has)
        {
            switch(targetLevel)
            {
                case 3:return has(Technology.Literacy);
                case 4:return has(Technology.MaterialEfficiency)||has(Technology.MilitaryTheory)||has(Technology.Hygiene);
                case 5:foreach(var d in Tree)if(IsSpecialization(d.Id)&&has(d.Id))return true;return false;
                default:return true;
            }
        }
        public string HallUpgradeBlock(int targetLevel)=>HallRequirementMet(targetLevel,Has)?null:"Исследования: "+HallRequirement(targetLevel);
        public bool MeetsGoal(ResearchQuestGoal goal)
        {
            switch(goal)
            {
                case ResearchQuestGoal.Hall2:return grid.TownHallLevel>=2;
                case ResearchQuestGoal.Hall3:return grid.TownHallLevel>=3;
                case ResearchQuestGoal.Hall4:return grid.TownHallLevel>=4;
                case ResearchQuestGoal.Hall5:return grid.TownHallLevel>=5;
                case ResearchQuestGoal.Academy:return HasAcademy;
                case ResearchQuestGoal.Literacy:return Has(Technology.Literacy);
                case ResearchQuestGoal.FourTechnologies:return OrdinaryCount>=4;
                case ResearchQuestGoal.EightTechnologies:return OrdinaryCount>=8;
                case ResearchQuestGoal.TwelveTechnologies:return OrdinaryCount>=12;
                case ResearchQuestGoal.Specialization:return Specialization!=Technology.None;
                default:return false;
            }
        }
        readonly WorldGrid grid;
        public ResearchService(WorldGrid world){grid=world;}
        public int Points {get;private set;}
        public int Progress {get;private set;}
        public Technology Active {get;private set;}
        int completed;
        static int Bit(Technology t)=>1<<((int)t-1);
        public static TechnologyDefinition Find(Technology t){foreach(var d in Tree)if(d.Id==t)return d;return null;}
        public bool Has(Technology t)=>(int)t>=1&&(int)t<=31&&(KnownMask&completed&Bit(t))!=0;
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.Scholar;
        public static int BasePerWorker(BuildingDefinition d,int level)=>3+d.ProductionBonus(level);
        public int PerWorker(BuildingDefinition d,int level)=>BasePerWorker(d,level)+(Has(Technology.Literacy)?1:0)+(Has(Technology.PublicEducation)?1:0);
        public int Capacity(PlacedBuilding b)=>b&&b.IsComplete&&b.Health>0&&IsRole(b.Definition.workerRole)?Mathf.Clamp(grid.Workers?.ActiveStaff(b)??0,0,b.Definition.workerSlots)*PerWorker(b.Definition,b.Level):0;
        public int Rate {get {if(!grid.StartupComplete||grid.RaidActive)return 0;int n=0;foreach(var b in grid.PlacedBuildings)n+=Capacity(b);return n;}}
        public bool HasAcademy {get {foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Health>0&&IsRole(b.Definition.workerRole))return true;return false;}}
        public string Block(Technology t)
        {
            var d=Find(t);if(d==null)return "Неизвестная технология";
            if(Has(t))return "Изучено";
            if(IsSpecialization(t)&&Specialization!=Technology.None)return "Уже выбрана другая специализация";
            if(Active!=Technology.None)return Active==t?"Изучается":"Сначала завершите или отмените текущее исследование";
            if(grid.RaidActive||grid.IsPaused||grid.Economy.GameOver)return "Недоступно сейчас";
            if(!grid.StartupComplete||!HasAcademy)return "Нужна действующая академия";
            if(grid.TownHallLevel<d.HallLevel)return "Требуется ратуша ур. "+d.HallLevel;
            if(d.Requires!=Technology.None&&!Has(d.Requires))return "Сначала: "+Find(d.Requires).Name;
            return null;
        }
        public bool Start(Technology t,out string message)
        {
            message=Block(t);if(message!=null)return false;
            Active=t;Progress=0;ApplyBank();message=Has(t)?"Изучено: "+Find(t).Name:"Начато: "+Find(t).Name;return true;
        }
        public bool Cancel()
        {
            if(Active==Technology.None||grid.RaidActive||grid.IsPaused||grid.Economy.GameOver)return false;
            Points=Math.Min(BankLimit,Points+Progress);Progress=0;Active=Technology.None;return true;
        }
        void ApplyBank()
        {
            var d=Find(Active);if(d==null)return;
            Invest(Points,Progress,d.Cost,out int bank,out int progress);Points=bank;Progress=progress;
            if(Progress==d.Cost){completed|=Bit(Active);Progress=0;Active=Technology.None;}
        }
        public void RunCycle()
        {
            if(!grid.StartupComplete||grid.RaidActive||grid.Economy.GameOver)return;
            Points=Math.Min(BankLimit,Points+Rate);ApplyBank();
        }
        public int RefinedInput(int normal)=>Math.Max(1,normal-(Has(Technology.MaterialEfficiency)?1:0));
        public float ConstructionSpeed=>(Has(Technology.MasonryPlanning)?1.25f:1f)*(Has(Technology.IndustrySpecialization)?1.10f:1f);
        public float HarvestSpeed=>(Has(Technology.ImprovedTools)?1.25f:1f)*(Has(Technology.IndustrySpecialization)?1.10f:1f);
        public int BuilderCarry=>Has(Technology.Logistics)?8:5;
        public int HarvestCarryBonus=>Has(Technology.Logistics)?2:0;
        public int WorkshopBatchBonus=>Has(Technology.WorkshopOrganization)?1:0;
        public int FarmYield(BuildingDefinition d,int staff,int level)
        {
            int n=Mathf.Clamp(staff,0,d.workerSlots);
            return d.FoodForStaff(n,level)+(Has(Technology.CropRotation)&&d.workerRole==WorkerRole.Farmer?n:0);
        }
        public int TradeDiscount=>Has(Technology.TradeSpecialization)?15:Has(Technology.TradeAgreements)?10:0;
        public int TradeTotal(int buyPrice,int sellPrice,int count,bool buy)=>TradeTotalWithDiscount(buyPrice,sellPrice,count,buy,TradeDiscount);
        public static int TradeTotal(int buyPrice,int sellPrice,int count,bool buy,bool researched)
        {
            return TradeTotalWithDiscount(buyPrice,sellPrice,count,buy,researched?10:0);
        }
        public static int TradeTotalWithDiscount(int buyPrice,int sellPrice,int count,bool buy,int discount)
        {
            if(!buy)return sellPrice*count;
            int normal=buyPrice*count;
            // Round up the invoice; never reduce the buy price below the resale price plus one.
            return discount>0?Math.Max((sellPrice+1)*count,(int)(((long)normal*(100-discount)+99)/100)):normal;
        }
        public float WarriorDamageMultiplier=>(Has(Technology.MilitaryTheory)?1.05f:1f)*(Has(Technology.MilitarySpecialization)?1.10f:1f);
        public float EquipmentDamageMultiplier(bool equipped)=>equipped&&Has(Technology.WeaponCraft)?1.10f:1f;
        public float DamageMultiplier(bool equipped)=>WarriorDamageMultiplier*EquipmentDamageMultiplier(equipped);
        public int ExtraArmor(bool equipped)=>equipped&&Has(Technology.ArmorCraft)?5:0;
        public int Armor(WarriorKind kind,bool equipped)=>CombatRules.Armor(CombatRules.ClassOf(kind),equipped)+ExtraArmor(equipped);
        public float AttackInterval(WarriorKind kind)=>WarriorCombat.Interval(kind)/(WarriorCombat.Ranged(kind)&&Has(Technology.MarksmanTraining)?1.20f:1f);
        public float MilitaryRecoverySpeed=>(Has(Technology.FieldMedicine)?1.25f:1f)*(Has(Technology.MilitarySpecialization)?1.10f:1f);
        public float BuildingDamageMultiplier(DefenseKind kind)=>Has(Technology.FortificationEngineering)&&SiegeRules.Fortification(kind) ? .85f : 1f;
        public float TowerDamageMultiplier(TowerBranch branch)=>Has(Technology.SiegeDefense)&&(branch==TowerBranch.Ballista||branch==TowerBranch.Catapult)?1.15f:1f;
        public int WaterOutputBonus=>(Has(Technology.WaterEngineering)?4:0)+(Has(Technology.WelfareSpecialization)?4:0);
        public float CivilRecoverySpeed=>Has(Technology.CivilMedicine)?1.25f:1f;
        public int HeatCapacityBonus=>Has(Technology.ThermalInsulation)?2:0;
        public int ClothingFullComfort=>Has(Technology.ClothingQuality)?5:3;
        public int LeisureCapacityBonus=>(Has(Technology.PublicLeisure)?4:0)+(Has(Technology.WelfareSpecialization)?2:0);
        public float IllnessMultiplier=>Has(Technology.Hygiene) ? .8f:1f;
        public string Status=> $"Специализация: {SpecializationName}\nИзучено технологий: {OrdinaryCount}/{OrdinaryTotal}\nИсследования: {Points}/{BankLimit} оч. · +{Rate}/мин.\n"+(Active==Technology.None?"Нет выбранной технологии":$"{Find(Active).Name}: {Progress}/{Find(Active).Cost}");
        public static string Summary(BuildingDefinition d,int level)=>$"Исследования: {BasePerWorker(d,level)} оч. / мин. на учёного (без технологий)";
        internal void Capture(SettlementSnapshot s){s.researchPoints=Points;s.researchProgress=Progress;s.researchActive=(int)Active;s.researchCompleted=completed;}
        internal void Restore(SettlementSnapshot s){Points=s.researchPoints;Progress=s.researchProgress;Active=(Technology)s.researchActive;completed=s.researchCompleted;}
        public static void Invest(int bank,int progress,int cost,out int remaining,out int invested)
        {int take=Math.Min(bank,cost-progress);remaining=bank-take;invested=progress+take;}
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            int mask=KnownMask;
            if(s.researchPoints<0||s.researchPoints>BankLimit||s.researchProgress<0||(s.researchCompleted&~mask)!=0)return false;
            foreach(var d in Tree)if((s.researchCompleted&Bit(d.Id))!=0&&d.Requires!=Technology.None&&(s.researchCompleted&Bit(d.Requires))==0)return false;
            int specialization=s.researchCompleted&SpecializationMask;
            if((specialization&(specialization-1))!=0)return false;
            if(s.researchActive==0)return s.researchProgress==0;
            if(specialization!=0&&IsSpecialization((Technology)s.researchActive))return false;
            var a=Find((Technology)s.researchActive);
            return a!=null&&(s.researchCompleted&Bit(a.Id))==0&&s.researchProgress<a.Cost&&s.researchPoints==0&&(a.Requires==Technology.None||(s.researchCompleted&Bit(a.Requires))!=0);
        }
    }
}

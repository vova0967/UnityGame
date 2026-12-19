using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Population is allocated once per resident, independent of visual GameObjects.
    public sealed class SettlementEconomy
    {
        public const float CycleSeconds=60f; // Hidden economic minute; do not double production/upkeep intervals.
        public const int VisibleTicks=12, MinutesPerVisibleTick=2;
        public const int RaidPeriod=VisibleTicks*MinutesPerVisibleTick, BanditRaidMinute=RaidPeriod/2, BanditGraceCycles=4;
        public static bool IsMajorRaidMinute(int minute)=>minute>0&&minute%RaidPeriod==0;
        public static int CompletedVisibleTicks(int minute)=>Mathf.Max(0,minute)%RaidPeriod/MinutesPerVisibleTick;
        readonly WorldGrid grid;
        readonly List<FarmCycle> farms=new List<FarmCycle>();
        float elapsed, hudElapsed;
        readonly List<Resident> residents=new List<Resident>();
        readonly List<PlacedBuilding> housing=new List<PlacedBuilding>();
        readonly System.Random random=new System.Random(18371);
        public IReadOnlyList<Resident> People=>residents;
        public int Residents=>residents.Count;
        public int SickResidents {get {int n=0;foreach(var r in residents)if(r.Sick)n++;return n;}}
        public int HousingCapacity {get {int n=0;foreach(var b in housing)if(b)n+=b.HousingCapacity;return n;}}
        public int Occupants(PlacedBuilding b){int n=0;foreach(var r in residents)if(r.Dwelling==b)n++;return n;}
        public bool CanRemoveHousing(PlacedBuilding b)=>Residents<=HousingCapacity-b.HousingCapacity;
        public int HealthComfortSources {get {int n=0;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Definition.treatmentSlots>0)n++;return n;}}
        public int HealthComfortPenalty=>-2*SickResidents;
        public int DecorationComfort {get {int n=0;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Definition.category==BuildingCategory.Decoration)n+=b.Comfort;return n;}}
        public RationLevel Rations {get;private set;}=RationLevel.Normal;
        public decimal NextFoodDemand=>RationPolicy.Demand(Rations,Residents);
        public RationLevel LastRequestedRations {get;private set;}=RationLevel.Normal;
        public RationLevel LastServedRations {get;private set;}=RationLevel.Normal;
        public int RationComfort=>RationPolicy.EffectiveHappiness(Rations,LastServedRations,LastFoodDemand,LastFoodShortage);
        public decimal LastFoodDemand {get;private set;}
        public decimal LastFoodShortage {get;private set;}
        public MealComposition LastMeal {get;private set;}
        public bool LastDietRecorded {get;private set;}
        public int DietComfort=>grid.StartupComplete&&LastDietRecorded?DietQuality.Comfort(LastMeal,LastFoodDemand):0;
        public string DietStatus=>!grid.StartupComplete?"Разнообразие питания: после обучения":!LastDietRecorded?"Разнообразие питания: после следующего пайка":$"Рацион: еда {LastMeal.Ordinary:0.##} · хлеб {LastMeal.Bread:0.##} · мясо {LastMeal.Meat:0.##}\nКачество: {DietQuality.QualifyingTypes(LastMeal,LastFoodDemand)}/3 · Довольствие +{DietComfort}{(LastFoodShortage>0m?" (нехватка еды)":"")}";
        public int HungerPenalty=>RationPolicy.HungerPenalty(LastFoodDemand,LastFoodShortage);
        public SettlementDebuffs Debuffs {get;}=new SettlementDebuffs();
        int foodCursor,waterCursor,clothingCursor;
        void ServeClothing()
        {
            var eligible=new bool[Residents];int demand=0;
            for(int i=0;i<Residents;i++)if(!residents[i].HasClothing){eligible[i]=true;demand++;}
            int available=System.Math.Min(demand,grid.Stock.Get(ResourceStock.Clothing));
            if(available<=0||!grid.Stock.Debit(ResourceStock.Clothing,available,false))return;
            var served=ResidentSupply.AllocateSlots(eligible,available,ref clothingCursor);
            for(int i=0;i<Residents;i++)if(served[i])residents[i].HasClothing=true;
        }
        void RecordMeals()
        {
            decimal demand=RationPolicy.Rate(LastServedRations);
            var portions=ResidentSupply.AllocateMeals(Residents,demand,LastMeal,ref foodCursor);
            for(int i=0;i<Residents;i++)
            {var r=residents[i];r.MealRecorded=true;r.LastMealDemand=demand;r.LastMeal=portions[i];}
        }
        void RecordWater()
        {
            var eligible=new bool[Residents];for(int i=0;i<Residents;i++)eligible[i]=true;
            var served=ResidentSupply.AllocateSlots(eligible,LastWaterDemand-LastWaterShortage,ref waterCursor);
            for(int i=0;i<Residents;i++){residents[i].WaterRecorded=true;residents[i].WaterReceived=served[i];}
        }
        // Includes only people who still live here; arrivals after the last tick are unknown.
        public string SupplyStatus(PlacedBuilding home=null)
        {
            int count=0,mealKnown=0,full=0,waterKnown=0,water=0,clothed=0;
            decimal food=0,demand=0;
            foreach(var r in residents)
            {
                if(home&&r.Dwelling!=home)continue;count++;
                if(r.HasClothing)clothed++;
                if(r.MealRecorded){mealKnown++;if(r.FullMeal)full++;food+=r.LastMeal.Total;demand+=r.LastMealDemand;}
                if(r.WaterRecorded){waterKnown++;if(r.WaterReceived)water++;}
            }
            string ration=mealKnown==0?"нет данных":$"{food:0.##}/{demand:0.##} ед. · полный {full}/{mealKnown}";
            string drink=waterKnown==0?"нет данных":$"{water}/{waterKnown}";
            return $"Снабжение жителей (последний такт)\nЕда: {ration}\nВода: {drink} · Одежда: {clothed}/{count}"+(mealKnown<count?$"\nОжидают первого пайка / нет данных: {count-mealKnown}":"")+(waterKnown>0&&waterKnown<count?$"\nВода: ещё не учтены {count-waterKnown}":"");
        }
        public string PersonalSupplyStatus(Resident r)
        {
            string meal=r.MealRecorded?$"{r.LastMeal.Total:0.##}/{r.LastMealDemand:0.##} ед. ({(r.FullMeal?"полный":"неполный")})\nЕда {r.LastMeal.Ordinary:0.##} · хлеб {r.LastMeal.Bread:0.##} · мясо {r.LastMeal.Meat:0.##}":"нет данных до следующего такта";
            string water=r.WaterRecorded?(r.WaterReceived?"получена":"не получена"):"нет данных";
            if(!WaterRequired)water+=" (без штрафа)";
            string heat=!HeatRequired?"без штрафа":!r.MealRecorded||!r.WaterRecorded?"нет данных":r.HeatedLastMinute?"получено":"не получено";
            string rest=!grid.StartupComplete||!r.WaterRecorded?"нет данных":r.RestedLastMinute?"получен":"не получен";
            return $"Паёк: {meal}\nВода: {water}\nОдежда: {(r.HasClothing?"надета (защита от холода)":"нет")}\nТепло: {heat} · Отдых: {rest}"+(Temperature<=0?$"\nОценка риска болезни (текущее тепло/одежда): ×{ColdIllnessMultiplier(r):0.##}":"");
        }
        public int ClothedResidents {get {int n=0;foreach(var r in residents)if(r.HasClothing)n++;return n;}}
        public float ClothingComfort=>TextileProduction.ClothingComfort(ClothedResidents,Residents,Research.ClothingFullComfort);
        public int WaterMinutes {get;private set;}
        public int LastWaterDemand {get;private set;}
        public int LastWaterShortage {get;private set;}
        public int LastWaterProduction {get;private set;}
        public int WaterGraceRemaining=>Mathf.Max(0,WaterSupply.GraceMinutes-WaterMinutes);
        public bool WaterRequired=>grid.StartupComplete&&WaterMinutes>WaterSupply.GraceMinutes;
        public int WaterComfort=>WaterSupply.Comfort(LastWaterDemand,LastWaterShortage,WaterRequired);
        public string WaterStatus=>!grid.StartupComplete?"Вода: после обучения":$"Вода: {grid.Stock.Get(ResourceStock.Water)} · Нужно {Residents}/мин. · Добыча {WaterSupply.Projected(grid)}/мин.\n"+(WaterRequired?$"Последняя минута: {LastWaterDemand-LastWaterShortage}/{LastWaterDemand} · Добыто {LastWaterProduction} · Довольствие {WaterComfort:+0;-0;0}":WaterGraceRemaining>0?$"Льготный период: {WaterGraceRemaining} мин.":"Со следующего такта учитывается жажда");
        public int HeatMinutes {get;private set;}
        public int LastHeatDemand {get;private set;}
        public int LastHeatServed {get;private set;}
        public int LastHeatFuelDemand {get;private set;}
        public int LastHeatFuelUsed {get;private set;}
        public int HeatGraceRemaining=>Mathf.Max(0,HousingComfort.GraceMinutes-HeatMinutes);
        public bool HeatRequired=>grid.StartupComplete&&HeatMinutes>HousingComfort.GraceMinutes;
        public int HeatComfort=>HousingComfort.HeatBonus(LastHeatDemand,LastHeatServed,HeatRequired);
        // The hall is emergency housing, not a higher-quality residential building.
        public int HousingLevel(PlacedBuilding b)=>b&&b.Definition!=grid.townHall?b.Level:1;
        public float HomeComfort
        {
            get {if(!grid.StartupComplete||Residents==0)return 0;long sum=0;foreach(var r in residents)sum+=HousingComfort.Quality(HousingLevel(r.Dwelling));return (float)sum/Residents;}
        }
        public int Temperature => WinterSurvival.Temperature(Calendar,Weather.Kind);
        public int HeatFuelPercent => WinterSurvival.FuelPercent(Temperature);
        public float ColdIllnessMultiplier(Resident resident)=>WinterSurvival.IllnessMultiplier(Temperature,resident.HeatedLastMinute,resident.HasClothing,HeatRequired);
        public int HomeFuel(PlacedBuilding b)=>HousingComfort.Fuel(Occupants(b),HousingLevel(b),Research.HeatCapacityBonus,HeatFuelPercent);
        // Use the known weather schedule and current occupancy. No resource reservation or mutation.
        public long WinterFuelReserve
        {
            get
            {
                var date=Calendar;
                if(!date.Started)return 0;
                var minutesByFuel=new int[4];
                for(int minute=WinterSurvival.WinterStartMinute(date);minute<SettlementCalendar.MinutesPerSeason;minute++)
                {
                    minutesByFuel[(WinterSurvival.WinterFuelPercent(date,minute)-100)/50]++;
                }
                var occupancy=new Dictionary<PlacedBuilding,int>();
                foreach(var r in residents)
                {
                    if(!r.Dwelling)continue;
                    occupancy.TryGetValue(r.Dwelling,out int count);occupancy[r.Dwelling]=count+1;
                }
                long sum=0;
                foreach(var pair in occupancy)
                {
                    var b=pair.Key;
                    if(!b||!b.IsComplete)continue;
                    int level=HousingLevel(b),bonus=Research.HeatCapacityBonus;
                    for(int i=0;i<minutesByFuel.Length;i++)
                        if(minutesByFuel[i]>0)sum+=(long)minutesByFuel[i]*HousingComfort.Fuel(pair.Value,level,bonus,100+i*50);
                }
                return sum;
            }
        }
        public string WinterHeatStatus
        {
            get
            {
                if(!Calendar.Started)return "Отопление: после обучения.";
                long need=WinterFuelReserve;int stored=grid.Stock.Get(ResourceStock.Wood);
                string period=Calendar.Season==SettlementSeason.Winter?"До весны":"На зиму";
                return $"{WinterSurvival.TemperatureLabel(Temperature)} · расход топлива {HeatFuelPercent}%\nДерево: {NextHeatFuel}/мин. · {period.ToLowerInvariant()}: {stored}/{need} (не хватает {System.Math.Max(0L,need-stored)})\nОдежда: {ClothedResidents}/{Residents} · прогноз без добычи и стройки.";
            }
        }
        public int NextHeatFuel
        {
            get {int sum=0;int percent=HeatFuelPercent;foreach(var b in housing)if(b&&b.IsComplete)sum+=HousingComfort.Fuel(Occupants(b),HousingLevel(b),Research.HeatCapacityBonus,percent);return sum;}
        }
        public int WarmOccupants(PlacedBuilding b){int count=0;foreach(var r in residents)if(r.Dwelling==b&&r.HeatedLastMinute)count++;return count;}
        public string HeatStatus=>!grid.StartupComplete?"Отопление: после обучения":$"Жильё: комфорт +{HomeComfort:0.##} · {WinterSurvival.TemperatureLabel(Temperature)} · Дрова: {NextHeatFuel}/мин.\n"+(HeatRequired?$"Тепло: {LastHeatServed}/{LastHeatDemand} · Дерево {LastHeatFuelUsed}/{LastHeatFuelDemand} · Довольствие {HeatComfort:+0;-0;0}":HeatGraceRemaining>0?$"Льготный период отопления: {HeatGraceRemaining} мин.":"Со следующего такта расходуется дерево");
        public string HomeStatus(PlacedBuilding b)=>$"Комфорт жилья: +{HousingComfort.Quality(HousingLevel(b))} на жителя\nОтопление: {HomeFuel(b)} дерева/мин. (погода {HeatFuelPercent}% · {WinterSurvival.TemperatureLabel(Temperature)})"+(HeatRequired?$"\nПолучили тепло в прошлом такте: {WarmOccupants(b)}/{Occupants(b)}":"");
        void ServeHeating()
        {
            HeatMinutes=Mathf.Min(HousingComfort.GraceMinutes+1,HeatMinutes+1);
            if(!HeatRequired)return;
            var groups=new Dictionary<PlacedBuilding,List<Resident>>();
            foreach(var r in residents)
            {
                r.HeatedLastMinute=false;
                if(!r.Dwelling)continue;
                if(!groups.TryGetValue(r.Dwelling,out var list)){list=new List<Resident>();groups.Add(r.Dwelling,list);}list.Add(r);
            }
            var homes=new List<PlacedBuilding>();foreach(var b in housing)if(b&&b.IsComplete&&groups.ContainsKey(b))homes.Add(b);
            var occupancy=new int[homes.Count];var levels=new int[homes.Count];var warmed=new int[homes.Count];
            LastHeatDemand=Residents;LastHeatFuelDemand=0;LastHeatServed=0;
            int fuelPercent=HeatFuelPercent;
            for(int i=0;i<homes.Count;i++){occupancy[i]=groups[homes[i]].Count;levels[i]=HousingLevel(homes[i]);LastHeatFuelDemand+=HousingComfort.Fuel(occupancy[i],levels[i],Research.HeatCapacityBonus,fuelPercent);}
            LastHeatFuelUsed=HousingComfort.Allocate(occupancy,levels,Mathf.Min(LastHeatFuelDemand,grid.Stock.Get(ResourceStock.Wood)),CycleNumber,warmed,Research.HeatCapacityBonus,fuelPercent);
            if(LastHeatFuelUsed>0&&!grid.Stock.Debit(ResourceStock.Wood,LastHeatFuelUsed,false)){LastHeatFuelUsed=0;System.Array.Clear(warmed,0,warmed.Length);}
            for(int i=0;i<homes.Count;i++)
            {
                var people=groups[homes[i]];LastHeatServed+=warmed[i];
                // Rotate residents as well, so partial heating does not always serve the same people.
                for(int j=0;j<warmed[i];j++)people[(CycleNumber%people.Count+j)%people.Count].HeatedLastMinute=true;
            }
        }
        public int LastLeisureDemand {get;private set;}
        public int LastLeisureServed {get;private set;}
        int leisureCursor;
        public int LeisureDemand=>Residents-SickResidents;
        public int LeisureComfort=>grid.StartupComplete?LeisureService.Comfort(LastLeisureDemand,LastLeisureServed):0;
        public string LeisureStatus=>!grid.StartupComplete?"Отдых: после обучения":$"Отдых: мест {LeisureService.Projected(grid)}/мин. · здоровых жителей {LeisureDemand}\nПрошлый такт: {LastLeisureServed}/{LastLeisureDemand} · Довольствие +{LeisureComfort}";
        public int RestedOccupants(PlacedBuilding b){int count=0;foreach(var r in residents)if(r.Dwelling==b&&r.RestedLastMinute)count++;return count;}
        void ServeLeisure()
        {
            var eligible=new bool[Residents];var rested=new bool[Residents];LastLeisureDemand=0;
            for(int i=0;i<residents.Count;i++)if(!residents[i].Sick&&!residents[i].Dead){eligible[i]=true;LastLeisureDemand++;}
            LastLeisureServed=LeisureService.Allocate(eligible,LeisureService.Projected(grid),ref leisureCursor,rested);
            for(int i=0;i<residents.Count;i++)residents[i].RestedLastMinute=rested[i];
        }
        public float Happiness=>Mathf.Clamp(grid.baseHappiness+RationComfort+TaxComfort+HealthComfortPenalty+HealthComfortSources*5+DecorationComfort+HungerPenalty+Debuffs.HappinessPenalty+ClothingComfort+WaterComfort+DietComfort+HomeComfort+HeatComfort+LeisureComfort+SeasonalEvent.HappinessBonus,0,100);
        public static int CalculateHappiness(int baseline,int ration,int tax,int sick,int clinic,int decoration,int hunger,int temporary=0)=>Mathf.Clamp(baseline+ration+tax+sick+clinic+decoration+hunger+temporary,0,100);
        public static bool Bankrupt(int gold)=>gold < -500;
        public bool GameOver {get;private set;}
        public string DefeatReason {get;private set;}="Казна обанкротилась.";
        public void Lose(string reason){if(GameOver)return;DefeatReason=reason;GameOver=true;grid.Stock.Notify();}
        public int MainGameCycles {get;private set;}
        public SettlementDate Calendar => SettlementCalendar.FromClock(grid.StartupComplete,MainGameCycles,elapsed);
        public bool FieldsOpen => SeasonalAgriculture.FieldsOpen(Calendar);
        public WeatherState Weather => SettlementWeather.FromDate(Calendar);
        public SeasonalEventState SeasonalEvent => SeasonalEvents.FromDate(Calendar);
        // The climate factors are constant within a completed economic minute. Avoid
        // hashing weather/event schedules for every farm on every simulation frame.
        int climateMinute=-1, climateScale=1000000;
        bool climateStarted;WeatherKind lastClimate;
        public int FarmYield(BuildingDefinition definition,int staff,int level)
        {
            var sky=Weather.Kind;
            if(climateMinute!=MainGameCycles||climateStarted!=grid.StartupComplete||sky!=lastClimate)
            {
                var date=Calendar;
                lastClimate=sky;climateScale=SeasonalEvents.ClimateScale(date,sky,SeasonalEvents.FromDate(date).Active);
                climateMinute=MainGameCycles;climateStarted=grid.StartupComplete;
            }
            return SeasonalEvents.ApplyYield(Research.FarmYield(definition,staff,level),climateScale);
        }
        public string FieldClimateStatus => SeasonalAgriculture.FieldSummary(Calendar)+
            (FieldsOpen&&Calendar.Started?$" · Погода: {SettlementWeather.Name(Weather.Kind)} (×{Weather.YieldPercent/100f:0.##})":"")+
            (FieldsOpen&&SeasonalEvent.YieldPercent!=100?$"\nСобытие: {SeasonalEvents.Name(SeasonalEvent.Active)} (×{SeasonalEvent.YieldPercent/100f:0.##})":"");
        public string WinterReserveStatus => SeasonalAgriculture.ReserveSummary(Calendar,grid.Stock,NextFoodDemand);
        public int RaidCycle=>CompletedVisibleTicks(MainGameCycles)+1; // Current visible cell (1..12), used by trade.
        public int CompletedRaidCells=>grid.RaidActive&&IsMajorRaidMinute(MainGameCycles)?VisibleTicks:CompletedVisibleTicks(MainGameCycles);
        public int RaidCycleIndex=>MainGameCycles/RaidPeriod;
        internal void BeginMainGame(){MainGameCycles=0;elapsed=0;climateMinute=-1;}
        public int LastArrivals {get;private set;}
        public int LastDepartures {get;private set;}
        public int LastUpkeep {get;private set;}
        public int NextUpkeep {get {long n=0;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&IsOperating(b))n+=Mathf.Max(0,b.Definition.upkeepGold);return (int)System.Math.Min(n,int.MaxValue);}}
        // A completed tower is always operating; clinics and taverns require active staff.
        public bool IsOperating(PlacedBuilding b)=>b&&b.IsComplete&&(b.Definition.treatmentSlots<=0||grid.Workers!=null&&grid.Workers.ClinicOperating(b))&&(!LeisureService.IsRole(b.Definition.workerRole)||grid.StartupComplete&&b.Health>0&&LeisureDemand>0&&(grid.Workers?.ActiveStaff(b)??0)>0);
        public bool SetRations(RationLevel level){if(GameOver||!RationPolicy.Valid(level))return false;Rations=level;grid.Stock.Notify();return true;}
        internal void RemoveResident(Resident r,bool died=false)
        {
            if(r==null||!residents.Remove(r))return;
            r.Dead=true;
            if(died)Debuffs.ResidentDied(CycleNumber);
            grid.Stock.Notify();
        }
        // A food shortage already affects Happiness. Do not impose a second food-stock gate.
        public static double ArrivalChance(float happiness)
        {
            if(happiness<20)return 0.0;
            if(happiness<=50)return .30+(happiness-20)*.015;
            return .75+(System.Math.Min(happiness,100)-50)*.005;
        }
        public static int RollArrivals(float happiness,int vacant,System.Random random)
        {
            if(vacant<=0||happiness<20)return 0;
            double chance=ArrivalChance(happiness);
            int count=0;
            for(int i=0;i<vacant;i++)if(random.NextDouble()<chance)count++;
            // Avoid an empty migration tick in a reasonably attractive settlement.
            return happiness>=50?System.Math.Max(1,count):count;
        }
        void Migration(float happiness)
        {
            LastArrivals=LastDepartures=0;
            if(happiness<20)
            {
                // One departure per tick. Prefer a resident without a job or an active treatment.
                Resident leaving=null;foreach(var r in residents){if(leaving==null)leaving=r;if(r.Job==null&&!r.Sick){leaving=r;break;}}
                if(leaving!=null){if(grid.Workers!=null)grid.Workers.Depart(leaving);else RemoveResident(leaving);LastDepartures=1;}
                return;
            }
            int remaining=RollArrivals(happiness,HousingCapacity-Residents,random);
            foreach(var b in housing)
            {
                if(remaining==0)break;
                if(!b||!b.IsComplete)continue;
                int vacant=System.Math.Max(0,b.HousingCapacity-Occupants(b));
                int arrivals=System.Math.Min(vacant,remaining);
                for(int i=0;i<arrivals;i++)residents.Add(new Resident{Dwelling=b});
                LastArrivals+=arrivals;remaining-=arrivals;
            }
        }
        public bool HasTreasury {get;private set;}
        public TaxLevel Taxes {get;private set;}=TaxLevel.None;
        public int TaxComfort=>TaxPolicy.Happiness(Taxes,HasTreasury);
        public int LastTaxIncome {get;private set;}
        public int NextTaxIncome=>HasTreasury?TaxPolicy.Income(Taxes,Residents):0;
        public bool SetTaxLevel(TaxLevel level)
        {
            if(GameOver||!HasTreasury||!TaxPolicy.Valid(level))return false;
            Taxes=level;grid.Stock.Notify();return true;
        }
        public int Employed=>grid.Workers?.EmployedCount??0;
        public int FreeResidents {get {int n=0;foreach(var r in residents)if(r.Job==null&&!r.Sick)n++;return n;}}
        public int CycleNumber {get;private set;}
        public float SecondsUntilCycle=>Mathf.Max(0,CycleSeconds-elapsed);
        public ResearchService Research {get;}
        public SettlementEconomy(WorldGrid grid){this.grid=grid;Research=new ResearchService(grid);}
        public void Register(PlacedBuilding b)
        {
            if(b.HousingCapacity>0){housing.Add(b);if(b.Definition==grid.townHall)for(int i=0;i<Mathf.Min(4,b.HousingCapacity);i++)residents.Add(new Resident{Dwelling=b});}
            if(b.Definition.providesTaxOffice)HasTreasury=true;
            if(b.Definition==grid.townHall||b.StorageCapacity>0)grid.Stock.RegisterDepot(b,b.StorageCapacity+(b.Definition==grid.townHall?grid.townHallStorage:0),b.Definition==grid.townHall);
            if(b.Definition.workerRole==WorkerRole.Farmer)farms.Add(new FarmCycle(grid,b));
        }
        public void Unregister(PlacedBuilding b)
        {
            housing.Remove(b);
            for(int i=residents.Count-1;i>=0;i--)
            {
                var r=residents[i];if(r.Dwelling!=b)continue;
                PlacedBuilding newHome=null;foreach(var h in housing)if(h&&Occupants(h)<h.HousingCapacity){newHome=h;break;}
                if(newHome)r.Dwelling=newHome;else if(grid.Workers!=null)grid.Workers.Depart(r);else RemoveResident(r);
            }
            grid.Stock.RemoveDepot(b);
            farms.RemoveAll(f=>f.Building==b);
            if(b.Definition.providesTaxOffice)
            {
                HasTreasury=false;foreach(var other in grid.PlacedBuildings)if(other&&other.IsComplete&&other.Definition.providesTaxOffice)HasTreasury=true;
                if(!HasTreasury){Taxes=TaxLevel.None;LastTaxIncome=0;}
            }
        }
        internal int IndexOf(Resident resident)=>residents.IndexOf(resident);
        internal void Capture(SettlementSnapshot s,List<PlacedBuilding> buildings)
        {
            s.dietRecorded=LastDietRecorded;s.dietOrdinary=SettlementSnapshot.Decimal(LastMeal.Ordinary);s.dietBread=SettlementSnapshot.Decimal(LastMeal.Bread);s.dietMeat=SettlementSnapshot.Decimal(LastMeal.Meat);
            s.foodCursor=foodCursor;s.waterCursor=waterCursor;s.clothingCursor=clothingCursor;
            Research.Capture(s);
            s.leisureDemand=LastLeisureDemand;s.leisureServed=LastLeisureServed;s.leisureCursor=leisureCursor;
            s.heatMinutes=HeatMinutes;s.heatDemand=LastHeatDemand;s.heatServed=LastHeatServed;s.heatFuelDemand=LastHeatFuelDemand;s.heatFuelUsed=LastHeatFuelUsed;
            s.waterMinutes=WaterMinutes;s.waterDemand=LastWaterDemand;s.waterShortage=LastWaterShortage;s.waterProduction=LastWaterProduction;
            s.cycle=CycleNumber;s.mainCycles=MainGameCycles;s.elapsed=elapsed;s.rations=(int)Rations;s.taxes=(int)Taxes;s.lastRequested=(int)LastRequestedRations;s.lastServed=(int)LastServedRations;s.demand=SettlementSnapshot.Decimal(LastFoodDemand);s.shortage=SettlementSnapshot.Decimal(LastFoodShortage);s.lastTax=LastTaxIncome;s.lastUpkeep=LastUpkeep;s.lastArrivals=LastArrivals;s.lastDepartures=LastDepartures;Debuffs.Capture(s);
            foreach(var r in residents)s.residents.Add(new SaveResident{dwelling=buildings.IndexOf(r.Dwelling),clinic=r.InTreatment?buildings.IndexOf(r.Clinic):-1,sick=r.Sick,hasClothing=r.HasClothing,mealRecorded=r.MealRecorded,mealDemand=SettlementSnapshot.Decimal(r.LastMealDemand),mealOrdinary=SettlementSnapshot.Decimal(r.LastMeal.Ordinary),mealBread=SettlementSnapshot.Decimal(r.LastMeal.Bread),mealMeat=SettlementSnapshot.Decimal(r.LastMeal.Meat),waterRecorded=r.WaterRecorded,waterReceived=r.WaterReceived,heatedLastMinute=r.HeatedLastMinute,restedLastMinute=r.RestedLastMinute,treating=r.InTreatment,sickSeconds=r.SickSeconds,treatment=r.TreatmentSeconds,banditHealth=r.BanditHealth});
            foreach(var f in farms)f.Capture(s.buildings[buildings.IndexOf(f.Building)]);
        }
        internal void Restore(SettlementSnapshot s,List<PlacedBuilding> buildings)
        {
            LastDietRecorded=s.dietRecorded;LastMeal=LastDietRecorded?new MealComposition(SettlementSnapshot.Parse(s.dietOrdinary),SettlementSnapshot.Parse(s.dietBread),SettlementSnapshot.Parse(s.dietMeat)):default;
            foodCursor=s.foodCursor;waterCursor=s.waterCursor;clothingCursor=s.clothingCursor;
            Research.Restore(s);
            LastLeisureDemand=s.leisureDemand;LastLeisureServed=s.leisureServed;leisureCursor=s.leisureCursor;
            HeatMinutes=s.heatMinutes;LastHeatDemand=s.heatDemand;LastHeatServed=s.heatServed;LastHeatFuelDemand=s.heatFuelDemand;LastHeatFuelUsed=s.heatFuelUsed;
            WaterMinutes=s.waterMinutes;LastWaterDemand=s.waterDemand;LastWaterShortage=s.waterShortage;LastWaterProduction=s.waterProduction;
            CycleNumber=s.cycle;MainGameCycles=s.mainCycles;climateMinute=-1;elapsed=Mathf.Clamp(s.elapsed,0,CycleSeconds-.001f);Rations=(RationLevel)s.rations;Taxes=HasTreasury?(TaxLevel)s.taxes:TaxLevel.None;LastRequestedRations=(RationLevel)s.lastRequested;LastServedRations=(RationLevel)s.lastServed;LastFoodDemand=SettlementSnapshot.Parse(s.demand);LastFoodShortage=SettlementSnapshot.Parse(s.shortage);LastTaxIncome=s.lastTax;LastUpkeep=s.lastUpkeep;LastArrivals=s.lastArrivals;LastDepartures=s.lastDepartures;Debuffs.Restore(s);
            residents.Clear();foreach(var d in s.residents){var clinic=d.clinic>=0?buildings[d.clinic]:null;residents.Add(new Resident{Dwelling=buildings[d.dwelling],Sick=d.sick,HasClothing=d.hasClothing,MealRecorded=d.mealRecorded,LastMealDemand=d.mealRecorded?SettlementSnapshot.Parse(d.mealDemand):0m,LastMeal=d.mealRecorded?new MealComposition(SettlementSnapshot.Parse(d.mealOrdinary),SettlementSnapshot.Parse(d.mealBread),SettlementSnapshot.Parse(d.mealMeat)):default,WaterRecorded=d.waterRecorded,WaterReceived=d.waterRecorded&&d.waterReceived,HeatedLastMinute=d.heatedLastMinute,RestedLastMinute=d.restedLastMinute,SickSeconds=d.sickSeconds,Clinic=clinic,InTreatment=clinic&&d.treating,TreatmentSeconds=d.treatment,BanditHealth=d.banditHealth>0?Mathf.Min(50,d.banditHealth):50});}
            // Older saves may contain five residents in a level-one house. Rehouse into free beds without deleting people.
            foreach(var h in housing)
            {
                int excess=Occupants(h)-h.HousingCapacity;
                if(excess<=0)continue;
                foreach(var person in residents)
                {
                    if(excess<=0)break;if(person.Dwelling!=h)continue;
                    var destination=housing.Find(other=>other&&other!=h&&Occupants(other)<other.HousingCapacity);
                    if(!destination)break;person.Dwelling=destination;excess--;
                }
            }
            foreach(var f in farms)f.Restore(s.buildings[buildings.IndexOf(f.Building)]);
        }
        public string FarmStatus(PlacedBuilding b)
        {foreach(var farm in farms)if(farm.Building==b)return farm.Status;return "";}
        public void Tick(float dt)
        {
            if(dt<=0||GameOver||grid.RaidActive)return;
            // Step exactly to minute boundaries, so a completed harvest can feed residents on that tick.
            while(dt>0f)
            {
                float step=Mathf.Min(dt,CycleSeconds-elapsed);
                foreach(var farm in farms)farm.Tick(step);
                elapsed+=step;dt-=step;
                if(elapsed>=CycleSeconds-.0001f)
                {
                    elapsed=0;CycleNumber++;
                    TextileProduction.RunCycle(grid);
                    RefinedProduction.RunCycle(grid);
                    FoodProduction.RunCycle(grid);
                    SmithingProduction.RunCycle(grid);
                    ServeClothing();
                    LastRequestedRations=Rations;
                    LastServedRations=RationPolicy.Serve(grid.Stock,Rations,Residents,out var foodDemand,out var foodShortage,out var meal);
                    LastMeal=meal;LastDietRecorded=grid.StartupComplete;
                    LastFoodDemand=foodDemand;
                    LastFoodShortage=foodShortage;
                    RecordMeals();
                    if(grid.StartupComplete)
                    {
                        WaterMinutes=Mathf.Min(WaterSupply.GraceMinutes+1,WaterMinutes+1);
                        LastWaterDemand=Residents;LastWaterProduction=WaterSupply.Projected(grid);
                        LastWaterShortage=WaterSupply.Serve(grid.Stock,LastWaterDemand,LastWaterProduction);
                        RecordWater();
                        ServeHeating();
                        ServeLeisure();
                        Research.RunCycle();
                    }
                    LastTaxIncome=HasTreasury?TaxPolicy.Collect(grid.Stock,Taxes,Residents):0;
                    LastUpkeep=NextUpkeep;grid.Stock.ChargeUpkeep(LastUpkeep,false);
                    if(Bankrupt(grid.Stock.Get(ResourceStock.Gold)))
                    {Lose("Казна обанкротилась.");return;}
                    grid.Workers?.RollIllness();Migration(Happiness);
                    // The fifth tick still uses the penalty; the HUD recovers immediately after it.
                    Debuffs.CompleteCycle(CycleNumber);
                    if(grid.StartupComplete)
                    {
                        MainGameCycles++;
                        grid.Expeditions?.CompleteMinute();
                        // Apply the new season before a raid freezes the clock and field visuals.
                        if(MainGameCycles%SettlementCalendar.MinutesPerSeason==0)
                            foreach(var farm in farms)farm.RefreshAppearance();
                        if(IsMajorRaidMinute(MainGameCycles))grid.Raids?.StartRaid();else grid.Bandits?.OnCycle(MainGameCycles);
                    }
                    grid.Stock.Notify();
                    if(grid.RaidActive)return;
                }
            }
            hudElapsed+=Time.deltaTime;
            if(hudElapsed>=1){hudElapsed=0;grid.Stock.Notify();}
        }
    }
    // Placeholder field art is controlled by named Crop_ meshes; the gameplay clock is independent of art.
    public sealed class FarmCycle
    {
        readonly WorldGrid grid;
        public PlacedBuilding Building {get;}
        readonly List<Transform> crops=new List<Transform>();
        readonly List<Vector3> sizes=new List<Vector3>(), positions=new List<Vector3>();
        Transform cropModel;
        int visualStep=int.MinValue;
        double workSeconds, accruedFood;
        float progress => (float)workSeconds;
        int pendingHarvest=-1;
        string HarvestResource=>FoodProduction.HarvestResource(Building.Definition);
        int active;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        public string Status
        {
            get
            {
                if(pendingHarvest>=0)return $"Урожай готов: {pendingHarvest} ({ResourceStock.Name(HarvestResource)}). Нет места на складе";
                if(!grid.Economy.FieldsOpen)return workSeconds>0?$"Зимний покой. Сохранено: {progress/SettlementEconomy.CycleSeconds*100:0}% цикла":"Зимний покой. Посев весной";
                return active==0?"Ожидает работников / возобновления":$"{Phase} — {Mathf.CeilToInt(SettlementEconomy.CycleSeconds-progress)} сек.";
            }
        }
        string Phase=>progress<15?"Подготовка земли":progress<30?"Посев":progress<45?"Рост": "Сбор урожая";
        public FarmCycle(WorldGrid grid,PlacedBuilding building)
        {
            this.grid=grid;Building=building;
            UpdateVisuals();
        }
        void BindCropModel()
        {
            // The model factory installs the current visual as child zero. Ignore the
            // old model awaiting deferred Destroy and all scaffolding/entrance markers.
            Transform current=Building&&Building.transform.childCount>0?Building.transform.GetChild(0):null;
            if(cropModel==current)return;
            cropModel=current;crops.Clear();sizes.Clear();positions.Clear();visualStep=int.MinValue;
            if(!cropModel)return;
            foreach(var t in cropModel.GetComponentsInChildren<Transform>(true))if(t.name.StartsWith("Crop_",System.StringComparison.Ordinal))
            {crops.Add(t);sizes.Add(t.localScale);positions.Add(t.localPosition);}
        }
        public void Tick(float dt)
        {
            active=grid.Workers?.ActiveStaff(Building)??0;
            if(pendingHarvest>=0)
            {
                if(grid.Stock.Free>=pendingHarvest&&grid.Stock.Credit(HarvestResource,pendingHarvest)){workSeconds=0;accruedFood=0;pendingHarvest=-1;}
            }
            else if(active>0&&grid.Economy.FieldsOpen)
            {
                double step=System.Math.Min(dt,SettlementEconomy.CycleSeconds-workSeconds);
                workSeconds+=step;
                accruedFood+=grid.Economy.FarmYield(Building.Definition,active,Building.Level)*step/SettlementEconomy.CycleSeconds;
                if(workSeconds>=SettlementEconomy.CycleSeconds-.0001)
                {
                    workSeconds=SettlementEconomy.CycleSeconds;
                    pendingHarvest=(int)System.Math.Floor(accruedFood+.001);
                    if(grid.Stock.Free>=pendingHarvest&&grid.Stock.Credit(HarvestResource,pendingHarvest)){workSeconds=0;accruedFood=0;pendingHarvest=-1;}
                }
            }
            UpdateVisuals();
        }
        internal void Capture(SaveBuilding d){d.farmWork=workSeconds;d.farmFood=accruedFood;d.farmPending=pendingHarvest;}
        internal void Restore(SaveBuilding d){workSeconds=d.farmWork;accruedFood=d.farmFood;pendingHarvest=d.farmPending;UpdateVisuals();}
        internal void RefreshAppearance()=>UpdateVisuals();
        void UpdateVisuals()
        {
            BindCropModel();
            bool winter=!grid.Economy.FieldsOpen;
            // No repeated transform/material writes during winter or idle periods.
            int step=winter?-1:Mathf.FloorToInt(progress*10f);
            if(step==visualStep)return;
            visualStep=step;
            // Preparation: bare earth. Sowing: seedlings appear. Growth: green crops rise.
            // Harvest: ripe crops progressively disappear from the field.
            float grown=progress<15?0:progress<30?.12f:progress<45?Mathf.Lerp(.12f,1,(progress-30)/15):1;
            float cut=progress<45?0:Mathf.Clamp01((progress-45)/15);
            for(int i=0;i<crops.Count;i++)
            {
                var t=crops[i];if(!t)continue;
                bool show=!winter && grown>0 && (progress<45 || (i+1f)/crops.Count>cut);
                if(t.gameObject.activeSelf!=show)t.gameObject.SetActive(show);
                if(!show)continue;
                var s=sizes[i];var pos=positions[i];t.localScale=new Vector3(s.x,s.y*grown,s.z);t.localPosition=new Vector3(pos.x,pos.y-s.y*(1-grown)*.5f,pos.z);
                var renderer=t.GetComponent<Renderer>();if(renderer){renderer.GetPropertyBlock(block);block.SetColor("_BaseColor",progress<45?new Color(.63f,1f,.60f):Color.white);renderer.SetPropertyBlock(block);}
            }

        }
    }
}

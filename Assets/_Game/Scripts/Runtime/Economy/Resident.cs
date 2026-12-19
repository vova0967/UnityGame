namespace CityBuilder
{
    public sealed class Resident
    {
        public PlacedBuilding Dwelling {get;internal set;}
        public bool HasClothing {get;internal set;}
        public bool MealRecorded {get;internal set;}
        public decimal LastMealDemand {get;internal set;}
        public MealComposition LastMeal {get;internal set;}
        public bool FullMeal=>MealRecorded&&LastMeal.Total>=LastMealDemand;
        public bool WaterRecorded {get;internal set;}
        public bool WaterReceived {get;internal set;}
        public bool HeatedLastMinute {get;internal set;}
        public bool RestedLastMinute {get;internal set;}
        public int ClothingComfort=>HasClothing?3:0;
        public bool Sick {get;internal set;}
        public float SickSeconds {get;internal set;}
        public bool Dead {get;internal set;}
        internal float BanditHealth=50;
        internal WorkerService.Worker Job;
        internal WorkerService.Worker PatientActor;
        internal WorkerService.Worker Escort;
        internal PlacedBuilding Clinic;
        internal bool InTreatment;
        internal float TreatmentSeconds;
    }
}

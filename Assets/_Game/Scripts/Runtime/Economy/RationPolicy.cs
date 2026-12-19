namespace CityBuilder
{
    public enum RationLevel { VeryLow, Low, Normal, Increased, Double }
    public static class RationPolicy
    {
        static readonly decimal[] Rates={.25m,.5m,1m,1.5m,2m};
        static readonly int[] Comfort={-20,-10,0,10,25};
        static readonly string[] Names={"Крайне малый паёк","Малый паёк","Нормальный паёк","Повышенный паёк","Двойной паёк"};
        public static bool Valid(RationLevel level)=>(int)level>=0&&(int)level<Rates.Length;
        public static decimal Rate(RationLevel level)=>Rates[Valid(level)?(int)level:2];
        public static int Happiness(RationLevel level)=>Comfort[Valid(level)?(int)level:2];
        // Positive comfort is earned by a fully served meal, not by selecting a policy.
        public static int EffectiveHappiness(RationLevel level,RationLevel servedLevel,decimal servedDemand,decimal shortage)
        {
            int comfort=Happiness(level);
            if(comfort<=0)return comfort;
            return level==servedLevel&&servedDemand>0m&&shortage==0m?comfort:0;
        }
        // A premium ration is optional; when it cannot be fully supplied, serve only the normal ration.
        public static RationLevel Serve(ResourceStock stock,RationLevel requested,int residents,out decimal demand,out decimal shortage)
            =>Serve(stock,requested,residents,out demand,out shortage,out _);
        public static RationLevel Serve(ResourceStock stock,RationLevel requested,int residents,out decimal demand,out decimal shortage,out MealComposition meal)
        {
            var served=Valid(requested)?requested:RationLevel.Normal;
            if(Rate(served)>Rate(RationLevel.Normal)&&stock.AvailableFood<Demand(served,residents))
                served=RationLevel.Normal;
            demand=Demand(served,residents);
            meal=stock.ConsumeBalancedFood(demand,false);
            shortage=demand-meal.Total;
            return served;
        }
        public static int HungerPenalty(decimal demand,decimal shortage)=>demand>0m?(int)-System.Math.Ceiling(40m*shortage/demand):0;
        public static string Name(RationLevel level)=>Names[Valid(level)?(int)level:2];
        public static decimal Demand(RationLevel level,int residents)=>Rate(level)*System.Math.Max(0,residents);
    }
}

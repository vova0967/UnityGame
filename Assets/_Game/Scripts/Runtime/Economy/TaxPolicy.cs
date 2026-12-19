using System;
namespace CityBuilder
{
    public enum TaxLevel { None, Low, Moderate, High, Unbearable }
    public static class TaxPolicy
    {
        static readonly decimal[] Rates={0m,1m,2m,4.5m,7.5m};
        static readonly string[] Names={"Нет налогов","Низкие налоги","Нормальные налоги","Повышенные налоги","Высокие налоги"};
        static readonly int[] Comfort={5,-5,-10,-20,-30};
        public static int Happiness(TaxLevel level,bool hasTreasury=true)=>!hasTreasury?Comfort[(int)TaxLevel.None]:Valid(level)?Comfort[(int)level]:0;
        public static bool Valid(TaxLevel level)=>(int)level>=0&&(int)level<Rates.Length;
        public static decimal Rate(TaxLevel level)=>Valid(level)?Rates[(int)level]:0;
        public static string Name(TaxLevel level)=>Valid(level)?Names[(int)level]:Names[0];
        public static int Income(TaxLevel level,int residents)=>(int)Math.Min(int.MaxValue,Math.Max(0,residents)*Rate(level));
        public static int Collect(ResourceStock stock,TaxLevel level,int residents)
        {
            if(stock==null)return 0;
            int amount=(int)Math.Min(Income(level,residents),(long)int.MaxValue-stock.Get(ResourceStock.Gold));
            return amount>0&&stock.Credit(ResourceStock.Gold,amount)?amount:0;
        }
    }
}

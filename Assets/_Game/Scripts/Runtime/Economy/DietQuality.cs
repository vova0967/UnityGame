using System;
namespace CityBuilder
{
    public readonly struct MealComposition
    {
        public readonly decimal Ordinary,Bread,Meat;
        public MealComposition(decimal ordinary,decimal bread,decimal meat){Ordinary=ordinary;Bread=bread;Meat=meat;}
        public decimal Total=>Ordinary+Bread+Meat;
    }
    public static class DietQuality
    {
        public const int BonusPerAdditionalType=5;
        public const decimal MinimumShare=.20m,MinimumPortion=1m;
        // Equal shares whenever stocks permit. Round specialty portions down and
        // distribute the remaining whole units before opening a fractional portion.
        public static MealComposition Plan(decimal demand,decimal food,decimal bread,decimal meat)
        {
            food=Math.Max(0,food);bread=Math.Max(0,bread);meat=Math.Max(0,meat);
            decimal total=Math.Min(Math.Max(0,demand),food+bread+meat);
            decimal lo=Math.Min(food,Math.Min(bread,meat)),hi=Math.Max(food,Math.Max(bread,meat)),mid=food+bread+meat-lo-hi;
            decimal share=total/3m;
            if(lo<share){share=(total-lo)/2m;if(mid<share)share=total-lo-mid;}
            decimal targetBread=Math.Min(bread,share),targetMeat=Math.Min(meat,share);
            decimal b=Math.Floor(targetBread),m=Math.Floor(targetMeat);
            decimal f=Math.Min(food,Math.Min(total-b-m,Math.Floor(share*4m)/4m));
            decimal left=total-f-b-m;
            // At most one extra whole unit per specialty after rounding.
            if(targetMeat-m>targetBread-b){AddWhole(ref m,meat,targetMeat,ref left);AddWhole(ref b,bread,targetBread,ref left);}
            else {AddWhole(ref b,bread,targetBread,ref left);AddWhole(ref m,meat,targetMeat,ref left);}
            decimal add=Math.Min(left,food-f);f+=add;left-=add;
            add=Math.Min(left,bread-b);b+=add;left-=add;
            add=Math.Min(left,meat-m);m+=add;
            return new MealComposition(f,b,m);
        }
        static void AddWhole(ref decimal portion,decimal available,decimal target,ref decimal left)
        {if(left>=1m&&available-portion>=1m&&target>portion){portion+=1m;left-=1m;}}
        public static int QualifyingTypes(MealComposition meal,decimal demand)
        {
            if(demand<=0m||meal.Total!=demand)return 0;
            decimal threshold=Math.Max(MinimumPortion,demand*MinimumShare);
            return (meal.Ordinary>=threshold?1:0)+(meal.Bread>=threshold?1:0)+(meal.Meat>=threshold?1:0);
        }
        public static int Comfort(MealComposition meal,decimal demand)=>Math.Max(0,QualifyingTypes(meal,demand)-1)*BonusPerAdditionalType;
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(!s.dietRecorded)return true; // previous versions have no composition history
            decimal food=SettlementSnapshot.Parse(s.dietOrdinary),bread=SettlementSnapshot.Parse(s.dietBread),meat=SettlementSnapshot.Parse(s.dietMeat);
            decimal demand=SettlementSnapshot.Parse(s.demand),shortage=SettlementSnapshot.Parse(s.shortage);
            return food>=0m&&bread>=0m&&meat>=0m&&shortage>=0m&&shortage<=demand&&food+bread+meat==demand-shortage;
        }
    }
}

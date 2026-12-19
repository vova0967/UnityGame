using System;
namespace CityBuilder
{
    // Distribution of already consumed resources. No stock mutation in these helpers.
    public static class ResidentSupply
    {
        public const decimal PortionStep=.25m;
        static int Start(int cursor,int count)=>count==0?0:Math.Max(0,cursor)%count;
        // Equal total portions first, then spread each food type across those portions.
        // The extra quarter(s) and the first product rotate between residents.
        public static MealComposition[] AllocateMeals(int count,decimal demandPerPerson,MealComposition meal,ref int cursor)
        {
            if(count<0||demandPerPerson<0||meal.Ordinary<0||meal.Bread<0||meal.Meat<0||meal.Total>count*demandPerPerson)throw new ArgumentException("Meal allocation");
            var result=new MealComposition[count];
            if(count==0){cursor=0;return result;}
            int start=Start(cursor,count);
            decimal common=Math.Min(demandPerPerson,Math.Floor(meal.Total/count/PortionStep)*PortionStep);
            var room=new decimal[count];for(int i=0;i<count;i++)room[i]=common;
            decimal extra=meal.Total-common*count;
            // Normally a single sweep; exact decimal remnants from legacy saves are supported.
            for(int j=0;extra>0&&j<count;j++)
            {
                int i=(start+j)%count;decimal add=Math.Min(extra,Math.Min(PortionStep,demandPerPerson-room[i]));room[i]+=add;extra-=add;
            }
            // Arbitrary non-quarter demand is also supported by the final capacity sweep.
            for(int j=0;extra>0&&j<count;j++)
            {int i=(start+j)%count;decimal add=Math.Min(extra,demandPerPerson-room[i]);room[i]+=add;extra-=add;}
            var ordinary=new decimal[count];var bread=new decimal[count];var meat=new decimal[count];
            int next=start;
            Fill(meal.Ordinary,room,ordinary,ref next);
            Fill(meal.Bread,room,bread,ref next);
            Fill(meal.Meat,room,meat,ref next);
            for(int i=0;i<count;i++)result[i]=new MealComposition(ordinary[i],bread[i],meat[i]);
            cursor=(start+1)%count;
            return result;
        }
        static void Fill(decimal amount,decimal[] room,decimal[] output,ref int next)
        {
            int n=room.Length,empty=0;
            while(amount>0&&empty<n)
            {
                int i=next;next=(next+1)%n;
                decimal portion=Math.Min(amount,Math.Min(PortionStep,room[i]));
                if(portion<=0){empty++;continue;}
                empty=0;output[i]+=portion;room[i]-=portion;amount-=portion;
            }
            if(amount!=0)throw new InvalidOperationException("Meal capacity mismatch");
        }
        public static bool[] AllocateSlots(bool[] eligible,int available,ref int cursor)
        {
            if(eligible==null)throw new ArgumentNullException(nameof(eligible));
            var served=new bool[eligible.Length];int n=eligible.Length;cursor=Start(cursor,n);
            for(int scanned=0;scanned<n&&available>0;scanned++)
            {
                int i=cursor;cursor=(cursor+1)%n;
                if(!eligible[i])continue;served[i]=true;available--;
            }
            return served;
        }
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s==null||s.residents==null||s.foodCursor<0||s.waterCursor<0||s.clothingCursor<0)return false;
            foreach(var r in s.residents)
            {
                if(r==null||r.waterReceived&&!r.waterRecorded)return false;
                if(!r.mealRecorded)continue;
                decimal demand,f,b,m;
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                var style=System.Globalization.NumberStyles.Number;
                if(!decimal.TryParse(r.mealDemand,style,culture,out demand)||!decimal.TryParse(r.mealOrdinary,style,culture,out f)||!decimal.TryParse(r.mealBread,style,culture,out b)||!decimal.TryParse(r.mealMeat,style,culture,out m))return false;
                if(demand<0||demand>2||f<0||b<0||m<0||f>demand||b>demand||m>demand||f+b+m>demand)return false;
            }
            return true;
        }
    }
}

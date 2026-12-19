using System;
using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // One unit of existing wood heats a group of residents. Occupied homes only.
    public static class HousingComfort
    {
        public const int GraceMinutes=4, FullHeatBonus=5, ColdPenalty=15;
        public static int Quality(int level)=>2*(Mathf.Clamp(level,1,5)-1);
        public static int PeoplePerWood(int level,int researchBonus=0)=>3+Mathf.Clamp(level,1,5)+Mathf.Max(0,researchBonus);
        // Preserve the original ratio at 100%; round up once per household, not per person.
        public static int Fuel(int people,int level,int researchBonus=0,int fuelPercent=100)
        {
            if(fuelPercent==0)return 0;
            long capacity=100L*PeoplePerWood(level,researchBonus);
            return people<=0?0:(int)Math.Min(int.MaxValue,((long)people*SafeFuelPercent(fuelPercent)+capacity-1)/capacity);
        }
        static int SafeFuelPercent(int percent)=>Mathf.Clamp(percent,100,250);
        public static int WarmedByFuel(int fuel,int level,int researchBonus=0,int fuelPercent=100)
            =>fuelPercent==0?int.MaxValue:(int)Math.Min(int.MaxValue,100L*Math.Max(0,fuel)*PeoplePerWood(level,researchBonus)/SafeFuelPercent(fuelPercent));
        public static int HeatBonus(int demand,int warmed,bool enabled)
        {
            if(!enabled||demand<=0)return 0;
            warmed=Mathf.Clamp(warmed,0,demand);
            return warmed==demand?FullHeatBonus:-(int)Math.Ceiling((decimal)ColdPenalty*(demand-warmed)/demand);
        }
        // Rotate priority between homes each minute; each pass distributes one fuel
        // unit to each occupied home before any home receives its next unit.
        public static int Allocate(int[] occupancy,int[] levels,int budget,int offset,int[] warmed,int researchBonus=0,int fuelPercent=100)
        {
            if(occupancy==null||levels==null||warmed==null||occupancy.Length!=levels.Length||occupancy.Length!=warmed.Length)throw new ArgumentException("Housing arrays");
            Array.Clear(warmed,0,warmed.Length);
            int count=occupancy.Length,used=0;
            if(fuelPercent==0){for(int i=0;i<count;i++)warmed[i]=Math.Max(0,occupancy[i]);return 0;}
            if(count==0||budget<=0)return 0;
            int start=(offset%count+count)%count;
            var delivered=new int[count];
            while(used<budget)
            {
                bool progress=false;
                for(int i=0;i<count&&used<budget;i++)
                {
                    int index=(start+i)%count;
                    if(warmed[index]>=occupancy[index])continue;
                    delivered[index]++;
                    warmed[index]=Math.Min(occupancy[index],WarmedByFuel(delivered[index],levels[index],researchBonus,fuelPercent));used++;progress=true;
                }
                if(!progress)break;
            }
            return used;
        }
        internal static bool ValidSnapshot(SettlementSnapshot s)=>s.heatMinutes>=0&&s.heatMinutes<=GraceMinutes+1&&s.heatDemand>=0&&s.heatServed>=0&&s.heatServed<=s.heatDemand&&s.heatFuelDemand>=0&&s.heatFuelUsed>=0&&s.heatFuelUsed<=s.heatFuelDemand&&(s.heatMinutes>GraceMinutes||s.heatDemand==0&&s.heatServed==0&&s.heatFuelDemand==0&&s.heatFuelUsed==0);
    }
}

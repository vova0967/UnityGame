using System;
using UnityEngine;
namespace CityBuilder
{
    // Optional recreation. Residents can receive at most one service per economic minute.
    public static class LeisureService
    {
        public const int FullComfort=10, BaseCapacityPerWorker=8;
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.TavernKeeper;
        public static int PerWorker(BuildingDefinition d,int level,int researchBonus=0)=>BaseCapacityPerWorker+d.ProductionBonus(level)+Mathf.Max(0,researchBonus);
        public static int Capacity(BuildingDefinition d,int level,int staff,int researchBonus=0)=>d&&IsRole(d.workerRole)&&d.ValidLevel(level)?Mathf.Clamp(staff,0,d.workerSlots)*PerWorker(d,level,researchBonus):0;
        public static int Projected(WorldGrid grid)
        {
            if(!grid.StartupComplete||grid.RaidActive)return 0;
            long total=0;
            foreach(var b in grid.PlacedBuildings)
                if(b&&b.IsComplete&&b.Health>0&&IsRole(b.Definition.workerRole))total+=Capacity(b.Definition,b.Level,grid.Workers?.ActiveStaff(b)??0,grid.Economy.Research.LeisureCapacityBonus);
            return (int)Math.Min(int.MaxValue,total);
        }
        public static int Comfort(int demand,int served)=>demand<=0?0:(int)((long)FullComfort*Mathf.Clamp(served,0,demand)/demand);
        // Cursor is a resident index, not a tavern index. Scan each resident at most once.
        public static int Allocate(bool[] eligible,int capacity,ref int cursor,bool[] rested)
        {
            if(eligible==null||rested==null||eligible.Length!=rested.Length)throw new ArgumentException("Leisure arrays");
            Array.Clear(rested,0,rested.Length);
            int n=eligible.Length,served=0;
            if(n==0){cursor=0;return 0;}
            cursor=Math.Max(0,cursor)%n;
            for(int scanned=0;scanned<n&&served<capacity;scanned++)
            {
                int i=cursor;cursor=(cursor+1)%n;
                if(!eligible[i])continue;
                rested[i]=true;served++;
            }
            return served;
        }
        public static string Summary(BuildingDefinition d,int level,int researchBonus=0)=>$"Отдых: {PerWorker(d,level,researchBonus)} жителей / мин. на трактирщика";
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            int n=grid.Workers?.ActiveStaff(b)??0;
            return $"Трактирщики на месте: {n}/{b.DesiredStaff}\nМеста для отдыха: {Capacity(b.Definition,b.Level,n,grid.Economy.Research.LeisureCapacityBonus)}/{Capacity(b.Definition,b.Level,b.Definition.workerSlots,grid.Economy.Research.LeisureCapacityBonus)} / мин.\nОбщая сеть развлечений, без расхода продовольствия.\n"+grid.Economy.LeisureStatus;
        }
        internal static bool ValidSnapshot(SettlementSnapshot s)=>s.leisureDemand>=0&&s.leisureServed>=0&&s.leisureServed<=s.leisureDemand&&s.leisureCursor>=0;
    }
}

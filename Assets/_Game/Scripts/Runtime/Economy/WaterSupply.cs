using UnityEngine;
namespace CityBuilder
{
    // Fresh water serves residents directly before the remainder enters the shared depots.
    // This prevents a full warehouse from shutting off a working well.
    public static class WaterSupply
    {
        public const int GraceMinutes=4, ReserveMinutes=2, MaximumPenalty=30, FullComfort=5;
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.WaterCarrier;
        public static int PerWorker(BuildingDefinition d,int level,int researchBonus=0)=>16+d.ProductionBonus(level)+Mathf.Max(0,researchBonus);
        public static int Output(BuildingDefinition d,int level,int staff,int researchBonus=0)=>d&&IsRole(d.workerRole)&&d.ValidLevel(level)?Mathf.Clamp(staff,0,d.workerSlots)*PerWorker(d,level,researchBonus):0;
        public static int Projected(WorldGrid grid)
        {
            if(grid.RaidActive)return 0;
            long total=0;
            foreach(var b in grid.PlacedBuildings)
                if(b&&b.IsComplete&&b.Health>0&&IsRole(b.Definition.workerRole))total+=Output(b.Definition,b.Level,grid.Workers?.ActiveStaff(b)??0,grid.Economy.Research.WaterOutputBonus);
            return (int)System.Math.Min(int.MaxValue,total);
        }
        public static int Comfort(int demand,int shortage,bool enabled)
        {
            if(!enabled||demand<=0)return 0;
            return shortage<=0?FullComfort:-(int)System.Math.Ceiling((decimal)MaximumPenalty*System.Math.Min(demand,shortage)/demand);
        }
        // Returns the number of unserved residents. A capped automatic reserve protects space for other materials.
        public static int Serve(ResourceStock stock,int residents,int fresh)
        {
            int demand=System.Math.Max(0,residents);fresh=System.Math.Max(0,fresh);
            int servedFresh=System.Math.Min(demand,fresh);
            int stored=System.Math.Min(demand-servedFresh,stock.Get(ResourceStock.Water));
            if(stored>0)stock.Debit(ResourceStock.Water,stored,false);
            long room=System.Math.Max(0L,(long)demand*ReserveMinutes-stock.Get(ResourceStock.Water));
            int reserve=(int)System.Math.Min(System.Math.Min(room,stock.Free),fresh-servedFresh);
            if(reserve>0)stock.CreditBatch(new System.Collections.Generic.Dictionary<string,int>{{ResourceStock.Water,reserve}},false);
            return demand-servedFresh-stored;
        }
        public static string Summary(BuildingDefinition d,int level,int researchBonus=0)=>$"Вода: {PerWorker(d,level,researchBonus)} ед. / мин. на водоноса";
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            int n=grid.Workers?.ActiveStaff(b)??0;
            return $"Водоносы: {n}/{b.DesiredStaff}\nДобыча: {Output(b.Definition,b.Level,n,grid.Economy.Research.WaterOutputBonus)} ед. / мин.\nЗапас воды: {grid.Stock.Get(ResourceStock.Water)} · Потребность: {grid.Economy.Residents}/мин.\nСначала вода жителям, избыток — в хранилища (запас до двух минут).";
        }
    }
}

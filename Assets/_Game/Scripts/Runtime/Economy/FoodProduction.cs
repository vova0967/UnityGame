using UnityEngine;
namespace CityBuilder
{
    // Grain uses the existing FarmCycle (including pending harvest and field routing).
    // Workshops operate in dependency order at every economic minute.
    public static class FoodProduction
    {
        public const string GrainFieldId="grain_field", MillId="grain_mill", BakeryId="bakery";
        public static string HarvestResource(BuildingDefinition d)=>d&&d.id==GrainFieldId?ResourceStock.Grain:ResourceStock.Food;
        public static bool IsWorkshop(WorkerRole role)=>role==WorkerRole.Miller||role==WorkerRole.Baker;
        public static string Input(WorkerRole role)=>role==WorkerRole.Miller?ResourceStock.Grain:ResourceStock.Flour;
        public static string Output(WorkerRole role)=>role==WorkerRole.Miller?ResourceStock.Flour:ResourceStock.Bread;
        public const int InputCost=2;
        public static int BatchOutput(WorkerRole role)=>role==WorkerRole.Miller?2:5;
        public static int BatchesPerWorker(BuildingDefinition d,int level)=>3+d.ProductionBonus(level);
        public static int BatchLimit(BuildingDefinition d,int level,int staff)=>Mathf.Clamp(staff,0,d.workerSlots)*BatchesPerWorker(d,level);
        public static int ProduceForStaff(ResourceStock stock,BuildingDefinition d,int level,int staff)
        {
            if(stock==null||!d||!IsWorkshop(d.workerRole)||!d.ValidLevel(level))return 0;
            var role=d.workerRole;int done=0,limit=BatchLimit(d,level,staff);
            for(int i=0;i<limit;i++)
            {
                if(!stock.TryConvert(Input(role),InputCost,Output(role),BatchOutput(role)))break;
                done++;
            }
            return done;
        }
        static readonly WorkerRole[] Order={WorkerRole.Miller,WorkerRole.Baker};
        public static void RunCycle(WorldGrid grid)
        {
            if(grid.RaidActive)return;
            foreach(var role in Order)foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Health<=0||b.Definition.workerRole!=role)continue;
                ProduceForStaff(grid.Stock,b.Definition,b.Level,grid.Workers?.ActiveStaff(b)??0);
            }
        }
        public static string Summary(BuildingDefinition d,int level)=>$"До {BatchesPerWorker(d,level)*BatchOutput(d.workerRole)} ед. / мин. на рабочего ({ResourceStock.Name(Output(d.workerRole))})";
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            var d=b.Definition;var role=d.workerRole;int staff=grid.Workers?.ActiveStaff(b)??0;
            int batches=BatchLimit(d,b.Level,staff);string input=Input(role),output=Output(role);
            return $"Активных работников: {staff}/{b.DesiredStaff}\nРецепт: {InputCost} × {ResourceStock.Name(input)} → {BatchOutput(role)} × {ResourceStock.Name(output)}\nЗа минуту: до {batches*BatchOutput(role)} ед. продукции (сырьё: до {batches*InputCost})\nЗапасы: {ResourceStock.Name(input)} {grid.Stock.Get(input)} · {ResourceStock.Name(output)} {grid.Stock.Get(output)}"+(role==WorkerRole.Baker?"\n1 хлеб = 1 единица еды при выдаче пайка.":"");
        }
        // HUD is a capacity estimate, like the existing farm income display. No stock mutations.
        public static int ProjectedBread(WorldGrid grid)
        {
            long grain=grid.Stock.Get(ResourceStock.Grain), flour=grid.Stock.Get(ResourceStock.Flour), millBatches=0,bakeBatches=0;
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Health<=0)continue;
                var d=b.Definition;int n=grid.Workers?.ActiveStaff(b)??0;
                if(d.id==GrainFieldId)grain+=grid.Economy.FarmYield(d,n,b.Level);
                else if(d.workerRole==WorkerRole.Miller)millBatches+=BatchLimit(d,b.Level,n);
                else if(d.workerRole==WorkerRole.Baker)bakeBatches+=BatchLimit(d,b.Level,n);
            }
            flour+=System.Math.Min(millBatches,grain/InputCost)*BatchOutput(WorkerRole.Miller);
            return (int)System.Math.Min(int.MaxValue,System.Math.Min(bakeBatches,flour/InputCost)*BatchOutput(WorkerRole.Baker));
        }
    }
}

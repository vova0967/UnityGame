using UnityEngine;
namespace CityBuilder
{
    // Same one-minute workplace production model as textile workshops.
    public static class RefinedProduction
    {
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.Sawyer||role==WorkerRole.BlockMason;
        public static string Input(WorkerRole role)=>role==WorkerRole.Sawyer?ResourceStock.Wood:ResourceStock.Stone;
        public static string Output(WorkerRole role)=>role==WorkerRole.Sawyer?ResourceStock.Planks:ResourceStock.StoneBlocks;
        public static int InputCost(WorkerRole role)=>role==WorkerRole.Sawyer?3:4;
        public const int BatchOutput=2;
        public static int BatchesPerWorker(BuildingDefinition d,int level)=>1+d.ProductionBonus(level);
        public static int ProduceForStaff(ResourceStock stock,BuildingDefinition d,int level,int staff,int inputDiscount=0,int batchBonus=0)
        {
            if(stock==null||!d||!IsRole(d.workerRole)||!d.ValidLevel(level))return 0;
            var role=d.workerRole;int batches=Mathf.Clamp(staff,0,d.workerSlots)*(BatchesPerWorker(d,level)+Mathf.Max(0,batchBonus)),done=0;
            for(int i=0;i<batches;i++)
            {
                if(!stock.TryConvert(Input(role),Mathf.Max(1,InputCost(role)-inputDiscount),Output(role),BatchOutput))break;
                done++;
            }
            return done;
        }
        public static void RunCycle(WorldGrid grid)
        {
            if(grid.RaidActive)return;
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Health<=0||!IsRole(b.Definition.workerRole))continue;
                ProduceForStaff(grid.Stock,b.Definition,b.Level,grid.Workers?.ActiveStaff(b)??0,grid.Economy.Research.Has(Technology.MaterialEfficiency)?1:0,grid.Economy.Research.WorkshopBatchBonus);
            }
        }
        public static string Summary(BuildingDefinition d,int level)=>$"До {BatchesPerWorker(d,level)*BatchOutput} ед. / мин. на рабочего ({ResourceStock.Name(Output(d.workerRole))})";
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            var d=b.Definition;var role=d.workerRole;int n=grid.Workers?.ActiveStaff(b)??0;
            int cost=grid.Economy.Research.RefinedInput(InputCost(role));int batches=n*(BatchesPerWorker(d,b.Level)+grid.Economy.Research.WorkshopBatchBonus);var input=Input(role);var output=Output(role);
            return $"Активных работников: {n}/{b.DesiredStaff}\nРецепт: {cost} × {ResourceStock.Name(input)} → {BatchOutput} × {ResourceStock.Name(output)}\nЗа минуту: до {batches*BatchOutput} ед. продукции (сырьё: до {batches*cost})\nЗапасы: {ResourceStock.Name(input)} {grid.Stock.Get(input)} · {ResourceStock.Name(output)} {grid.Stock.Get(output)}";
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public static class TextileProduction
    {
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.Shepherd||role==WorkerRole.Spinner||role==WorkerRole.Weaver;
        public static float ClothingComfort(int clothed,int people,int fullComfort=3)=>people<=0?0:(float)fullComfort*Mathf.Clamp(clothed,0,people)/people;
        public static int FoodPerShepherd(BuildingDefinition d,int level)=>3+d.ExtraFoodPerWorker(level);
        public static int WoolPerShepherd(BuildingDefinition d,int level)=>2+d.ProductionBonus(level);
        public static int BatchesPerWorker(BuildingDefinition d,int level)=>1+d.ProductionBonus(level);
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            int n=grid.Workers?.ActiveStaff(b)??0;
            var d=b.Definition;int level=b.Level;
            switch(d.workerRole)
            {
                case WorkerRole.Shepherd:return $"За минуту: {FoodPerShepherd(d,level)*n} мяса + {WoolPerShepherd(d,level)*n} шерсти";
                case WorkerRole.Spinner:return $"За минуту: до {n*BatchesPerWorker(d,level)} ткани (10 шерсти / ткань)\nШерсть в поселении: {grid.Stock.Get(ResourceStock.Wool)}";
                case WorkerRole.Weaver:return $"За минуту: до {n*BatchesPerWorker(d,level)} одежды (5 ткани / одежду)\nТкань в поселении: {grid.Stock.Get(ResourceStock.Fabric)}";
                default:return "";
            }
        }
        public static void RunCycle(WorldGrid grid)
        {
            // Fixed order: harvest first, then spinning, then weaving, regardless of build order.
            foreach(var role in new[]{WorkerRole.Shepherd,WorkerRole.Spinner,WorkerRole.Weaver})foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Definition.workerRole!=role)continue;
                int n=grid.Workers?.ActiveStaff(b)??0;
                ProduceForStaff(grid.Stock,b.Definition,b.Level,n);
            }
        }
        // A single economic minute. Every recipe remains atomic, including the last partial stock.
        public static int ProduceForStaff(ResourceStock stock,BuildingDefinition d,int level,int staff)
        {
            if(stock==null||!d||!IsRole(d.workerRole))return 0;
            int n=Mathf.Clamp(staff,0,d.workerSlots);
            var role=d.workerRole;
            int batches=role==WorkerRole.Shepherd?n:n*BatchesPerWorker(d,level);
            int completed=0;
            for(int i=0;i<batches;i++)
            {
                if(role==WorkerRole.Shepherd)
                {
                    if(!stock.CreditBatch(new Dictionary<string,int>{{ResourceStock.Meat,FoodPerShepherd(d,level)},{ResourceStock.Wool,WoolPerShepherd(d,level)}},false))break;
                }
                else
                {
                    string input=role==WorkerRole.Spinner?ResourceStock.Wool:ResourceStock.Fabric;
                    string output=role==WorkerRole.Spinner?ResourceStock.Fabric:ResourceStock.Clothing;
                    int cost=role==WorkerRole.Spinner?10:5;
                    if(!stock.TryConvert(input,cost,output,1))break;
                }
                completed++;
            }
            return completed;
        }
    }
}

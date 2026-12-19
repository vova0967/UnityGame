using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Uses the same minute-workplace and shared-depot model as the textile chain.
    public static class SmithingProduction
    {
        public static bool IsRole(WorkerRole role)=>role==WorkerRole.Blacksmith||role==WorkerRole.Weaponsmith||role==WorkerRole.Armorsmith;
        public static string Output(WorkerRole role)=>role==WorkerRole.Blacksmith?ResourceStock.Tools:role==WorkerRole.Weaponsmith?ResourceStock.Weapons:ResourceStock.Armor;
        static readonly Dictionary<string,int> ToolRecipe=new Dictionary<string,int>{{ResourceStock.Iron,1},{ResourceStock.Wood,2}};
        static readonly Dictionary<string,int> WeaponRecipe=new Dictionary<string,int>{{ResourceStock.Iron,2},{ResourceStock.Wood,1}};
        static readonly Dictionary<string,int> ArmorRecipe=new Dictionary<string,int>{{ResourceStock.Iron,3},{ResourceStock.Fabric,1}};
        public static IReadOnlyDictionary<string,int> Recipe(WorkerRole role)=>role==WorkerRole.Blacksmith?ToolRecipe:role==WorkerRole.Weaponsmith?WeaponRecipe:ArmorRecipe;
        public static int BatchesPerWorker(BuildingDefinition d,int level)=>1+d.ProductionBonus(level);
        public static int ProduceForStaff(ResourceStock stock,BuildingDefinition d,int level,int staff)
        {
            if(stock==null||!d||!IsRole(d.workerRole)||!d.ValidLevel(level))return 0;
            int limit=Mathf.Clamp(staff,0,d.workerSlots)*BatchesPerWorker(d,level),done=0;
            for(int i=0;i<limit;i++){if(!stock.TryConvert(Recipe(d.workerRole),Output(d.workerRole),1))break;done++;}
            return done;
        }
        public static void RunCycle(WorldGrid grid)
        {
            if(grid.RaidActive)return;
            foreach(var b in grid.PlacedBuildings)
            {if(!b||!b.IsComplete||b.Health<=0||!IsRole(b.Definition.workerRole))continue;ProduceForStaff(grid.Stock,b.Definition,b.Level,grid.Workers?.ActiveStaff(b)??0);}
        }
        public static string Summary(BuildingDefinition d,int level)=>$"До {BatchesPerWorker(d,level)} ед. / мин. на рабочего ({ResourceStock.Name(Output(d.workerRole))})";
        public static string Status(WorldGrid grid,PlacedBuilding b)
        {
            var d=b.Definition;int n=grid.Workers?.ActiveStaff(b)??0;var parts=new List<string>();var stocks=new List<string>();
            foreach(var pair in Recipe(d.workerRole)){parts.Add($"{pair.Value} × {ResourceStock.Name(pair.Key)}");stocks.Add($"{ResourceStock.Name(pair.Key)} {grid.Stock.Get(pair.Key)}");}
            string output=Output(d.workerRole);return $"Активных работников: {n}/{b.DesiredStaff}\nРецепт: {string.Join(" + ",parts)} → 1 × {ResourceStock.Name(output)}\nДо {n*BatchesPerWorker(d,b.Level)} ед. / мин.\nЗапасы: {string.Join(" · ",stocks)} · {ResourceStock.Name(output)} {grid.Stock.Get(output)}";
        }
    }
}

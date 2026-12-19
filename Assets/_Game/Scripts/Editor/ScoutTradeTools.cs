using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class ScoutTradeTools
    {
        [MenuItem("Tools/City Builder/Economy/Test scout and trade")]
        public static void Run()
        {
            int pass=0,fail=0;void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var cat=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            BuildingDefinition scout=null,post=null;foreach(var d in cat.Definitions){if(d.id=="scout_tent")scout=d;if(d.id==MerchantService.BuildingId)post=d;}
            Check(scout&&BuildingCatalog.IsValid(scout)&&scout.workerRole==WorkerRole.Scout&&scout.workerSlots==1&&scout.requiredTownHallLevel==2,"scout asset");
            Check(scout&&scout.TryGetCosts(out var cost)&&cost.Count==3&&cost[ResourceStock.Gold]==150&&cost[ResourceStock.Wood]==15&&cost[ResourceStock.Fabric]==5,"scout exact price");
            Check(post&&BuildingCatalog.IsValid(post)&&post.workerSlots==0&&post.InstanceLimit(2)==1&&post.requiredTownHallLevel==2,"trading post asset");
            for(int i=1;i<=12;i++)Check(MerchantService.TradingCycle(i)==(i>=6&&i<=8),"merchant cycle "+i);
            int count=0;for(int x=-10;x<=10;x++)for(int y=-10;y<=10;y++)if(WorldGrid.WithinScoutSight(Vector2Int.zero,new Vector2Int(x,y)))count++;
            Check(count==253&&WorldGrid.WithinScoutSight(Vector2Int.zero,new Vector2Int(9,0))&&!WorldGrid.WithinScoutSight(Vector2Int.zero,new Vector2Int(9,1)),"scout circle radius nine");
            for(int v=0;v<100;v++)
            {
                var a=MerchantService.GenerateOffers(179,v);var b=MerchantService.GenerateOffers(179,v);bool ok=a.Count==ResourceStock.MaterialIds.Length&&a.Count==b.Count;var seen=new HashSet<string>();
                for(int i=0;i<a.Count;i++)ok&=seen.Add(a[i].Resource)&&a[i].Stock>0&&a[i].BuyPrice>a[i].SellPrice&&a[i].SellPrice>0&&a[i].Resource==b[i].Resource&&a[i].Stock==b[i].Stock&&a[i].BuyPrice==b[i].BuyPrice&&a[i].SellPrice==b[i].SellPrice;
                Check(ok,"offer generation / reload "+v);
            }
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(Application.isPlaying&&grid&&grid.Ready)
            {
                Vector2Int? start=null,target=null;
                for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)
                {var c=new Vector2Int(x,y);if(grid.Walkable(c)&&start==null)start=c;if(!grid.IsUnlocked(c)&&grid.Walkable(c,true)&&target==null)target=c;}
                if(start.HasValue&&target.HasValue)
                {
                    var route=new GridRoute(grid);Check(route.FindCell(start.Value,target.Value)==null,"normal route cannot leave owned land");
                    var path=route.FindCell(start.Value,target.Value,true);
                    if(path==null)Debug.LogWarning("No scout path in this settlement; check walls/gates.");else{var previous=start.Value;bool legal=true;foreach(var c in path){legal&=grid.CanStep(previous,c,true);previous=c;}Check(legal&&previous==target.Value,"scout route across fog");}
                }
            }
            Debug.Log($"Scout / trade: {pass} passed, {fail} failed.");
        }
    }
}

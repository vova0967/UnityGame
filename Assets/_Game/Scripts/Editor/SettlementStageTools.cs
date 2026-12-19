using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SettlementStageTools
    {
        [MenuItem("Tools/City Builder/Settlement/Test economy rules")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            // Use default capacity to stay compatible with the original runtime API.
            var stock = new ResourceStock();
            if (stock.Capacity < 11) { Debug.LogError("FAIL: default storage capacity is too small for this test."); return; }
            Check(stock.Credit(ResourceStock.Food,6)&&stock.Credit(ResourceStock.Wood, stock.Capacity - 11)&&stock.Free==5,"shared food/material capacity");
            Check(stock.Credit(ResourceStock.Gold,1000)&&stock.Free==5,"gold excluded from storage");
            Check(!stock.Credit(ResourceStock.Stone,6)&&stock.Get(ResourceStock.Stone)==0,"overflow rejected");
            Check(!stock.CreditBatch(new Dictionary<string,int>{{ResourceStock.Gold,10},{ResourceStock.Stone,6}})&&stock.Get(ResourceStock.Gold)==1000,"atomic overflow");
            Check(stock.Credit(ResourceStock.Stone,5)&&stock.Free==0,"exact fit");
            Check(stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Food,4}})&&stock.Free==4,"food consumption frees storage");
            var house=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_House.asset");
            var farm=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Farm.asset");
            var store=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Warehouse.asset");
            Check(house&&house.residentCapacity==4,"four base residents per house");
            Check(farm&&farm.footprint==new Vector2Int(3,3)&&farm.workerSlots==4&&farm.FoodForStaff(0)==0&&farm.FoodForStaff(1)==3&&farm.FoodForStaff(2)==6&&farm.FoodForStaff(3)==8&&farm.FoodForStaff(4)==12,"farm configuration");
            Check(store&&store.footprint==new Vector2Int(2,2)&&store.storageCapacity==500&&store.maxInstances==1&&store.workerSlots==0&&store.workerRole==WorkerRole.None,"warehouse configuration");
            var payment=new ResourceStock();payment.Credit(ResourceStock.Gold,25);payment.Credit(ResourceStock.Wood,25);payment.Credit(ResourceStock.Stone,24);
            Check(store&&store.TryGetCosts(out var price)&&!payment.TrySpend(price)&&payment.Get(ResourceStock.Gold)==25&&payment.Get(ResourceStock.Wood)==25&&payment.Get(ResourceStock.Stone)==24,"atomic mixed cost rejection");
            payment.Credit(ResourceStock.Stone,1);
            Check(store&&store.TryGetCosts(out var exactPrice)&&payment.TrySpend(exactPrice)&&payment.Get(ResourceStock.Gold)==0&&payment.Get(ResourceStock.Wood)==0&&payment.Get(ResourceStock.Stone)==0,"exact mixed cost payment");
            void CheckPrice(string name,int gold,int wood,int stone)
            {
                var d=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
                if(!d||!d.TryGetCosts(out var c)){Check(false,name+" price definition");return;}
                c.TryGetValue(ResourceStock.Gold,out int g);c.TryGetValue(ResourceStock.Wood,out int w);c.TryGetValue(ResourceStock.Stone,out int s);
                Check(g==gold&&w==wood&&s==stone,name+" price");
                if(name=="Lumberjack"||name=="Stonecutter")
                {
                    Check(Mathf.Approximately(d.harvestSeconds,12),name+" felling/crushing duration");
                    Check(Mathf.Approximately(d.pileCollectionSeconds,2),name+" pile collection duration");
                }
            }
            CheckPrice("House",0,20,0);CheckPrice("WorkerHut",0,15,0);CheckPrice("Farm",0,15,0);
            CheckPrice("Warehouse",25,25,25);Check(store&&Mathf.Approximately(store.constructionSeconds,20),"warehouse construction duration");CheckPrice("Stonecutter",10,5,10);CheckPrice("Lumberjack",10,10,5);CheckPrice("Forester",40,15,0);
            if(EditorApplication.isPlaying)
            {
                var g=Object.FindFirstObjectByType<WorldGrid>();
                if(g&&g.Ready&&g.Workers!=null)
                {
                    Check(g.Workers.EmployedCount<=g.Economy.Residents,"employment within population");
                    int localFree=0,localCapacity=0;foreach(var b in g.PlacedBuildings){var depot=g.Stock.AtDepot(b);if(depot==null)continue;localFree+=depot.Free;localCapacity+=depot.Capacity;}
                    Check(g.Stock.Free==localFree&&g.Stock.Capacity==localCapacity,"sum of independent depot capacities and free space");
                    Check(g.CountBuildings(store)<=1,"warehouse limit");
                    if(g.CountBuildings(store)==1)Check(g.CheckPlacement(store,Vector2Int.zero)==PlacementResult.BuildingLimit,"second warehouse rejected");
                }
            }
            Debug.Log($"Settlement checks: {passed} passed, {failed} failed. Runtime checks require Play Mode.");
        }
    }
}

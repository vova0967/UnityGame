using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class RefinedProductionTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test refined production L1-L5")]
        public static void Run()
        {
            int pass=0,fail=0;void Check(bool ok,string message){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+message);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            foreach(var id in new[]{"sawmill","stone_workshop"})
            {
                BuildingDefinition d=null;foreach(var item in catalog.Definitions)if(item&&item.id==id)d=item;
                Check(BuildingCatalog.IsValid(d)&&d.MaxLevel==5&&d.workerSlots==2&&d.requiredTownHallLevel==2,id+" definition");if(!d)continue;
                var role=d.workerRole;string input=RefinedProduction.Input(role),output=RefinedProduction.Output(role);int cost=RefinedProduction.InputCost(role);
                for(int l=1;l<=5;l++)
                {
                    var stock=new ResourceStock();stock.Credit(input,2*l*cost+cost-1);
                    Check(RefinedProduction.ProduceForStaff(stock,d,l,0)==0,id+" no staff L"+l);
                    Check(RefinedProduction.ProduceForStaff(stock,d,l,2)==2*l&&stock.Get(output)==4*l&&stock.Get(input)==cost-1,id+" recipe L"+l);
                    Check(RefinedProduction.ProduceForStaff(stock,d,l,2)==0,id+" shortage L"+l);
                }
                var capped=new ResourceStock();
                typeof(ResourceStock).GetProperty("Capacity").SetValue(capped,cost);
                capped.Credit(input,cost);
                Check(RefinedProduction.ProduceForStaff(capped,d,1,1)==1&&capped.Get(output)==2&&capped.Get(input)==0,id+" full stock can convert in place");
                var u=d.UpgradeFor(3);var materials=u.Costs();Check(materials[ResourceStock.Planks]>0&&materials[ResourceStock.StoneBlocks]>0,id+" refined upgrade costs");
                var ledger=new ConstructionMaterials(new Dictionary<string,int>{{output,6}});var depot=new ResourceStock();depot.Credit(output,6);
                Check(ledger.TryClaim(depot,out string rid,out int amount)&&rid==output&&amount==5&&ledger.Deliver(rid,amount)&&!ledger.Ready,id+" physical construction claim");
                Check(ledger.TryClaim(depot,out rid,out amount)&&amount==1&&ledger.Deliver(rid,amount)&&ledger.Ready,id+" construction completion");
            }
            var offers=MerchantService.GenerateOffers(123,1);Check(offers.Exists(x=>x.Resource==ResourceStock.Planks)&&offers.Exists(x=>x.Resource==ResourceStock.StoneBlocks),"merchant offers");
            Debug.Log($"Refined production: {pass} passed, {fail} failed.");
        }
    }
}

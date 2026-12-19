using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class GriffinProductionTools
    {
        [MenuItem("Tools/City Builder/Army/Test griffin production")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var mine=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_GriffinMine.asset");
            var press=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_GriffinPress.asset");
            Check(mine&&BuildingCatalog.IsValid(mine)&&mine.footprint==Vector2Int.one&&mine.workerSlots==2&&mine.maxHealth==500,"mine definition");
            if(mine&&mine.TryGetCosts(out var cost))Check(cost[ResourceStock.Wood]==25&&cost[ResourceStock.Stone]==25&&cost[ResourceStock.Gold]==50,"mine cost");
            Check(press&&BuildingCatalog.IsValid(press)&&press.griffinPressCapacity==3&&press.powderPerGriffin==100&&press.workerSlots==1&&press.workerRole==WorkerRole.GriffinPresser,"press definition");
            if(!mine||!press)return;
            var stock=new ResourceStock();var mining=new GriffinProduction(mine);var production=new GriffinProduction(press);
            mining.Tick(stock,0,60);Check(stock.Get(ResourceStock.GriffinPowder)==0,"no mining without workers");
            mining.Tick(stock,2,60);Check(stock.Get(ResourceStock.GriffinPowder)==2*mine.powderPerWorkerCycle,"staff production");
            stock.TrySpend(new System.Collections.Generic.Dictionary<string,int>{{ResourceStock.GriffinPowder,stock.Get(ResourceStock.GriffinPowder)}});
            stock.Credit(ResourceStock.GriffinPowder,99);
            production.Tick(stock,0,press.griffinPressSeconds);
            Check(production.Ready==0&&stock.Get(ResourceStock.GriffinPowder)==99,"no automatic press");
            Check(!production.WorkPress(press.griffinPressSeconds),"no work before delivery");
            int first=production.PickupPowder(stock);Check(first==5&&production.BufferedPowder==0,"pickup only, not delivered");
            production.DeliverPowder(first);
            for(int i=0;i<19;i++)production.DeliverPowder(production.PickupPowder(stock));
            Check(production.BufferedPowder==99&&stock.Get(ResourceStock.GriffinPowder)==0,"partial stock delivered");
            Check(!production.WorkPress(press.griffinPressSeconds),"99 not enough");
            stock.Credit(ResourceStock.GriffinPowder,301);
            Check(production.PickupPowder(stock)==1,"last load exact");production.DeliverPowder(1);
            Check(!production.WorkPress(press.griffinPressSeconds/2)&&production.Ready==0,"half cycle");
            production.Tick(stock,1,press.griffinPressSeconds);
            Check(production.Ready==0,"no global automatic progress");
            Check(production.WorkPress(press.griffinPressSeconds/2)&&production.Ready==1,"worker completes cycle");
            for(int cycle=0;cycle<2;cycle++)
            {
                for(int i=0;i<20;i++)production.DeliverPowder(production.PickupPowder(stock));
                production.WorkPress(press.griffinPressSeconds);
            }
            Check(production.Ready==3&&stock.Get(ResourceStock.GriffinPowder)==100&&stock.Get(ResourceStock.Griffin)==0,"three buffered griffins");
            Check(production.PickupPowder(stock)==0&&!production.WorkPress(press.griffinPressSeconds),"full press stops supply");
            Check(production.Collect(stock)&&stock.Get(ResourceStock.Griffin)==3&&production.Ready==0,"manual collection");
            Check(!production.Collect(stock),"no duplicate collection");
            var other=new GriffinProduction(press);
            for(int i=0;i<19;i++)production.DeliverPowder(production.PickupPowder(stock));
            int final=production.PickupPowder(stock);
            Check(final==5&&other.PickupPowder(stock)==0,"competing presses cannot double spend");
            production.DeliverPowder(final);production.WorkPress(press.griffinPressSeconds);
            Check(production.Ready==1&&other.Ready==0&&stock.Get(ResourceStock.GriffinPowder)==0,"final output");
            Debug.Log($"Griffin production: {pass} passed, {fail} failed.");
        }
    }
}

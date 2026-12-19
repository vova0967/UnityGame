using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class GlobalTradeTools
    {
        [MenuItem("Tools/City Builder/World/Test global trade")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            for(int r=0;r<3;r++)for(int n=0;n<=1000;n+=25){int buy=GlobalTrade.Price(r,n,1000,true),sell=GlobalTrade.Price(r,n,1000,false);Check(buy>sell&&sell>=1,"price spread");}
            foreach(int discount in new[]{0,10,15,20,25})for(int price=2;price<=6;price++)for(int qty=1;qty<=100;qty++)
            {
                int lost=(qty+3)/4,filled=(qty-lost)/2;
                int a=GlobalTrade.SegmentCost(0,lost,price,discount),b=GlobalTrade.SegmentCost(lost,filled,price,discount),c=GlobalTrade.SegmentCost(lost+filled,qty-lost-filled,price,discount);
                Check(a+b+c==GlobalTrade.Total(qty,price,discount),"escrow partition");
            }
            for(int id=1;id<=1000;id++){Check(GlobalTrade.Loss(1481,id,4,100)==0,"full escort");Check(GlobalTrade.Loss(1481,id,0,100)==0||GlobalTrade.Loss(1481,id,0,100)==25,"bounded loss");}
            var s=new SettlementSnapshot{globalMapSchema=GlobalWorld.GenerationVersion,globalMapSeed=1481,globalTradeSchema=GlobalTrade.Schema,globalRelations=new[]{0,0,40,0,-60,0},globalTradeAgreements=4,globalExpeditionSchema=1,globalExpeditionNext=2};
            var w=new GlobalWorld(1481);GlobalRoutes.Find(w,w.Capital.Cell,w.Sites[1].Cell,out var route,out int cost);
            s.globalExpeditions.Add(new SaveGlobalExpedition{id=1,targetSite=1,route=route,food=2*GlobalRoutes.Minutes(cost),tradeKind=1,tradeResource=1,tradeQuantity=20,tradePrice=4,tradeDiscount=10});
            Check(GlobalTrade.ValidSnapshot(s)&&GlobalExpeditions.ValidSnapshot(s),"unescorted caravan accepted");
            var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(s));Check(GlobalTrade.ValidSnapshot(copy)&&GlobalExpeditions.ValidSnapshot(copy),"roundtrip");
            copy.globalExpeditions[0].tradeFilled=21;Check(!GlobalExpeditions.ValidSnapshot(copy),"invalid cargo rejected");
            copy.globalRelations[2]=101;Check(!GlobalTrade.ValidSnapshot(copy),"invalid relation rejected");
            Check(GlobalTrade.ValidSnapshot(new SettlementSnapshot()),"legacy diplomacy accepted");
            Debug.Log($"Global trade: {passed} passed, {failed} failed.");
        }
    }
}

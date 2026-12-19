using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class WarLootTools
    {
        [MenuItem("Tools/City Builder/Army/Test war loot")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            for(int kind=0;kind<EnemyCombat.KindCount;kind++)
            {
                var goods=WarLoot.Drop((EnemyKind)kind);Check(goods.ContainsKey(ResourceStock.Gold)&&goods[ResourceStock.Gold]>0,"drop "+kind);
                foreach(var p in goods)Check(p.Value>0&&(p.Key==ResourceStock.Gold||System.Array.IndexOf(ResourceStock.MaterialIds,p.Key)>=0),"known resource");
            }
            for(int wave=1;wave<=100;wave++)
            {
                var reward=WarLoot.Victory(wave);Check(reward[ResourceStock.Gold]==20+5*Mathf.Min(wave,30)&&reward[ResourceStock.Wood]==4+Mathf.Min(wave,20)&&reward[ResourceStock.Stone]==reward[ResourceStock.Wood],"victory value");
                Check(reward.ContainsKey(ResourceStock.Griffin)==(wave%3==0),"griffin cadence");
                for(int expected=0;expected<=80;expected++)for(int kills=0;kills<=81;kills++)
                    Check(WarLoot.EarnedVictory(wave,expected,kills)==(expected>0&&expected==kills),"victory eligibility");
            }
            for(int wanted=0;wanted<=80;wanted++)for(int free=0;free<=80;free++)
            {
                Check(WarLoot.TransferAmount(wanted,free,0,true)==Mathf.Min(wanted,free),"partial credit");
                Check(WarLoot.TransferAmount(wanted,free,-500,false)==wanted,"gold independent of storage");
            }
            Check(WarLoot.TransferAmount(10,10,int.MaxValue-2,true)==2,"resource ceiling");
            Check(WarLoot.TransferAmount(10,10,int.MaxValue-.25m,true)==0,"fractional ceiling");
            Check(WarLoot.TransferAmount(10,0,int.MaxValue-2,false)==2,"currency ceiling");
            Check(WarLoot.ValidSnapshot(new SettlementSnapshot()),"old snapshot defaults");
            var s=new SettlementSnapshot{wave=3,lootSchema=1,lootLastWave=3,lootLastGold=35};
            s.lootPending.Add(new SaveAmount(ResourceStock.Wood,3));
            var cache=new SaveWarLoot{cell=new Vector2Int(12,13)};cache.goods.Add(new SaveAmount(ResourceStock.Gold,5));s.warLoot.Add(cache);
            var restored=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(s));
            Check(WarLoot.ValidSnapshot(restored)&&restored.warLoot.Count==1&&restored.lootPending[0].value==3&&restored.warLoot[0].goods[0].value==5,"save roundtrip");
            restored.warLoot.Add(restored.warLoot[0]);Check(!WarLoot.ValidSnapshot(restored),"duplicate cache rejected");restored.warLoot.RemoveAt(1);
            restored.lootPending[0].value=-1;Check(!WarLoot.ValidSnapshot(restored),"negative pending rejected");
            Debug.Log($"War loot: {pass} passed, {fail} failed.");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
namespace CityBuilder
{
    // Loot is neither a stockpile nor a combat occupant until recovered. Recovered
    // goods wait in a persistent ledger; only successfully credited goods leave it.
    public sealed class WarLoot
    {
        readonly WorldGrid grid;
        readonly Dictionary<Vector2Int,Dictionary<string,int>> caches=new Dictionary<Vector2Int,Dictionary<string,int>>();
        readonly Dictionary<string,int> pending=new Dictionary<string,int>(StringComparer.Ordinal);
        readonly HashSet<Vector2Int> reachable=new HashSet<Vector2Int>();
        readonly List<Vector2Int> collected=new List<Vector2Int>();
        readonly List<string> keys=new List<string>();
        float poll;
        int majorWave,majorExpected,majorKills;
        public int LastVictoryGold {get;private set;}
        public int LastVictoryWave {get;private set;}
        internal IReadOnlyDictionary<Vector2Int,Dictionary<string,int>> Caches=>caches;
        public WarLoot(WorldGrid world){grid=world;}
        public static Dictionary<string,int> Drop(EnemyKind kind)
        {
            var d=new Dictionary<string,int>();
            switch(kind)
            {
                case EnemyKind.Clubman:d[ResourceStock.Gold]=2;break;
                case EnemyKind.Swordsman:d[ResourceStock.Gold]=3;break;
                case EnemyKind.Spearman:d[ResourceStock.Gold]=3;d[ResourceStock.Wood]=1;break;
                case EnemyKind.Archer:d[ResourceStock.Gold]=4;d[ResourceStock.Wood]=1;break;
                case EnemyKind.Crossbowman:d[ResourceStock.Gold]=5;d[ResourceStock.Wood]=1;break;
                case EnemyKind.Knight:d[ResourceStock.Gold]=8;d[ResourceStock.Weapons]=1;break;
                case EnemyKind.Brute:d[ResourceStock.Gold]=8;d[ResourceStock.Armor]=1;break;
                case EnemyKind.Ram:d[ResourceStock.Gold]=10;d[ResourceStock.Wood]=8;d[ResourceStock.Iron]=1;break;
                case EnemyKind.Catapult:d[ResourceStock.Gold]=12;d[ResourceStock.Wood]=6;d[ResourceStock.Stone]=4;break;
            }
            return d;
        }
        public static Dictionary<string,int> Victory(int wave)
        {
            var d=new Dictionary<string,int>();if(wave<=0)return d;
            d[ResourceStock.Gold]=20+5*Math.Min(wave,30);d[ResourceStock.Wood]=4+Math.Min(wave,20);d[ResourceStock.Stone]=4+Math.Min(wave,20);
            if(wave%3==0)d[ResourceStock.Griffin]=1;return d;
        }
        public static int TransferAmount(int wanted,int free,decimal existing,bool stored)
        {
            decimal room=Math.Max(0m,(decimal)int.MaxValue-existing);
            if(stored)room=Math.Min(room,Math.Max(0,free));
            return (int)Math.Min(Math.Max(0,wanted),Math.Floor(room));
        }
        static bool Stored(string id)=>id!=ResourceStock.Gold&&id!=ResourceStock.Griffin;
        static bool Known(string id)=>id==ResourceStock.Gold||id==ResourceStock.Griffin||Array.IndexOf(ResourceStock.MaterialIds,id)>=0;
        static void Merge(Dictionary<string,int> target,IReadOnlyDictionary<string,int> amounts)
        {
            foreach(var p in amounts)if(p.Value>0){target.TryGetValue(p.Key,out int old);target[p.Key]=checked(old+p.Value);}
        }
        internal void Queue(IReadOnlyDictionary<string,int> amounts){Merge(pending,amounts);poll=0;}
        internal void BeginMajor(int wave,int expected){majorWave=expected>0?wave:0;majorExpected=expected;majorKills=0;}
        internal void RecordDeath(EnemyKind kind,Vector2Int cell,bool bandit)
        {
            if(!bandit&&majorWave>0)majorKills++;
            if(!grid.Inside(cell))return;
            if(!caches.TryGetValue(cell,out var goods)){goods=new Dictionary<string,int>(StringComparer.Ordinal);caches.Add(cell,goods);}
            Merge(goods,Drop(kind));poll=0;
        }
        public static bool EarnedVictory(int wave,int expected,int kills)=>wave>0&&expected>0&&kills==expected;
        // Called only after both raid systems and hostile projectiles are inactive.
        internal int FinishMajor()
        {
            if(majorWave==0)return 0;int wave=majorWave;majorWave=0;
            if(!EarnedVictory(wave,majorExpected,majorKills))return 0;
            var reward=Victory(wave);Queue(reward);LastVictoryWave=wave;LastVictoryGold=reward[ResourceStock.Gold];return LastVictoryGold;
        }
        void Collect()
        {
            if(caches.Count==0)return;
            bool peace=!grid.RaidActive;
            reachable.Clear();collected.Clear();
            foreach(var s in grid.Guards.Soldiers)
            {
                if(!GuardService.IsCommandable(s)||!grid.Guards.Attackable(s)||s.Mounted)continue;
                var cell=grid.Cell(s.Body.transform.position);
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
                {
                    var p=cell+new Vector2Int(x,y);
                    if(!caches.ContainsKey(p)||!grid.Inside(p)||!grid.IsExplored(p))continue;
                    if(p==cell||grid.CanStep(cell,p,true)&&WarriorCombat.LineClear(grid,cell,p))reachable.Add(p);
                }
            }
            foreach(var p in caches)if((peace&&grid.IsUnlocked(p.Key))||reachable.Contains(p.Key))collected.Add(p.Key);
            foreach(var cell in collected){Merge(pending,caches[cell]);caches.Remove(cell);}
        }
        void Deliver()
        {
            if(pending.Count==0)return;
            keys.Clear();keys.AddRange(pending.Keys);bool changed=false;
            foreach(var id in keys)
            {
                int take=TransferAmount(pending[id],grid.Stock.Free,grid.Stock.GetExact(id),Stored(id));if(take<=0)continue;
                if(!grid.Stock.CreditBatch(new Dictionary<string,int>{{id,take}},false))continue;
                pending[id]-=take;if(pending[id]==0)pending.Remove(id);changed=true;
            }
            if(changed)grid.Stock.Notify();
        }
        internal void Tick(float dt)
        {
            poll-=dt;if(poll>0)return;poll=.35f;Collect();if(!grid.RaidActive)Deliver();
        }
        internal void FlushPeace(){Collect();Deliver();}
        public static long Total(IReadOnlyDictionary<string,int> goods){long total=0;foreach(var p in goods)total+=p.Value;return total;}
        public string Status()
        {
            var b=new StringBuilder("Военные трофеи:");int visible=0;foreach(var p in caches)if(grid.IsExplored(p.Key))visible++;
            b.Append("\nТайников на карте: ").Append(visible);
            if(pending.Count==0)b.Append("\nОжидают доставки: нет");
            else {b.Append("\nОжидают доставки:");foreach(var p in pending)b.Append('\n').Append(ResourceStock.Name(p.Key)).Append(": ").Append(p.Value);}
            if(LastVictoryWave>0)b.Append($"\nРейд №{LastVictoryWave}: +{LastVictoryGold} зол. (награда)");
            return b.ToString();
        }
        internal void Capture(SettlementSnapshot s)
        {
            s.lootSchema=1;s.lootLastWave=LastVictoryWave;s.lootLastGold=LastVictoryGold;s.lootPending=SettlementSnapshot.Amounts(pending);
            foreach(var p in caches)s.warLoot.Add(new SaveWarLoot{cell=p.Key,goods=SettlementSnapshot.Amounts(p.Value)});
        }
        internal void Restore(SettlementSnapshot s)
        {
            if(s==null)return;LastVictoryWave=s.lootLastWave;LastVictoryGold=s.lootLastGold;
            if(s.lootPending!=null)Merge(pending,SettlementSnapshot.Dictionary(s.lootPending));
            if(s.warLoot!=null)foreach(var p in s.warLoot)caches.Add(p.cell,SettlementSnapshot.Dictionary(p.goods));
            // Old bandit rewards were all-or-nothing. Transfer only the still unpaid batches.
            if(s.banditLoot!=null)foreach(int level in s.banditLoot)if(level>=1&&level<=3)Queue(BanditExpedition.Rewards(level));
        }
        static bool ValidGoods(List<SaveAmount> values)
        {
            if(values==null)return false;var seen=new HashSet<string>();
            foreach(var p in values)if(p==null||!Known(p.id)||p.value<=0||!seen.Add(p.id))return false;return true;
        }
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s.lootSchema<0||s.lootSchema>1||s.lootLastWave<0||s.lootLastWave>s.wave||s.lootLastGold<0)return false;
            if(s.lootLastWave==0?s.lootLastGold!=0:s.lootLastGold!=Victory(s.lootLastWave)[ResourceStock.Gold])return false;
            if(s.lootPending!=null&&!ValidGoods(s.lootPending))return false;
            if(s.warLoot==null)return true;if(s.warLoot.Count>WorldGrid.Size*WorldGrid.Size)return false;
            var seen=new HashSet<Vector2Int>();foreach(var p in s.warLoot)
                if(p==null||p.cell.x<0||p.cell.y<0||p.cell.x>=WorldGrid.Size||p.cell.y>=WorldGrid.Size||!seen.Add(p.cell)||!ValidGoods(p.goods)||p.goods.Count==0)return false;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;

namespace CityBuilder
{
    public enum RecruitmentSymbol { Warrior, Powder, Wood, Stone, Food, Gold, Griffin }
    public sealed class RecruitmentPrize
    {
        public int Warriors {get;internal set;}
        public readonly Dictionary<string,int> Resources=new Dictionary<string,int>();
        public readonly bool[] Winning=new bool[RecruitmentGame.Columns];
    }
    // One paid round, one optional free reroll, one settlement. State belongs to the barracks.
    public sealed class RecruitmentGame
    {
        public const int Columns=5, SpinCost=1, SymbolCount=7;
        static readonly int[,] Weights={{38,11,12,11,12,10,6},{34,12,13,12,13,10,6},{30,13,14,13,14,10,6},{22,15,16,15,16,10,6},{24,15,15,15,15,10,6}};
        static readonly int[,] Pay={{0,0,1,3,5},{0,10,25,50,100},{0,5,15,30,50},{0,5,15,30,50},{0,5,10,20,40},{0,10,25,60,120},{0,1,1,2,3}};
        static readonly string[] Ids={null,ResourceStock.GriffinPowder,ResourceStock.Wood,ResourceStock.Stone,ResourceStock.Food,ResourceStock.Gold,ResourceStock.Griffin};
        readonly RecruitmentSymbol[] line=new RecruitmentSymbol[Columns];
        readonly int[] pendingCards=new int[BarracksRoster.KindCount];
        public long PendingCardCount {get {long n=0;foreach(int count in pendingCards)n+=count;return n;}}
        public int PendingCards(WarriorKind kind)=>pendingCards[(int)kind];
        public int CollectCards(BarracksRoster roster)
        {
            if(roster==null||roster.Recruitment!=this)return 0;int total=0;
            for(int i=0;i<pendingCards.Length;i++){int take=roster.Recruit((WarriorKind)i,pendingCards[i]);pendingCards[i]-=take;total+=take;}return total;
        }
        readonly Dictionary<string,int> pending=new Dictionary<string,int>();
        public IReadOnlyList<RecruitmentSymbol> Line=>line;
        public IReadOnlyDictionary<string,int> PendingResources=>pending;
        public WarriorKind Kind {get;private set;}
        public bool Active {get;private set;}
        public bool Rerolled {get;private set;}
        public static int Chance(WarriorKind kind,RecruitmentSymbol symbol)=>Weights[(int)kind,(int)symbol];
        public static int Reward(RecruitmentSymbol symbol,int matches)=>matches<1||matches>Columns?0:Pay[(int)symbol,matches-1];
        public static string ResourceName(string id)
        {switch(id){case ResourceStock.GriffinPowder:return "Грифовый порошок";case ResourceStock.Wood:return "Дерево";case ResourceStock.Stone:return "Камень";case ResourceStock.Food:return "Еда";case ResourceStock.Gold:return "Золото";case ResourceStock.Griffin:return "Грифоны";default:return id;}}
        public static string Name(RecruitmentSymbol s,WarriorKind kind)=>s==RecruitmentSymbol.Warrior?BarracksRoster.Name(kind):ResourceName(Ids[(int)s]);
        public static RecruitmentSymbol Draw(WarriorKind kind,Func<int,int> random)
        {
            int roll=random(100);if(roll<0||roll>=100)throw new ArgumentOutOfRangeException(nameof(random));
            for(int i=0;i<SymbolCount;i++){roll-=Weights[(int)kind,i];if(roll<0)return (RecruitmentSymbol)i;}
            throw new InvalidOperationException("Invalid reel weights");
        }
        public static RecruitmentPrize Evaluate(IReadOnlyList<RecruitmentSymbol> symbols)
        {
            if(symbols==null||symbols.Count!=Columns)throw new ArgumentException("Expected five symbols");
            var counts=new int[SymbolCount];foreach(var s in symbols)counts[(int)s]++;
            var prize=new RecruitmentPrize();
            for(int i=0;i<SymbolCount;i++)
            {
                int reward=Reward((RecruitmentSymbol)i,counts[i]);if(reward==0)continue;
                if(i==0)prize.Warriors=reward;else prize.Resources.Add(Ids[i],reward);
                for(int j=0;j<Columns;j++)if((int)symbols[j]==i)prize.Winning[j]=true;
            }
            return prize;
        }
        internal void Capture(SaveBuilding d){d.round=Active;d.rerolled=Rerolled;d.kind=(int)Kind;d.symbols=Array.ConvertAll(line,x=>(int)x);d.prizes=SettlementSnapshot.Amounts(pending);d.pendingCards=(int[])pendingCards.Clone();}
        internal void Restore(SaveBuilding d){Active=d.round;Rerolled=d.rerolled;Kind=(WarriorKind)d.kind;if(d.symbols!=null&&d.symbols.Length==Columns)for(int i=0;i<Columns;i++)line[i]=(RecruitmentSymbol)d.symbols[i];else Active=false;Array.Clear(pendingCards,0,pendingCards.Length);if(d.pendingCards!=null)Array.Copy(d.pendingCards,pendingCards,Math.Min(d.pendingCards.Length,pendingCards.Length));pending.Clear();foreach(var p in d.prizes)pending.Add(p.id,p.value);}
        public bool Begin(BarracksRoster roster,ResourceStock stock,WarriorKind kind,Func<int,int> random)
        {
            if(Active||roster==null||roster.Recruitment!=this||stock==null||random==null||roster.Free==0||(int)kind<0||(int)kind>=BarracksRoster.KindCount||!stock.CanAfford(ResourceStock.Griffin,SpinCost))return false;
            var next=new RecruitmentSymbol[Columns];for(int i=0;i<Columns;i++)next[i]=Draw(kind,random);
            if(!stock.Debit(ResourceStock.Griffin,SpinCost,false))return false;
            Array.Copy(next,line,Columns);Kind=kind;Rerolled=false;Active=true;stock.Notify();return true;
        }
        // A new paid spin settles the previous round first, even if a new
        // round cannot start (last griffin spent or barracks now full).
        public bool Continue(BarracksRoster roster,ResourceStock stock,WarriorKind kind,Func<int,int> random,out bool settled,out int accepted,out int overflow)
        {
            settled=false;accepted=overflow=0;
            if(roster==null||roster.Recruitment!=this||stock==null||random==null||(int)kind<0||(int)kind>=BarracksRoster.KindCount)return false;
            if(Active)
            {
                if(Kind!=kind)return false;
                settled=Accept(roster,stock,out accepted,out overflow);
                if(!settled)return false;
            }
            return Begin(roster,stock,kind,random);
        }
        public bool Reroll(int index,Func<int,int> random)=>Reroll(index,-1,random);
        public bool Reroll(int first,int second,Func<int,int> random)
        {
            if(!Active||Rerolled||first<0||first>=Columns||second< -1||second>=Columns||first==second||random==null)return false;
            var a=Draw(Kind,random);
            var b=second>=0?Draw(Kind,random):default;
            line[first]=a;if(second>=0)line[second]=b;
            Rerolled=true;return true;
        }
        public bool Accept(BarracksRoster roster,ResourceStock stock,out int accepted,out int overflow)
        {
            accepted=overflow=0;if(!Active||roster==null||roster.Recruitment!=this||stock==null)return false;
            var prize=Evaluate(line);Active=false;
            accepted=roster.Recruit(Kind,prize.Warriors);overflow=prize.Warriors-accepted;pendingCards[(int)Kind]=(int)Math.Min(int.MaxValue,(long)pendingCards[(int)Kind]+overflow);
            foreach(var pair in prize.Resources){pending.TryGetValue(pair.Key,out int old);pending[pair.Key]=(int)Math.Min(int.MaxValue,(long)old+pair.Value);}
            Collect(stock);return true;
        }
        // Material prizes that do not fit remain in the barracks until space is available.
        public int Collect(ResourceStock stock)
        {
            if(stock==null)return 0;int total=0;
            foreach(var id in new List<string>(pending.Keys))
            {
                int amount=pending[id];int room=(int)Math.Max(0,Math.Min(int.MaxValue,(long)int.MaxValue-stock.Get(id)));
                if(id!=ResourceStock.Gold&&id!=ResourceStock.Griffin)room=Math.Min(room,stock.Free);
                int take=Math.Min(amount,room);if(take<=0||!stock.Credit(id,take))continue;
                if(take==amount)pending.Remove(id);else pending[id]=amount-take;
                total=(int)Math.Min(int.MaxValue,(long)total+take);
            }
            return total;
        }
    }
}

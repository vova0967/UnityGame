using System;
using System.Collections.Generic;
namespace CityBuilder
{
    public enum SettlementDebuffKind { ResidentDeath }

    // Each occurrence has its own expiry. Apply to the happiness calculation,
    // not to a mutable happiness balance. Expire AFTER the corresponding migration tick.
    public sealed class SettlementDebuffs
    {
        public const int DeathPenalty=-10, DeathDuration=5;
        public readonly struct Summary
        {
            public readonly int Count, Penalty, FirstRemaining, LastRemaining;
            public Summary(int count,int penalty,int first,int last)
            {Count=count;Penalty=penalty;FirstRemaining=first;LastRemaining=last;}
        }
        readonly struct Effect
        {
            public readonly SettlementDebuffKind Kind;
            public readonly int Penalty, ExpiresAfterCycle;
            public Effect(SettlementDebuffKind kind,int penalty,int expiry)
            {Kind=kind;Penalty=penalty;ExpiresAfterCycle=expiry;}
        }
        readonly List<Effect> effects=new List<Effect>();
        public event Action<SettlementDebuffKind> Added;
        public int HappinessPenalty
        {get {int value=0;foreach(var e in effects)value+=e.Penalty;return value;}}
        public void ResidentDied(int currentCycle)
        {Add(SettlementDebuffKind.ResidentDeath,DeathPenalty,DeathDuration,currentCycle);}
        void Add(SettlementDebuffKind kind,int penalty,int duration,int currentCycle)
        {
            effects.Add(new Effect(kind,penalty,currentCycle+duration));
            Added?.Invoke(kind);
        }
        public void CompleteCycle(int completedCycle)
        {effects.RemoveAll(e=>e.ExpiresAfterCycle<=completedCycle);}
        internal void Capture(SettlementSnapshot s){foreach(var e in effects)s.deathExpiry.Add(e.ExpiresAfterCycle);}
        internal void Restore(SettlementSnapshot s){effects.Clear();foreach(int expiry in s.deathExpiry)if(expiry>s.cycle)effects.Add(new Effect(SettlementDebuffKind.ResidentDeath,DeathPenalty,expiry));}
        public Summary GetSummary(SettlementDebuffKind kind,int currentCycle)
        {
            int count=0,penalty=0,first=int.MaxValue,last=0;
            foreach(var e in effects)
            {
                if(e.Kind!=kind)continue;
                int remaining=Math.Max(0,e.ExpiresAfterCycle-currentCycle);
                count++;penalty+=e.Penalty;first=Math.Min(first,remaining);last=Math.Max(last,remaining);
            }
            return new Summary(count,penalty,count==0?0:first,last);
        }
    }
}

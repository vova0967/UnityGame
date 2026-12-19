using System;
using System.Text;

namespace CityBuilder
{
    // Numeric IDs are persisted; append new classes rather than renumbering old ones.
    public enum WarriorKind { Swordsman=0, Archer=1, Spearman=2, Knight=3, Crossbowman=4 }
    // The roster belongs to the placed barracks, not to the UI or the prefab.
    public sealed class BarracksRoster
    {
        public const int KindCount=5;
        public sealed class Warrior
        {
            public WarriorKind Kind {get;internal set;}
            public const float BaseHealth=100;
            public const int MaxLevel=10, MaxExperience=125;
            public int Level {get;internal set;}=1;
            public int Experience {get;internal set;}
            public int VeteranRank=>Experience/25;
            public static float StatMultiplier(int level,int experience)=>1f+.25f*(level-1)+.05f*(experience/25);
            public float Multiplier=>StatMultiplier(Level,Experience);
            public bool HasWeapon {get;internal set;}
            public bool HasArmor {get;internal set;}
            public const float WeaponFactor=1.20f, ArmorFactor=1.25f;
            public float MaxHealth=>BaseHealth*Multiplier*(HasArmor?ArmorFactor:1f);
            public float Damage=>WarriorCombat.BaseDamage(Kind)*Multiplier*(HasWeapon?WeaponFactor:1f);
            public int ArmorPercent=>CombatRules.Armor(CombatRules.ClassOf(Kind),HasArmor);
            public CombatDamageType DamageType=>CombatRules.DamageType(CombatRules.ClassOf(Kind));
            public float Health {get;internal set;}=BaseHealth;
            internal void AddExperience(int amount)
            {
                if(amount<=0)return;
                float old=MaxHealth;Experience=(int)Math.Min(MaxExperience,(long)Experience+amount);
                Health=Math.Min(MaxHealth,Health+MaxHealth-old);
            }
            public bool Assigned {get;internal set;}
            public bool NeedsTreatment=>Health<=MaxHealth*.5f;
        }
        readonly System.Collections.Generic.List<Warrior> units=new System.Collections.Generic.List<Warrior>();
        public System.Collections.Generic.IReadOnlyList<Warrior> Units=>units;
        public int Available(WarriorKind kind)=>units.FindAll(w=>w.Kind==kind&&!w.Assigned&&!w.NeedsTreatment).Count;
        internal Warrior ReserveUnit(WarriorKind kind){Warrior w=null;foreach(var x in units)if(x.Kind==kind&&!x.Assigned&&!x.NeedsTreatment&&(w==null||x.Multiplier>w.Multiplier))w=x;if(w!=null)w.Assigned=true;return w;}
        internal void ReleaseUnit(Warrior w,bool dead=false){if(w==null||!units.Contains(w))return;if(dead)units.Remove(w);else w.Assigned=false;}
        public bool Reserve(WarriorKind kind)=>ReserveUnit(kind)!=null;
        public void Release(WarriorKind kind,bool dead=false)=>ReleaseUnit(units.Find(w=>w.Assigned&&w.Kind==kind),dead);
        public void RecoverIdle(float dt){foreach(var w in units)if(!w.Assigned&&!w.NeedsTreatment)w.Health=Math.Min(w.MaxHealth,w.Health+dt);}
        public bool CanMerge(Warrior first,Warrior second)=>first!=null&&second!=null&&first!=second&&units.Contains(first)&&units.Contains(second)&&!first.Assigned&&!second.Assigned&&!first.NeedsTreatment&&!second.NeedsTreatment&&first.Kind==second.Kind&&first.Level==second.Level&&first.Level<Warrior.MaxLevel;
        public enum MergeResult { Unavailable, Improved, Lost }
        static readonly int[] rates={0,95,90,85,80,72,64,55,45,35};
        public static int Chance(int level)=>level>0&&level<rates.Length?rates[level]:0;
        public bool Merge(Warrior first,Warrior second,ResourceStock stock=null,Func<int,int> roll=null)
            =>Resolve(first,second,stock,roll)==MergeResult.Improved;
        public MergeResult Resolve(Warrior first,Warrior second,ResourceStock stock=null,Func<int,int> roll=null)
        {
            if(!CanMerge(first,second))return MergeResult.Unavailable;
            int value=roll==null?UnityEngine.Random.Range(0,100):roll(100);
            if(value<0||value>=100)return MergeResult.Unavailable;
            bool won=value<Chance(first.Level);
            var refund=new System.Collections.Generic.Dictionary<string,int>();
            if(second.HasWeapon&&(!won||first.HasWeapon))refund.Add(ResourceStock.Weapons,1);
            if(second.HasArmor&&(!won||first.HasArmor))refund.Add(ResourceStock.Armor,1);
            if(refund.Count>0&&(stock==null||!stock.CreditRefund(refund)))return MergeResult.Unavailable;
            if(won)
            {
                float fraction=first.Health/first.MaxHealth;
                first.HasWeapon|=second.HasWeapon;first.HasArmor|=second.HasArmor;
                first.Level++;first.Experience=Math.Min(Warrior.MaxExperience,first.Experience+second.Experience);
                first.Health=Math.Min(first.MaxHealth,first.MaxHealth*fraction);
            }
            units.Remove(second);
            if(refund.Count>0)stock.Notify();
            return won?MergeResult.Improved:MergeResult.Lost;
        }
        public bool CanEquip(Warrior w,ResourceStock stock,bool armor)=>w!=null&&units.Contains(w)&&!w.Assigned&&!w.NeedsTreatment&&stock!=null&&!(armor?w.HasArmor:w.HasWeapon)&&stock.CanAfford(armor?ResourceStock.Armor:ResourceStock.Weapons,1);
        public bool Equip(Warrior w,ResourceStock stock,bool armor)
        {
            if(!CanEquip(w,stock,armor)||!stock.Debit(armor?ResourceStock.Armor:ResourceStock.Weapons,1,false))return false;
            if(armor){float fraction=w.Health/w.MaxHealth;w.HasArmor=true;w.Health=w.MaxHealth*fraction;}else w.HasWeapon=true;
            stock.Notify();return true;
        }
        public int Wounded=>units.FindAll(w=>w.NeedsTreatment).Count;
        public int Capacity {get;internal set;}
        public int Count=>units.Count;
        public int Free=>Math.Max(0,Capacity-Count);
        public BarracksRoster(int capacity){Capacity=Math.Max(0,capacity);}
        public int CountOf(WarriorKind kind)=>units.FindAll(w=>w.Kind==kind).Count;
        public static string Name(WarriorKind kind)
        {switch(kind){case WarriorKind.Swordsman:return "Мечник";case WarriorKind.Archer:return "Лучник";case WarriorKind.Spearman:return "Копейщик";case WarriorKind.Knight:return "Рыцарь";case WarriorKind.Crossbowman:return "Арбалетчик";default:return "Воин";}}
        public string Summary(){var b=new StringBuilder();for(int i=0;i<KindCount;i++){if(i>0)b.AppendLine();b.Append(Name((WarriorKind)i)).Append(": ").Append(CountOf((WarriorKind)i)).Append(" (свободно: ").Append(Available((WarriorKind)i)).Append(')');}return b.ToString();}
        public RecruitmentGame Recruitment {get;}=new RecruitmentGame();
        internal int IndexOf(Warrior w)=>units.IndexOf(w);
        internal void Capture(SaveBuilding d){foreach(var w in units)d.roster.Add(new SaveWarrior{kind=(int)w.Kind,health=w.Health,level=w.Level,experience=w.Experience,weapon=w.HasWeapon,armor=w.HasArmor});Recruitment.Capture(d);}
        internal void Restore(SaveBuilding d){units.Clear();foreach(var w in d.roster)if(units.Count<Capacity&&w.health>0){var unit=new Warrior{Kind=(WarriorKind)w.kind,Level=Math.Max(1,w.level),Experience=w.experience,HasWeapon=w.weapon,HasArmor=w.armor};unit.Health=Math.Min(unit.MaxHealth,w.health);units.Add(unit);}Recruitment.Restore(d);}
        internal bool RestoreExpeditionWarrior(SaveWarrior w)
        {
            if(Free<=0||w==null)return false;
            var unit=new Warrior{Kind=(WarriorKind)w.kind,Level=w.level,Experience=w.experience,HasWeapon=w.weapon,HasArmor=w.armor};
            unit.Health=Math.Min(unit.MaxHealth,w.health);units.Add(unit);return true;
        }
        internal int Recruit(WarriorKind kind,int amount)
        {
            int accepted=Math.Min(Free,Math.Max(0,amount));
            for(int i=0;i<accepted;i++)units.Add(new Warrior{Kind=kind});
            return accepted;
        }
    }
}

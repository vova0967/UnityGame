using System;
using System.Collections.Generic;
namespace CityBuilder
{
    public sealed class ResourceStock
    {
        public const string Gold="gold", Wood="wood", Stone="stone", Food="food", Griffin="griffin", GriffinPowder="griffin_powder", IronOre="iron_ore", Iron="iron", Wool="wool", Fabric="fabric", Clothing="clothing", Planks="planks", StoneBlocks="stone_blocks", Grain="grain", Flour="flour", Bread="bread", Tools="tools", Weapons="weapons", Armor="armor", Water="water", Meat="meat";
        public static readonly string[] MaterialIds={Wood,Stone,Food,IronOre,Iron,GriffinPowder,Wool,Fabric,Clothing,Planks,StoneBlocks,Grain,Flour,Bread,Tools,Weapons,Armor,Water,Meat};
        public static string Name(string id){switch(id){case Wood:return "Дерево";case Stone:return "Камень";case Food:return "Еда";case IronOre:return "Руда";case Iron:return "Железо";case GriffinPowder:return "Грифовый порошок";case Wool:return "Шерсть";case Fabric:return "Ткань";case Clothing:return "Одежда";case Planks:return "Доски";case StoneBlocks:return "Каменные блоки";case Grain:return "Зерно";case Flour:return "Мука";case Bread:return "Хлеб";case Tools:return "Инструменты";case Weapons:return "Оружие";case Armor:return "Доспехи";case Water:return "Вода";case Meat:return "Мясо";case Gold:return "Золото";case Griffin:return "Грифоны";default:return id;}}
        static bool UsesStorage(string id)=>id!=Gold&&id!=Griffin;
        int capacity=int.MaxValue;
        readonly Dictionary<PlacedBuilding,ResourceStock> depots=new Dictionary<PlacedBuilding,ResourceStock>();
        ResourceStock hall;
        public int Capacity {get {if(hall==null)return capacity;long n=0;foreach(var d in depots.Values)n+=d.Capacity;return (int)Math.Min(int.MaxValue,n);}internal set=>capacity=value;}
        decimal food;
        readonly Dictionary<string,int> quantities=new Dictionary<string,int>(StringComparer.Ordinal);
        decimal OwnUsed {get {decimal n=food;foreach(var p in quantities)if(UsesStorage(p.Key))n+=p.Value;return n;}}
        public decimal ExactUsed {get {decimal n=OwnUsed;foreach(var d in depots.Values)n+=d.ExactUsed;return n;}}
        public int Used=>(int)Math.Min(int.MaxValue,Math.Ceiling(ExactUsed));
        public int Free {get {if(hall==null)return (int)Math.Max(0,Math.Min(int.MaxValue,Math.Floor(capacity-OwnUsed)));long n=0;foreach(var d in depots.Values)n+=d.Free;return (int)Math.Min(int.MaxValue,n);}}
        public event Action Changed;
        decimal Own(string id)=>id==Food?food:!string.IsNullOrEmpty(id)&&quantities.TryGetValue(id,out var n)?n:0;
        public decimal GetExact(string id){decimal n=Own(id);if(UsesStorage(id))foreach(var d in depots.Values)n+=d.Own(id);return n;}
        public int Get(string id)=>(int)Math.Floor(GetExact(id));
        public bool CanAfford(string id,int amount)=>!string.IsNullOrWhiteSpace(id)&&amount>=0&&(amount==0||GetExact(id)>=amount);
        void AddOwn(string id,decimal amount){if(id==Food)food+=amount;else quantities[id]=(int)(Own(id)+amount);}
        // Negative changes draw from the hall first, then independent depots. Physical pickups use the local ledger.
        void DebitExact(string id,decimal amount)
        {
            if(hall==null||!UsesStorage(id)){AddOwn(id,-amount);return;}
            foreach(var d in depots.Values){decimal take=Math.Min(d.Own(id),amount);d.AddOwn(id,-take);amount-=take;if(amount<=0)return;}
        }
        internal bool Debit(string id,int amount,bool notify=true){if(!CanAfford(id,amount))return false;DebitExact(id,amount);if(notify)Notify();return true;}
        // Specialty foods remain integer trade/storage resources. If a fractional
        // portion is indispensable, the uneaten remainder becomes ordinary food in
        // that same depot, preserving food and storage space (legacy bread rule).
        public decimal AvailableFood=>GetExact(Food)+GetExact(Bread)+GetExact(Meat);
        decimal EatOwnSpecial(string id,decimal demand)
        {
            decimal eaten=Math.Min(Own(id),Math.Max(0,demand));
            if(eaten<=0)return 0;
            decimal whole=Math.Ceiling(eaten);AddOwn(id,-whole);AddOwn(Food,whole-eaten);return eaten;
        }
        decimal EatSpecial(string id,decimal demand)
        {
            if(demand<=0)return 0;
            if(hall==null)return EatOwnSpecial(id,demand);
            decimal eaten=0;foreach(var d in depots.Values){eaten+=d.EatOwnSpecial(id,demand-eaten);if(eaten>=demand)break;}return eaten;
        }
        // Retain legacy priority for non-ration callers.
        public decimal ConsumeFood(decimal demand,bool notify=true)
        {
            demand=Math.Max(0,demand);decimal eaten=Math.Min(GetExact(Food),demand);DebitExact(Food,eaten);
            eaten+=EatSpecial(Bread,demand-eaten);eaten+=EatSpecial(Meat,demand-eaten);
            if(notify)Notify();return eaten;
        }
        public MealComposition ConsumeBalancedFood(decimal demand,bool notify=true)
        {
            var plan=DietQuality.Plan(demand,GetExact(Food),GetExact(Bread),GetExact(Meat));
            // Consume ordinary food before specialty leftovers can enter its ledger.
            DebitExact(Food,plan.Ordinary);
            var served=new MealComposition(plan.Ordinary,EatSpecial(Bread,plan.Bread),EatSpecial(Meat,plan.Meat));
            if(notify)Notify();return served;
        }
        public void ChargeUpkeep(int amount,bool notify=true){if(amount<=0)return;quantities[Gold]=(int)Math.Max(int.MinValue,(long)Get(Gold)-amount);if(notify)Notify();}
        public bool Credit(string id,int amount)=>!string.IsNullOrWhiteSpace(id)&&CreditBatch(new Dictionary<string,int>{{id,amount}});
        public bool CanAfford(IReadOnlyDictionary<string,int> costs){if(costs==null)return false;foreach(var p in costs)if(!CanAfford(p.Key,p.Value))return false;return true;}
        public bool TrySpend(IReadOnlyDictionary<string,int> costs)=>Spend(costs,true);
        internal bool Spend(IReadOnlyDictionary<string,int> costs,bool notify){if(!CanAfford(costs))return false;foreach(var p in costs)DebitExact(p.Key,p.Value);if(notify)Notify();return true;}
        bool ValidCredit(IReadOnlyDictionary<string,int> amounts,out long incoming){incoming=0;if(amounts==null)return false;foreach(var p in amounts){if(string.IsNullOrWhiteSpace(p.Key)||p.Value<0||GetExact(p.Key)+p.Value>int.MaxValue)return false;if(UsesStorage(p.Key))incoming+=p.Value;}return true;}
        void Distribute(string id,decimal amount,bool overflow)
        {
            if(hall==null||!UsesStorage(id)){AddOwn(id,amount);return;}
            foreach(var d in depots.Values){decimal room=id==Food&&amount!=Math.Floor(amount)?Math.Max(0,d.capacity-d.OwnUsed):d.Free;decimal take=Math.Min(room,amount);d.AddOwn(id,take);amount-=take;if(amount<=0)return;}
            if(overflow&&amount>0)hall.AddOwn(id,amount);
        }
        internal bool CanCreditBatch(IReadOnlyDictionary<string,int> amounts)=>ValidCredit(amounts,out long incoming)&&incoming<=Free;
        public bool CreditBatch(IReadOnlyDictionary<string,int> amounts)=>CreditBatch(amounts,true);
        internal bool CreditBatch(IReadOnlyDictionary<string,int> amounts,bool notify){if(!ValidCredit(amounts,out long incoming)||incoming>Free)return false;foreach(var p in amounts)Distribute(p.Key,p.Value,false);if(notify)Notify();return true;}
        internal bool CreditRefund(IReadOnlyDictionary<string,int> amounts){if(!ValidCredit(amounts,out _))return false;foreach(var p in amounts)Distribute(p.Key,p.Value,true);return true;}
        internal bool TryConvert(string input,int cost,string output,int amount)
        {
            if(!UsesStorage(input)||!UsesStorage(output)||input==output||cost<=0||amount<=0||!CanAfford(input,cost)||GetExact(output)+amount>int.MaxValue)return false;
            // Predict the exact free space after consuming the ingredients. An overfull
            // local depot must not cause a failed recipe to move materials elsewhere.
            decimal remaining=cost;long freeAfter=0;
            if(hall==null)freeAfter=(long)Math.Max(0,Math.Floor(capacity-OwnUsed+cost));
            else foreach(var d in depots.Values){decimal take=Math.Min(d.Own(input),remaining);remaining-=take;freeAfter+=(long)Math.Max(0,Math.Floor(d.capacity-d.OwnUsed+take));}
            if(freeAfter<amount)return false;
            DebitExact(input,cost);Distribute(output,amount,false);return true;
        }
        internal bool TryConvert(IReadOnlyDictionary<string,int> inputs,string output,int amount)
        {
            if(inputs==null||inputs.Count==0||string.IsNullOrWhiteSpace(output)||!UsesStorage(output)||amount<=0||GetExact(output)+amount>int.MaxValue)return false;
            foreach(var pair in inputs)
                if(string.IsNullOrWhiteSpace(pair.Key)||!UsesStorage(pair.Key)||pair.Key==output||pair.Value<=0||!CanAfford(pair.Key,pair.Value))return false;
            var remaining=new Dictionary<string,decimal>();foreach(var pair in inputs)remaining.Add(pair.Key,pair.Value);
            long freeAfter=0;
            if(hall==null){decimal released=0;foreach(var pair in inputs)released+=pair.Value;freeAfter=(long)Math.Max(0,Math.Floor(capacity-OwnUsed+released));}
            else foreach(var d in depots.Values)
            {
                decimal released=0;foreach(var pair in inputs){decimal take=Math.Min(d.Own(pair.Key),remaining[pair.Key]);remaining[pair.Key]-=take;released+=take;}
                freeAfter+=(long)Math.Max(0,Math.Floor(d.capacity-d.OwnUsed+released));
            }
            if(freeAfter<amount)return false;
            foreach(var pair in inputs)DebitExact(pair.Key,pair.Value);
            Distribute(output,amount,false);return true;
        }
        internal void RegisterDepot(PlacedBuilding b,int cap,bool isHall)
        {
            if(depots.ContainsKey(b))return;
            var local=new ResourceStock{capacity=Math.Max(0,cap)};local.Changed+=Notify;depots.Add(b,local);
            if(!isHall)return;hall=local;
            foreach(var p in new Dictionary<string,int>(quantities))if(UsesStorage(p.Key)){local.AddOwn(p.Key,p.Value);quantities.Remove(p.Key);}local.food=food;food=0;
        }
        internal void ResizeDepot(PlacedBuilding b,int cap){if(depots.TryGetValue(b,out var d))d.capacity=Math.Max(0,cap);}
        internal void RemoveDepot(PlacedBuilding b)
        {if(!depots.TryGetValue(b,out var d)||d==hall)return;depots.Remove(b);d.Changed-=Notify;foreach(var p in d.quantities)Distribute(p.Key,p.Value,true);Distribute(Food,d.food,true);}
        public ResourceStock AtDepot(PlacedBuilding b)=>b&&depots.TryGetValue(b,out var d)?d:null;
        internal void Capture(SettlementSnapshot s){var all=new Dictionary<string,int>(quantities);foreach(var d in depots.Values)foreach(var p in d.quantities){all.TryGetValue(p.Key,out int n);all[p.Key]=n+p.Value;}s.stock=SettlementSnapshot.Amounts(all);s.food=SettlementSnapshot.Decimal(GetExact(Food));s.storageSchema=1;}
        internal void CaptureDepot(PlacedBuilding b,SaveBuilding data){var d=AtDepot(b);if(d==null)return;data.depotStock=SettlementSnapshot.Amounts(d.quantities);data.depotFood=SettlementSnapshot.Decimal(d.food);}
        internal void Restore(SettlementSnapshot s,System.Collections.Generic.List<PlacedBuilding> buildings)
        {
            quantities.Clear();food=0;foreach(var d in depots.Values){d.quantities.Clear();d.food=0;}
            var remaining=SettlementSnapshot.Dictionary(s.stock);decimal f=SettlementSnapshot.Parse(s.food);
            if(s.storageSchema>0)for(int i=0;i<buildings.Count;i++)
            {
                var d=AtDepot(buildings[i]);if(d==null)continue;var saved=s.buildings[i];
                foreach(var p in saved.depotStock??new List<SaveAmount>()){if(!UsesStorage(p.id)||p.id==Food||p.value<0||!remaining.TryGetValue(p.id,out int available))continue;int n=Math.Min(p.value,Math.Max(0,available));d.AddOwn(p.id,n);remaining[p.id]-=n;}
                decimal nFood=Math.Min(f,Math.Max(0,SettlementSnapshot.Parse(saved.depotFood??"0")));d.food=nFood;f-=nFood;
            }
            foreach(var p in remaining)Distribute(p.Key,p.Value,true);Distribute(Food,f,true);
        }
        internal void Notify()=>Changed?.Invoke();
    }
}

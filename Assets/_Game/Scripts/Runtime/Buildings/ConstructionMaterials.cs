using System;
using System.Collections.Generic;
namespace CityBuilder
{
    // Site ledger: requirements are independent of stock. Each claim atomically
    // debits a batch from shared stock; cancellation returns the undelivered batch.
    public sealed class ConstructionMaterials
    {
        readonly Dictionary<string,int> required = new Dictionary<string,int>(StringComparer.Ordinal);
        readonly Dictionary<string,int> reserved = new Dictionary<string,int>(StringComparer.Ordinal);
        readonly Dictionary<string,int> delivered = new Dictionary<string,int>(StringComparer.Ordinal);
        public long RequiredTotal { get; private set; }
        public long DeliveredTotal { get; private set; }
        public bool Ready => DeliveredTotal == RequiredTotal;
        static int Get(Dictionary<string,int> data,string id)=>data.TryGetValue(id,out int n)?n:0;
        public ConstructionMaterials(IReadOnlyDictionary<string,int> costs)
        {
            foreach(var p in costs)if(p.Key!=ResourceStock.Gold&&p.Value>0){required.Add(p.Key,p.Value);RequiredTotal+=p.Value;}
        }
        public int Missing(string id)=>Get(required,id)-Get(reserved,id)-Get(delivered,id);
        public bool HasAvailable(ResourceStock stock)
        {
            if(stock==null)return false;
            foreach(var p in required)if(Missing(p.Key)>0&&stock.Get(p.Key)>0)return true;
            return false;
        }
        public bool WaitingForStock(ResourceStock stock)
        {
            foreach(var p in required)if(Missing(p.Key)>0&&stock.Get(p.Key)<=0)return true;
            return false;
        }
        public bool TryClaim(ResourceStock stock,out string id,out int amount,int carryLimit=5)
        {
            if(stock!=null)foreach(var p in required)
            {
                int n=Math.Min(Math.Max(0,carryLimit),Math.Min(Missing(p.Key),stock.Get(p.Key)));if(n<=0)continue;
                if(!stock.Debit(p.Key,n,false))continue;
                id=p.Key;amount=n;reserved[id]=Get(reserved,id)+n;stock.Notify();return true;
            }
            id=null;amount=0;return false;
        }
        bool CanRelease(string id,int amount)=>!string.IsNullOrEmpty(id)&&amount>0&&Get(reserved,id)>=amount;
        public bool Release(ResourceStock stock,string id,int amount)
        {
            if(stock==null||!CanRelease(id,amount))return false;
            // A cancelled claim must not disappear just because the depot filled up.
            if(!stock.CreditRefund(new Dictionary<string,int>{{id,amount}}))return false;
            reserved[id]-=amount;stock.Notify();return true;
        }
        public bool Deliver(string id,int amount)
        {
            if(!CanRelease(id,amount))return false;
            reserved[id]-=amount;delivered[id]=Get(delivered,id)+amount;DeliveredTotal+=amount;return true;
        }
        internal void AddDeliveredRefund(Dictionary<string,int> refund,bool full=false)
        {
            foreach(var p in delivered)if(p.Value>0){refund.TryGetValue(p.Key,out int n);refund[p.Key]=n+(full?p.Value:PlacedBuilding.HalfRefund(p.Value));}
        }
        internal SaveLedger Capture(SettlementSnapshot s)
        {foreach(var p in reserved)s.Refund(p.Key,p.Value);return new SaveLedger{required=SettlementSnapshot.Amounts(required),delivered=SettlementSnapshot.Amounts(delivered)};}
        internal static ConstructionMaterials Restore(SaveLedger data)
        {
            if(data==null)return null;var result=new ConstructionMaterials(SettlementSnapshot.Dictionary(data.required));
            foreach(var p in data.delivered){int n=Math.Min(Math.Max(0,p.value),result.Missing(p.id));if(n==0)continue;result.delivered[p.id]=n;result.DeliveredTotal+=n;}return result;
        }
        public string Summary(ResourceStock stock)
        {
            var parts=new List<string>();foreach(var p in required)
            {
                string name=ResourceStock.Name(p.Key);
                int shortage=Math.Max(0,Missing(p.Key)-stock.Get(p.Key));
                parts.Add($"{name}: {Get(delivered,p.Key)}/{p.Value} (назначено: {Get(reserved,p.Key)})"+(shortage>0?$" · не хватает {shortage}":""));
            }
            return string.Join("\n",parts);
        }
    }
}

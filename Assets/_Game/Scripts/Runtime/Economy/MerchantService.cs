using System;
using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public sealed class MerchantService
    {
        public const string BuildingId="trading_post";
        public sealed class Offer
        {
            public string Resource {get;internal set;}
            public int BuyPrice {get;internal set;}
            public int SellPrice {get;internal set;}
            public int Stock {get;internal set;}
        }
        static readonly string[] ids=ResourceStock.MaterialIds;
        static readonly int[] basePrices={3,4,2,5,16,5,6,40,180,9,12,3,5,4,50,80,100,2,5};
        static readonly int[] maxStock={90,80,100,60,30,60,50,16,5,45,40,90,60,80,12,10,8,100,80};
        readonly WorldGrid grid;
        readonly List<Offer> offers=new List<Offer>();
        int visit=-1,seed;
        PlacedBuilding visualPost;
        GameObject merchantVisual;
        public MerchantService(WorldGrid grid){this.grid=grid;seed=Guid.NewGuid().GetHashCode();if(seed==0)seed=1;}
        public static bool TradingCycle(int cycle)=>cycle>=6&&cycle<=8;
        public bool Present=>grid.StartupComplete&&!grid.RaidActive&&!grid.Economy.GameOver&&TradingCycle(grid.Economy.RaidCycle);
        public IReadOnlyList<Offer> Offers {get {EnsureVisit();return offers;}}
        bool IsPost(PlacedBuilding b)=>b&&b.IsComplete&&b.Health>0&&b.Definition.id==BuildingId&&b.gameObject.activeInHierarchy;
        public bool Available(PlacedBuilding b)=>IsPost(b)&&Present&&!grid.IsPaused;
        public string Status(PlacedBuilding b)
        {
            if(!grid.StartupComplete)return "Торговля после завершения стартовых заданий.";
            if(grid.RaidActive)return "Во время рейда торговля закрыта.";
            if(Present)return $"Торговец на месте · такт {grid.Economy.RaidCycle}/12. Уедет в начале 9-го такта.";
            int c=grid.Economy.RaidCycle;int wait=c<6?6-c:18-c;
            return $"Торговец приезжает с 6-го по 8-й такт. До визита: {wait} такт(а).";
        }
        public static List<Offer> GenerateOffers(int seed,int number)
        {
            var result=new List<Offer>();var rng=new System.Random(unchecked(seed*397^number));
            for(int i=0;i<ids.Length;i++)
            {
                int buy=Math.Max(2,(basePrices[i]*rng.Next(80,131)+50)/100);
                int sell=Math.Max(1,Math.Min(buy-1,buy*65/100));
                int stock=rng.Next(Math.Max(1,maxStock[i]/2),maxStock[i]+1);
                result.Add(new Offer{Resource=ids[i],BuyPrice=buy,SellPrice=sell,Stock=stock});
            }
            return result;
        }
        void Generate(int number){visit=number;offers.Clear();offers.AddRange(GenerateOffers(seed,number));}
        void EnsureVisit(){if(Present&&visit!=grid.Economy.RaidCycleIndex)Generate(grid.Economy.RaidCycleIndex);}
        internal void Capture(SettlementSnapshot s)
        {
            EnsureVisit();s.merchantSeed=seed;s.merchantVisit=visit;s.merchantStock.Clear();foreach(var offer in offers)s.merchantStock.Add(new SaveAmount(offer.Resource,offer.Stock));
        }
        static bool ValidSavedOffers(List<SaveAmount> saved)
        {
            if(saved==null||saved.Count<9||saved.Count>ids.Length)return false;
            var seen=new HashSet<string>();foreach(var item in saved)
                if(item==null||item.value<0||Array.IndexOf(ids,item.id)<0||!seen.Add(item.id))return false;
            for(int i=0;i<9;i++)if(!seen.Contains(ids[i]))return false;
            return true;
        }
        internal void Restore(SettlementSnapshot s)
        {
            if(s.merchantSeed!=0)seed=s.merchantSeed;
            if(s.merchantSeed!=0&&s.merchantVisit>=0&&s.merchantVisit<=grid.Economy.RaidCycleIndex&&s.merchantStock!=null&&ValidSavedOffers(s.merchantStock))
            {
                Generate(s.merchantVisit);foreach(var o in offers){var saved=s.merchantStock.Find(x=>x!=null&&x.id==o.Resource);if(saved!=null)o.Stock=Math.Max(0,saved.value);}
            }
            EnsureVisit();
        }
        public int TotalPrice(Offer offer,int count,bool buy)=>grid.Economy.Research.TradeTotal(offer.BuyPrice,offer.SellPrice,count,buy);
        public string Block(PlacedBuilding post,Offer offer,int count,bool buy)
        {
            if(!Available(post))return "Торговец недоступен.";
            EnsureVisit();if(offer==null||!offers.Contains(offer)||count<=0||count>10)return "Предложение устарело.";
            var stock=grid.Stock;int total=TotalPrice(offer,count,buy);
            if(buy){if(offer.Stock<count)return "У торговца недостаточно товара.";if(!stock.CanAfford(ResourceStock.Gold,total))return "Недостаточно золота.";if(!stock.CanCreditBatch(new Dictionary<string,int>{{offer.Resource,count}}))return "Недостаточно места в хранилищах.";}
            else {if(!stock.CanAfford(offer.Resource,count))return "Недостаточно ресурса.";if(offer.Stock>int.MaxValue-count||!stock.CanCreditBatch(new Dictionary<string,int>{{ResourceStock.Gold,total}}))return "Достигнут лимит запасов.";}
            return null;
        }
        public bool Trade(PlacedBuilding post,Offer offer,int count,bool buy,out string message)
        {
            message=Block(post,offer,count,buy);if(message!=null)return false;
            int total=TotalPrice(offer,count,buy);string input=buy?ResourceStock.Gold:offer.Resource,output=buy?offer.Resource:ResourceStock.Gold;
            int debit=buy?total:count,credit=buy?count:total;
            if(!grid.Stock.Debit(input,debit,false)){message="Недостаточно ресурсов.";return false;}
            if(!grid.Stock.CreditBatch(new Dictionary<string,int>{{output,credit}},false)){grid.Stock.CreditRefund(new Dictionary<string,int>{{input,debit}});grid.Stock.Notify();message="Обмен не выполнен.";return false;}
            offer.Stock+=buy?-count:count;grid.Stock.Notify();message=$"{(buy?"Куплено":"Продано")}: {ResourceStock.Name(offer.Resource)} ×{count} за {total} зол.";return true;
        }
        internal void Tick()
        {
            EnsureVisit();PlacedBuilding post=null;
            if(Present)foreach(var b in grid.PlacedBuildings)if(IsPost(b)){post=b;break;}
            if(merchantVisual&&(!post||post!=visualPost)){UnityEngine.Object.Destroy(merchantVisual);merchantVisual=null;visualPost=null;}
            if(!post)return;
            if(!merchantVisual){visualPost=post;merchantVisual=new GameObject("Visiting_Merchant");merchantVisual.transform.SetParent(grid.transform,false);CreateVisual(merchantVisual.transform);}
            // Park the wagon on the trading post's own platform, without blocking public paths.
            merchantVisual.transform.position=grid.Center(post.Anchor,post.Footprint)+Quaternion.Euler(0,post.QuarterTurns*90f,0)*new Vector3(.42f,0,-.38f)*grid.cellSize;
            merchantVisual.transform.rotation=Quaternion.Euler(0,post.QuarterTurns*90f,0);merchantVisual.transform.localScale=Vector3.one*grid.cellSize;
        }
        void CreateVisual(Transform root)
        {
            void Part(string name,PrimitiveType type,Vector3 position,Vector3 size,Color color,Quaternion rotation)
            {
                var go=RuntimePrimitive.Create(type);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=position;go.transform.localScale=size;go.transform.localRotation=rotation;
                var r=go.GetComponent<Renderer>();r.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);r.SetPropertyBlock(block);
            }
            var brown=new Color(.54f,.34f,.16f);var dark=new Color(.24f,.20f,.16f);var cloth=new Color(.65f,.22f,.13f);
            Part("Cart",PrimitiveType.Cube,new Vector3(0,.23f,0),new Vector3(.46f,.23f,.65f),brown,Quaternion.identity);
            for(int i=-1;i<=1;i+=2)Part("Wheel",PrimitiveType.Cylinder,new Vector3(i*.25f,.14f,0),new Vector3(.28f,.055f,.28f),dark,Quaternion.Euler(0,0,90));
            Part("Cargo",PrimitiveType.Cube,new Vector3(0,.42f,.06f),new Vector3(.37f,.20f,.42f),cloth,Quaternion.identity);
            Part("Merchant",PrimitiveType.Capsule,new Vector3(-.43f,.32f,-.15f),new Vector3(.23f,.32f,.23f),cloth,Quaternion.identity);
            Part("Head",PrimitiveType.Sphere,new Vector3(-.43f,.67f,-.15f),Vector3.one*.20f,new Color(.87f,.67f,.46f),Quaternion.identity);
            Part("Hat",PrimitiveType.Cylinder,new Vector3(-.43f,.78f,-.15f),new Vector3(.29f,.055f,.29f),brown,Quaternion.identity);
        }
    }
}

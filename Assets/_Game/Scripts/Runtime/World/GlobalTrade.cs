using System;
using UnityEngine;
namespace CityBuilder
{
    // Persistent diplomacy is independent of the procedural map and local merchant.
    public sealed class GlobalTrade
    {
        public const int Schema=1, MaxCargo=100, MaxEscort=4, GiftCost=50, AgreementCost=100;
        readonly WorldGrid grid;
        readonly int[] relations={0,0,40,0,-60,0};
        int agreements;
        public GlobalTrade(WorldGrid grid){this.grid=grid;}
        public static bool External(WorldFaction f)=>(int)f>=2&&(int)f<=5;
        public int Relation(WorldFaction f)=>External(f)?relations[(int)f]:0;
        public bool Agreement(WorldFaction f)=>External(f)&&(agreements&(1<<(int)f))!=0;
        public bool CanTrade(WorldFaction f)=>External(f)&&Relation(f)>=-20&&(grid.Wars==null||!grid.Wars.AtWar(f));
        public string Attitude(WorldFaction f)=>!External(f)?GlobalSettlements.AttitudeName(f):(grid.Wars!=null&&grid.Wars.AtWar(f)||Relation(f)<-20)?"Враждебное":Relation(f)>=30?"Дружественное":"Нейтральное";
        public static string Resource(int r)=>r==0?ResourceStock.Food:r==1?ResourceStock.Wood:ResourceStock.Stone;
        public static int Stock(GlobalSettlement s,int r)=>r==0?s.Food:r==1?s.Wood:s.Stone;
        internal static void SetStock(GlobalSettlement s,int r,int n){if(r==0)s.Food=n;else if(r==1)s.Wood=n;else s.Stone=n;}
        public static int Price(int resource,int stock,int capacity,bool buy)
        {
            int basis=resource==2?4:resource==1?3:2;
            int percent=150-Math.Max(0,Math.Min(100,stock*100/Math.Max(1,capacity)));
            int ask=Math.Max(2,(basis*percent+99)/100);
            return buy?ask:Math.Max(1,ask/2);
        }
        internal void Goodwill(WorldFaction f,int value){if(External(f))relations[(int)f]=Math.Min(100,Relation(f)+value);}
        public int Quote(GlobalSettlement s,int resource,bool buy)
        {
            int value=Price(resource,Stock(s,resource),GlobalSettlements.StockCapacity(s.Level),buy);
            int trust=grid.Council?.At(s.SiteId)?.standing??0;
            if(trust>=40&&buy)value=Math.Max(2,value-1);
            if(trust<=-20&&buy)value=Math.Min(6,value+1);
            return value;
        }
        public int Discount(GlobalSettlement s,bool buy)=>buy?grid.Economy.Research.TradeDiscount+(Agreement(s.Faction)?10:0):0;
        public static int Total(int quantity,int price,int discount)=>(quantity*price*(100-discount)+99)/100;
        // Cumulative rounding partitions the original escrow exactly, including losses.
        public static int SegmentCost(int start,int count,int price,int discount)=>Total(start+count,price,discount)-Total(start,price,discount);
        bool Ready=>grid.StartupComplete&&!grid.RaidActive&&!grid.Economy.GameOver;
        public bool Gift(WorldFaction f,out string message)
        {
            message="Подарок недоступен";if(!Ready||!External(f)||Relation(f)>=100||!grid.Stock.Debit(ResourceStock.Gold,GiftCost,false))return false;
            relations[(int)f]=Math.Min(100,Relation(f)+10);grid.Stock.Notify();message="Отношения +10";return true;
        }
        public bool Sign(WorldFaction f,out string message)
        {
            message="Нужно отношение от +30 и 100 золота";if(!Ready||!CanTrade(f)||Relation(f)<30||Agreement(f)||!grid.Stock.Debit(ResourceStock.Gold,AgreementCost,false))return false;
            agreements|=1<<(int)f;grid.Stock.Notify();message="Торговое соглашение заключено";return true;
        }
        internal void DeclareWar(WorldFaction f)
        {
            if(!External(f)||(grid.Wars!=null&&!grid.Wars.CanAttack(f)))return;
            grid.Wars?.MarkWar(f);
            relations[(int)f]=Math.Min(Relation(f),-60);agreements&=~(1<<(int)f);
        }
        internal void MakePeace(WorldFaction f){if(External(f))relations[(int)f]=Math.Max(-20,Relation(f));}
        public static int Loss(int seed,int id,int escorts,int quantity)
        {
            unchecked{uint h=(uint)seed^(uint)id*0x9E3779B9u;h^=h>>16;h*=0x7FEB352Du;h^=h>>15;h*=0x846CA68Bu;h^=h>>16;return h%100<(uint)Math.Max(0,25-7*escorts)?(quantity+3)/4:0;}
        }
        internal void Exchange(SaveGlobalExpedition p)
        {
            p.tradeLost=Loss(grid.WorldSeed,p.id,p.warriors.Count,p.tradeQuantity);
            var s=grid.ExternalSettlements.At(p.targetSite);if(s==null||!CanTrade(s.Faction))return;
            int available=p.tradeQuantity-p.tradeLost,stock=Stock(s,p.tradeResource);
            bool buy=p.tradeKind==1;
            p.tradeFilled=buy?Math.Min(available,stock):Math.Min(available,Math.Min(GlobalSettlements.StockCapacity(s.Level)-stock,s.Gold/p.tradePrice));
            if(buy)while(p.tradeFilled>0&&SegmentCost(p.tradeLost,p.tradeFilled,p.tradePrice,p.tradeDiscount)>GlobalSettlements.GoldCapacity(s.Level)-s.Gold)p.tradeFilled--;
            int cost=SegmentCost(p.tradeLost,p.tradeFilled,p.tradePrice,p.tradeDiscount);
            SetStock(s,p.tradeResource,stock+(buy?-p.tradeFilled:p.tradeFilled));s.Gold+=buy?cost:-cost;
            if(p.tradeFilled>0){Goodwill(s.Faction,1);grid.Council?.At(s.SiteId)?.Adjust(3);SunvaleAudio.Play("trade");}
        }
        internal void Capture(SettlementSnapshot s){s.globalTradeSchema=Schema;s.globalRelations=(int[])relations.Clone();s.globalTradeAgreements=agreements;}
        internal void Restore(SettlementSnapshot s){if(s==null||s.globalTradeSchema==0)return;Array.Copy(s.globalRelations,relations,6);agreements=s.globalTradeAgreements;}
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s==null)return false;
            if(s.globalTradeSchema==0)return s.globalTradeAgreements==0&&(s.globalRelations==null||s.globalRelations.Length==0);
            if(s.globalTradeSchema!=Schema||s.globalMapSchema!=GlobalWorld.GenerationVersion||s.globalRelations==null||s.globalRelations.Length!=6||(s.globalTradeAgreements&~60)!=0)return false;
            for(int i=0;i<6;i++)if(s.globalRelations[i]<-100||s.globalRelations[i]>100||(i<2&&s.globalRelations[i]!=0)||((s.globalTradeAgreements&(1<<i))!=0&&s.globalRelations[i]<30))return false;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;

namespace CityBuilder
{
    public enum Proposal { None, Market, Order, Aid, Gift, Demand, Ceasefire }
    [Serializable]
    public sealed class CityContact
    {
        public int site,owner,standing,expiry,resource,amount,price,visitAfter;
        public Proposal kind;
        public bool negotiated;
        internal CityContact Copy()=>(CityContact)MemberwiseClone();
        internal void Clear(){kind=Proposal.None;expiry=amount=price=resource=0;negotiated=false;}
        internal void Adjust(int change){standing=Math.Max(-100,Math.Min(100,standing+change));}
        public int BargainChance=>Math.Max(20,Math.Min(90,55+standing/2));
        public bool Commercial=>kind==Proposal.Order||kind==Proposal.Market;
        public string Description
        {
            get
            {
                string cargo=ResourceStock.Name(GlobalTrade.Resource(resource))+" × "+amount;
                switch(kind)
                {
                    case Proposal.Market:return $"Ярмарка\nКупить у города {cargo} за {price} зол.";
                    case Proposal.Order:return $"Заказ гильдии\nПередать {cargo} за {price} зол.";
                    case Proposal.Gift:return $"Дар соседей\nГород прислал {cargo}";
                    case Proposal.Aid:return $"Просьба о помощи\nПередать {cargo}   •   Доверие +18";
                    case Proposal.Demand:return $"Ультиматум   •   {price} зол.\nОтказ или истечение срока приведёт к войне.";
                    case Proposal.Ceasefire:return $"Мирная делегация   •   {price} зол.\nПеремирие со всей фракцией на {GlobalWars.TruceMinutes} мин.";
                    default:return "Нет открытых предложений";
                }
            }
        }
    }

    // Contacts are local to the current owner. Treaties and wars remain faction-wide.
    public sealed class CityCouncil
    {
        const int Deadline=8,VisitPeriod=12;
        readonly WorldGrid grid;
        readonly List<CityContact> contacts=new List<CityContact>();
        int Now=>grid.Economy.MainGameCycles;
        public string Report {get;private set;}="";
        public IReadOnlyList<CityContact> Contacts=>contacts;
        public int Count {get{int n=0;foreach(var c in contacts)if(c.kind!=Proposal.None)n++;return n;}}
        public CityCouncil(WorldGrid grid,SettlementSnapshot snapshot)
        {
            this.grid=grid;
            if(snapshot!=null&&snapshot.councilSchema==1)
            {
                foreach(var c in snapshot.contacts)contacts.Add(c.Copy());
                Report=snapshot.councilReport??"";
            }
            Sync();
        }
        public CityContact At(int site)
        {
            foreach(var c in contacts)if(c.site==site&&(int)grid.ExternalSettlements.Owner(site)==c.owner)return c;
            return null;
        }
        public void Sync()
        {
            for(int i=contacts.Count-1;i>=0;i--)
            {
                var c=contacts[i];var f=(WorldFaction)c.owner;
                if(grid.ExternalSettlements.Owner(c.site)!=f){contacts.RemoveAt(i);continue;}
                if(c.kind==Proposal.None)continue;
                bool war=grid.Wars.AtWar(f);
                if(war!=(c.kind==Proposal.Ceasefire)||c.kind==Proposal.Demand&&!grid.Wars.CanAttack(f))c.Clear();
            }
            foreach(var site in grid.GlobalMap.Sites)
            {
                var f=grid.ExternalSettlements.Owner(site.Id);
                if(!GlobalTrade.External(f)||At(site.Id)!=null)continue;
                contacts.Add(new CityContact{site=site.Id,owner=(int)f,standing=grid.Trade.Relation(f)/2});
            }
            contacts.Sort((a,b)=>a.site.CompareTo(b.site));
        }
        // World events never advance Unity's random stream or change on reload.
        static int Hash(int seed,int site,int minute,int salt)
        {
            unchecked
            {
                uint h=(uint)(seed^site*26544357^minute*314159^salt*7919);
                h^=h>>16;h*=0x7feb352du;h^=h>>15;h*=0x846ca68bu;return (int)((h^(h>>16))&0x7fffffff);
            }
        }
        int Until(int delta)=>(int)Math.Min(int.MaxValue,(long)Now+delta);
        void Refuse(CityContact c)
        {
            var f=(WorldFaction)c.owner;
            bool war=c.kind==Proposal.Demand&&grid.Wars.CanAttack(f)&&!grid.Wars.AtWar(f);
            c.Adjust(war?-15:c.kind==Proposal.Aid?-6:-2);c.Clear();
            if(war){grid.Trade.DeclareWar(f);Report=GlobalSettlements.Name(f)+" объявляет войну";SunvaleAudio.Play("alarm");}
        }
        public void Minute()
        {
            Sync();
            foreach(var c in contacts)
            {
                if(c.kind==Proposal.None||c.expiry>Now)continue;
                if(c.kind==Proposal.Demand||c.kind==Proposal.Aid)Refuse(c);else c.Clear();
            }
            Sync();
            if(Now%4!=2||contacts.Count==0||Count>=3)return;
            int start=(Hash(grid.WorldSeed,0,0,1)%contacts.Count+Now/4)%contacts.Count;
            for(int i=0;i<contacts.Count;i++)
            {
                var c=contacts[(start+i)%contacts.Count];
                if(c.kind!=Proposal.None||contacts.Exists(x=>x.owner==c.owner&&x.kind!=Proposal.None))continue;
                var s=grid.ExternalSettlements.At(c.site);var f=s.Faction;
                int roll=Hash(grid.WorldSeed,c.site,Now,2)%100;
                int rich=0,poor=0;
                for(int r=1;r<3;r++)
                {
                    if(GlobalTrade.Stock(s,r)>GlobalTrade.Stock(s,rich))rich=r;
                    if(GlobalTrade.Stock(s,r)<GlobalTrade.Stock(s,poor))poor=r;
                }
                if(grid.Wars.AtWar(f)){c.kind=Proposal.Ceasefire;c.price=Math.Max(20,48-c.standing/3);}
                else if(grid.Wars.CanAttack(f)&&(c.standing<=-20||grid.Trade.Relation(f)<-15||roll<12&&c.standing<=0&&!grid.Trade.Agreement(f)))
                {c.kind=Proposal.Demand;c.price=25+5*s.Level;}
                else
                {
                    bool gift=c.standing>=25&&roll<30;
                    bool request=GlobalTrade.Stock(s,poor)<12||roll>=78;
                    bool order=!request&&!gift&&roll>=45;
                    c.kind=gift?Proposal.Gift:request?Proposal.Aid:order?Proposal.Order:Proposal.Market;
                    c.resource=request||order?poor:rich;
                    int available=GlobalTrade.Stock(s,c.resource);
                    int room=GlobalSettlements.StockCapacity(s.Level)-available;
                    c.amount=Math.Min(8+2*s.Level,request||order?room:available);
                    if(c.amount<1){c.Clear();continue;}
                    if(c.Commercial)
                    {
                        int basis=grid.Trade.Quote(s,c.resource,!order)*c.amount;
                        c.price=order?Math.Min(s.Gold,basis+Math.Max(2,c.standing/10)):Math.Max(1,basis-Math.Max(2,c.standing/8));
                        if(c.price<1||!order&&s.Gold+c.price>GlobalSettlements.GoldCapacity(s.Level)){c.Clear();continue;}
                    }
                }
                c.expiry=Until(Deadline);
                Report=grid.ExternalSettlements.SiteName(c.site)+"   •   Новое письмо";
                SunvaleAudio.Play(c.kind==Proposal.Demand?"alarm":"letter");break;
            }
        }
        public enum Reply { Accept, Decline, Bargain, Visit }
        public bool Answer(int site,Reply reply,out string message)
        {
            message="Предложение уже недоступно";
            if(grid.RaidActive||grid.Economy.GameOver||!grid.StartupComplete)return false;
            Sync();var c=At(site);if(c==null)return false;
            var town=grid.ExternalSettlements.At(site);var f=town.Faction;
            if(reply==Reply.Visit)
            {
                message="Визит стоит 20 золота и доступен раз в 12 мин. в мирное время";
                if(grid.Wars.AtWar(f)||Now<c.visitAfter||c.standing>=100||!grid.Stock.Debit(ResourceStock.Gold,20,false))return false;
                c.visitAfter=Until(VisitPeriod);c.Adjust(10);grid.Trade.Goodwill(f,2);message="Визит завершён   •   Доверие +10";
            }
            else if(c.kind==Proposal.None||c.expiry<=Now)return false;
            else if(reply==Reply.Decline)
            {
                bool war=c.kind==Proposal.Demand;Refuse(c);message=war?Report:"Предложение отклонено";
            }
            else if(reply==Reply.Bargain)
            {
                if(!c.Commercial||c.negotiated)return false;
                c.negotiated=true;
                if(Hash(grid.WorldSeed,c.site,c.expiry,3)%100<c.BargainChance)
                {
                    int diff=Math.Max(1,c.price/5);
                    c.price=c.kind==Proposal.Order?Math.Min(town.Gold,c.price+diff):Math.Max(1,c.price-diff);
                    message="Согласованы новые условия";
                }
                else{c.Adjust(-4);message="Город оставил прежнюю цену   •   Доверие −4";}
            }
            else if(reply==Reply.Accept)
            {
                var kind=c.kind;
                if(kind==Proposal.Ceasefire||kind==Proposal.Demand)
                {
                    message="Не хватает золота";
                    if(!grid.Stock.Debit(ResourceStock.Gold,c.price,false))return false;
                    if(kind==Proposal.Ceasefire)grid.Wars.Settle(f);
                }
                else
                {
                    message="Проверьте запасы и свободное место обоих городов";
                    if(!Exchange(town,c,grid.Stock))return false;
                }
                int delta=kind==Proposal.Aid?18:kind==Proposal.Demand?10:kind==Proposal.Ceasefire?14:7;
                c.Adjust(delta);grid.Trade.Goodwill(f,kind==Proposal.Aid?7:2);
                c.Clear();message=$"Соглашение исполнено   •   Доверие +{delta}";
            }
            else return false;
            Report=message;Sync();grid.Stock.Notify();SunvaleAudio.Play("letter");return true;
        }
        internal static bool Exchange(GlobalSettlement s,CityContact c,ResourceStock stock)
        {
            bool selling=c.kind==Proposal.Order||c.kind==Proposal.Aid;
            int delta=selling?c.amount:-c.amount;
            int goods=GlobalTrade.Stock(s,c.resource)+delta;
            int gold=s.Gold+(selling?-c.price:c.price);
            if(goods<0||goods>GlobalSettlements.StockCapacity(s.Level)||gold<0||gold>GlobalSettlements.GoldCapacity(s.Level))return false;
            string id=GlobalTrade.Resource(c.resource);
            var income=new Dictionary<string,int>();
            if(!selling)income.Add(id,c.amount);else if(c.price>0)income.Add(ResourceStock.Gold,c.price);
            if(!stock.CanCreditBatch(income)||!stock.Debit(selling?id:ResourceStock.Gold,selling?c.amount:c.price,false))return false;
            stock.CreditBatch(income,false);GlobalTrade.SetStock(s,c.resource,goods);s.Gold=gold;
            return true;
        }
        public void Capture(SettlementSnapshot s)
        {
            Sync();s.councilSchema=1;s.contacts=new List<CityContact>();s.councilReport=Report;
            foreach(var c in contacts)s.contacts.Add(c.Copy());
        }
        public static bool Valid(SettlementSnapshot s)
        {
            if(s.councilSchema==0)return s.contacts==null||s.contacts.Count==0;
            if(s.councilSchema!=1||s.contacts==null||s.globalSettlements==null||s.contacts.Count>s.globalSettlements.Count||s.councilReport?.Length>256)return false;
            var seen=new HashSet<int>();int active=0;
            foreach(var c in s.contacts)
            {
                if(c==null||!seen.Add(c.site)||!GlobalTrade.External((WorldFaction)c.owner)||
                    !s.globalSettlements.Exists(x=>x!=null&&x.siteId==c.site&&x.faction==c.owner)||
                    c.standing< -100||c.standing>100||(int)c.kind<0||(int)c.kind>6||
                    c.resource<0||c.resource>2||c.amount<0||c.amount>18||c.price<0||c.price>150||
                    c.visitAfter<0||c.visitAfter>(long)s.mainCycles+VisitPeriod)return false;
                if(c.kind==Proposal.None){if(c.expiry!=0||c.amount!=0||c.price!=0||c.negotiated)return false;continue;}
                if(++active>3||c.expiry<=s.mainCycles||c.expiry>(long)s.mainCycles+Deadline)return false;
                if((c.Commercial||c.kind==Proposal.Gift||c.kind==Proposal.Aid)!=(c.amount>0)||
                   (c.Commercial||c.kind==Proposal.Demand||c.kind==Proposal.Ceasefire)!=(c.price>0)||
                   c.negotiated&&!c.Commercial)return false;
            }
            return true;
        }
    }
}

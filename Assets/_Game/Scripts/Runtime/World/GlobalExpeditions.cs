using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    [Serializable] public sealed class SaveGlobalExpedition
    {
        public int id, phase, food, progress, index, exploration, targetSite=-1;
        public int mission,missionResult; // 0=survey; 1=assault; 2=founding. Result: 0=pending/recall, 1=success, 2=failed.
        public int tradeKind,tradeResource,tradeQuantity,tradePrice,tradeFilled,tradeLost,tradeDiscount;
        public List<Vector2Int> route=new List<Vector2Int>();
        public List<SaveWarrior> warriors=new List<SaveWarrior>();
        public List<SaveAmount> loot=new List<SaveAmount>();
    }
    // Route cost is symmetric, so the same path can safely be reversed with its reserved food.
    public static class GlobalRoutes
    {
        public const int PointsPerMinute=4;
        static readonly Vector2Int[] Directions={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
        public static int TerrainCost(WorldBiome b)=>b==WorldBiome.Marsh?3:b==WorldBiome.Forest||b==WorldBiome.Hills?2:1;
        public static int EdgeCost(GlobalWorld w,Vector2Int a,Vector2Int b)=>Math.Max(TerrainCost(w.Biome(a)),TerrainCost(w.Biome(b)));
        public static int Minutes(int cost)=>(cost+PointsPerMinute-1)/PointsPerMinute;
        static int Id(Vector2Int p)=>p.y*GlobalWorld.Width+p.x;
        static Vector2Int Cell(int id)=>new Vector2Int(id%GlobalWorld.Width,id/GlobalWorld.Width);
        public static bool Find(GlobalWorld world,Vector2Int from,Vector2Int to,out List<Vector2Int> route,out int cost)
        {
            route=new List<Vector2Int>();cost=0;if(!world.IsTraversable(from)||!world.IsTraversable(to))return false;
            int n=GlobalWorld.Width*GlobalWorld.Height,start=Id(from),end=Id(to);
            var dist=new int[n];var parent=new int[n];for(int i=0;i<n;i++){dist[i]=int.MaxValue;parent[i]=-1;}
            var heap=new RouteHeap();dist[start]=0;heap.Push(start,0);
            while(heap.Count>0)
            {
                int id=heap.Pop(out float priority);if(priority!=dist[id])continue;if(id==end)break;var p=Cell(id);
                foreach(var d in Directions){var q=p+d;if(!world.IsTraversable(q))continue;int j=Id(q),v=dist[id]+EdgeCost(world,p,q);if(v>=dist[j])continue;dist[j]=v;parent[j]=id;heap.Push(j,v);}
            }
            if(dist[end]==int.MaxValue)return false;cost=dist[end];for(int i=end;i!=-1;i=parent[i])route.Add(Cell(i));route.Reverse();return true;
        }
        public static int Cost(GlobalWorld w,IReadOnlyList<Vector2Int> route){int cost=0;for(int i=1;i<route.Count;i++)cost+=EdgeCost(w,route[i-1],route[i]);return cost;}
    }
    // Warriors belong either to a local roster or to a travelling party, never both.
    public sealed class GlobalExpeditions
    {
        public const int Schema=1, MaxParties=4, MaxWarriors=12, ExploreMinutes=2;
        public enum Phase { Outbound, Exploring, Returning, AwaitingBarracks }
        readonly WorldGrid grid;readonly GlobalWorld world;
        readonly List<SaveGlobalExpedition> parties=new List<SaveGlobalExpedition>();
        readonly HashSet<int> explored=new HashSet<int>();int nextId=1;
        public IReadOnlyList<SaveGlobalExpedition> Parties=>parties;
        public int Revision {get;private set;}
        readonly Dictionary<int,string> reports=new Dictionary<int,string>();
        readonly Queue<int> reportOrder=new Queue<int>();
        public string Report(int id)=>reports.TryGetValue(id,out var text)?text:"";
        void RecordReport(int id,string text)
        {
            if(!reports.ContainsKey(id))reportOrder.Enqueue(id);
            reports[id]=text;
            while(reportOrder.Count>16)reports.Remove(reportOrder.Dequeue());
        }
        public GlobalExpeditions(WorldGrid grid){this.grid=grid;world=grid.GlobalMap;}
        public bool Explored(int site)=>explored.Contains(site);
        public SaveGlobalExpedition At(int id)=>parties.Find(p=>p.id==id);
        public static string Status(SaveGlobalExpedition p)=>p.phase==(int)Phase.Outbound?"В пути":p.phase==(int)Phase.Exploring?"Исследует руины":p.phase==(int)Phase.Returning?"Возвращается":"Ожидает мест в казарме";
        public static Vector2Int Position(SaveGlobalExpedition p)=>p.route[p.index];
        public int Available(WarriorKind kind){int count=0;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Roster!=null)count+=b.Roster.Available(kind);return count;}
        public float PreviewStrength(int[] counts)
        {
            float result=0;
            for(int k=0;k<counts.Length;k++)
            {
                int left=counts[k];foreach(var b in grid.PlacedBuildings)
                {
                    if(!b||!b.IsComplete||b.Roster==null)continue;
                    foreach(var u in b.Roster.Units)if(left>0&&u.Kind==(WarriorKind)k&&!u.Assigned&&!u.NeedsTreatment)
                    {result+=GlobalConquest.Strength(new SaveWarrior{kind=k,level=u.Level,experience=u.Experience,health=u.Health,weapon=u.HasWeapon,armor=u.HasArmor});left--;}
                }
            }
            return result;
        }
        public int SiteAt(Vector2Int cell){foreach(var s in world.Sites)if(s.Cell==cell)return s.Id;return -1;}
        public bool Plan(Vector2Int target,out List<Vector2Int> route,out int minutes,out int foodPerWarrior)
        {
            minutes=foodPerWarrior=0;if(target==world.Capital.Cell){route=new List<Vector2Int>();return false;}
            if(!GlobalRoutes.Find(world,world.Capital.Cell,target,out route,out int cost))return false;
            int site=SiteAt(target);minutes=GlobalRoutes.Minutes(cost);foodPerWarrior=minutes*2+(site>=0&&grid.ExternalSettlements.Kind(site)==WorldSiteKind.Ruins&&!Explored(site)?ExploreMinutes:0);return true;
        }
        public bool Dispatch(Vector2Int target,int[] counts,out string message)=>Dispatch(target,counts,GlobalConquest.Recon,out message);
        public bool Dispatch(Vector2Int target,int[] counts,int mission,out string message)
        {
            message="Экспедиция недоступна";if(!grid.StartupComplete||grid.RaidActive||grid.Economy.GameOver||parties.Count>=MaxParties||counts==null||counts.Length!=BarracksRoster.KindCount||nextId==int.MaxValue)return false;
            if(!Plan(target,out var route,out _,out int foodPerWarrior)){message="Нет сухопутного маршрута";return false;}
            int count=0;for(int k=0;k<counts.Length;k++){if(counts[k]<0||counts[k]>MaxWarriors)return false;count+=counts[k];if(counts[k]>Available((WarriorKind)k)){message="Недостаточно свободных воинов";return false;}}
            if(count<1||count>MaxWarriors){message="Выберите 1–12 воинов";return false;}
            int site=SiteAt(target);var state=grid.ExternalSettlements.At(site);
            if(mission<0||mission>GlobalConquest.Founding)return false;
            if(mission==GlobalConquest.Assault&&(state==null||!GlobalTrade.External(state.Faction)||!grid.Wars.CanAttack(state.Faction))){message="Выберите чужое поселение вне союза и перемирия";return false;}
            if(mission==GlobalConquest.Founding&&(!grid.ExternalSettlements.CanFound(site)||!Explored(site)||count<GlobalConquest.MinFoundWarriors||!grid.Stock.CanAfford(GlobalConquest.FoundCost()))){message="Нужны исследованные руины, 4 воина и 300 зол., 100 дер., 75 кам., 40 еды";return false;}
            if(mission!=0&&parties.Exists(p=>p.targetSite==site&&p.mission!=0&&p.phase<2)){message="К цели уже отправлен отряд";return false;}
            int food=count*foodPerWarrior;if(grid.Stock.AvailableFood<food+(mission==GlobalConquest.Founding?GlobalConquest.FoundFood:0)){message=$"Нужно {food} еды на весь путь (отдельно от груза)";return false;}
            var picked=new List<KeyValuePair<BarracksRoster,BarracksRoster.Warrior>>();
            for(int k=0;k<counts.Length;k++)
            {
                int left=counts[k];foreach(var b in grid.PlacedBuildings)
                {
                    if(!b||!b.IsComplete||b.Roster==null)continue;
                    foreach(var u in b.Roster.Units)if(left>0&&u.Kind==(WarriorKind)k&&!u.Assigned&&!u.NeedsTreatment){picked.Add(new KeyValuePair<BarracksRoster,BarracksRoster.Warrior>(b.Roster,u));left--;}
                }
                if(left!=0)return false;
            }
            var party=new SaveGlobalExpedition{id=nextId++,route=route,food=food,targetSite=site,mission=mission};
            foreach(var pair in picked){var u=pair.Value;party.warriors.Add(new SaveWarrior{kind=(int)u.Kind,level=u.Level,experience=u.Experience,health=u.Health,weapon=u.HasWeapon,armor=u.HasArmor});}
            if(mission==GlobalConquest.Founding&&!grid.Stock.Spend(GlobalConquest.FoundCost(),false))return false;
            if(mission==GlobalConquest.Assault)grid.Trade.DeclareWar(state.Faction);
            grid.Stock.ConsumeFood(food,false);foreach(var pair in picked)pair.Key.ReleaseUnit(pair.Value,true);
            parties.Add(party);Revision++;grid.Stock.Notify();message=$"Отряд №{party.id} отправлен";return true;
        }
        public bool DispatchTrade(int siteId,int resource,bool buy,int quantity,int escorts,out string message)
        {
            message="Караван недоступен";
            if(!grid.StartupComplete||grid.RaidActive||grid.Economy.GameOver||parties.Count>=MaxParties||nextId==int.MaxValue||resource<0||resource>2||quantity<1||quantity>GlobalTrade.MaxCargo||escorts<0||escorts>GlobalTrade.MaxEscort)return false;
            var state=grid.ExternalSettlements.At(siteId);if(state==null||!grid.Trade.CanTrade(state.Faction)){message="Торговля с этой фракцией закрыта";return false;}
            if(!Plan(world.Sites[siteId].Cell,out var route,out int minutes,out _))return false;
            int price=grid.Trade.Quote(state,resource,buy),discount=grid.Trade.Discount(state,buy),food=(escorts+1)*minutes*2;
            var costs=new Dictionary<string,int>{{buy?ResourceStock.Gold:GlobalTrade.Resource(resource),buy?GlobalTrade.Total(quantity,price,discount):quantity}};
            var picked=new List<KeyValuePair<BarracksRoster,BarracksRoster.Warrior>>();
            foreach(var b in grid.PlacedBuildings){if(!b||!b.IsComplete||b.Roster==null)continue;foreach(var u in b.Roster.Units)if(picked.Count<escorts&&!u.Assigned&&!u.NeedsTreatment)picked.Add(new KeyValuePair<BarracksRoster,BarracksRoster.Warrior>(b.Roster,u));}
            if(picked.Count!=escorts){message="Недостаточно свободных воинов";return false;}
            int foodCargo=!buy&&resource==0?quantity:0;
            if(!grid.Stock.CanAfford(costs)||grid.Stock.AvailableFood<food+foodCargo){message="Не хватает товара, золота или провизии";return false;}
            var party=new SaveGlobalExpedition{id=nextId++,route=route,food=food,targetSite=siteId,tradeKind=buy?1:2,tradeResource=resource,tradeQuantity=quantity,tradePrice=price,tradeDiscount=discount};
            foreach(var pair in picked){var u=pair.Value;party.warriors.Add(new SaveWarrior{kind=(int)u.Kind,level=u.Level,experience=u.Experience,health=u.Health,weapon=u.HasWeapon,armor=u.HasArmor});}
            grid.Stock.Spend(costs,false);grid.Stock.ConsumeFood(food,false);foreach(var pair in picked)pair.Key.ReleaseUnit(pair.Value,true);
            parties.Add(party);Revision++;grid.Stock.Notify();message=$"Караван №{party.id} отправлен";return true;
        }
        void Return(SaveGlobalExpedition p)
        {
            // Return along the already travelled prefix; discard partial edge progress.
            if(p.index+1<p.route.Count)p.route.RemoveRange(p.index+1,p.route.Count-p.index-1);
            p.route.Reverse();p.index=0;p.progress=0;p.exploration=0;p.phase=(int)Phase.Returning;
            if(p.route.Count==1)AtCapital(p);
        }
        public bool Recall(int id)
        {var p=At(id);if(p==null||p.phase>=(int)Phase.Returning||grid.RaidActive||grid.Economy.GameOver)return false;Return(p);Revision++;grid.Stock.Notify();return true;}
        void AtCapital(SaveGlobalExpedition p)
        {
            p.phase=(int)Phase.AwaitingBarracks;p.progress=0;p.exploration=0;
            var reward=SettlementSnapshot.Dictionary(p.loot);
            if(p.mission==GlobalConquest.Founding&&p.missionResult!=1)foreach(var item in GlobalConquest.FoundCost()){reward.TryGetValue(item.Key,out int prior);reward[item.Key]=prior+item.Value;}
            if(p.food>0){reward.TryGetValue(ResourceStock.Food,out int old);reward[ResourceStock.Food]=old+p.food;}
            if(p.tradeKind!=0)
            {
                int rest=p.tradeQuantity-p.tradeLost-p.tradeFilled;
                void Add(string id,int value){if(value<=0)return;reward.TryGetValue(id,out int previous);reward[id]=previous+value;}
                if(p.tradeKind==1){Add(GlobalTrade.Resource(p.tradeResource),p.tradeFilled);Add(ResourceStock.Gold,GlobalTrade.SegmentCost(p.tradeLost+p.tradeFilled,rest,p.tradePrice,p.tradeDiscount));}
                else{Add(ResourceStock.Gold,GlobalTrade.SegmentCost(p.tradeLost,p.tradeFilled,p.tradePrice,p.tradeDiscount));Add(GlobalTrade.Resource(p.tradeResource),rest);}
            }
            grid.Loot.Queue(reward);p.food=0;p.loot.Clear();
        }
        void Arrive(SaveGlobalExpedition p)
        {
            if(p.phase==(int)Phase.Returning){AtCapital(p);return;}
            if(p.tradeKind!=0){grid.Trade.Exchange(p);Return(p);return;}
            if(p.mission==GlobalConquest.Assault)
            {
                var state=grid.ExternalSettlements.At(p.targetSite);
                bool win=false;int before=p.warriors.Count;
                if(state!=null&&grid.Wars.AtWar(state.Faction))
                {
                    win=GlobalConquest.Resolve(state,grid.ExternalSettlements.Kind(p.targetSite),p.warriors);
                    if(win)grid.ExternalSettlements.CaptureSite(state);
                }
                p.missionResult=win?1:2;RecordReport(p.id,$"Штурм №{p.id}: {(win?"поселение захвачено":"цель не захвачена")}. Потери: {before-p.warriors.Count}");
                if(p.warriors.Count==0){p.food=0;p.loot.Clear();p.phase=(int)Phase.AwaitingBarracks;return;}
                Return(p);return;
            }
            if(p.mission==GlobalConquest.Founding)
            {
                bool founded=Explored(p.targetSite)&&grid.ExternalSettlements.Found(p.targetSite);p.missionResult=founded?1:2;
                RecordReport(p.id,founded?$"Основано новое поселение: {grid.ExternalSettlements.SiteName(p.targetSite)}":"Основание не удалось. Материалы возвращаются.");
                Return(p);return;
            }
            if(p.targetSite>=0&&world.Sites[p.targetSite].Kind==WorldSiteKind.Ruins&&!Explored(p.targetSite)){p.phase=(int)Phase.Exploring;p.exploration=ExploreMinutes;p.progress=0;return;}
            Return(p);
        }
        void Explore(SaveGlobalExpedition p)
        {
            if(--p.exploration>0)return;
            if(explored.Add(p.targetSite))
            {
                p.loot.Add(new SaveAmount(ResourceStock.Gold,150));p.loot.Add(new SaveAmount(ResourceStock.Griffin,1));p.loot.Add(new SaveAmount(ResourceStock.Iron,5));
                foreach(var w in p.warriors)
                {
                    float old=BarracksRoster.Warrior.StatMultiplier(w.level,w.experience);w.experience=Math.Min(BarracksRoster.Warrior.MaxExperience,w.experience+15);
                    float now=BarracksRoster.Warrior.StatMultiplier(w.level,w.experience);w.health+=BarracksRoster.Warrior.BaseHealth*(now-old)*(w.armor?BarracksRoster.Warrior.ArmorFactor:1f);
                }
            }
            Return(p);
        }
        void DepositWarriors(SaveGlobalExpedition p)
        {
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.Roster==null)continue;
                while(p.warriors.Count>0&&b.Roster.Free>0){if(!b.Roster.RestoreExpeditionWarrior(p.warriors[0]))break;p.warriors.RemoveAt(0);}
            }
        }
        internal void Homecoming()
        {
            foreach(var p in parties){
                if(p.phase!=(int)Phase.AwaitingBarracks)AtCapital(p);
                p.route.Clear();p.route.Add(world.Capital.Cell);p.index=0;p.targetSite=-1;
                p.mission=p.missionResult=p.tradeKind=p.tradeResource=p.tradeQuantity=p.tradePrice=p.tradeFilled=p.tradeLost=p.tradeDiscount=0;
            }
            CompleteMinute();
        }
        internal void CompleteMinute()
        {
            if(parties.Count==0)return;
            for(int i=parties.Count-1;i>=0;i--)
            {
                var p=parties[i];
                if(p.phase!=(int)Phase.AwaitingBarracks)
                {
                    int demand=p.warriors.Count+(p.tradeKind!=0?1:0);
                    // Fully provisioned at departure; defensive guard against malformed states.
                    if(p.food<demand){p.food=0;foreach(var w in p.warriors)w.health=Math.Max(1,w.health-5);}else p.food-=demand;
                    if(p.phase==(int)Phase.Exploring)Explore(p);
                    else
                    {
                        p.progress+=GlobalRoutes.PointsPerMinute;
                        while(p.index+1<p.route.Count){int cost=GlobalRoutes.EdgeCost(world,p.route[p.index],p.route[p.index+1]);if(p.progress<cost)break;p.progress-=cost;p.index++;}
                        if(p.index==p.route.Count-1){p.progress=0;Arrive(p);}
                    }
                }
                if(p.phase==(int)Phase.AwaitingBarracks){DepositWarriors(p);if(p.warriors.Count==0)parties.RemoveAt(i);}
            }
            Revision++;
        }
        internal void Capture(SettlementSnapshot s){s.globalExpeditionSchema=Schema;s.globalExpeditionNext=nextId;s.globalExpeditions.AddRange(parties);s.globalRuinsExplored.AddRange(explored);}
        internal void Restore(SettlementSnapshot s){if(s==null||s.globalExpeditionSchema==0)return;nextId=s.globalExpeditionNext;parties.AddRange(s.globalExpeditions);foreach(int id in s.globalRuinsExplored)explored.Add(id);Revision++;}
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s.globalExpeditionSchema==0)return true;
            if(s.globalExpeditionSchema!=Schema||s.globalMapSchema!=GlobalWorld.GenerationVersion||s.globalExpeditions==null||s.globalRuinsExplored==null||s.globalExpeditions.Count>MaxParties||s.globalExpeditionNext<1)return false;
            var seen=new HashSet<int>();foreach(int id in s.globalRuinsExplored)if(id<17||id>20||!seen.Add(id))return false;
            if(s.globalExpeditions.Count==0)return true;
            var world=new GlobalWorld(s.globalMapSeed);
            var activeTargets=new HashSet<int>();
            seen.Clear();foreach(var p in s.globalExpeditions)
            {
                if(p==null||p.id<1||p.id>=s.globalExpeditionNext||!seen.Add(p.id)||p.phase<0||p.phase>3||p.food<0||p.food>MaxWarriors*(GlobalWorld.Width*GlobalWorld.Height*2+ExploreMinutes)||p.route==null||p.route.Count<1||p.route.Count>GlobalWorld.Width*GlobalWorld.Height||p.index<0||p.index>=p.route.Count||p.progress<0||p.progress>=3||p.warriors==null||(p.tradeKind==0&&p.warriors.Count<1)||p.warriors.Count>MaxWarriors||p.targetSite< -1||p.targetSite>=world.Sites.Count||p.loot==null)return false;
                if(p.mission<0||p.mission>GlobalConquest.Founding||p.missionResult<0||p.missionResult>2||(p.mission==0&&p.missionResult!=0)||(p.phase<2&&p.missionResult!=0))return false;
                if(p.mission!=0)
                {
                    if(p.tradeKind!=0||p.phase==(int)Phase.Exploring||p.loot.Count!=0||(s.globalSettlementSchema!=2&&s.globalSettlementSchema!=GlobalSettlements.Schema)||s.globalSettlements==null)return false;
                    if(p.phase<2&&!activeTargets.Add(p.targetSite))return false;
                    if(p.missionResult==1&&!s.globalSettlements.Exists(d=>d!=null&&d.siteId==p.targetSite&&(s.globalSettlementSchema>=3||d.faction==(int)WorldFaction.Player)))return false;
                    if(p.mission==GlobalConquest.Assault&&(p.targetSite<1||p.targetSite>(s.globalSettlementSchema>=3?20:16)||p.targetSite>=17&&!s.globalSettlements.Exists(d=>d!=null&&d.siteId==p.targetSite)))return false;
                    if(p.mission==GlobalConquest.Founding&&(p.targetSite<17||p.targetSite>20||!s.globalRuinsExplored.Contains(p.targetSite)||(p.phase==0&&p.warriors.Count<GlobalConquest.MinFoundWarriors)))return false;
                }
                if(p.tradeKind!=0)
                {
                    if(s.globalTradeSchema!=GlobalTrade.Schema||p.tradeKind<1||p.tradeKind>2||p.tradeResource<0||p.tradeResource>2||p.tradeQuantity<1||p.tradeQuantity>GlobalTrade.MaxCargo||p.tradePrice<1||p.tradePrice>6||p.tradeDiscount<0||p.tradeDiscount>25||(p.tradeKind==2&&p.tradeDiscount!=0)||p.tradeLost<0||p.tradeLost>(p.tradeQuantity+3)/4||p.tradeFilled<0||p.tradeFilled>p.tradeQuantity-p.tradeLost||p.targetSite<1||p.targetSite>(s.globalSettlementSchema>=3?20:16)||p.targetSite>=17&&(s.globalSettlements==null||!s.globalSettlements.Exists(d=>d!=null&&d.siteId==p.targetSite))||p.warriors.Count>GlobalTrade.MaxEscort||p.phase==(int)Phase.Exploring||p.loot.Count!=0||(p.phase==0&&(p.tradeFilled!=0||p.tradeLost!=0)))return false;
                }
                else if(p.tradeResource!=0||p.tradeQuantity!=0||p.tradePrice!=0||p.tradeDiscount!=0||p.tradeFilled!=0||p.tradeLost!=0)return false;
                var cells=new HashSet<Vector2Int>();for(int i=0;i<p.route.Count;i++){var c=p.route[i];if(!world.IsTraversable(c)||!cells.Add(c))return false;if(i>0){var d=c-p.route[i-1];if(Math.Abs(d.x)+Math.Abs(d.y)!=1)return false;}}
                if(p.phase<2&&p.route[0]!=world.Capital.Cell||p.phase>=2&&p.route[p.route.Count-1]!=world.Capital.Cell)return false;
                if(p.phase<2&&p.targetSite>=0&&p.route[p.route.Count-1]!=world.Sites[p.targetSite].Cell)return false;
                if(p.phase==(int)Phase.Exploring&&(p.index!=p.route.Count-1||p.targetSite<0||world.Sites[p.targetSite].Kind!=WorldSiteKind.Ruins||p.exploration<1||p.exploration>ExploreMinutes))return false;
                if(p.phase==(int)Phase.AwaitingBarracks&&(p.index!=p.route.Count-1||p.food!=0||p.loot.Count!=0))return false;
                if(p.phase!=(int)Phase.Exploring&&p.exploration!=0)return false;
                if(p.phase==(int)Phase.Outbound||p.phase==(int)Phase.Returning)
                {
                    if(p.index>=p.route.Count-1||p.progress>=GlobalRoutes.EdgeCost(world,p.route[p.index],p.route[p.index+1]))return false;
                }
                else if(p.progress!=0)return false;
                foreach(var u in p.warriors)if(u==null||u.kind<0||u.kind>=BarracksRoster.KindCount||u.level<1||u.level>BarracksRoster.Warrior.MaxLevel||u.experience<0||u.experience>BarracksRoster.Warrior.MaxExperience||u.health<=0||float.IsNaN(u.health)||float.IsInfinity(u.health))return false;
                var lootIds=new HashSet<string>();foreach(var item in p.loot)if(item==null||item.value<=0||!lootIds.Add(item.id)||!(item.id==ResourceStock.Gold&&item.value==150||item.id==ResourceStock.Griffin&&item.value==1||item.id==ResourceStock.Iron&&item.value==5))return false;
            }
            return true;
        }
    }
}

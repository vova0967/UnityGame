using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    [Serializable] public sealed class SaveWorldArmy
    {
        public int id, faction, source, target, soldiers, index, progress;
        public bool returning;
        public List<Vector2Int> route=new List<Vector2Int>();
    }

    // All operations are driven by completed peaceful economy minutes, never wall-clock time.
    public sealed class GlobalWars
    {
        public const int Schema=1, MaxArmies=3, DispatchInterval=18, PeaceCost=100, AllianceCost=150, TruceMinutes=24, ReinforceGold=20, ReinforceFood=10;
        readonly WorldGrid grid;
        readonly GlobalWorld world;
        readonly GlobalSettlements towns;
        readonly List<SaveWorldArmy> armies=new List<SaveWorldArmy>();
        sealed class RoutePlan {public List<Vector2Int> Cells;public int Cost;}
        readonly Dictionary<int,RoutePlan> routes=new Dictionary<int,RoutePlan>();
        RoutePlan Plan(int from,int to)
        {int key=from*world.Sites.Count+to;if(routes.TryGetValue(key,out var existing))return existing;if(!GlobalRoutes.Find(world,world.Sites[from].Cell,world.Sites[to].Cell,out var path,out int cost)||path.Count<2)return null;var result=new RoutePlan{Cells=path,Cost=cost};routes.Add(key,result);return result;}
        readonly int[] truceUntil=new int[6];
        int wars, alliances, nextId=1, lastMinute;
        string report="";
        public IReadOnlyList<SaveWorldArmy> Armies=>armies;
        public string LastReport=>report;
        public int Revision {get;private set;}
        public int IncomingPlayerArmies {get{int n=0;foreach(var a in armies)if(!a.returning&&towns.Owner(a.target)==WorldFaction.Player&&AtWar((WorldFaction)a.faction))n++;return n;}}
        public GlobalWars(WorldGrid grid):this(grid.GlobalMap,grid.ExternalSettlements,grid.Economy.MainGameCycles){this.grid=grid;wars=0;for(int i=2;i<=5;i++)if(grid.Trade.Relation((WorldFaction)i)<=-60)wars|=1<<i;}
        // Simulation-only constructor used by editor tests.
        public GlobalWars(GlobalWorld world,GlobalSettlements towns,int minute=0)
        {this.world=world;this.towns=towns;lastMinute=minute;wars=1<<(int)WorldFaction.IronPrincipality;}
        static int Bit(WorldFaction f)=>1<<(int)f;
        public bool AtWar(WorldFaction f)=>GlobalTrade.External(f)&&(wars&Bit(f))!=0;
        public bool Allied(WorldFaction f)=>GlobalTrade.External(f)&&(alliances&Bit(f))!=0;
        public int TruceRemaining(WorldFaction f)=>GlobalTrade.External(f)?Math.Max(0,truceUntil[(int)f]-lastMinute):0;
        public bool CanAttack(WorldFaction f)=>GlobalTrade.External(f)&&!Allied(f)&&TruceRemaining(f)==0;
        public string Status(WorldFaction f)=>!GlobalTrade.External(f)?"—":AtWar(f)?"Война":Allied(f)?"Военный союз":TruceRemaining(f)>0?$"Перемирие: {TruceRemaining(f)} мин.":"Мир";
        internal void MarkWar(WorldFaction f){if(!CanAttack(f))return;wars|=Bit(f);Revision++;}
        bool Ready=>grid!=null&&grid.StartupComplete&&!grid.RaidActive&&!grid.Economy.GameOver;
        public bool Declare(WorldFaction f,out string message)
        {message="Война недоступна: союз или перемирие";if(!Ready||!CanAttack(f)||AtWar(f))return false;grid.Trade.DeclareWar(f);message="Война объявлена";return true;}
        public bool Peace(WorldFaction f,out string message)
        {
            message="Для мира нужно 100 золота и действующая война";
            if(!Ready||!AtWar(f)||!grid.Stock.Debit(ResourceStock.Gold,PeaceCost,false))return false;
            Settle(f);grid.Stock.Notify();message="Мир заключён, перемирие 24 мин.";return true;
        }
        internal void Settle(WorldFaction f)
        {
            wars&=~Bit(f);truceUntil[(int)f]=(int)Math.Min(int.MaxValue,(long)lastMinute+TruceMinutes);
            grid.Trade.MakePeace(f);Revision++;
        }
        public bool Alliance(WorldFaction f,out string message)
        {
            message="Нужны мир, отношения +60, торговый договор и 150 золота";
            if(!Ready||!GlobalTrade.External(f)||AtWar(f)||Allied(f)||grid.Trade.Relation(f)<60||!grid.Trade.Agreement(f)||!grid.Stock.Debit(ResourceStock.Gold,AllianceCost,false))return false;
            alliances|=Bit(f);Revision++;grid.Stock.Notify();message="Военный союз заключён";return true;
        }
        public bool BreakAlliance(WorldFaction f,out string message)
        {message="Союз отсутствует";if(!Ready||!Allied(f))return false;alliances&=~Bit(f);Revision++;message="Союз расторгнут";return true;}
        // No teleportation of capital units: this is local recruiting paid by the player.
        public bool Reinforce(int site,out string message)
        {
            message="Нужны свободное место в гарнизоне, житель, 20 зол. и 10 еды";
            var s=towns.At(site);if(!Ready||s==null||s.Faction!=WorldFaction.Player||s.Garrison>=Math.Min(s.Population,GlobalSettlements.GarrisonCapacity(towns.Kind(site),s.Level))||s.Food<ReinforceFood||!grid.Stock.Debit(ResourceStock.Gold,ReinforceGold,false))return false;
            s.Food-=ReinforceFood;s.Garrison++;Revision++;grid.Stock.Notify();message="Гарнизон пополнен на 1 воина";return true;
        }
        public bool Enemies(WorldFaction a,WorldFaction b)
        {
            if(a==b||a==WorldFaction.Unclaimed||b==WorldFaction.Unclaimed)return false;
            if(a==WorldFaction.Player)return AtWar(b);if(b==WorldFaction.Player)return AtWar(a);
            if(Allied(a)&&Allied(b))return false;
            if((Allied(a)&&AtWar(b))||(Allied(b)&&AtWar(a)))return true;
            return a==WorldFaction.IronPrincipality&&(b==WorldFaction.FreeCities||b==WorldFaction.NorthernUnion)||b==WorldFaction.IronPrincipality&&(a==WorldFaction.FreeCities||a==WorldFaction.NorthernUnion);
        }
        public static int AttackPower(int soldiers)=>Math.Max(0,soldiers)*12;
        public static int SurvivingAttackers(int soldiers,float defense,bool win)
        {if(soldiers<=0)return 0;float fraction=GlobalConquest.DamageFraction(AttackPower(soldiers),defense,win);return Math.Max(0,soldiers-(int)Math.Ceiling(soldiers*fraction));}
        public static Vector2Int Position(SaveWorldArmy a)=>a.route[a.index];
        public int MinutesLeft(SaveWorldArmy a)
        {int cost=-a.progress;for(int i=a.index+1;i<a.route.Count;i++)cost+=GlobalRoutes.EdgeCost(world,a.route[i-1],a.route[i]);return GlobalRoutes.Minutes(Math.Max(0,cost));}
        public SaveWorldArmy At(int id)=>armies.Find(a=>a.id==id);
        void Report(string text){report=text;Revision++;}
        public void CompleteMinute(int minute)
        {
            if(minute<=lastMinute)return;lastMinute=minute;
            for(int i=armies.Count-1;i>=0;i--)
            {
                var a=armies[i];a.progress+=GlobalRoutes.PointsPerMinute;
                while(a.index+1<a.route.Count){int cost=GlobalRoutes.EdgeCost(world,a.route[a.index],a.route[a.index+1]);if(a.progress<cost)break;a.progress-=cost;a.index++;}
                if(a.index==a.route.Count-1){a.progress=0;if(Arrive(a))armies.RemoveAt(i);}
            }
            if(armies.Count>0)Revision++;
            if(minute>=24&&minute%DispatchInterval==0&&armies.Count<MaxArmies)Dispatch();
        }
        void Dispatch()
        {
            if(nextId==int.MaxValue)return;
            // Stable iteration order, with priority for player holdings and allied assistance.
            GlobalSettlement source=null,target=null;int best=int.MinValue,n=0,food=0;List<Vector2Int> route=null;
            foreach(var site in world.Sites)
            {
                var s=towns.At(site.Id);if(s==null||!GlobalTrade.External(s.Faction)||s.Garrison<8||armies.Exists(a=>a.source==s.SiteId))continue;
                int soldiers=Math.Min(24,s.Garrison/2);if(s.Gold<soldiers*2||s.Food<s.Population+soldiers*3)continue;
                foreach(var dest in world.Sites)
                {
                    var t=towns.At(dest.Id);if(t==null||!Enemies(s.Faction,t.Faction)||armies.Exists(a=>!a.returning&&a.target==t.SiteId))continue;
                    float defense=GlobalConquest.Defense(towns.Kind(t.SiteId),t.Level,t.Garrison);
                    if(AttackPower(soldiers)<defense*.8f)continue;
                    int score=(int)(AttackPower(soldiers)-defense)-(site.Cell-dest.Cell).sqrMagnitude/8+(t.Faction==WorldFaction.Player?500:0)+(Allied(s.Faction)&&AtWar(t.Faction)?200:0);
                    if(score<=best)continue;
                    var candidate=Plan(s.SiteId,t.SiteId);if(candidate==null)continue;
                    int provisions=((soldiers+3)/4)*2*GlobalRoutes.Minutes(candidate.Cost);if(s.Food<s.Population+provisions)continue;
                    best=score;source=s;target=t;n=soldiers;food=provisions;route=candidate.Cells;
                }
            }
            if(source==null)return;
            // Reserve provisions for the round trip in advance. Abstract NPC food is spent at launch.
            source.Garrison-=n;source.Population-=n;source.Gold-=n*2;source.Food-=food;
            armies.Add(new SaveWorldArmy{id=nextId++,source=source.SiteId,target=target.SiteId,faction=(int)source.Faction,soldiers=n,route=new List<Vector2Int>(route)});
            Report($"{GlobalSettlements.Name(source.Faction)}: армия ({n}) идёт на {towns.SiteName(target.SiteId)}");
        }
        bool Arrive(SaveWorldArmy a)
        {
            var faction=(WorldFaction)a.faction;
            if(a.returning)
            {
                var home=towns.At(a.source);if(home!=null&&home.Faction==faction){home.Population=Math.Min(GlobalSettlements.PopulationCapacity(towns.Kind(home.SiteId),home.Level),home.Population+a.soldiers);home.Garrison=Math.Min(Math.Min(home.Population,GlobalSettlements.GarrisonCapacity(towns.Kind(home.SiteId),home.Level)),home.Garrison+a.soldiers);}
                return true;
            }
            var target=towns.At(a.target);
            if(target!=null&&Enemies(faction,target.Faction))
            {
                float attack=AttackPower(a.soldiers),defense=GlobalConquest.Defense(towns.Kind(a.target),target.Level,target.Garrison);
                bool win=GlobalConquest.Wins(attack,defense);int loss=GlobalConquest.DefenderLoss(target.Garrison,attack,defense,win);
                target.Garrison-=loss;target.Population=Math.Max(1,target.Population-(loss+1)/2);target.Garrison=Math.Min(target.Garrison,target.Population);
                a.soldiers=SurvivingAttackers(a.soldiers,defense,win);
                if(win&&a.soldiers>0)
                {
                    towns.TransferSite(target,faction);int stationed=Math.Min(a.soldiers,GlobalSettlements.GarrisonCapacity(towns.Kind(a.target),target.Level));target.Population=Math.Min(GlobalSettlements.PopulationCapacity(towns.Kind(a.target),target.Level),target.Population+stationed);target.Garrison=Math.Min(target.Population,stationed);a.soldiers-=stationed;
                    Report($"{towns.SiteName(a.target)} захвачено: {GlobalSettlements.Name(faction)}");
                }
                else Report($"{towns.SiteName(a.target)}: нападение отражено");
            }
            else Report($"Армия возвращается: цель больше не враждебна");
            if(a.soldiers<=0)return true;
            a.route.Reverse();a.index=0;a.progress=0;a.returning=true;return false;
        }
        public void Capture(SettlementSnapshot s)
        {s.globalWarSchema=Schema;s.globalWarMinute=lastMinute;s.globalWarMask=wars;s.globalAllianceMask=alliances;s.globalTruceUntil=(int[])truceUntil.Clone();s.globalArmyNext=nextId;s.globalArmies=new List<SaveWorldArmy>(armies);s.globalWarReport=report;}
        public void Restore(SettlementSnapshot s)
        {if(s==null||s.globalWarSchema==0)return;if(!ValidSnapshot(s))throw new ArgumentException("Invalid global wars");armies.Clear();lastMinute=s.globalWarMinute;wars=s.globalWarMask;alliances=s.globalAllianceMask;Array.Copy(s.globalTruceUntil,truceUntil,6);nextId=s.globalArmyNext;armies.AddRange(s.globalArmies);report=s.globalWarReport??"";Revision++;}
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s==null)return false;
            if(s.globalWarSchema==0)return s.globalWarMinute==0&&s.globalWarMask==0&&s.globalAllianceMask==0&&s.globalArmyNext==0&&(s.globalArmies==null||s.globalArmies.Count==0)&&(s.globalTruceUntil==null||s.globalTruceUntil.Length==0);
            if(s.globalWarSchema!=Schema||s.globalMapSchema!=GlobalWorld.GenerationVersion||s.globalSettlementSchema!=GlobalSettlements.Schema||s.globalTradeSchema!=GlobalTrade.Schema||s.globalRelations==null||s.globalRelations.Length!=6||s.globalWarMinute!=s.mainCycles||s.globalWarMinute<0||((s.globalWarMask|s.globalAllianceMask)&~60)!=0||(s.globalWarMask&s.globalAllianceMask)!=0||(s.globalWarMask&s.globalTradeAgreements)!=0||s.globalTruceUntil==null||s.globalTruceUntil.Length!=6||s.globalArmyNext<1||s.globalArmies==null||s.globalArmies.Count>MaxArmies||(s.globalWarReport!=null&&s.globalWarReport.Length>512))return false;
            for(int i=0;i<6;i++)if(s.globalTruceUntil[i]<0||(i<2&&s.globalTruceUntil[i]!=0)||(long)s.globalTruceUntil[i]>(long)s.mainCycles+TruceMinutes||((s.globalWarMask&(1<<i))!=0&&s.globalTruceUntil[i]>s.mainCycles)||((s.globalAllianceMask&(1<<i))!=0&&((s.globalTradeAgreements&(1<<i))==0||s.globalRelations[i]<60)))return false;
            if(s.globalArmies.Count==0)return true;
            if(s.globalSettlements==null)return false;
            var world=new GlobalWorld(s.globalMapSeed);var seen=new HashSet<int>();var sources=new HashSet<int>();
            foreach(var a in s.globalArmies)
            {
                if(a==null||a.id<1||a.id>=s.globalArmyNext||!seen.Add(a.id)||!sources.Add(a.source)||!GlobalTrade.External((WorldFaction)a.faction)||a.source<1||a.source>=world.Sites.Count||a.target<1||a.target>=world.Sites.Count||a.source==a.target||!s.globalSettlements.Exists(d=>d!=null&&d.siteId==a.source)||!s.globalSettlements.Exists(d=>d!=null&&d.siteId==a.target)||a.soldiers<1||a.soldiers>24||a.route==null||a.route.Count<2||a.route.Count>GlobalWorld.Width*GlobalWorld.Height||a.index<0||a.index>=a.route.Count-1||a.progress<0||a.progress>=3)return false;
                if(a.route[0]!=world.Sites[a.returning?a.target:a.source].Cell||a.route[a.route.Count-1]!=world.Sites[a.returning?a.source:a.target].Cell)return false;
                var cells=new HashSet<Vector2Int>();for(int i=0;i<a.route.Count;i++){var c=a.route[i];if(!world.IsTraversable(c)||!cells.Add(c))return false;if(i>0){var d=c-a.route[i-1];if(Math.Abs(d.x)+Math.Abs(d.y)!=1)return false;}}
                if(a.progress>=GlobalRoutes.EdgeCost(world,a.route[a.index],a.route[a.index+1]))return false;
            }
            return true;
        }
    }
}

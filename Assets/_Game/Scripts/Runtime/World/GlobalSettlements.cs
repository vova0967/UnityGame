using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    // Values are persistent IDs. Append new factions rather than renumbering existing ones.
    public enum WorldFaction { Unclaimed=0, Player=1, FreeCities=2, NorthernUnion=3, IronPrincipality=4, Independent=5 }
    public enum WorldAttitude { None, Own, Friendly, Neutral, Hostile }

    [Serializable] public sealed class SaveGlobalSettlement
    {
        public int siteId, faction, level, population, garrison, food, wood, stone, gold;
    }

    public sealed class GlobalSettlement
    {
        public int SiteId { get; internal set; }
        public WorldFaction Faction { get; internal set; }
        public int Level { get; internal set; }
        public int Population { get; internal set; }
        public int Garrison { get; internal set; }
        public int Food { get; internal set; }
        public int Wood { get; internal set; }
        public int Stone { get; internal set; }
        public int Gold { get; internal set; }
        internal SaveGlobalSettlement Capture()=>new SaveGlobalSettlement{siteId=SiteId,faction=(int)Faction,level=Level,population=Population,garrison=Garrison,food=Food,wood=Wood,stone=Stone,gold=Gold};
        internal static GlobalSettlement Restore(SaveGlobalSettlement s)=>new GlobalSettlement{SiteId=s.siteId,Faction=(WorldFaction)s.faction,Level=s.level,Population=s.population,Garrison=s.garrison,Food=s.food,Wood=s.wood,Stone=s.stone,Gold=s.gold};
    }

    // Lightweight external economy; never creates local buildings, workers or armies.
    public sealed class GlobalSettlements
    {
        public const int Schema=3, MinutesPerStep=4, MaxLevel=5;
        readonly GlobalWorld world;
        readonly Dictionary<int,GlobalSettlement> states=new Dictionary<int,GlobalSettlement>();
        readonly WorldFaction[] regions=new WorldFaction[GlobalWorld.RegionCount];
        public int LastStep {get;private set;}
        public int TerritoryRevision {get;private set;}
        public WorldSiteKind Kind(int id)=>id>=17&&At(id)!=null?WorldSiteKind.Village:world.Sites[id].Kind;
        public string SiteName(int id)=>id>=17&&At(id)!=null?"Поселение «"+world.Sites[id].Name+"»":world.Sites[id].Name;
        public IReadOnlyDictionary<int,GlobalSettlement> States=>states;
        public GlobalSettlement At(int siteId)=>states.TryGetValue(siteId,out var s)?s:null;
        public WorldFaction Owner(int siteId)=>siteId==0?WorldFaction.Player:At(siteId)?.Faction??WorldFaction.Unclaimed;
        public WorldFaction RegionOwner(int region)=>region>=0&&region<regions.Length?regions[region]:WorldFaction.Unclaimed;
        public static string Name(WorldFaction f)
        {
            switch(f){case WorldFaction.Player:return "Ваши владения";case WorldFaction.FreeCities:return "Союз свободных городов";case WorldFaction.NorthernUnion:return "Северный союз";case WorldFaction.IronPrincipality:return "Железное княжество";case WorldFaction.Independent:return "Независимые поселения";default:return "Нет владельца";}
        }
        public static WorldAttitude Attitude(WorldFaction f)
        {switch(f){case WorldFaction.Player:return WorldAttitude.Own;case WorldFaction.FreeCities:return WorldAttitude.Friendly;case WorldFaction.IronPrincipality:return WorldAttitude.Hostile;case WorldFaction.NorthernUnion:case WorldFaction.Independent:return WorldAttitude.Neutral;default:return WorldAttitude.None;}}
        public static string AttitudeName(WorldFaction f)
        {switch(Attitude(f)){case WorldAttitude.Own:return "Ваши владения";case WorldAttitude.Friendly:return "Дружественное";case WorldAttitude.Neutral:return "Нейтральное";case WorldAttitude.Hostile:return "Враждебное";default:return "—";}}
        public static Color32 ColorOf(WorldFaction f)
        {switch(f){case WorldFaction.Player:return new Color32(245,218,122,255);case WorldFaction.FreeCities:return new Color32(89,174,225,255);case WorldFaction.NorthernUnion:return new Color32(126,185,113,255);case WorldFaction.IronPrincipality:return new Color32(220,100,86,255);case WorldFaction.Independent:return new Color32(202,180,158,255);default:return new Color32(130,130,130,255);}}
        public static int PopulationCapacity(WorldSiteKind kind,int level)=>kind==WorldSiteKind.Village?36+16*(level-1):kind==WorldSiteKind.Town?96+32*(level-1):60+20*(level-1);
        public static int GarrisonCapacity(WorldSiteKind kind,int level)=>kind==WorldSiteKind.Village?4+4*level:kind==WorldSiteKind.Town?8+6*level:16+12*level;
        public static int StockCapacity(int level)=>600+400*level;
        public static int GoldCapacity(int level)=>1000+1000*level;
        static int Hash(int seed,int id,int salt)
        {unchecked{uint x=(uint)seed^(uint)id*0x9E3779B9u^(uint)salt*0x85EBCA6Bu;x^=x>>16;x*=0x7FEB352Du;x^=x>>15;x*=0x846CA68Bu;return (int)((x^(x>>16))&0x7FFFFFFF);}}
        WorldFaction InitialOwner(WorldSite site)
        {
            if(site.Kind==WorldSiteKind.Town)return site.Id==9||site.Id==10?WorldFaction.FreeCities:site.Id==11?WorldFaction.NorthernUnion:WorldFaction.Independent;
            if(site.Kind==WorldSiteKind.Fortress)return WorldFaction.IronPrincipality;
            // Villages inherit their nearest town/fortress, except two independent villages.
            if(site.Id==1||site.Id==2)return WorldFaction.Independent;
            WorldSite best=default;int distance=int.MaxValue;
            foreach(var anchor in world.Sites)
            {
                if(anchor.Kind!=WorldSiteKind.Town&&anchor.Kind!=WorldSiteKind.Fortress)continue;
                int d=(anchor.Cell-site.Cell).sqrMagnitude;if(d<distance){best=anchor;distance=d;}
            }
            return InitialOwner(best);
        }
        public GlobalSettlements(GlobalWorld world,int mainMinute=0)
        {
            this.world=world??throw new ArgumentNullException(nameof(world));LastStep=Math.Max(0,mainMinute)/MinutesPerStep;
            foreach(var site in world.Sites)
            {
                if(site.Kind==WorldSiteKind.Capital||site.Kind==WorldSiteKind.Ruins)continue;
                int level=site.Kind==WorldSiteKind.Village?1:2,cap=PopulationCapacity(site.Kind,level);
                int pop=cap*(55+Hash(world.Seed,site.Id,1)%21)/100;
                int garrison=Math.Min(pop,GarrisonCapacity(site.Kind,level)*(site.Kind==WorldSiteKind.Fortress?75:50)/100);
                states.Add(site.Id,new GlobalSettlement{SiteId=site.Id,Faction=InitialOwner(site),Level=level,Population=pop,Garrison=garrison,Food=pop*5,Wood=80*level,Stone=60*level,Gold=100*level});
            }
            RebuildRegions();
        }
        void RebuildRegions()
        {
            TerritoryRevision++;
            // Region ownership is an administrative approximation, not the ownership of every site within it.
            for(int r=0;r<regions.Length;r++)
            {
                int ox=r%GlobalWorld.RegionColumns*GlobalWorld.RegionSize,oy=r/GlobalWorld.RegionColumns*GlobalWorld.RegionSize;
                int sx=0,sy=0,count=0;
                for(int y=oy;y<oy+GlobalWorld.RegionSize;y++)for(int x=ox;x<ox+GlobalWorld.RegionSize;x++)if(world.IsTraversable(new Vector2Int(x,y))){sx+=x;sy+=y;count++;}
                regions[r]=WorldFaction.Unclaimed;if(count==0)continue;
                if(GlobalWorld.RegionId(world.Capital.Cell)==r){regions[r]=WorldFaction.Player;continue;}
                long best=long.MaxValue;
                foreach(var site in world.Sites)
                {
                    var owner=Owner(site.Id);if(owner==WorldFaction.Unclaimed)continue;
                    long dx=(long)site.Cell.x*count-sx,dy=(long)site.Cell.y*count-sy;
                    long score=dx*dx+dy*dy;
                    // A region containing a settlement prefers a local seat of administration.
                    if(GlobalWorld.RegionId(site.Cell)!=r)score+=1000000000L;
                    if(owner==WorldFaction.Player&&GlobalWorld.RegionId(site.Cell)==r)score-=2000000000L;
                    if(score>=best)continue;best=score;regions[r]=owner;
                }
            }
        }
        public int RegionCount(WorldFaction faction){int n=0;foreach(var f in regions)if(f==faction)n++;return n;}
        public int SettlementCount(WorldFaction faction){int n=faction==WorldFaction.Player?1:0;foreach(var s in states.Values)if(s.Faction==faction)n++;return n;}
        // Called at the end of each completed main-game minute. No wall-clock simulation or catch-up on migration.
        public int CompleteMinute(int minute)
        {
            if(minute<=0||minute%MinutesPerStep!=0||minute/MinutesPerStep<=LastStep)return 0;
            LastStep=minute/MinutesPerStep;
            var season=(SettlementSeason)(((minute-1)/SettlementCalendar.MinutesPerSeason)%4);
            int tribute=0;
            foreach(var site in world.Sites)if(states.TryGetValue(site.Id,out var s))
            {
                Step(s,Kind(site.Id),world.Biome(site.Cell),season,LastStep);
                if(s.Faction==WorldFaction.Player){int tax=Tribute(s.Gold,s.Population);s.Gold-=tax;tribute+=tax;}
            }
            return tribute;
        }
        public static int Tribute(int gold,int population)=>Math.Min(Math.Max(0,gold)/10,Math.Max(0,population)/5);
        public bool CanFound(int id)=>id>=17&&id<world.Sites.Count&&At(id)==null;
        internal bool Found(int id)
        {
            if(!CanFound(id))return false;
            states.Add(id,new GlobalSettlement{SiteId=id,Faction=WorldFaction.Player,Level=1,Population=8,Garrison=0,Food=40,Wood=0,Stone=0,Gold=0});
            RebuildRegions();return true;
        }
        internal void CaptureSite(GlobalSettlement s)=>TransferSite(s,WorldFaction.Player);
        internal void TransferSite(GlobalSettlement s,WorldFaction owner)
        {s.Faction=owner;s.Garrison=0;RebuildRegions();}
        static void Step(GlobalSettlement s,WorldSiteKind kind,WorldBiome biome,SettlementSeason season,int step)
        {
            int cap=StockCapacity(s.Level),pop=s.Population;
            int foodYield=season==SettlementSeason.Winter?75:season==SettlementSeason.Summer?145:season==SettlementSeason.Autumn?120:130;
            if(kind==WorldSiteKind.Fortress)foodYield-=5;
            if(biome==WorldBiome.Plains&&season!=SettlementSeason.Winter)foodYield+=10;
            int demand=pop+(s.Garrison+5)/6;
            int available=s.Food+Math.Max(1,pop*foodYield/100);
            bool fed=available>=demand;s.Food=Math.Min(cap,Math.Max(0,available-demand));
            s.Wood=Math.Min(cap,s.Wood+Math.Max(1,pop/(biome==WorldBiome.Forest?3:6)));
            s.Stone=Math.Min(cap,s.Stone+Math.Max(1,pop/(biome==WorldBiome.Hills?3:8)));
            s.Gold=Math.Min(GoldCapacity(s.Level),Math.Max(0,s.Gold+Math.Max(1,pop/4)-s.Garrison/3));
            if(!fed)s.Population=Math.Max(1,pop-Math.Max(1,pop/30));
            else if(s.Food>=pop&&pop<PopulationCapacity(kind,s.Level))s.Population=Math.Min(PopulationCapacity(kind,s.Level),pop+Math.Max(1,pop/40));
            s.Garrison=Math.Min(s.Garrison,s.Population);
            if(fed&&s.Gold>=8&&s.Food>=s.Population+2&&s.Garrison<Math.Min(s.Population,GarrisonCapacity(kind,s.Level)))
            {s.Gold-=8;s.Food-=2;s.Garrison++;}
            if(s.Level<MaxLevel&&step%6==s.SiteId%6&&s.Population*4>=PopulationCapacity(kind,s.Level)*3&&s.Food>=s.Population*3&&s.Gold>=100*s.Level&&s.Wood>=70*s.Level&&s.Stone>=60*s.Level)
            {s.Gold-=100*s.Level;s.Wood-=70*s.Level;s.Stone-=60*s.Level;s.Level++;}
        }
        public void Capture(SettlementSnapshot s)
        {
            s.globalSettlementSchema=Schema;s.globalSettlementStep=LastStep;s.globalSettlements=new List<SaveGlobalSettlement>();
            foreach(var site in world.Sites)if(states.TryGetValue(site.Id,out var state))s.globalSettlements.Add(state.Capture());
        }
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s==null)return false;
            if(s.globalSettlementSchema==0)return s.globalSettlementStep==0&&(s.globalSettlements==null||s.globalSettlements.Count==0);
            if((s.globalSettlementSchema!=1&&s.globalSettlementSchema!=2&&s.globalSettlementSchema!=Schema)||s.globalMapSchema!=GlobalWorld.GenerationVersion||s.mainCycles<0||s.globalSettlementStep!=s.mainCycles/MinutesPerStep||s.globalSettlements==null||s.globalSettlements.Count<16||s.globalSettlements.Count>(s.globalSettlementSchema==1?16:20))return false;
            var seen=new HashSet<int>();
            foreach(var d in s.globalSettlements)
            {
                if(d==null||d.siteId<1||d.siteId>(s.globalSettlementSchema==1?16:20)||!seen.Add(d.siteId)||d.faction<(s.globalSettlementSchema==1?(int)WorldFaction.FreeCities:(int)WorldFaction.Player)||d.faction>(int)WorldFaction.Independent||d.level<1||d.level>MaxLevel)return false;
                if(d.siteId>=17&&((s.globalSettlementSchema<3&&d.faction!=(int)WorldFaction.Player)||s.globalRuinsExplored==null||!s.globalRuinsExplored.Contains(d.siteId)))return false;
                var kind=d.siteId<=8||d.siteId>=17?WorldSiteKind.Village:d.siteId<=12?WorldSiteKind.Town:WorldSiteKind.Fortress;
                if(d.population<1||d.population>PopulationCapacity(kind,d.level)||d.garrison<0||d.garrison>Math.Min(d.population,GarrisonCapacity(kind,d.level)))return false;
                int cap=StockCapacity(d.level);if(d.food<0||d.food>cap||d.wood<0||d.wood>cap||d.stone<0||d.stone>cap||d.gold<0||d.gold>GoldCapacity(d.level))return false;
            }
            for(int i=1;i<=16;i++)if(!seen.Contains(i))return false;
            return true;
        }
        public void Restore(SettlementSnapshot s)
        {
            if(s==null||s.globalSettlementSchema==0)return;
            if(!ValidSnapshot(s))throw new ArgumentException("Invalid global settlements");
            states.Clear();foreach(var d in s.globalSettlements)states.Add(d.siteId,GlobalSettlement.Restore(d));LastStep=s.globalSettlementStep;RebuildRegions();
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public enum WorldBiome { Water, Coast, Plains, Forest, Hills, Mountains, Marsh }
    public enum WorldSiteKind { Capital, Village, Town, Fortress, Ruins }

    public readonly struct WorldSite
    {
        public readonly int Id;
        public readonly WorldSiteKind Kind;
        public readonly Vector2Int Cell;
        public readonly string Name;
        public WorldSite(int id, WorldSiteKind kind, Vector2Int cell, string name)
        { Id=id; Kind=kind; Cell=cell; Name=name; }
    }

    // Integer-only generation keeps world IDs and positions stable across platforms and reloads.
    // Do not change version-1 generation after releasing saves; introduce a new schema instead.
    public sealed class GlobalWorld
    {
        public const int GenerationVersion=1, DefaultSeed=1481, Width=64, Height=48, RegionSize=8;
        public const int RegionColumns=Width/RegionSize, RegionRows=Height/RegionSize;
        public const int RegionCount=RegionColumns*RegionRows;
        public int Seed { get; }
        readonly WorldBiome[,] biomes=new WorldBiome[Width,Height];
        readonly int[,] elevation=new int[Width,Height];
        readonly List<WorldSite> sites=new List<WorldSite>();
        public IReadOnlyList<WorldSite> Sites=>sites;
        public WorldSite Capital=>sites[0];
        public static bool Inside(Vector2Int p)=>p.x>=0&&p.x<Width&&p.y>=0&&p.y<Height;
        public static int RegionId(Vector2Int p)=>Inside(p)?p.y/RegionSize*RegionColumns+p.x/RegionSize:-1;
        public WorldBiome Biome(Vector2Int p)=>Inside(p)?biomes[p.x,p.y]:WorldBiome.Water;
        public int Elevation(Vector2Int p)=>Inside(p)?elevation[p.x,p.y]:0;
        public bool IsLand(Vector2Int p)=>Inside(p)&&Biome(p)!=WorldBiome.Water;
        public bool IsTraversable(Vector2Int p)=>IsLand(p)&&Biome(p)!=WorldBiome.Mountains;
        static readonly Vector2Int[] Directions={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
        static readonly string[] VillageNames={"Берёзовка","Липовка","Ольховка","Речное","Дубровка","Медовое","Ключи","Сосновка"};
        static readonly string[] TownNames={"Яровград","Белокамень","Ратмир","Златобор"};
        static readonly string[] FortressNames={"Северный дозор","Каменный щит","Волчьи ворота","Рубеж"};
        static readonly string[] RuinNames={"Старое городище","Забытый храм","Развалины башни","Древний курган"};
        public GlobalWorld(int seed)
        {
            Seed=seed;
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int dx=2*x-(Width-1),dy=2*y-(Height-1);
                int falloff=dx*dx*390/((Width-1)*(Width-1))+dy*dy*390/((Height-1)*(Height-1));
                int h=440+Noise(seed,x,y,16,11)/2+Noise(seed,x,y,7,23)/5-falloff;
                // Ensure a broad accessible heartland; the local town remains on dry ground.
                int core=Math.Max(0,100-dx*dx*100/(26*26)-dy*dy*100/(22*22));
                h=Lerp(h,500,core,100);
                elevation[x,y]=h=Math.Max(0,Math.Min(1000,h));
                int wet=Noise(seed,x,y,12,71)*2/3+Noise(seed,x,y,5,97)/3;
                biomes[x,y]=h<300?WorldBiome.Water:h<345?WorldBiome.Coast:h>=710?WorldBiome.Mountains:h>=600?WorldBiome.Hills:wet>710&&h<430?WorldBiome.Marsh:wet>=510?WorldBiome.Forest:WorldBiome.Plains;
            }
            var center=new Vector2Int(Width/2,Height/2);
            biomes[center.x,center.y]=WorldBiome.Plains;
            sites.Add(new WorldSite(0,WorldSiteKind.Capital,center,"Ваше поселение"));
            var connected=Reachable(center);
            Place(WorldSiteKind.Village,VillageNames,connected);
            Place(WorldSiteKind.Town,TownNames,connected);
            Place(WorldSiteKind.Fortress,FortressNames,connected);
            Place(WorldSiteKind.Ruins,RuinNames,connected);
        }
        static uint Hash(int seed,int x,int y,int salt)
        {
            unchecked {uint n=(uint)seed^(uint)x*0x9E3779B9u^(uint)y*0x85EBCA6Bu^(uint)salt*0xC2B2AE35u;n^=n>>16;n*=0x7FEB352Du;n^=n>>15;n*=0x846CA68Bu;return n^(n>>16);}
        }
        static int Lerp(int a,int b,int t,int span)=>(a*(span-t)+b*t)/span;
        static int Noise(int seed,int x,int y,int size,int salt)
        {
            int gx=x/size,gy=y/size,tx=x%size,ty=y%size;
            int a=(int)(Hash(seed,gx,gy,salt)%1001),b=(int)(Hash(seed,gx+1,gy,salt)%1001);
            int c=(int)(Hash(seed,gx,gy+1,salt)%1001),d=(int)(Hash(seed,gx+1,gy+1,salt)%1001);
            return Lerp(Lerp(a,b,tx,size),Lerp(c,d,tx,size),ty,size);
        }
        public bool[,] Reachable(Vector2Int start)
        {
            var seen=new bool[Width,Height];if(!IsTraversable(start))return seen;
            var q=new Queue<Vector2Int>();q.Enqueue(start);seen[start.x,start.y]=true;
            while(q.Count>0){var p=q.Dequeue();foreach(var dir in Directions){var n=p+dir;if(!IsTraversable(n)||seen[n.x,n.y])continue;seen[n.x,n.y]=true;q.Enqueue(n);}}
            return seen;
        }
        void Place(WorldSiteKind kind,string[] names,bool[,] reachable)
        {
            foreach(string name in names)
            {
                int id=sites.Count;Vector2Int chosen=default;bool found=false;
                // Prefer spacious locations, with a guaranteed non-overlap fallback.
                for(int gap=6;gap>=1&&!found;gap--)
                {
                    long best=long.MinValue;
                    for(int y=1;y<Height-1;y++)for(int x=1;x<Width-1;x++)
                    {
                        if(!reachable[x,y])continue;var p=new Vector2Int(x,y);var biome=Biome(p);
                        if(biome==WorldBiome.Marsh&&gap>2)continue;
                        int nearest=int.MaxValue;foreach(var site in sites)nearest=Math.Min(nearest,(site.Cell-p).sqrMagnitude);
                        if(nearest<gap*gap)continue;
                        int preference=kind==WorldSiteKind.Fortress?(biome==WorldBiome.Hills?180:0):kind==WorldSiteKind.Ruins?(biome==WorldBiome.Forest?130:0):(biome==WorldBiome.Plains?150:0);
                        long score=(long)(Hash(Seed,x,y,200+id)%1000)+preference+Math.Min(nearest,144);
                        if(score<=best)continue;best=score;chosen=p;found=true;
                    }
                }
                if(!found)throw new InvalidOperationException("Global map has no available site cell");
                sites.Add(new WorldSite(id,kind,chosen,name));
            }
        }
        public WorldBiome RegionBiome(int id)
        {
            if(id<0||id>=RegionCount)return WorldBiome.Water;
            var count=new int[7];int ox=id%RegionColumns*RegionSize,oy=id/RegionColumns*RegionSize;
            for(int y=oy;y<oy+RegionSize;y++)for(int x=ox;x<ox+RegionSize;x++)count[(int)biomes[x,y]]++;
            int best=0;for(int i=1;i<count.Length;i++)if(count[i]>count[best])best=i;return (WorldBiome)best;
        }
        public static string BiomeName(WorldBiome b)
        {switch(b){case WorldBiome.Coast:return "Побережье";case WorldBiome.Plains:return "Равнины";case WorldBiome.Forest:return "Леса";case WorldBiome.Hills:return "Холмы";case WorldBiome.Mountains:return "Горы";case WorldBiome.Marsh:return "Болота";default:return "Воды";}}
        public static string SiteName(WorldSiteKind k)
        {switch(k){case WorldSiteKind.Capital:return "Столица";case WorldSiteKind.Village:return "Деревня";case WorldSiteKind.Town:return "Город";case WorldSiteKind.Fortress:return "Крепость";default:return "Руины";}}
    }
}

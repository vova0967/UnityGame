using UnityEngine;
namespace CityBuilder
{
    public enum EnemyKind { Clubman, Swordsman, Spearman, Archer, Crossbowman, Knight, Brute, Ram, Catapult }
    public static class EnemyCombat
    {
        public readonly struct Profile
        {
            public readonly string Name;
            public readonly float Health,Damage,Interval,Range,Speed,Size;
            public readonly int FirstWave,Weight;
            public Profile(string name,float hp,float damage,float interval,float range,float speed,float size,int firstWave,int weight)
            {Name=name;Health=hp;Damage=damage;Interval=interval;Range=range;Speed=speed*.5f;Size=size;FirstWave=firstWave;Weight=weight;}
            public bool Ranged=>Range>2;
        }
        static readonly Profile[] Profiles={
            new Profile("Пехотинец с дубиной",55,10,1.3f,1.45f,.85f,.32f,1,30),
            new Profile("Мечник",65,12,1.2f,1.45f,.90f,.32f,1,30),
            new Profile("Копейщик",70,14,1.5f,1.45f,.85f,.32f,1,22),
            new Profile("Лучник",50,8,1.1f,6f,.85f,.30f,2,20),
            new Profile("Арбалетчик",60,17,2.2f,5f,.78f,.32f,3,14),
            new Profile("Рыцарь",120,19,1.4f,1.45f,.75f,.36f,4,10),
            new Profile("Громила",170,30,2f,1.45f,.60f,.44f,5,8),
            new Profile("Таран",240,32,3f,1.45f,.46f,.46f,SiegeRules.RamFirstWave,0),
            new Profile("Осадная катапульта",160,40,5f,8f,.42f,.46f,SiegeRules.CatapultFirstWave,0)
        };
        public const int InfantryKindCount=7, KindCount=9;
        public static Profile Get(EnemyKind kind)=>Profiles[(int)kind];
        public static EnemyKind Choose(int wave,System.Func<int,int> roll)
        {
            int total=0;foreach(var p in Profiles)if(wave>=p.FirstWave)total+=p.Weight;
            if(total<=0)return EnemyKind.Clubman;
            int ticket=Mathf.Clamp(roll(total),0,total-1);
            for(int i=0;i<Profiles.Length;i++)if(wave>=Profiles[i].FirstWave){ticket-=Profiles[i].Weight;if(ticket<0)return (EnemyKind)i;}
            return EnemyKind.Clubman;
        }
        public static float Health(EnemyKind kind,int wave)=>Get(kind).Health+Mathf.Min(100,Mathf.Max(0,wave-1)*8);
        public static float Damage(EnemyKind kind,int wave)=>Get(kind).Damage*(1+Mathf.Min(.5f,Mathf.Max(0,wave-1)*.025f));
        // A firing position must see a cell on the target building, not a cell behind it.
        public static bool BuildingTarget(WorldGrid grid,EnemyKind kind,Vector2Int from,PlacedBuilding b,out Vector2Int target)
        {
            target=default;if(!b)return false;
            if(!Get(kind).Ranged)
            {if(!GridRoute.Adjacent(from,b.Anchor,b.Footprint))return false;target=new Vector2Int(Mathf.Clamp(from.x,b.Anchor.x,b.Anchor.x+b.Footprint.x-1),Mathf.Clamp(from.y,b.Anchor.y,b.Anchor.y+b.Footprint.y-1));return true;}
            float best=Get(kind).Range+.0001f;bool found=false;
            for(int x=0;x<b.Footprint.x;x++)for(int y=0;y<b.Footprint.y;y++)
            {
                var p=b.Anchor+new Vector2Int(x,y);float d=Vector2Int.Distance(from,p);
                if(d>best||!WarriorCombat.LineClear(grid,from,p,b))continue;best=d;target=p;found=true;
            }
            return found;
        }
    }
}

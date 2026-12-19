using UnityEngine;
namespace CityBuilder
{
    // Siege machines are raid-only. Existing infantry IDs and damage are unchanged.
    public static class SiegeRules
    {
        public const int RamFirstWave=4, CatapultFirstWave=6;
        public const float SplashRadius=1.5f, SplashFraction=.35f;
        public static bool IsSiege(EnemyKind kind)=>kind==EnemyKind.Ram||kind==EnemyKind.Catapult;
        public static int RamCount(int wave,int total)=>wave<RamFirstWave?0:Mathf.Min(total/3, wave>=8?2:1);
        public static int CatapultCount(int wave,int total)=>wave<CatapultFirstWave?0:Mathf.Min(Mathf.Max(0,total/3-RamCount(wave,total)),wave>=10?2:1);
        // Reserve siege slots without increasing total wave size or changing infantry weights.
        public static bool TrySlot(int wave,int total,int index,out EnemyKind kind)
        {
            kind=EnemyKind.Clubman;if(index<0||index>=total)return false;
            int ram=RamCount(wave,total),cat=CatapultCount(wave,total);
            if(index>=total-cat){kind=EnemyKind.Catapult;return true;}
            if(index>=total-cat-ram){kind=EnemyKind.Ram;return true;}
            return false;
        }
        public static bool Fortification(DefenseKind kind)=>kind==DefenseKind.Wall||kind==DefenseKind.Gate||kind==DefenseKind.Tower;
        public static float BuildingMultiplier(EnemyKind attacker,DefenseKind defense)
        {
            if(attacker==EnemyKind.Ram)return defense==DefenseKind.Wall||defense==DefenseKind.Gate?2.5f:defense==DefenseKind.Tower?1.5f:.8f;
            if(attacker==EnemyKind.Catapult)return Fortification(defense)?1.5f:1f;
            return 1f;
        }
        public static float BuildingDamage(float raw,EnemyKind attacker,DefenseKind defense)=>Mathf.Max(0,raw)*BuildingMultiplier(attacker,defense);
        public static float BreachSeconds(float hp,float damage,float interval)=>Mathf.Max(0,hp)/Mathf.Max(.01f,damage)*Mathf.Max(.1f,interval);
        public static float Priority(EnemyKind attacker,DefenseKind defense,float distance)
        {
            float bonus=attacker==EnemyKind.Ram?(defense==DefenseKind.Gate?2:0):(defense==DefenseKind.Tower?2:0);
            return bonus-distance;
        }
    }
}

using UnityEngine;
namespace CityBuilder
{
    public enum RaidType { Assault, Ranged, Heavy, Siege, Encirclement }
    public static class RaidDoctrine
    {
        public static RaidType TypeFor(int wave)
        {
            if(wave<=1)return RaidType.Assault;if(wave==2)return RaidType.Ranged;if(wave==3)return RaidType.Assault;if(wave==4)return RaidType.Siege;if(wave==5)return RaidType.Heavy;
            switch((wave-6)%5){case 0:return RaidType.Siege;case 1:return RaidType.Ranged;case 2:return RaidType.Encirclement;case 3:return RaidType.Heavy;default:return RaidType.Assault;}
        }
        public static string Name(RaidType type)
        {switch(type){case RaidType.Ranged:return "Обстрел";case RaidType.Heavy:return "Тяжёлая пехота";case RaidType.Siege:return "Осада";case RaidType.Encirclement:return "Окружение";default:return "Штурм";}}
        public static int SideCount(RaidType type,int available)
        {return Mathf.Min(available,type==RaidType.Encirclement?3:type==RaidType.Ranged?2:1);}
        public static int Weight(EnemyKind kind,int wave,RaidType type)
        {
            var p=EnemyCombat.Get(kind);if(wave<p.FirstWave||SiegeRules.IsSiege(kind))return 0;
            bool ranged=p.Ranged,heavy=kind==EnemyKind.Knight||kind==EnemyKind.Brute;
            int multiplier=type==RaidType.Ranged?(ranged?4:1):type==RaidType.Heavy?(heavy?5:1):type==RaidType.Siege?(kind==EnemyKind.Spearman||kind==EnemyKind.Swordsman?3:1):type==RaidType.Assault?(ranged?1:2):1;
            return p.Weight*multiplier;
        }
        public static EnemyKind Choose(int wave,RaidType type,System.Func<int,int> roll)
        {
            int total=0;for(int i=0;i<EnemyCombat.InfantryKindCount;i++)total+=Weight((EnemyKind)i,wave,type);
            if(total<=0)return EnemyKind.Clubman;int ticket=Mathf.Clamp(roll(total),0,total-1);
            for(int i=0;i<EnemyCombat.InfantryKindCount;i++){ticket-=Weight((EnemyKind)i,wave,type);if(ticket<0)return (EnemyKind)i;}return EnemyKind.Clubman;
        }
        public static EnemyKind ChooseSlot(int wave,RaidType type,int total,int index,System.Func<int,int> roll)
        {
            if(SiegeRules.TrySlot(wave,total,index,out var siege))return siege;
            // Guarantee the signature role in the first non-siege slot; the rest are weighted.
            if(index==0&&type==RaidType.Ranged&&wave>=2)return wave>=3&&roll(2)==1?EnemyKind.Crossbowman:EnemyKind.Archer;
            if(index==0&&type==RaidType.Heavy&&wave>=4)return wave>=5&&roll(2)==1?EnemyKind.Brute:EnemyKind.Knight;
            return Choose(wave,type,roll);
        }
        // Bounded progression beyond the old early-wave limits. Applies only to major raids.
        public static float LateHealth(int wave)=>1+Mathf.Min(.50f,Mathf.Max(0,wave-12)*.015f);
        public static float LateDamage(int wave)=>1+Mathf.Min(.25f,Mathf.Max(0,wave-16)*.01f);
    }
}

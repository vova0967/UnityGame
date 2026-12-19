using UnityEngine;

namespace CityBuilder
{
    // Single damage resolver for physical combat. Health, experience and equipment remain on the roster.
    public enum CombatDamageType { Slashing, Thrust, Arrow, Bolt, Blunt }
    public enum CombatClass { Swordsman, Archer, Spearman, Knight, Crossbowman, Clubman, Brute, Ram, Catapult }

    public static class CombatRules
    {
        public const int EquipmentArmor = 10;
        public static CombatClass ClassOf(WarriorKind kind)
        {
            switch(kind)
            {
                case WarriorKind.Archer: return CombatClass.Archer;
                case WarriorKind.Spearman: return CombatClass.Spearman;
                case WarriorKind.Knight: return CombatClass.Knight;
                case WarriorKind.Crossbowman: return CombatClass.Crossbowman;
                default: return CombatClass.Swordsman;
            }
        }
        public static CombatClass ClassOf(EnemyKind kind)
        {
            switch(kind)
            {
                case EnemyKind.Swordsman: return CombatClass.Swordsman;
                case EnemyKind.Spearman: return CombatClass.Spearman;
                case EnemyKind.Archer: return CombatClass.Archer;
                case EnemyKind.Crossbowman: return CombatClass.Crossbowman;
                case EnemyKind.Knight: return CombatClass.Knight;
                case EnemyKind.Brute: return CombatClass.Brute;
                case EnemyKind.Ram: return CombatClass.Ram;
                case EnemyKind.Catapult: return CombatClass.Catapult;
                default: return CombatClass.Clubman;
            }
        }
        public static CombatDamageType DamageType(CombatClass kind)
        {
            switch(kind)
            {
                case CombatClass.Spearman: return CombatDamageType.Thrust;
                case CombatClass.Archer: return CombatDamageType.Arrow;
                case CombatClass.Crossbowman: return CombatDamageType.Bolt;
                case CombatClass.Clubman:
                case CombatClass.Brute:
                case CombatClass.Ram:
                case CombatClass.Catapult: return CombatDamageType.Blunt;
                default: return CombatDamageType.Slashing;
            }
        }
        public static int Armor(CombatClass kind,bool equipped=false)
        {
            int armor;
            switch(kind)
            {
                case CombatClass.Knight: armor=25;break;
                case CombatClass.Brute: armor=15;break;
                case CombatClass.Ram: armor=20;break;
                case CombatClass.Catapult: armor=10;break;
                case CombatClass.Swordsman: armor=10;break;
                case CombatClass.Spearman:
                case CombatClass.Crossbowman: armor=5;break;
                default: armor=0;break;
            }
            return armor+(equipped?EquipmentArmor:0);
        }
        // Penetration ignores a fraction of armor, not a fraction of total health.
        public static int Penetration(CombatDamageType type)
        {
            switch(type)
            {
                case CombatDamageType.Thrust: return 20;
                case CombatDamageType.Bolt: return 60;
                case CombatDamageType.Blunt: return 30;
                default: return 0;
            }
        }
        public static float ClassMultiplier(CombatClass attacker,CombatClass defender)
        {
            if(attacker==CombatClass.Spearman&&defender==CombatClass.Knight)return 1.5f;
            if(attacker==CombatClass.Swordsman&&defender==CombatClass.Spearman)return 1.25f;
            if(attacker==CombatClass.Knight&&(defender==CombatClass.Archer||defender==CombatClass.Crossbowman))return 1.25f;
            if(attacker==CombatClass.Archer&&(defender==CombatClass.Clubman||defender==CombatClass.Spearman))return 1.2f;
            return 1f;
        }
        public static float Resolve(float raw,CombatDamageType type,int armor,float multiplier=1f)
        {
            if(float.IsNaN(raw)||float.IsInfinity(raw)||raw<=0||float.IsNaN(multiplier)||float.IsInfinity(multiplier)||multiplier<=0)return 0;
            float protection=Mathf.Clamp(armor,0,60)*.01f*(1f-Penetration(type)*.01f);
            return raw*multiplier*(1f-protection);
        }
        public static float UnitDamage(float raw,CombatClass attacker,CombatClass defender,bool defenderEquipped=false)
            =>Resolve(raw,DamageType(attacker),Armor(defender,defenderEquipped),ClassMultiplier(attacker,defender));
        public static float AgainstEnemy(float raw,WarriorKind attacker,EnemyKind defender)
            =>UnitDamage(raw,ClassOf(attacker),ClassOf(defender));
        public static float AgainstWarrior(float raw,EnemyKind attacker,WarriorKind defender,bool equipped,int extraArmor=0)
            =>Resolve(raw,DamageType(ClassOf(attacker)),Armor(ClassOf(defender),equipped)+extraArmor,ClassMultiplier(ClassOf(attacker),ClassOf(defender)));
        public static float TowerDamage(float raw,CombatDamageType type,EnemyKind defender)
            =>Resolve(raw,type,Armor(ClassOf(defender)),type==CombatDamageType.Bolt&&SiegeRules.IsSiege(defender)?1.25f:1f);
        public static string TypeName(CombatDamageType type)
        {
            switch(type)
            {
                case CombatDamageType.Thrust:return "Колющий";
                case CombatDamageType.Arrow:return "Стрелы";
                case CombatDamageType.Bolt:return "Болты";
                case CombatDamageType.Blunt:return "Дробящий";
                default:return "Рубящий";
            }
        }
        public static string Advantage(CombatClass kind)
        {
            switch(kind)
            {
                case CombatClass.Swordsman:return "+25% против копейщиков";
                case CombatClass.Spearman:return "+50% против рыцарей";
                case CombatClass.Knight:return "+25% против стрелков";
                case CombatClass.Archer:return "+20% против копейщиков и дубинщиков";
                case CombatClass.Crossbowman:return "Игнорирует 60% брони";
                case CombatClass.Ram:return "Осадный урон: стены и ворота ×2,5";
                case CombatClass.Catapult:return "Осадный урон: укрепления ×1,5";
                default:return "Игнорирует 30% брони";
            }
        }
        public static string DefenseText(CombatClass kind,bool equipped=false,int extraArmor=0)
            => $"Броня {Armor(kind,equipped)+extraArmor}% · {TypeName(DamageType(kind))}"+(Penetration(DamageType(kind))>0?$" · пробитие {Penetration(DamageType(kind))}%":"");
    }
}

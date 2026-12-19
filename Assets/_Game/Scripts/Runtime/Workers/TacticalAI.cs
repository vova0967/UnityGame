using UnityEngine;
namespace CityBuilder
{
    // Pure tactical policy. No changes to damage, roster, or save formats.
    public static class TacticalAI
    {
        public const float CriticalHealth=.25f;
        public const int GuardLeash=3, ProtectionRadius=2, EscortRadius=4;
        public const float KiteCooldown=2f;
        public static bool Critical(float health,float maxHealth)=>maxHealth>0&&health<=maxHealth*CriticalHealth;
        public static float TargetScore(CombatClass attacker,CombatClass defender,bool armored,float hp,float maxHp,float distance,bool ready,bool protecting,bool focused,bool unreachable=false,int extraArmor=0)
        {
            float armor=Mathf.Clamp(CombatRules.Armor(defender,armored)+extraArmor,0,60);
            float penetration=CombatRules.Penetration(CombatRules.DamageType(attacker))*.01f;
            float advantage=CombatRules.ClassMultiplier(attacker,defender);
            float efficiency=advantage*(1-armor*.01f*(1-penetration));
            // Favor a legal strike over a chase; among legal targets favor counters,
            // wounded opponents and enemies threatening our ranged rank.
            float score=(ready?100:0)-Mathf.Min(40,Mathf.Max(0,distance)*3)+20*(efficiency-1);
            score+=12*(1-Mathf.Clamp01(hp/Mathf.Max(1,maxHp)));
            if(attacker==CombatClass.Crossbowman&&armor>=15)score+=8;
            if(protecting)score+=25;
            if(focused)score+=4;
            if(unreachable&&!ready)score-=45;
            return score;
        }
        public static bool WithinLeash(Vector2Int anchor,Vector2Int from,Vector2Int to,int radius)
        {
            int a=(from-anchor).sqrMagnitude,b=(to-anchor).sqrMagnitude;
            // Outside the leash only moves back toward it are legal.
            return b<=radius*radius||a>radius*radius&&b<a;
        }
    }
}

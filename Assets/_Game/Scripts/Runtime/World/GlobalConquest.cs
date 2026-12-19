using System;
using System.Collections.Generic;
namespace CityBuilder
{
    public static class GlobalConquest
    {
        public const int Recon=0, Assault=1, Founding=2, FoundGold=300, FoundWood=100, FoundStone=75, FoundFood=40, MinFoundWarriors=4;
        public static Dictionary<string,int> FoundCost()=>new Dictionary<string,int>{{ResourceStock.Gold,FoundGold},{ResourceStock.Wood,FoundWood},{ResourceStock.Stone,FoundStone},{ResourceStock.Food,FoundFood}};
        public static float MaxHealth(SaveWarrior u)=>BarracksRoster.Warrior.BaseHealth*BarracksRoster.Warrior.StatMultiplier(u.level,u.experience)*(u.armor?BarracksRoster.Warrior.ArmorFactor:1f);
        public static float Strength(SaveWarrior u)
        {
            float damage=WarriorCombat.BaseDamage((WarriorKind)u.kind)/8f;
            return 10f*damage*BarracksRoster.Warrior.StatMultiplier(u.level,u.experience)*(u.weapon?1.2f:1f)*(u.armor?1.15f:1f)*Math.Min(1f,Math.Max(0f,u.health/MaxHealth(u)));
        }
        public static float Defense(WorldSiteKind kind,int level,int garrison)=>garrison*(kind==WorldSiteKind.Fortress?12f:kind==WorldSiteKind.Town?10f:8f)+level*(kind==WorldSiteKind.Fortress?12f:kind==WorldSiteKind.Town?6f:3f);
        public static bool Wins(float attack,float defense)=>attack>=defense&&attack>0;
        public static float DamageFraction(float attack,float defense,bool victory)=>victory?Math.Min(.65f,.15f+.4f*defense/Math.Max(1f,attack)):Math.Min(1f,.55f+.45f*(1f-attack/Math.Max(1f,defense)));
        public static int DefenderLoss(int guard,float attack,float defense,bool win)=>win?guard:Math.Min(guard,Math.Max(0,(int)Math.Floor(guard*.5f*attack/Math.Max(1f,defense))));
        public static bool Resolve(GlobalSettlement state,WorldSiteKind kind,List<SaveWarrior> warriors)
        {
            float attack=0;foreach(var w in warriors)attack+=Strength(w);
            float defense=Defense(kind,state.Level,state.Garrison);bool win=Wins(attack,defense);
            int loss=DefenderLoss(state.Garrison,attack,defense,win);state.Garrison-=loss;state.Population=Math.Max(1,state.Population-(loss+1)/2);state.Garrison=Math.Min(state.Garrison,state.Population);
            float damage=DamageFraction(attack,defense,win);
            for(int i=warriors.Count-1;i>=0;i--)
            {
                var w=warriors[i];w.health-=MaxHealth(w)*damage;
                if(w.health<=0){warriors.RemoveAt(i);continue;}
                if(win){float old=MaxHealth(w);w.experience=Math.Min(BarracksRoster.Warrior.MaxExperience,w.experience+20);w.health+=MaxHealth(w)-old;}
            }
            // A victory requires a surviving force to secure the site.
            return win&&warriors.Count>0;
        }
    }
}

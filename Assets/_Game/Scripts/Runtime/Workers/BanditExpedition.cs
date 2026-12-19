using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Expedition selection delegates physical combat to GuardService.
    public static class BanditExpedition
    {
        public sealed class Member
        {
            public PlacedBuilding Source;
            public BarracksRoster.Warrior Unit;
            public bool Available=>Source&&Source.IsComplete&&Source.Roster!=null&&Unit!=null&&Source.Roster.IndexOf(Unit)>=0&&!Unit.Assigned&&!Unit.NeedsTreatment;
        }
        public static int Strength(NatureNode n)=>Mathf.Clamp(n.InitialStock,1,3);
        public static EnemyKind[] Enemies(int strength)
        {
            if(strength<=1)return new[]{EnemyKind.Clubman,EnemyKind.Swordsman,EnemyKind.Clubman};
            if(strength==2)return new[]{EnemyKind.Clubman,EnemyKind.Swordsman,EnemyKind.Spearman,EnemyKind.Archer,EnemyKind.Crossbowman};
            return new[]{EnemyKind.Swordsman,EnemyKind.Spearman,EnemyKind.Spearman,EnemyKind.Archer,EnemyKind.Crossbowman,EnemyKind.Knight,EnemyKind.Brute};
        }
        public static Dictionary<string,int> Rewards(int strength)=>new Dictionary<string,int>{{ResourceStock.Gold,250*strength},{ResourceStock.Wood,60*strength},{ResourceStock.Stone,50*strength},{ResourceStock.Food,30*strength},{ResourceStock.Griffin,2*strength}};
        public static string Description(NatureNode n,WorldGrid grid=null)
        {int l=Strength(n);var text=new System.Text.StringBuilder($"Опасность: {l}/3\nРазбойников: { (grid?.Bandits!=null?grid.Bandits.PatrolCount(n):Enemies(l).Length) }\nНаграда за победу:\n");foreach(var p in Rewards(l))text.AppendLine($"{ResourceStock.Name(p.Key)}: {p.Value}");return text.ToString();}
        public static List<Member> Available(WorldGrid grid)
        {var result=new List<Member>();foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Roster!=null)foreach(var u in b.Roster.Units){var m=new Member{Source=b,Unit=u};if(m.Available)result.Add(m);}return result;}
        public static bool CanAttack(WorldGrid grid,NatureNode camp,IReadOnlyList<Member> members,out string reason)
        {
            if(!grid||grid.IsPaused||grid.RaidActive||grid.Economy.GameOver||!grid.StartupComplete){reason="Экспедиция доступна после обучения, вне рейда и паузы.";return false;}
            if(camp==null||camp.Definition.kind!=NatureKind.BanditCamp||!grid.Nature.CampDiscovered(camp)){reason="Лагерь недоступен.";return false;}
            if(members==null||members.Count==0){reason="Выберите хотя бы одного воина.";return false;}
            var unique=new HashSet<BarracksRoster.Warrior>();foreach(var m in members)if(m==null||!m.Available||!unique.Add(m.Unit)){reason="Некоторые карточки больше недоступны.";return false;}
            if(grid.Bandits==null||grid.Guards.ExpeditionPresent(camp)){reason="Отряд уже направлен к лагерю.";return false;}
            reason="";return true;
        }
        public static bool Attack(WorldGrid grid,NatureNode camp,IReadOnlyList<Member> members,out string result)
        {
            if(!CanAttack(grid,camp,members,out result))return false;
            if(!grid.Bandits.ValidateLaunch(camp,members)){result="Нет прохода к лагерю из одной из казарм.";return false;}
            if(!grid.Guards.SendExpedition(camp,members)){result="Карточки недоступны.";return false;}
            result="Отряд выступил к лагерю. Бой происходит на карте.";return true;
        }
    }
}

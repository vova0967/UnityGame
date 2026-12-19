using System;
using System.Collections.Generic;

namespace CityBuilder
{
    public enum ResearchQuestGoal { Hall2, Academy, Literacy, Hall3, FourTechnologies, Hall4, EightTechnologies, Specialization, Hall5, TwelveTechnologies }

    public sealed class QuestDefinition
    {
        public readonly string Title, Story;
        public readonly string[] Buildings, Tasks;
        public readonly ResearchQuestGoal[] ResearchGoals;
        public readonly IReadOnlyDictionary<string,int> Reward;
        public QuestDefinition(string title,string story,string[] buildings,string[] tasks,Dictionary<string,int> reward)
        {Title=title;Story=story;Buildings=buildings;Tasks=tasks;Reward=reward;ResearchGoals=Array.Empty<ResearchQuestGoal>();}
        public QuestDefinition(string title,string story,ResearchQuestGoal[] goals,string[] tasks,Dictionary<string,int> reward)
            :this(title,story,Array.Empty<string>(),tasks,reward)
        {
            if(goals.Length!=tasks.Length)throw new ArgumentException("Quest objective count mismatch");
            ResearchGoals=goals;
        }
        public string RewardLabel
        {
            get
            {
                var parts=new List<string>();
                foreach(var pair in Reward)
                {
                    string name=pair.Key==ResourceStock.Griffin?"грифоны":pair.Key==ResourceStock.Gold?"золото":pair.Key==ResourceStock.Wood?"дерево":"камень";
                    parts.Add(name+": "+pair.Value);
                }
                return string.Join("  ·  ",parts);
            }
        }
    }

    // CurrentIndex is also the number of rewards already credited. No separate
    // claim flag can get out of sync with a saved resource balance.
    public sealed class QuestProgress
    {
        public static readonly QuestDefinition[] Definitions={
            new QuestDefinition("Первый очаг","На этой земле предстоит возвести новое поселение. Обеспечьте людей кровом, пищей и всем необходимым для добычи строительных материалов.",
                new[]{"worker_hut","house","farm","lumberjack","stonecutter"},new[]{"Хижина рабочих","Жилой дом","Ферма","Лагерь лесорубов","Лагерь каменотёсов"},new Dictionary<string,int>{{ResourceStock.Griffin,3},{ResourceStock.Gold,100}}),
            new QuestDefinition("Щит поселения","Слухи о новом поселении уже разошлись по окрестностям. Подготовьте место для найма воинов, наблюдения за врагом и охраны территории.",
                new[]{"barracks","watchtower","outpost"},new[]{"Казарма","Сторожевая вышка","Застава"},new Dictionary<string,int>{{ResourceStock.Griffin,3},{ResourceStock.Gold,100}}),
            new QuestDefinition("Крепкий тыл","Поселение растёт. Теперь ему нужны запасы на трудные времена, средства для развития и лекарь, который позаботится о больных и раненых.",
                new[]{"treasury","warehouse","clinic"},new[]{"Сокровищница","Склад","Дом лекаря"},new Dictionary<string,int>{{ResourceStock.Wood,100},{ResourceStock.Stone,100}}),
            new QuestDefinition("Первое испытание","Враги приближаются к нашим землям. Ратуша не должна пасть. Отразите первое нападение и докажите, что поселение способно выстоять.",
                Array.Empty<string>(),new[]{"Отразить вражеский рейд"},new Dictionary<string,int>{{ResourceStock.Griffin,5}}),
            new QuestDefinition("Первые знания","Настало время развивать знания. Постройте академию и изучите письменность.",
                new[]{ResearchQuestGoal.Hall2,ResearchQuestGoal.Academy,ResearchQuestGoal.Literacy},new[]{"Ратуша ур. 2","Построить академию","Изучить письменность"},new Dictionary<string,int>{{ResourceStock.Gold,150},{ResourceStock.Griffin,1}}),
            new QuestDefinition("Эпоха открытий","Развивайте науки и откройте новые возможности поселения. Выбирайте технологии любой ветви.",
                new[]{ResearchQuestGoal.Hall3,ResearchQuestGoal.FourTechnologies},new[]{"Ратуша ур. 3","Изучить 4 технологии"},new Dictionary<string,int>{{ResourceStock.Gold,300},{ResourceStock.Griffin,2}}),
            new QuestDefinition("Свой путь","Определите направление развития города. Другие обычные технологии останутся доступны.",
                new[]{ResearchQuestGoal.Hall4,ResearchQuestGoal.EightTechnologies,ResearchQuestGoal.Specialization},new[]{"Ратуша ур. 4","Изучить 8 технологий","Выбрать специализацию"},new Dictionary<string,int>{{ResourceStock.Gold,600},{ResourceStock.Griffin,3}}),
            new QuestDefinition("Город будущего","Достигните высшего уровня ратуши и укрепите научную основу города.",
                new[]{ResearchQuestGoal.Hall5,ResearchQuestGoal.TwelveTechnologies},new[]{"Ратуша ур. 5","Изучить 12 технологий"},new Dictionary<string,int>{{ResourceStock.Gold,1200},{ResourceStock.Griffin,5}})
        };
        readonly ResourceStock stock;
        readonly Func<string,bool> complete;
        readonly Func<ResearchQuestGoal,bool> researchComplete;
        public const int StarterQuestCount=4, Schema=2;
        public int CurrentIndex {get;private set;}
        public bool IntroSeen {get;private set;}
        public bool DefenseWon {get;private set;}
        public bool Finished=>CurrentIndex>=Definitions.Length;
        public QuestDefinition Current=>Finished?null:Definitions[CurrentIndex];
        public QuestProgress(ResourceStock stock,Func<string,bool> complete,Func<ResearchQuestGoal,bool> researchComplete=null){this.stock=stock;this.complete=complete;this.researchComplete=researchComplete;}
        public void Acknowledge(){if(!Finished)IntroSeen=true;}
        public void RecordVictory()=>DefenseWon=true;
        public int CompletedMask
        {
            get
            {
                if(Finished)return 0;
                if(Current.ResearchGoals.Length>0)
                {
                    int researchMask=0;
                    for(int i=0;i<Current.ResearchGoals.Length;i++)if(researchComplete?.Invoke(Current.ResearchGoals[i])==true)researchMask|=1<<i;
                    return researchMask;
                }
                if(Current.Buildings.Length==0)return DefenseWon?1:0;
                int mask=0;for(int i=0;i<Current.Buildings.Length;i++)if(complete(Current.Buildings[i]))mask|=1<<i;
                return mask;
            }
        }
        public bool Tick()
        {
            if(Finished||!IntroSeen||CompletedMask!=(1<<Current.Tasks.Length)-1)return false;
            // Quest grants, like refunds, may temporarily exceed storage capacity.
            // All of the reward is credited atomically or none is; never lose it.
            if(!stock.CreditRefund(Current.Reward))return false;
            CurrentIndex++;IntroSeen=false;stock.Notify();return true;
        }
        public void Capture(SettlementSnapshot s){s.questSchema=Schema;s.questIndex=CurrentIndex;s.questIntroSeen=IntroSeen;s.questDefenseWon=DefenseWon;}
        public void Restore(SettlementSnapshot s)
        {
            // Old peaceful saves may already have repelled a raid, but have never
            // received quest rewards. Start their quest chain from the beginning.
            bool hasQuestData=s.questSchema==1||s.questSchema==Schema;
            CurrentIndex=hasQuestData?s.questIndex:0;
            IntroSeen=hasQuestData&&s.questIntroSeen;
            DefenseWon=hasQuestData?s.questDefenseWon:s.wave>0;
        }
        public static bool ValidSnapshot(SettlementSnapshot s)
        {
            if(s.questSchema==0)return true;
            if(s.questSchema!=1&&s.questSchema!=Schema)return false;
            int limit=s.questSchema==1?StarterQuestCount:Definitions.Length;
            return s.questIndex>=0&&s.questIndex<=limit&&(!s.questIntroSeen||s.questIndex<limit)&&
                (s.questIndex<StarterQuestCount||s.questDefenseWon);
        }
    }
}

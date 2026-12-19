using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class QuestStageTools
    {
        [MenuItem("Tools/City Builder/Quests/Test research progression")]
        static void TestResearchProgression()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            int Bit(Technology t)=>1<<((int)t-1);
            Check(ResearchService.OrdinaryTotal==22&&ResearchService.CountOrdinaryMask(-1)==22,"ordinary count excludes specialization and unknown bits");
            for(int mask=0;mask<256;mask++)
            {
                int m=mask;bool Has(Technology t){int i=(int)t;return i<=4?(m&(1<<(i-1)))!=0:ResearchService.IsSpecialization(t)&&(m&(1<<(i-19)))!=0;}
                Check(ResearchService.HallRequirementMet(2,Has),"level 2 always reachable");
                Check(ResearchService.HallRequirementMet(3,Has)==((m&1)!=0),"level 3 literacy");
                Check(ResearchService.HallRequirementMet(4,Has)==((m&14)!=0),"level 4 any branch");
                Check(ResearchService.HallRequirementMet(5,Has)==((m&240)!=0),"level 5 any specialization");
                int savedMask=m&15;int expected=0;
                for(int i=0;i<4;i++){if((m&(1<<i))!=0)expected++;if((m&(16<<i))!=0)savedMask|=Bit((Technology)(23+i));}
                Check(ResearchService.CountOrdinaryMask(savedMask)==expected,"specializations do not count as ordinary technologies");
            }
            var old=new SettlementSnapshot{questSchema=1,questIndex=4,questDefenseWon=true};
            var goals=new HashSet<ResearchQuestGoal>();var stock=new ResourceStock();
            var quest=new QuestProgress(stock,_=>false,goals.Contains);quest.Restore(old);
            Check(QuestProgress.ValidSnapshot(old)&&quest.CurrentIndex==4&&!quest.Finished&&!quest.IntroSeen&&quest.DefenseWon,"old completed chain opens first research quest");
            Check(!quest.Tick()&&stock.Get(ResourceStock.Gold)==0,"no duplicate starter rewards");
            int gold=0,griffins=0;
            for(int i=4;i<QuestProgress.Definitions.Length;i++)
            {
                var d=QuestProgress.Definitions[i];Check(quest.CurrentIndex==i&&!quest.IntroSeen,"sequential acceptance");
                quest.Acknowledge();foreach(var goal in d.ResearchGoals)goals.Add(goal);
                var missing=d.ResearchGoals[d.ResearchGoals.Length-1];goals.Remove(missing);
                Check(!quest.Tick()&&stock.Get(ResourceStock.Gold)==gold,"partial research goal cannot pay");
                goals.Add(missing);Check(quest.Tick(),"all objectives pay");
                gold+=d.Reward[ResourceStock.Gold];griffins+=d.Reward[ResourceStock.Griffin];
                Check(stock.Get(ResourceStock.Gold)==gold&&stock.Get(ResourceStock.Griffin)==griffins,"exact reward");
                var save=new SettlementSnapshot();quest.Capture(save);var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(save));
                Check(QuestProgress.ValidSnapshot(copy)&&copy.questSchema==QuestProgress.Schema&&copy.questIndex==i+1,"schema 2 round trip");
                quest=new QuestProgress(stock,_=>false,goals.Contains);quest.Restore(copy);
                Check(!quest.Tick()&&stock.Get(ResourceStock.Gold)==gold,"restored reward cannot repeat");
            }
            Check(quest.Finished&&gold==2250&&griffins==11,"all four research rewards");
            Check(!QuestProgress.ValidSnapshot(new SettlementSnapshot{questSchema=2,questIndex=8,questIntroSeen=true,questDefenseWon=true}),"finished intro invalid");
            Check(!QuestProgress.ValidSnapshot(new SettlementSnapshot{questSchema=2,questIndex=4}),"research chain without starter victory invalid");
            Check(!QuestProgress.ValidSnapshot(new SettlementSnapshot{questSchema=1,questIndex=5,questDefenseWon=true}),"schema 1 cannot claim new rewards");
            Check(!QuestProgress.ValidSnapshot(new SettlementSnapshot{questSchema=2,questIndex=9,questDefenseWon=true}),"invalid new index");
            Debug.Log($"Research progression: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Quests/Test starter quests")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var built=new HashSet<string>();var stock=new ResourceStock();var q=new QuestProgress(stock,built.Contains);
            Check(q.CurrentIndex==0&&!q.IntroSeen&&q.CompletedMask==0,"new game starts at first intro");
            q.Acknowledge();built.Add("worker_hut");Check(q.CompletedMask==1&&!q.Tick(),"only completed building checked");
            foreach(var id in QuestProgress.Definitions[0].Buildings)built.Add(id);
            built.Remove("house");Check(!q.Tick()&&stock.Get(ResourceStock.Griffin)==0,"demolition reopens unfinished objective");built.Add("house");
            Check(q.Tick()&&q.CurrentIndex==1&&!q.IntroSeen&&stock.Get(ResourceStock.Griffin)==3&&stock.Get(ResourceStock.Gold)==100,"first exact reward");
            foreach(var id in QuestProgress.Definitions[1].Buildings)built.Add(id);
            Check(!q.Tick(),"new intro must be acknowledged");q.Acknowledge();Check(q.Tick()&&stock.Get(ResourceStock.Griffin)==6&&stock.Get(ResourceStock.Gold)==200,"second exact reward");
            q.RecordVictory();q.Acknowledge();foreach(var id in QuestProgress.Definitions[2].Buildings)built.Add(id);
            // Deliberately fill a test stock and ensure the quest grant cannot vanish.
            typeof(ResourceStock).GetProperty("Capacity").SetValue(stock,0);
            Check(q.Tick()&&q.CurrentIndex==3&&stock.Get(ResourceStock.Wood)==100&&stock.Get(ResourceStock.Stone)==100,"third reward even when storage is full");
            var saved=new SettlementSnapshot();q.Capture(saved);var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(saved));
            var restored=new QuestProgress(stock,built.Contains);restored.Restore(copy);
            Check(QuestProgress.ValidSnapshot(copy)&&restored.CurrentIndex==3&&restored.DefenseWon&&!restored.IntroSeen,"quest progress and early victory survive JSON");
            restored.Acknowledge();Check(restored.Tick()&&restored.CurrentIndex==QuestProgress.StarterQuestCount&&!restored.Finished&&stock.Get(ResourceStock.Griffin)==11,"fourth exact reward after early victory");
            restored.Capture(saved);var final=new QuestProgress(stock,built.Contains);final.Restore(JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(saved)));
            Check(final.CurrentIndex==QuestProgress.StarterQuestCount&&!final.Tick()&&stock.Get(ResourceStock.Griffin)==11,"starter rewards cannot pay again");
            var legacy=new QuestProgress(new ResourceStock(),built.Contains);legacy.Restore(new SettlementSnapshot{wave=1});Check(legacy.CurrentIndex==0&&legacy.DefenseWon&&!legacy.IntroSeen,"legacy peaceful save migration");
            var noVictory=new QuestProgress(new ResourceStock(),built.Contains);noVictory.Restore(new SettlementSnapshot{questSchema=1,questIndex=3,questIntroSeen=true});Check(!noVictory.Tick(),"no victory, no reward");
            Check(!QuestProgress.ValidSnapshot(new SettlementSnapshot{questSchema=1,questIndex=5}),"invalid progress rejected");
            Debug.Log($"Starter quest checks: {pass} passed, {fail} failed.");
        }
    }
}

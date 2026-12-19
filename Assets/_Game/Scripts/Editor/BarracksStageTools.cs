using System;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class BarracksStageTools
    {
        [MenuItem("Tools/City Builder/Army/Grant 10 test griffins (Play Mode)")]
        public static void Grant()
        {
            if(!EditorApplication.isPlaying){Debug.LogWarning("Start Play Mode first.");return;}
            var grid=UnityEngine.Object.FindFirstObjectByType<WorldGrid>();
            if(!grid||!grid.Ready||grid.Economy.GameOver){Debug.LogWarning("Active settlement required.");return;}
            Debug.Log(grid.Stock.Credit(ResourceStock.Griffin,10)?"Added 10 test griffins.":"Unable to grant griffins.");
        }
        [MenuItem("Tools/City Builder/Army/Test barracks and recruitment")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string name){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+name);}}
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Barracks.asset");
            var resource=AssetDatabase.LoadAssetAtPath<ResourceDefinition>("Assets/_Game/Data/Resources/RD_griffin.asset");
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            Check(def&&BuildingCatalog.IsValid(def)&&def.footprint==new Vector2Int(3,3)&&def.barracksCapacity==30&&def.workerSlots==0,"barracks definition");
            Check(def&&def.TryGetCosts(out var costs)&&costs.Count==3&&costs[ResourceStock.Gold]==50&&costs[ResourceStock.Wood]==25&&costs[ResourceStock.Stone]==25,"building cost");
            Check(def&&Mathf.Approximately(def.constructionSeconds,25),"barracks construction duration");
            Check(resource&&resource.id==ResourceStock.Griffin,"griffin definition");
            bool found=false;if(catalog)foreach(var d in catalog.Definitions)if(d==def&&def)found=true;Check(found,"catalog entry");
            var stock=new ResourceStock();stock.Credit(ResourceStock.Griffin,3);Check(stock.Used==0,"griffin does not occupy material storage");
            var roster=new BarracksRoster(30);
            var game=roster.Recruitment;
            Check(game.Begin(roster,stock,WarriorKind.Knight,n=>0)&&roster.Count==0&&stock.Get(ResourceStock.Griffin)==2,"one cost, no premature reward");
            Check(!game.Begin(roster,stock,WarriorKind.Archer,n=>0)&&stock.Get(ResourceStock.Griffin)==2,"no second payment during active game");
            Check(game.Reroll(2,n=>99)&&!game.Reroll(3,n=>0)&&game.Line[0]==RecruitmentSymbol.Warrior&&game.Line[1]==RecruitmentSymbol.Warrior&&game.Line[2]==RecruitmentSymbol.Griffin&&game.Line[3]==RecruitmentSymbol.Warrior&&game.Line[4]==RecruitmentSymbol.Warrior&&stock.Get(ResourceStock.Griffin)==2,"one free reel only");
            Check(game.Accept(roster,stock,out int accepted,out int overflow)&&accepted==3&&overflow==0&&roster.CountOf(WarriorKind.Knight)==3&&!game.Accept(roster,stock,out _,out _),"selected class, reward once");
            Check(game.Begin(roster,stock,WarriorKind.Archer,n=>99)&&game.Accept(roster,stock,out _,out _)&&stock.Get(ResourceStock.Griffin)==4,"five griffins award three after cost");
            var prize=RecruitmentGame.Evaluate(new[]{RecruitmentSymbol.Wood,RecruitmentSymbol.Food,RecruitmentSymbol.Wood,RecruitmentSymbol.Food,RecruitmentSymbol.Stone});
            Check(prize.Resources[ResourceStock.Wood]==5&&prize.Resources[ResourceStock.Food]==5&&prize.Warriors==0,"multiple resource matches");
            for(int k=0;k<BarracksRoster.KindCount;k++){int sum=0;for(int i=0;i<RecruitmentGame.SymbolCount;i++)sum+=RecruitmentGame.Chance((WarriorKind)k,(RecruitmentSymbol)i);Check(sum==100,"weights total 100");}
            int[] expectedChance={38,34,30,22,24};
            for(int k=0;k<expectedChance.Length;k++)
            {
                int hits=0;for(int roll=0;roll<100;roll++){int ticket=roll;if(RecruitmentGame.Draw((WarriorKind)k,n=>ticket)==RecruitmentSymbol.Warrior)hits++;}
                Check(hits==expectedChance[k],"exact new warrior chance: "+k);
            }
            var nextRoster=new BarracksRoster(30);var nextStock=new ResourceStock();nextStock.Credit(ResourceStock.Griffin,2);var nextGame=nextRoster.Recruitment;
            Check(nextGame.Begin(nextRoster,nextStock,WarriorKind.Swordsman,n=>0),"start round for continuation");
            Check(nextGame.Continue(nextRoster,nextStock,WarriorKind.Swordsman,n=>0,out bool settled,out int won,out int reserved)&&settled&&won==5&&reserved==0&&nextRoster.Count==5&&nextStock.Get(ResourceStock.Griffin)==0,"next spin grants previous result and charges once");
            Check(!nextGame.Continue(nextRoster,nextStock,WarriorKind.Swordsman,n=>0,out settled,out won,out reserved)&&settled&&won==5&&nextRoster.Count==10&&!nextGame.Active,"last round payout without currency");
            Check(!nextGame.Continue(nextRoster,nextStock,WarriorKind.Swordsman,n=>0,out settled,out won,out reserved)&&!settled&&nextRoster.Count==10,"no duplicate payout");
            var fullRoster=new BarracksRoster(2);var fullStock=new ResourceStock();fullStock.Credit(ResourceStock.Griffin,2);var fullGame=fullRoster.Recruitment;
            Check(fullGame.Begin(fullRoster,fullStock,WarriorKind.Archer,n=>0)&&!fullGame.Continue(fullRoster,fullStock,WarriorKind.Archer,n=>0,out settled,out won,out reserved)&&settled&&won==2&&reserved==3&&fullStock.Get(ResourceStock.Griffin)==1&&!fullGame.Active,"full roster settles and preserves reserve without charging");
            // Returning to the chooser uses Accept without another Begin. The
            // resulting class is the paid round's class, not the next selection.
            var switchRoster=new BarracksRoster(30);var switchStock=new ResourceStock();switchStock.Credit(ResourceStock.Griffin,2);var switchGame=switchRoster.Recruitment;
            Check(switchGame.Begin(switchRoster,switchStock,WarriorKind.Archer,n=>0)&&switchGame.Reroll(0,n=>99),"prepare paid round with free reroll before leaving");
            Check(switchGame.Accept(switchRoster,switchStock,out int switchAccepted,out int switchOverflow)&&switchAccepted==3&&switchOverflow==0&&switchRoster.CountOf(WarriorKind.Archer)==3&&!switchGame.Active&&switchStock.Get(ResourceStock.Griffin)==1,"chooser settles rerolled result without another payment");
            Check(!switchGame.Accept(switchRoster,switchStock,out _,out _)&&switchRoster.Count==3,"repeated exit cannot duplicate reward");
            Check(switchGame.Begin(switchRoster,switchStock,WarriorKind.Crossbowman,n=>0)&&switchGame.Kind==WarriorKind.Crossbowman&&switchStock.Get(ResourceStock.Griffin)==0,"select another class and pay only on new spin");
            Check(switchGame.Accept(switchRoster,switchStock,out _,out _)&&switchRoster.CountOf(WarriorKind.Crossbowman)==5&&switchRoster.CountOf(WarriorKind.Archer)==3&&!switchGame.Active,"exit settles last paid round with no griffins left");
            var exitRoster=new BarracksRoster(2);var exitStock=new ResourceStock();exitStock.Credit(ResourceStock.Griffin,1);
            Check(exitRoster.Recruitment.Begin(exitRoster,exitStock,WarriorKind.Knight,n=>0)&&exitRoster.Recruitment.Accept(exitRoster,exitStock,out _,out _)&&exitRoster.Count==2&&exitRoster.Recruitment.PendingCards(WarriorKind.Knight)==3&&!exitRoster.Recruitment.Active,"exit settles full barracks and preserves excess cards");
            var exitSaved=new SaveBuilding();var exitFlags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            typeof(BarracksRoster).GetMethod("Capture",exitFlags).Invoke(exitRoster,new object[]{exitSaved});
            var exitLoaded=new BarracksRoster(2);typeof(BarracksRoster).GetMethod("Restore",exitFlags).Invoke(exitLoaded,new object[]{exitSaved});
            Check(!exitLoaded.Recruitment.Active&&exitLoaded.CountOf(WarriorKind.Knight)==2&&exitLoaded.Recruitment.PendingCards(WarriorKind.Knight)==3&&!exitLoaded.Recruitment.Accept(exitLoaded,exitStock,out _,out _),"settled exit persists without replaying reward after load");
            var small=new BarracksRoster(2);var limited=new ResourceStock();limited.Credit(ResourceStock.Griffin,2);
            Check(small.Recruitment.Begin(small,limited,WarriorKind.Spearman,n=>0)&&small.Recruitment.Accept(small,limited,out accepted,out overflow)&&accepted==2&&overflow==3,"capacity holds cards in reserve");
            Check(!small.Recruitment.Begin(small,limited,WarriorKind.Spearman,n=>0)&&limited.Get(ResourceStock.Griffin)==1,"full roster no charge");
            var store=new ResourceStock();store.Credit(ResourceStock.Griffin,1);var reserve=new BarracksRoster(30);var pending=reserve.Recruitment;
            typeof(ResourceStock).GetProperty(nameof(ResourceStock.Capacity)).SetValue(store,2);Check(pending.Begin(reserve,store,WarriorKind.Swordsman,n=>50)&&pending.Accept(reserve,store,out _,out _)&&store.Get(ResourceStock.Wood)==2&&pending.PendingResources[ResourceStock.Wood]==48,"overflow resources retained");
            typeof(ResourceStock).GetProperty(nameof(ResourceStock.Capacity)).SetValue(store,100);Check(pending.Collect(store)==48&&store.Get(ResourceStock.Wood)==50&&pending.PendingResources.Count==0,"collect retained prize");
            var empty=RecruitmentGame.Evaluate(new[]{RecruitmentSymbol.Warrior,RecruitmentSymbol.Powder,RecruitmentSymbol.Wood,RecruitmentSymbol.Stone,RecruitmentSymbol.Food});
            Check(empty.Warriors==0&&empty.Resources.Count==0,"all different means no payout");
            var independent=new BarracksRoster(30);Check(independent.Count==0&&!independent.Recruitment.Begin(independent,new ResourceStock(),WarriorKind.Archer,n=>0),"independent barracks and no currency no game");
            // Cards are the actual soldiers. A merge consumes only an eligible second entry.
            Check(small.Recruitment.PendingCards(WarriorKind.Spearman)==3,"overflow cards retained");
            var first=small.Units[0];var donor=small.Units[1];
            Check(first.Level==1&&first.Experience==0&&Mathf.Approximately(first.MaxHealth,100)&&Mathf.Approximately(first.Damage,8),"new card baseline");
            Check(!small.CanMerge(first,first),"cannot merge same object");
            Check(small.Reserve(WarriorKind.Spearman)&&!small.Merge(first,donor,roll:maximum=>0)&&small.Count==2,"assigned card protected");
            small.Release(WarriorKind.Spearman);
            var gain=typeof(BarracksRoster.Warrior).GetMethod("AddExperience",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            gain.Invoke(first,new object[]{25});gain.Invoke(donor,new object[]{50});
            Check(first.Experience==25&&Mathf.Approximately(first.MaxHealth,105)&&Mathf.Approximately(first.Damage,8.4f),"experience affects stats");
            Check(small.Merge(first,donor,roll:maximum=>0)&&small.Count==1&&first.Level==2&&first.Experience==75&&Mathf.Approximately(first.MaxHealth,140)&&Mathf.Approximately(first.Damage,11.2f),"merge upgrades and combines experience");
            Check(!small.Merge(first,donor,roll:maximum=>0),"consumed card cannot be reused");
            Check(small.Recruitment.CollectCards(small)==1&&small.Count==2&&small.Recruitment.PendingCardCount==2&&!small.CanMerge(first,small.Units[1]),"collect reserved card, reject different levels");
            var saved=new SaveBuilding();var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            typeof(BarracksRoster).GetMethod("Capture",flags).Invoke(small,new object[]{saved});
            var loaded=new BarracksRoster(2);typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(loaded,new object[]{saved});
            Check(loaded.Count==2&&loaded.Units[0].Level==2&&loaded.Units[0].Experience==75&&Mathf.Approximately(loaded.Units[0].MaxHealth,140)&&loaded.Recruitment.PendingCardCount==2,"round-trip card and reserve data");
            var legacy=new SaveBuilding();legacy.roster.Add(new SaveWarrior{kind=(int)WarriorKind.Knight,health=65});
            typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(loaded,new object[]{legacy});
            Check(loaded.Count==1&&loaded.Units[0].Level==1&&loaded.Units[0].Experience==0&&Mathf.Approximately(loaded.Units[0].Health,65)&&Mathf.Approximately(loaded.Units[0].Damage,12),"legacy warriors migrate without losing health");
            Check((int)WarriorKind.Knight==3&&(int)WarriorKind.Crossbowman==4&&BarracksRoster.KindCount==5,"stable serialized class IDs");
            Check(RecruitmentGame.Chance(WarriorKind.Knight,RecruitmentSymbol.Warrior)==22&&RecruitmentGame.Chance(WarriorKind.Crossbowman,RecruitmentSymbol.Warrior)==24&&RecruitmentGame.Chance(WarriorKind.Spearman,RecruitmentSymbol.Warrior)>24,"crossbow rarity between spearman and knight");
            Check(WarriorCombat.Ranged(WarriorKind.Archer)&&WarriorCombat.Ranged(WarriorKind.Crossbowman)&&!WarriorCombat.Ranged(WarriorKind.Swordsman)&&!WarriorCombat.Ranged(WarriorKind.Spearman)&&!WarriorCombat.Ranged(WarriorKind.Knight),"separate ranged and melee profiles");
            Check(WarriorCombat.Range(WarriorKind.Archer)==6&&WarriorCombat.Range(WarriorKind.Crossbowman)==5&&WarriorCombat.Interval(WarriorKind.Crossbowman)>WarriorCombat.Interval(WarriorKind.Archer)&&WarriorCombat.BaseDamage(WarriorKind.Crossbowman)>WarriorCombat.BaseDamage(WarriorKind.Archer),"crossbow slower and stronger");
            Check(!WarriorCombat.InRange(WarriorKind.Swordsman,2)&&WarriorCombat.InRange(WarriorKind.Spearman,Mathf.Sqrt(2))&&WarriorCombat.InRange(WarriorKind.Archer,6)&&!WarriorCombat.InRange(WarriorKind.Crossbowman,6),"attack distances");
            var crossbows=new BarracksRoster(2);var currency=new ResourceStock();currency.Credit(ResourceStock.Griffin,1);
            Check(crossbows.Recruitment.Begin(crossbows,currency,WarriorKind.Crossbowman,n=>0)&&crossbows.Recruitment.Accept(crossbows,currency,out accepted,out overflow)&&accepted==2&&overflow==3,"crossbow slot and overflow");
            Check(crossbows.CountOf(WarriorKind.Crossbowman)==2&&crossbows.Merge(crossbows.Units[0],crossbows.Units[1],roll:maximum=>0)&&crossbows.Units[0].Level==2&&Mathf.Approximately(crossbows.Units[0].Damage,20),"crossbow merge and real damage");
            var crossbowSave=new SaveBuilding();typeof(BarracksRoster).GetMethod("Capture",flags).Invoke(crossbows,new object[]{crossbowSave});
            typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(loaded,new object[]{crossbowSave});
            Check(loaded.Count==1&&loaded.Units[0].Kind==WarriorKind.Crossbowman&&loaded.Units[0].Level==2&&loaded.Recruitment.PendingCards(WarriorKind.Crossbowman)==3,"crossbow save round trip");
            legacy.pendingCards=new[]{1,2,3,4};typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(loaded,new object[]{legacy});
            Check(loaded.Recruitment.PendingCardCount==10&&loaded.Recruitment.PendingCards(WarriorKind.Knight)==4&&loaded.Recruitment.PendingCards(WarriorKind.Crossbowman)==0,"legacy four-class reserve migration");
            Debug.Log($"Barracks and recruitment: {passed} passed, {failed} failed.");
        }
    }
}

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class HappinessStageTools
    {
        [MenuItem("Tools/City Builder/Settlement/Test happiness, rations and upkeep")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var stock=new ResourceStock();stock.Credit(ResourceStock.Food,5);
            Check(stock.ConsumeFood(.25m)==.25m&&stock.GetExact(ResourceStock.Food)==4.75m&&stock.Get(ResourceStock.Food)==4,"fractional food / integer HUD");
            Check(stock.ConsumeFood(1.5m)==1.5m&&stock.GetExact(ResourceStock.Food)==3.25m,"fractional food preserved");
            Check(stock.ConsumeFood(8m)==3.25m&&stock.GetExact(ResourceStock.Food)==0,"no negative food");
            stock.ChargeUpkeep(500);Check(stock.Get(ResourceStock.Gold)==-500&&!SettlementEconomy.Bankrupt(-500),"debt at threshold allowed");
            stock.ChargeUpkeep(1);Check(SettlementEconomy.Bankrupt(stock.Get(ResourceStock.Gold)),"debt below threshold loses");
            Check(!stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Gold,1}}),"paid purchase cannot use debt");
            Check(TaxPolicy.Collect(stock,TaxLevel.Low,10)==10&&stock.Get(ResourceStock.Gold)==-491,"taxes repay debt without overflow");
            Check(stock.Credit(ResourceStock.Wood,1)&&stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Wood,1}}),"material-only payments allowed in debt");
            int[] ration={-20,-10,0,10,25}, tax={5,-5,-10,-20,-30};decimal[] portions={.25m,.5m,1m,1.5m,2m};
            for(int i=0;i<5;i++)Check(RationPolicy.Happiness((RationLevel)i)==ration[i]&&TaxPolicy.Happiness((TaxLevel)i)==tax[i]&&RationPolicy.Demand((RationLevel)i,3)==portions[i]*3,"policy level "+i);
            foreach(var level in new[]{RationLevel.Increased,RationLevel.Double})
            {
                decimal demand=RationPolicy.Demand(level,4);
                // Exercise the same serving path used by SettlementEconomy.Tick.
                foreach(int available in new[]{0,2,4,5,(int)demand-1,(int)demand,(int)demand+1})
                {
                    var supplies=new ResourceStock();supplies.Credit(ResourceStock.Food,available);
                    var served=RationPolicy.Serve(supplies,level,4,out var effectiveDemand,out var shortage);
                    bool full=available>=demand;
                    decimal expectedDemand=full?demand:4m;
                    decimal expectedShortage=System.Math.Max(0m,expectedDemand-available);
                    Check(served==(full?level:RationLevel.Normal)&&effectiveDemand==expectedDemand&&shortage==expectedShortage&&supplies.GetExact(ResourceStock.Food)==System.Math.Max(0m,available-expectedDemand),"actual meal / fallback "+level+" stock "+available);
                    Check(RationPolicy.EffectiveHappiness(level,served,effectiveDemand,shortage)==(full?RationPolicy.Happiness(level):0),"actual meal comfort "+level+" stock "+available);
                    Check(RationPolicy.HungerPenalty(effectiveDemand,shortage)==(available>=4?0:available==2?-20:-40),"actual hunger "+level+" stock "+available);
                }
                var meal=new ResourceStock();
                Check(RationPolicy.EffectiveHappiness(level,RationLevel.Normal,4m,0m)==0,"switching ration does not grant unearned comfort "+level);
                Check(RationPolicy.EffectiveHappiness(level,level,0m,0m)==0,"no meal yet / no residents "+level);
                Check(RationPolicy.EffectiveHappiness(level,level,demand,demand-meal.ConsumeFood(demand))==0,"empty food store "+level);
                meal.Credit(ResourceStock.Food,(int)demand-1);
                Check(RationPolicy.EffectiveHappiness(level,level,demand,demand-meal.ConsumeFood(demand))==0,"partial meal "+level);
                meal.Credit(ResourceStock.Food,(int)demand);
                Check(RationPolicy.EffectiveHappiness(level,level,demand,demand-meal.ConsumeFood(demand))==RationPolicy.Happiness(level)&&meal.GetExact(ResourceStock.Food)==0m,"full meal grants comfort even if it consumes last food "+level);
                Check(RationPolicy.EffectiveHappiness(level,level,demand,demand-meal.ConsumeFood(demand))==0,"bonus lost on next missed meal "+level);
            }
            var fractional=new ResourceStock();fractional.Credit(ResourceStock.Food,6);fractional.ConsumeFood(.25m);
            Check(RationPolicy.Serve(fractional,RationLevel.Increased,4,out var fractionalDemand,out var fractionalShortage)==RationLevel.Normal&&fractionalDemand==4m&&fractionalShortage==0m&&fractional.GetExact(ResourceStock.Food)==1.75m,"fractional stock falls back without wasting surplus");
            foreach(var level in new[]{RationLevel.VeryLow,RationLevel.Low,RationLevel.Normal})
            {
                var supplies=new ResourceStock();supplies.Credit(ResourceStock.Food,10);
                Check(RationPolicy.Serve(supplies,level,4,out var actual,out var shortage)==level&&actual==RationPolicy.Demand(level,4)&&shortage==0m,"nonpremium ration unchanged "+level);
            }
            Check(RationPolicy.EffectiveHappiness(RationLevel.Double,RationLevel.Increased,6m,0m)==0,"higher ration must actually be served");
            Check(RationPolicy.EffectiveHappiness(RationLevel.VeryLow,RationLevel.Normal,4m,4m)==-20&&RationPolicy.EffectiveHappiness(RationLevel.Low,RationLevel.Double,8m,0m)==-10&&RationPolicy.EffectiveHappiness(RationLevel.Normal,RationLevel.Double,8m,0m)==0,"nonpositive ration modifiers unchanged");
            for(int i=0;i<5;i++)Check(TaxPolicy.Happiness((TaxLevel)i,false)==5,"no treasury: no tax comfort regardless of selected level "+i);
            Check(SettlementEconomy.CalculateHappiness(50,0,TaxPolicy.Happiness(TaxLevel.Unbearable,false),0,0,0,0)==55,"starting comfort without treasury");
            Check(SettlementEconomy.CalculateHappiness(50,-20,-25,-6,5,1,0)==5,"additive satisfaction");
            Check(SettlementEconomy.CalculateHappiness(50,-20,-25,-10,0,0,-40)==0&&SettlementEconomy.CalculateHappiness(50,25,5,0,5,20,0)==100,"clamp to 0..100");
            Check(SettlementEconomy.ArrivalChance(19)==0&&System.Math.Abs(SettlementEconomy.ArrivalChance(20)-.30)<.00001&&System.Math.Abs(SettlementEconomy.ArrivalChance(50)-.75)<.00001&&SettlementEconomy.ArrivalChance(100)==1,"migration chance curve");
            var migrationRandom=new System.Random(184);
            Check(SettlementEconomy.RollArrivals(19,4,migrationRandom)==0&&SettlementEconomy.RollArrivals(100,0,migrationRandom)==0,"no arrivals below threshold / no housing");
            Check(SettlementEconomy.RollArrivals(100,4,migrationRandom)==4,"full happiness fills vacancies");
            int migrationTotal=0;bool migrationBounds=true;
            for(int i=0;i<2000;i++)
            {
                int arrivals=SettlementEconomy.RollArrivals(50,4,migrationRandom);
                migrationBounds &= arrivals>=1&&arrivals<=4;
                migrationTotal+=arrivals;
            }
            Check(migrationBounds&&migrationTotal/2000.0>2.8&&migrationTotal/2000.0<3.2,"50% happiness: at least one, around three arrivals per four vacancies");
            var debuffs=new SettlementDebuffs();int notices=0;debuffs.Added+=kind=>{if(kind==SettlementDebuffKind.ResidentDeath)notices++;};
            debuffs.ResidentDied(10);
            var first=debuffs.GetSummary(SettlementDebuffKind.ResidentDeath,10);
            Check(first.Count==1&&first.Penalty==-10&&first.FirstRemaining==5&&notices==1,"death debuff immediately active / notification");
            debuffs.CompleteCycle(11);debuffs.ResidentDied(11);
            var overlap=debuffs.GetSummary(SettlementDebuffKind.ResidentDeath,11);
            Check(overlap.Count==2&&overlap.Penalty==-20&&overlap.FirstRemaining==4&&overlap.LastRemaining==5&&notices==2,"independent stacked deaths");
            Check(SettlementEconomy.CalculateHappiness(50,0,0,0,0,0,0,debuffs.HappinessPenalty)==30,"temporary penalty before happiness clamp");
            debuffs.CompleteCycle(14);Check(debuffs.HappinessPenalty==-20,"penalty remains before fifth tick");
            debuffs.CompleteCycle(15);Check(debuffs.HappinessPenalty==-10&&debuffs.GetSummary(SettlementDebuffKind.ResidentDeath,15).LastRemaining==1,"first expires after five ticks");
            debuffs.CompleteCycle(16);Check(debuffs.HappinessPenalty==0&&debuffs.GetSummary(SettlementDebuffKind.ResidentDeath,16).Count==0,"all effects expire");
            BuildingDefinition Load(string n)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+n+".asset");
            foreach(var n in new[]{"Treasury","Warehouse","Clinic"}){var b=Load(n);Check(b&&b.upkeepGold==(n=="Clinic"?10:5),n+" upkeep");}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            foreach(var n in new[]{"Bench","Flowerbed","Statue"})
            {
                var b=Load(n);bool found=false;if(catalog)foreach(var d in catalog.Definitions)if(d==b)found=true;
                Check(BuildingCatalog.IsValid(b)&&found&&b.category==BuildingCategory.Decoration&&b.footprint==Vector2Int.one&&b.upkeepGold==1&&b.happinessBonus==(n=="Statue"?3:1),n+" asset / catalogue");
                if(b&&b.TryGetCosts(out var c))Check(c[ResourceStock.Gold]==(n=="Bench"?300:n=="Flowerbed"?400:1000)&&c[n=="Bench"?ResourceStock.Wood:ResourceStock.Stone]==(n=="Bench"?15:n=="Flowerbed"?30:50),n+" price");
            }
            var world=Object.FindFirstObjectByType<WorldGrid>();
            if(EditorApplication.isPlaying&&world&&world.Ready){Check(Mathf.Approximately(world.illnessChancePerMinute,.01f),"1% illness per tick");Check(Mathf.Approximately(world.treatmentSeconds,2f*SettlementEconomy.CycleSeconds),"treatment takes two ticks");Check(world.Economy.TaxComfort==(world.Economy.HasTreasury?TaxPolicy.Happiness(world.Economy.Taxes):5),"live effective tax comfort");Check(world.Economy.Happiness>=0&&world.Economy.Happiness<=100&&world.Economy.Residents<=world.Economy.HousingCapacity,"live bounds");}
            Debug.Log($"Happiness tests: {pass} passed, {fail} failed. UI and migration require Play Mode.");
        }
    }
}

using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class ResearchTools
    {
        [MenuItem("Tools/City Builder/Economy/Test settlement specialization")]
        public static void TestSpecialization()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            bool Near(float a,float b)=>Mathf.Abs(a-b)<.0001f;
            var service=new ResearchService(null);
            var restore=typeof(ResearchService).GetMethod("Restore",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            int all=(1<<22)-1;
            for(int flags=0;flags<16;flags++)
            {
                var save=new SettlementSnapshot{researchCompleted=all|(flags<<22)};
                bool valid=(flags&(flags-1))==0;
                Check(ResearchService.ValidSnapshot(save)==valid,"exclusive completed "+flags);
                if(!valid)continue;
                restore.Invoke(service,new object[]{save});
                Check(Near(service.ConstructionSpeed,1.25f*(flags==1?1.1f:1f))&&Near(service.HarvestSpeed,1.25f*(flags==1?1.1f:1f)),"industry");
                Check(service.TradeDiscount==(flags==2?15:10),"trade");
                Check(Near(service.WarriorDamageMultiplier,1.05f*(flags==4?1.1f:1f))&&Near(service.MilitaryRecoverySpeed,1.25f*(flags==4?1.1f:1f)),"military");
                Check(service.WaterOutputBonus==(flags==8?8:4)&&service.LeisureCapacityBonus==(flags==8?6:4),"welfare");
                Check(ResearchService.ValidSnapshot(JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(save))),"JSON roundtrip");
                for(int id=23;id<=26;id++)
                {
                    var active=new SettlementSnapshot{researchCompleted=save.researchCompleted,researchActive=id,researchProgress=30};
                    Check(ResearchService.ValidSnapshot(active)==(flags==0),"active exclusivity");
                    if(flags!=0)Check(service.Block((Technology)id)!=null,"runtime block");
                }
            }
            foreach(var d in ResearchService.Tree)if(ResearchService.IsSpecialization(d.Id))
            {
                int bit=1<<((int)d.Id-1),requires=1<<((int)d.Requires-1);
                Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=(all&~requires)|bit}),"prerequisite "+d.Id);
                Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=bit}),"standalone forbidden "+d.Id);
            }
            restore.Invoke(service,new object[]{new SettlementSnapshot()});
            Check(service.Specialization==Technology.None&&service.TradeDiscount==0&&service.ConstructionSpeed==1&&service.WaterOutputBonus==0,"legacy defaults");
            for(int buy=2;buy<=200;buy++)for(int sell=1;sell<buy;sell++)for(int count=1;count<=10;count++)
            {
                int total=ResearchService.TradeTotalWithDiscount(buy,sell,count,true,15);
                Check(total<=ResearchService.TradeTotal(buy,sell,count,true,true)&&total>sell*count&&total*100>=buy*count*85,"trade bounds");
                Check(ResearchService.TradeTotalWithDiscount(buy,sell,count,false,15)==sell*count,"sale unchanged");
            }
            Debug.Log($"Settlement specialization: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Economy/Test social technologies")]
        public static void TestSocial()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            bool Near(float a,float b)=>Mathf.Abs(a-b)<.0001f;
            var research=new ResearchService(null);
            var restore=typeof(ResearchService).GetMethod("Restore",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var well=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Well.asset");
            var tavern=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Tavern.asset");
            var academy=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Academy.asset");
            Check(well&&well.footprint==Vector2Int.one&&well.workerSlots==1&&tavern&&tavern.workerSlots==2&&academy&&academy.workerSlots==2,"existing definitions");
            if(!well||!tavern||!academy)return;
            foreach(int baseline in new[]{0,1,9,65535})for(int flags=0;flags<64;flags++)
            {
                bool water=(flags&1)!=0,medicine=(flags&2)!=0,heat=(flags&4)!=0,clothes=(flags&8)!=0,education=(flags&16)!=0,leisure=(flags&32)!=0;
                bool literacy=(baseline&1)!=0,hygiene=(baseline&8)!=0;
                bool expected=(!(water||medicine)||hygiene)&&(!(heat||education)||literacy)&&(!clothes||heat)&&(!leisure||education);
                var save=new SettlementSnapshot{researchCompleted=baseline|(flags<<16)};
                Check(ResearchService.ValidSnapshot(save)==expected,"social prerequisites "+baseline+"/"+flags);
                if(!expected)continue;
                restore.Invoke(research,new object[]{save});
                Check(research.WaterOutputBonus==(water?4:0)&&research.HeatCapacityBonus==(heat?2:0)&&research.LeisureCapacityBonus==(leisure?4:0),"capacity bonuses");
                Check(Near(research.CivilRecoverySpeed,medicine?1.25f:1f)&&Near(research.IllnessMultiplier,hygiene ? .8f : 1f),"civil treatment and prior hygiene");
                Check(research.ClothingFullComfort==(clothes?5:3)&&Near(TextileProduction.ClothingComfort(3,6,research.ClothingFullComfort),clothes?2.5f:1.5f),"weighted clothing comfort");
                for(int l=1;l<=5;l++)
                {
                    Check(WaterSupply.Output(well,l,0,research.WaterOutputBonus)==0&&WaterSupply.Output(well,l,1,research.WaterOutputBonus)==16+8*(l-1)+(water?4:0),"well output L"+l);
                    Check(LeisureService.Capacity(tavern,l,0,research.LeisureCapacityBonus)==0&&LeisureService.Capacity(tavern,l,2,research.LeisureCapacityBonus)==16+8*(l-1)+(leisure?8:0),"tavern capacity L"+l);
                    Check(research.PerWorker(academy,l)==l+2+(literacy?1:0)+(education?1:0),"academy output L"+l);
                    int capacity=l+3+(heat?2:0);
                    Check(HousingComfort.PeoplePerWood(l,research.HeatCapacityBonus)==capacity&&HousingComfort.Fuel(capacity+1,l,research.HeatCapacityBonus)==2,"heat capacity L"+l);
                    var warmed=new int[2];int used=HousingComfort.Allocate(new[]{capacity+1,capacity},new[]{l,l},2,0,warmed,research.HeatCapacityBonus);
                    Check(used==2&&warmed[0]==capacity&&warmed[1]==capacity,"fair heating allocation");
                }
                var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(save));
                Check(copy.researchCompleted==save.researchCompleted&&ResearchService.ValidSnapshot(copy),"save roundtrip");
            }
            Check(ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=9,researchActive=17,researchProgress=20}),"active social research");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=1,researchActive=17}),"water requires hygiene");
            Debug.Log($"Social research: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Army/Test military technologies")]
        public static void TestMilitary()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            bool Near(float a,float b)=>Mathf.Abs(a-b)<.0001f;
            int Bit(Technology t)=>1<<((int)t-1);
            var service=new ResearchService(null);
            var restore=typeof(ResearchService).GetMethod("Restore",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            int baseline=Bit(Technology.Literacy)|Bit(Technology.MilitaryTheory);
            for(int mask=0;mask<64;mask++)
            {
                int completed=baseline|(mask<<10);
                bool expected=(mask&2)==0||(mask&1)!=0;
                expected &= (mask&32)==0||(mask&16)!=0;
                var save=new SettlementSnapshot{researchCompleted=completed};
                Check(ResearchService.ValidSnapshot(save)==expected,"military dependency mask "+mask);
                if(!expected)continue;
                restore.Invoke(service,new object[]{save});
                Check(Near(service.DamageMultiplier(false),1.05f)&&Near(service.DamageMultiplier(true),1.05f*((mask&1)!=0?1.10f:1f)),"weapon research");
                foreach(WarriorKind kind in System.Enum.GetValues(typeof(WarriorKind)))
                {
                    Check(service.Armor(kind,false)==CombatRules.Armor(CombatRules.ClassOf(kind)),"no armor bonus without equipment");
                    Check(service.Armor(kind,true)==CombatRules.Armor(CombatRules.ClassOf(kind),true)+((mask&2)!=0?5:0),"armor research");
                    Check(Near(service.AttackInterval(kind),WarriorCombat.Interval(kind)/(WarriorCombat.Ranged(kind)&&(mask&4)!=0?1.2f:1f)),"ranged interval");
                    foreach(EnemyKind enemy in System.Enum.GetValues(typeof(EnemyKind)))
                    {
                        float damage=CombatRules.AgainstWarrior(100,enemy,kind,true,service.ExtraArmor(true));
                        float baseDamage=CombatRules.AgainstWarrior(100,enemy,kind,true);
                        Check(damage>0&&damage<=baseDamage+.0001f,"armor applied on incoming damage");
                    }
                }
                Check(Near(service.MilitaryRecoverySpeed,(mask&8)!=0?1.25f:1f),"medical recovery");
                foreach(DefenseKind defense in System.Enum.GetValues(typeof(DefenseKind)))
                    Check(Near(service.BuildingDamageMultiplier(defense),defense!=DefenseKind.None&&(mask&16)!=0 ? .85f : 1f),"fortification damage");
                foreach(TowerBranch branch in System.Enum.GetValues(typeof(TowerBranch)))
                    Check(Near(service.TowerDamageMultiplier(branch),(branch==TowerBranch.Ballista||branch==TowerBranch.Catapult)&&(mask&32)!=0?1.15f:1f),"siege defense");
                var copy=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(save));
                Check(copy.researchCompleted==completed&&ResearchService.ValidSnapshot(copy),"save roundtrip");
            }
            restore.Invoke(service,new object[]{new SettlementSnapshot()});
            Check(Near(service.DamageMultiplier(true),1)&&service.ExtraArmor(true)==0&&Near(service.AttackInterval(WarriorKind.Archer),1)&&Near(service.MilitaryRecoverySpeed,1)&&Near(service.BuildingDamageMultiplier(DefenseKind.Wall),1)&&Near(service.TowerDamageMultiplier(TowerBranch.Ballista),1),"legacy defaults");
            Debug.Log($"Military research: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Economy/Test economic technologies")]
        public static void TestEconomy()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            int Bit(Technology t)=>1<<((int)t-1);
            var ids=new System.Collections.Generic.HashSet<Technology>();
            foreach(var d in ResearchService.Tree)
            {
                Check(ids.Add(d.Id)&&(int)d.Id>0&&(int)d.Id<=31&&d.Cost>0&&d.HallLevel>=2&&d.HallLevel<=5,"unique valid tech "+d.Id);
                var parent=ResearchService.Find(d.Requires);
                Check(d.Requires==Technology.None||parent!=null&&parent.HallLevel<=d.HallLevel,"valid dependency "+d.Id);
            }
            int valid=0;
            for(int mask=0;mask<1024;mask++)
            {
                bool expected=true;
                foreach(var d in ResearchService.Tree)if((mask&Bit(d.Id))!=0&&d.Requires!=Technology.None&&(mask&Bit(d.Requires))==0)expected=false;
                bool actual=ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=mask});
                Check(actual==expected,"completed mask "+mask);if(actual)valid++;
            }
            Check(valid>16&&ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=15}),"old fully researched save");
            var all=new SettlementSnapshot{researchCompleted=1023};
            var restore=typeof(ResearchService).GetMethod("Restore",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var service=new ResearchService(null);
            Check(service.ConstructionSpeed==1&&service.HarvestSpeed==1&&service.BuilderCarry==5&&service.HarvestCarryBonus==0&&service.WorkshopBatchBonus==0,"unchanged defaults");
            restore.Invoke(service,new object[]{all});
            Check(service.ConstructionSpeed==1.25f&&service.HarvestSpeed==1.25f&&service.BuilderCarry==8&&service.HarvestCarryBonus==2&&service.WorkshopBatchBonus==1,"all research effects");
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            foreach(var d in catalog.Definitions)
            {
                if(!d)continue;
                if(d.workerRole==WorkerRole.Farmer)
                    for(int l=d.BaseLevel;l<=d.MaxLevel;l++)for(int staff=0;staff<=d.workerSlots;staff++)
                        Check(service.FarmYield(d,staff,l)==d.FoodForStaff(staff,l)+staff,"harvest bonus "+d.id);
                if(RefinedProduction.IsRole(d.workerRole))
                    for(int l=d.BaseLevel;l<=d.MaxLevel;l++)
                    {
                        int batches=d.workerSlots*(RefinedProduction.BatchesPerWorker(d,l)+1),cost=service.RefinedInput(RefinedProduction.InputCost(d.workerRole));
                        var stock=new ResourceStock();stock.Credit(RefinedProduction.Input(d.workerRole),batches*cost);
                        int done=RefinedProduction.ProduceForStaff(stock,d,l,d.workerSlots,1,1);
                        Check(done==batches&&stock.Get(RefinedProduction.Input(d.workerRole))==0&&stock.Get(RefinedProduction.Output(d.workerRole))==batches*RefinedProduction.BatchOutput,"workshop bonus "+d.id);
                    }
            }
            var supply=new ResourceStock();supply.Credit(ResourceStock.Wood,13);
            var ledger=new ConstructionMaterials(new System.Collections.Generic.Dictionary<string,int>{{ResourceStock.Wood,13}});
            Check(ledger.TryClaim(supply,out var id,out int amount,service.BuilderCarry)&&amount==8&&ledger.Deliver(id,amount),"first shipment 8");
            Check(ledger.TryClaim(supply,out id,out amount,service.BuilderCarry)&&amount==5&&ledger.Deliver(id,amount)&&ledger.Ready&&supply.Get(ResourceStock.Wood)==0,"remaining shipment 5, no overdelivery");
            for(int buy=2;buy<=200;buy++)for(int sell=1;sell<buy;sell++)for(int count=1;count<=10;count++)
            {
                int regular=buy*count,discount=ResearchService.TradeTotal(buy,sell,count,true,true);
                Check(discount<=regular&&discount>sell*count&&discount*10>=regular*9&&ResearchService.TradeTotal(buy,sell,count,false,true)==sell*count,"price and resale bounds");
            }
            Debug.Log($"Economic research: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Economy/Test academy and research")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var d=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Academy.asset");
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            bool found=false;if(catalog&&d)foreach(var entry in catalog.Definitions)if(entry==d)found=true;
            Check(found&&BuildingCatalog.IsValid(d)&&d.icon&&d.workerRole==WorkerRole.Scholar&&d.workerSlots==2&&d.MaxLevel==5&&d.InstanceLimit(5)==1,"academy definition, icon and limit");
            if(d)for(int l=1;l<=5;l++)Check(ResearchService.BasePerWorker(d,l)==l+2,"production level "+l);
            foreach(var tech in ResearchService.Tree)
                for(int progress=0;progress<=tech.Cost;progress++)
                    for(int bank=0;bank<=80;bank++)
                    {ResearchService.Invest(bank,progress,tech.Cost,out int left,out int invested);Check(left>=0&&invested<=tech.Cost&&left+invested==bank+progress&&(left==0||invested==tech.Cost),"research point conservation");}
            Check(ResearchService.ValidSnapshot(new SettlementSnapshot()),"legacy default");
            Check(ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=1,researchActive=2,researchProgress=22}),"valid active");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=2}),"missing prerequisite");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchActive=2}),"locked active");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchCompleted=1,researchActive=1}),"repeated research");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchActive=1,researchProgress=24}),"already finished progress");
            Check(!ResearchService.ValidSnapshot(new SettlementSnapshot{researchPoints=2001}),"bank cap");
            var s=JsonUtility.FromJson<SettlementSnapshot>(JsonUtility.ToJson(new SettlementSnapshot{researchCompleted=1,researchActive=3,researchProgress=18}));
            Check(ResearchService.ValidSnapshot(s)&&s.researchProgress==18&&s.researchActive==3,"JSON round trip");
            Debug.Log($"Academy and research: {pass} passed, {fail} failed.");
        }
    }
}

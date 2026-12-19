using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class BuildingUpgradeTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test town hall upgrades")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_TownHall.asset");
            if(!def||def.MaxLevel!=5||!def.ValidUpgrades()){Debug.LogError("Invalid town hall upgrades");return;}
            var expected=new int[,]{{350,120,120,24},{1500,240,240,36},{6000,350,450,64},{18000,600,800,168}};
            var go=new GameObject("UpgradeTest");var other=new GameObject("UpgradeRestoreTest");
            try
            {
                var b=go.AddComponent<PlacedBuilding>();var restored=other.AddComponent<PlacedBuilding>();
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var init=typeof(PlacedBuilding).GetMethod("Initialize",flags);
                var apply=typeof(PlacedBuilding).GetMethod("ApplyUpgrade",flags);
                var damage=typeof(PlacedBuilding).GetMethod("TakeDamage",flags);
                var begin=typeof(PlacedBuilding).GetMethod("BeginConstruction",flags);
                var capture=typeof(PlacedBuilding).GetMethod("Capture",flags);
                var restore=typeof(PlacedBuilding).GetMethod("Restore",flags);
                var args=new object[]{def,new Vector2Int(12,13),1};
                init.Invoke(b,args);init.Invoke(restored,args);
                begin.Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                Check(b.Level==1&&b.MaxHealth==1000,"base level and HP");
                damage.Invoke(b,new object[]{100f});
                for(int level=2;level<=5;level++)
                {
                    var u=b.NextUpgrade;int row=level-2;
                    Check(u!=null&&u.gold==expected[row,0]&&u.wood==expected[row,1]&&u.stone==expected[row,2]&&u.residents==expected[row,3],"exact requirements level "+level);
                    if(u==null)break;
                    var stock=new ResourceStock();stock.Credit(ResourceStock.Gold,u.gold);stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone-1);
                    Check(!u.RequirementsMet(stock,u.residents)&&!stock.TrySpend(u.Costs())&&stock.Get(ResourceStock.Gold)==u.gold,"missing stone does not charge level "+level);
                    stock.Credit(ResourceStock.Stone,1);
                    Check(!u.RequirementsMet(stock,u.residents-1)&&u.RequirementsMet(stock,u.residents),"population threshold level "+level);
                    Check(650+b.StorageCapacity>=u.wood+u.stone,"storage supports next upgrade "+level);
                    Check(stock.TrySpend(u.Costs())&&stock.Get(ResourceStock.Gold)==0&&stock.Get(ResourceStock.Wood)==0&&stock.Get(ResourceStock.Stone)==0,"exact debit level "+level);
                    apply.Invoke(b,null);
                    Check(b.Level==level&&Mathf.Approximately(b.MaxHealth-b.Health,100)&&b.Anchor==new Vector2Int(12,13)&&b.QuarterTurns==1,"upgrade preserves damage and location "+level);
                    Check(restored.Level==1&&def.BaseLevel==1,"definition and other instance unaffected");
                }
                Check(b.Level==5&&b.NextUpgrade==null&&b.MaxHealth==5000,"max level reached");
                var data=(SaveBuilding)capture.Invoke(b,new object[]{new SettlementSnapshot()});
                var copy=JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data));
                restore.Invoke(restored,new object[]{copy,1f,null});
                Check(restored.Level==5&&restored.Health==4900&&restored.StorageCapacity==3500,"JSON round trip level, health and storage");
                copy.level=0;copy.health=900;restore.Invoke(restored,new object[]{copy,1f,null});
                Check(restored.Level==1&&restored.Health==900&&restored.StorageCapacity==0,"legacy save defaults to base level");
                Check(!def.ValidLevel(6)&&!def.ValidLevel(-1),"invalid levels rejected");
            }
            finally {Object.DestroyImmediate(go);Object.DestroyImmediate(other);}
            Debug.Log($"Town hall upgrades: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test house upgrades and limits")]
        static void TestHouses()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var house=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_House.asset");
            var hall=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_TownHall.asset");
            if(!house||!hall||!BuildingCatalog.IsValid(house)||house.MaxLevel!=5){Debug.LogError("Invalid house definition");return;}
            var limits=new[]{4,6,8,10,12};var capacities=new[]{4,6,8,17,20};
            var costs=new int[,]{{20,10},{50,25},{150,60},{250,150}};
            var root=new GameObject("HouseLimitTest");root.SetActive(false);
            try
            {
                var grid=root.AddComponent<WorldGrid>();grid.townHall=hall;
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var list=(List<PlacedBuilding>)typeof(WorldGrid).GetField("placed",flags).GetValue(grid);
                var init=typeof(PlacedBuilding).GetMethod("Initialize",flags);
                var apply=typeof(PlacedBuilding).GetMethod("ApplyUpgrade",flags);
                var begin=typeof(PlacedBuilding).GetMethod("BeginConstruction",flags);
                var capture=typeof(PlacedBuilding).GetMethod("Capture",flags);
                var restore=typeof(PlacedBuilding).GetMethod("Restore",flags);
                PlacedBuilding New(BuildingDefinition def)
                {
                    var go=new GameObject(def.id);go.transform.SetParent(root.transform,false);
                    var b=go.AddComponent<PlacedBuilding>();init.Invoke(b,new object[]{def,new Vector2Int(12,13),1});return b;
                }
                var town=New(hall);list.Add(town);var b=New(house);var loaded=New(house);
                begin.Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                for(int level=1;level<=5;level++)
                {
                    Check(grid.TownHallLevel==level&&grid.BuildingLimit(house)==limits[level-1],"house limit level "+level);
                    Check(b.Level==level&&b.HousingCapacity==capacities[level-1],"housing capacity level "+level);
                    list.RemoveAll(x=>x!=town);
                    for(int i=0;i<limits[level-1];i++)
                    {
                        Check(grid.CanAddBuilding(house),"free slot "+i+" / level "+level);
                        list.Add(New(house)); // not complete: construction sites count too
                    }
                    Check(!grid.CanAddBuilding(house),"construction sites fill limit "+level);
                    list.RemoveAt(list.Count-1);Check(grid.CanAddBuilding(house),"removal frees slot "+level);
                    if(level==5)break;
                    var u=b.NextUpgrade;var h=hall.UpgradeFor(level+1);
                    Check(hall.residentCapacity+limits[level-1]*capacities[level-1]>=h.residents,"town hall population gate reachable "+(level+1));
                    Check(u!=null&&u.gold==0&&u.wood==costs[level-1,0]&&u.stone==costs[level-1,1]&&u.requiredTownHallLevel==level+1,"exact upgrade requirements "+(level+1));
                    if(u==null)break;
                    var stock=new ResourceStock();stock.Credit(ResourceStock.Gold,100);stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone-1);
                    Check(!u.RequirementsMet(stock,0,level+1)&&!stock.TrySpend(u.Costs()),"missing material blocks payment");
                    stock.Credit(ResourceStock.Stone,1);
                    Check(!u.RequirementsMet(stock,0,level)&&u.RequirementsMet(stock,0,level+1),"town hall requirement");
                    Check(stock.TrySpend(u.Costs())&&stock.Get(ResourceStock.Gold)==100&&stock.Get(ResourceStock.Wood)==0&&stock.Get(ResourceStock.Stone)==0,"no gold spent");
                    apply.Invoke(town,null);apply.Invoke(b,null);
                }
                Check(b.NextUpgrade==null&&b.HousingCapacity==20&&b.Anchor==new Vector2Int(12,13)&&loaded.HousingCapacity==4,"max level, independent instances");
                var data=(SaveBuilding)capture.Invoke(b,new object[]{new SettlementSnapshot()});
                restore.Invoke(loaded,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data)),1f,null});
                Check(loaded.Level==5&&loaded.HousingCapacity==20,"save restores house level and housing");
                data.level=0;restore.Invoke(loaded,new object[]{data,1f,null});Check(loaded.Level==1&&loaded.HousingCapacity==4,"legacy house save");
            }
            finally{Object.DestroyImmediate(root);}
            Debug.Log($"House upgrades and limits: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test timed upgrades and tower level 2")]
        static void TestTimed()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Watchtower.asset");
            if(!def||!BuildingCatalog.IsValid(def)||def.MaxLevel!=5){Debug.LogError("Invalid tower");return;}
            var u=def.UpgradeFor(2);
            Check(u.gold==50&&u.wood==30&&u.stone==25&&u.extraHealth==300&&u.extraArrows==1&&u.seconds==60&&u.model,"tower settings");
            var root=new GameObject("TimedUpgradeTest");var other=new GameObject("TimedUpgradeRestoreTest");
            try
            {
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var init=typeof(PlacedBuilding).GetMethod("Initialize",flags);
                var begin=typeof(PlacedBuilding).GetMethod("BeginConstruction",flags);
                var start=typeof(PlacedBuilding).GetMethod("BeginUpgrade",flags);
                var advance=typeof(PlacedBuilding).GetMethod("AdvanceUpgrade",flags);
                var capture=typeof(PlacedBuilding).GetMethod("Capture",flags);
                var restore=typeof(PlacedBuilding).GetMethod("Restore",flags);
                var damage=typeof(PlacedBuilding).GetMethod("TakeDamage",flags);
                var b=root.AddComponent<PlacedBuilding>();var loaded=other.AddComponent<PlacedBuilding>();
                foreach(var instance in new[]{b,loaded}){init.Invoke(instance,new object[]{def,new Vector2Int(12,13),1});begin.Invoke(instance,new object[]{0f,1f,null,new Dictionary<string,int>()});}
                damage.Invoke(b,new object[]{30f});start.Invoke(b,new object[]{1f,null});
                bool Step(PlacedBuilding instance,float dt)=>(bool)advance.Invoke(instance,new object[]{dt,1f,null});
                Check(b.IsComplete&&b.IsUpgrading&&b.Level==1&&b.Health==270&&b.ArrowsPerAttack==1,"old stats until finish");
                Check(!Step(b,100)&&b.UpgradeRemaining==60,"timer waits for deliveries");
                var stock=new ResourceStock();stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone);
                Check(b.UpgradeMaterials.TryClaim(stock,out var id,out int amount)&&amount==5&&b.UpgradeMaterials.Deliver(id,amount),"first shipment delivered");
                Check(b.UpgradeMaterials.TryClaim(stock,out var heldId,out int held)&&held==5,"second shipment reserved");
                var snapshot=new SettlementSnapshot();var data=(SaveBuilding)capture.Invoke(b,new object[]{snapshot});
                Check(data.hasUpgrade&&snapshot.stock.Exists(x=>x.id==heldId&&x.value==held),"save refunds in-flight shipment once");
                restore.Invoke(loaded,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data)),1f,null});
                Check(loaded.IsUpgrading&&loaded.UpgradeMaterials.DeliveredTotal==5&&loaded.UpgradeRemaining==60,"restore partial upgrade");
                stock.Credit(heldId,held);
                while(loaded.UpgradeMaterials.TryClaim(stock,out var nextId,out int load))loaded.UpgradeMaterials.Deliver(nextId,load);
                Check(loaded.UpgradeMaterials.Ready&&stock.Get(ResourceStock.Wood)==0&&stock.Get(ResourceStock.Stone)==0,"materials paid exactly once");
                Check(!Step(loaded,30)&&loaded.Level==1&&loaded.UpgradeRemaining==30,"half work remains");
                data=(SaveBuilding)capture.Invoke(loaded,new object[]{new SettlementSnapshot()});
                restore.Invoke(loaded,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data)),1f,null});
                Check(loaded.IsUpgrading&&loaded.UpgradeRemaining==30&&loaded.UpgradeMaterials.Ready,"restore timer");
                Check(Step(loaded,30)&&!loaded.IsUpgrading&&loaded.Level==2&&loaded.MaxHealth==600&&loaded.Health==570&&loaded.ArrowsPerAttack==2,"completion preserves damage and doubles arrows and maximum HP");
                Check(!Step(loaded,30)&&loaded.Level==2,"cannot complete twice");
                data=(SaveBuilding)capture.Invoke(loaded,new object[]{new SettlementSnapshot()});
                restore.Invoke(b,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data)),1f,null});
                Check(!b.IsUpgrading&&b.Level==2&&b.ArrowsPerAttack==2,"completed save");
                var third=def.UpgradeFor(3);
                Check(third.HasTowerBranches&&third.model&&third.gold==150&&third.wood==50&&third.stone==60&&third.requiredTownHallLevel==3,"tower branch data");
                var levelTwo=(SaveBuilding)capture.Invoke(b,new object[]{new SettlementSnapshot()});
                foreach(var branch in new[]{TowerBranch.Archers,TowerBranch.Ballista,TowerBranch.Catapult})
                {
                    restore.Invoke(b,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(levelTwo)),1f,null});
                    typeof(PlacedBuilding).GetProperty("PendingSpecialization").SetValue(b,branch);
                    start.Invoke(b,new object[]{1f,null});
                    Check(b.PendingSpecialization==branch&&b.Level==2&&b.ArrowsPerAttack==2,"pending branch "+branch);
                    var pending=(SaveBuilding)capture.Invoke(b,new object[]{new SettlementSnapshot()});
                    restore.Invoke(loaded,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(pending)),1f,null});
                    Check(loaded.PendingSpecialization==branch&&loaded.IsUpgrading,"restore pending branch "+branch);
                    var materials=new ResourceStock();materials.Credit(ResourceStock.Wood,third.wood);materials.Credit(ResourceStock.Stone,third.stone);
                    while(loaded.UpgradeMaterials.TryClaim(materials,out var resource,out int quantity))loaded.UpgradeMaterials.Deliver(resource,quantity);
                    Check(Step(loaded,third.seconds)&&loaded.Level==3&&loaded.Specialization==branch&&loaded.MaxHealth==900&&loaded.ArrowsPerAttack==TowerCombat.Count(branch)&&loaded.AttackDamage==TowerCombat.Damage(branch)&&loaded.AttackInterval==TowerCombat.Interval(branch)&&loaded.AttackRange==TowerCombat.Range(branch),"completed branch "+branch);
                    var completed=(SaveBuilding)capture.Invoke(loaded,new object[]{new SettlementSnapshot()});
                    restore.Invoke(b,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(completed)),1f,null});
                    Check(b.Specialization==branch&&b.Level==3&&third.ModelFor(branch),"restore completed branch "+branch);
                }
                var house=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_House.asset");
                for(int level=2;level<=5;level++)Check(house.UpgradeFor(level).model&&house.UpgradeFor(level).seconds>0,"house model and time level "+level);
            }
            finally{Object.DestroyImmediate(root);Object.DestroyImmediate(other);}
            Debug.Log($"Timed upgrades: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test palisade upgrade")]
        static void TestPalisade()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_Palisade.asset");
            if(!def||!BuildingCatalog.IsValid(def)||def.MaxLevel!=5){Debug.LogError("Invalid palisade upgrades");return;}
            var third=def.UpgradeFor(3);
            Check(third!=null&&third.gold==75&&third.wood==15&&third.stone==30&&third.extraHealth==700&&third.requiredTownHallLevel==3&&third.model,"level 3 wall config");
            var u=def.UpgradeFor(2);
            Check(def.defenseKind==DefenseKind.Wall&&u.gold==15&&u.wood==10&&u.stone==15&&u.extraHealth==140&&u.requiredTownHallLevel==2&&u.seconds==30,"palisade settings");
            var stock=new ResourceStock();stock.Credit(ResourceStock.Gold,u.gold);stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone);
            Check(!u.RequirementsMet(stock,100,1),"level 1 town hall blocks upgrade despite sufficient resources");
            Check(u.RequirementsMet(stock,0,2)&&u.RequirementsMet(stock,0,5),"level 2 or higher town hall allows upgrade");
            Check(u.model&&u.model!=def.prefab,"separate level 2 model");
            if(u.model)
            {
                var visual=Object.Instantiate(u.model);
                try
                {
                    string[] prefixes={"Arm_E_","Arm_N_","Arm_W_","Arm_S_"};
                    var transforms=visual.GetComponentsInChildren<Transform>(true);
                    for(int i=0;i<4;i++)
                    {
                        int stakes=0,parts=0;
                        foreach(var tr in transforms)if(tr.name.StartsWith(prefixes[i],System.StringComparison.Ordinal))
                        {parts++;if(tr.name.Contains("_Stake_")&&tr.name.EndsWith("_Shaft",System.StringComparison.Ordinal))stakes++;}
                        Check(parts>0&&stakes==4,"direction "+i+" has four stakes and its own geometry");
                    }
                    // Exercise every topology, repeatedly changing the same instance.
                    for(int mask=0;mask<16;mask++)
                    {
                        DefenseTopology.Apply(visual,mask,true);
                        int expected=DefenseTopology.VisibleMask(mask);bool correct=true;
                        foreach(var tr in transforms)for(int i=0;i<4;i++)
                            if(tr.name.StartsWith(prefixes[i],System.StringComparison.Ordinal)&&tr.gameObject.activeSelf!=((expected&(1<<i))!=0))correct=false;
                        Check(correct,"level 2 visible geometry mask "+mask);
                    }
                    Check(visual.transform.Find("__LevelDecor")==null,"no legacy overlay");
                }
                finally{Object.DestroyImmediate(visual);}
            }
            var go=new GameObject("PalisadeUpgradeTest");
            try
            {
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var b=go.AddComponent<PlacedBuilding>();
                typeof(PlacedBuilding).GetMethod("Initialize",flags).Invoke(b,new object[]{def,new Vector2Int(12,13),0});
                typeof(PlacedBuilding).GetMethod("BeginConstruction",flags).Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                typeof(PlacedBuilding).GetMethod("BeginUpgrade",flags).Invoke(b,new object[]{1f,null});
                var advance=typeof(PlacedBuilding).GetMethod("AdvanceUpgrade",flags);
                bool Step(float dt)=>(bool)advance.Invoke(b,new object[]{dt,1f,null});
                Check(b.Level==1&&b.MaxHealth==140&&b.IsUpgrading&&!Step(30),"old HP until delivery");
                while(b.UpgradeMaterials.TryClaim(stock,out var id,out int amount))b.UpgradeMaterials.Deliver(id,amount);
                Check(b.UpgradeMaterials.Ready&&stock.Get(ResourceStock.Wood)==0&&stock.Get(ResourceStock.Stone)==0,"delivery exact materials");
                Check(!Step(29)&&b.Level==1&&Step(1)&&b.Level==2&&b.MaxHealth==280&&b.NextUpgrade==def.UpgradeFor(3),"timed upgrade doubles HP");
                Check(b.GarrisonCapacity==0,"level 2 has no garrison");
                stock.Credit(ResourceStock.Wood,20);stock.Credit(ResourceStock.Stone,50);
                typeof(PlacedBuilding).GetMethod("BeginUpgrade",flags).Invoke(b,new object[]{1f,null});
                while(b.UpgradeMaterials.TryClaim(stock,out var id3,out int amount3))b.UpgradeMaterials.Deliver(id3,amount3);
                Check(Step(60)&&b.Level==3&&b.MaxHealth==840&&b.GarrisonCapacity==1&&b.NextUpgrade==def.UpgradeFor(4),"level 3 triples level 2 HP and provides one slot");
            }
            finally{Object.DestroyImmediate(go);}
            Debug.Log($"Palisade upgrade: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test production upgrades")]
        static void TestProduction()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var init=typeof(PlacedBuilding).GetMethod("Initialize",flags);
            var begin=typeof(PlacedBuilding).GetMethod("BeginConstruction",flags);
            var start=typeof(PlacedBuilding).GetMethod("BeginUpgrade",flags);
            var advance=typeof(PlacedBuilding).GetMethod("AdvanceUpgrade",flags);
            var uiType=typeof(NatureContextUI);
            var uiRoot=new GameObject("ProductionUpgradeUITest",typeof(RectTransform));
            try
            {
                var ui=uiRoot.AddComponent<NatureContextUI>();
                var buttonObject=new GameObject("Secondary",typeof(RectTransform),typeof(UnityEngine.UI.Button));
                buttonObject.transform.SetParent(uiRoot.transform,false);
                var button=buttonObject.GetComponent<UnityEngine.UI.Button>();
                var labelObject=new GameObject("Label",typeof(RectTransform),typeof(UnityEngine.UI.Text));
                labelObject.transform.SetParent(buttonObject.transform,false);
                var label=labelObject.GetComponent<UnityEngine.UI.Text>();
                uiType.GetField("secondary",flags).SetValue(ui,button);
                uiType.GetField("secondaryLabel",flags).SetValue(ui,label);
                var show=uiType.GetMethod("ShowUpgradeButton",flags);
                string[] names={"Lumberjack","Stonecutter","Farm","Warehouse"};
                int[,] costs={{35,20,10},{35,10,20},{60,20,0},{40,35,25}};
                for(int i=0;i<names.Length;i++)
                {
                    var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+names[i]+".asset");
                    if(!def||!BuildingCatalog.IsValid(def)||def.MaxLevel!=5){Check(false,names[i]+" definition");continue;}
                    var u=def.UpgradeFor(2);
                    Check(u.requiredTownHallLevel==2&&u.gold==costs[i,0]&&u.wood==costs[i,1]&&u.stone==costs[i,2]&&u.model&&u.model!=def.prefab,names[i]+" requirements and model");
                    var stock=new ResourceStock();stock.Credit(ResourceStock.Gold,u.gold);stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone);
                    Check(!u.RequirementsMet(stock,0,1)&&u.RequirementsMet(stock,0,2),names[i]+" hall gate");
                    var go=new GameObject("ProductionUpgradeTest");
                    try
                    {
                        var b=go.AddComponent<PlacedBuilding>();init.Invoke(b,new object[]{def,Vector2Int.zero,0});
                        uiType.GetField("building",flags).SetValue(ui,b);
                        bool Show()=>(bool)show.Invoke(ui,null);
                        Check(!Show()&&!buttonObject.activeSelf,names[i]+" hides on incomplete site");
                        begin.Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                        Check(Show()&&buttonObject.activeSelf&&button.interactable&&label.text=="Улучшение до ур. 2",names[i]+" level one button");
                        start.Invoke(b,new object[]{1f,null});
                        Check(Show()&&label.text=="Ход улучшения",names[i]+" progress button");
                        while(b.UpgradeMaterials.TryClaim(stock,out var id,out int amount))b.UpgradeMaterials.Deliver(id,amount);
                        Check((bool)advance.Invoke(b,new object[]{u.seconds,1f,null})&&b.Level==2,names[i]+" complete");
                        Check(Show()&&label.text=="Улучшить до ур. 3",names[i]+" next level button");
                        if(i<2)Check(def.WorkerCarryLimitAt(1)==5&&def.WorkerCarryLimitAt(2)==10&&b.MaxHealth==2*def.maxHealth,names[i]+" hauling and health");
                        else if(i==2)
                        {
                            int[] expected={0,4,8,11,16};
                            for(int n=0;n<expected.Length;n++)Check(def.FoodForStaff(n,2)==expected[n],"farm food staff "+n);
                            // Simulate the visual replacement including the old inactive model
                            // which remains until the end of the Unity frame.
                            var oldModel=new GameObject("OldFarm");oldModel.transform.SetParent(go.transform,false);
                            var oldCrop=new GameObject("Crop_Old");oldCrop.transform.SetParent(oldModel.transform,false);
                            var farm=new FarmCycle(null,b);
                            Check(!oldCrop.activeSelf,"farm preparation hides original crop");
                            var newModel=new GameObject("NewFarm");newModel.transform.SetParent(go.transform,false);newModel.transform.SetSiblingIndex(0);
                            var newCrop=new GameObject("Crop_New");newCrop.transform.SetParent(newModel.transform,false);newCrop.transform.localScale=new Vector3(1,2,1);
                            oldModel.SetActive(false);
                            typeof(FarmCycle).GetMethod("Restore",flags).Invoke(farm,new object[]{new SaveBuilding{farmWork=20,farmPending=-1}});
                            Check(newCrop.activeSelf&&Mathf.Approximately(newCrop.transform.localScale.y,.24f)&&!oldCrop.activeSelf,"farm rebinds new crop and preserves sowing phase");
                        }
                        else
                        {
                            Check(b.Footprint==new Vector2Int(2,2)&&b.StorageCapacity==1000&&def.storageCapacity==500,"warehouse footprint and capacity");
                            Check(def.rearEntrance&&BuildingEntrances.Row(b).size==new Vector2Int(2,1)&&BuildingEntrances.Row(b,true).size==new Vector2Int(2,1),"warehouse entrance rows");
                            Check(def.workerSlots==0&&def.upkeepGold==5&&def.maxInstances==1&&u.seconds==30,"warehouse settings unchanged except upgrade");
                            var data=(SaveBuilding)typeof(PlacedBuilding).GetMethod("Capture",flags).Invoke(b,new object[]{new SettlementSnapshot()});
                            var copy=JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data));
                            var restore=typeof(PlacedBuilding).GetMethod("Restore",flags);
                            restore.Invoke(b,new object[]{copy,1f,null});
                            Check(b.Level==2&&b.StorageCapacity==1000&&b.Footprint==new Vector2Int(2,2),"warehouse save round trip");
                            copy.level=1;restore.Invoke(b,new object[]{copy,1f,null});
                            Check(b.StorageCapacity==500&&b.Footprint==new Vector2Int(2,2),"old warehouse shrinks without capacity loss");
                        }
                    }
                    finally{Object.DestroyImmediate(go);}
                }
            }
            finally{Object.DestroyImmediate(uiRoot);}
            Debug.Log($"Production upgrades: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test production progression L1-L5")]
        static void TestProductionProgression()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var init=typeof(PlacedBuilding).GetMethod("Initialize",flags);
            var begin=typeof(PlacedBuilding).GetMethod("BeginConstruction",flags);
            var start=typeof(PlacedBuilding).GetMethod("BeginUpgrade",flags);
            var advance=typeof(PlacedBuilding).GetMethod("AdvanceUpgrade",flags);
            var capture=typeof(PlacedBuilding).GetMethod("Capture",flags);
            var restore=typeof(PlacedBuilding).GetMethod("Restore",flags);
            string[] names={"Farm","Lumberjack","Stonecutter","Warehouse"};
            int[] food={12,16,20,24,28},carry={5,10,12,15,18},storage={500,1000,1500,2250,3000};
            float[] speed={1f,1f,1.15f,1.30f,1.50f};
            foreach(var name in names)
            {
                var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
                if(!def||def.MaxLevel!=5||!BuildingCatalog.IsValid(def)){Check(false,name+" definition");continue;}
                var go=new GameObject("ProductionProgressionTest");var copy=new GameObject("ProductionProgressionRestoreTest");
                try
                {
                    var b=go.AddComponent<PlacedBuilding>();var saved=copy.AddComponent<PlacedBuilding>();
                    init.Invoke(b,new object[]{def,Vector2Int.zero,0});init.Invoke(saved,new object[]{def,Vector2Int.zero,0});
                    begin.Invoke(b,new object[]{0f,1f,null,new Dictionary<string,int>()});
                    for(int level=1;level<=5;level++)
                    {
                        if(level>1)
                        {
                            var u=b.NextUpgrade;
                            if(u==null){Check(false,name+" missing upgrade "+level);break;}
                            var stock=new ResourceStock();stock.Credit(ResourceStock.Gold,u.gold);stock.Credit(ResourceStock.Wood,u.wood);stock.Credit(ResourceStock.Stone,u.stone);
                            Check(u.model&&u.requiredTownHallLevel==level&&!u.RequirementsMet(stock,0,level-1)&&u.RequirementsMet(stock,0,level),name+" hall gate "+level);
                            start.Invoke(b,new object[]{1f,null});
                            while(b.UpgradeMaterials.TryClaim(stock,out var id,out int amount))b.UpgradeMaterials.Deliver(id,amount);
                            Check((bool)advance.Invoke(b,new object[]{u.seconds,1f,null})&&b.Level==level,name+" completed upgrade "+level);
                        }
                        if(name=="Farm")Check(def.FoodForStaff(def.workerSlots,level)==food[level-1],name+" output "+level);
                        else if(name=="Warehouse")Check(b.StorageCapacity==storage[level-1],name+" capacity "+level);
                        else
                        {
                            Check(def.WorkerCarryLimitAt(level)==carry[level-1],name+" carry "+level);
                            Check(Mathf.Approximately(def.WorkSpeedAt(level),speed[level-1])&&Mathf.Approximately(def.HarvestSecondsAt(level)*speed[level-1],def.harvestSeconds)&&Mathf.Approximately(def.PileCollectionSecondsAt(level)*speed[level-1],def.pileCollectionSeconds)&&Mathf.Approximately(def.ProcessingSecondsAt(level)*speed[level-1],name=="Stonecutter"?def.stoneProcessingSeconds:def.woodProcessingSeconds),name+" timing "+level);
                        }
                        var data=(SaveBuilding)capture.Invoke(b,new object[]{new SettlementSnapshot()});
                        restore.Invoke(saved,new object[]{JsonUtility.FromJson<SaveBuilding>(JsonUtility.ToJson(data)),1f,null});
                        Check(saved.Level==level&&saved.StorageCapacity==b.StorageCapacity&&Mathf.Approximately(saved.MaxHealth,b.MaxHealth),name+" save round trip "+level);
                    }
                    Check(b.NextUpgrade==null,name+" max level");
                }
                finally{Object.DestroyImmediate(go);Object.DestroyImmediate(copy);}
            }
            Debug.Log($"Production progression: {pass} passed, {fail} failed.");
        }
    }
}

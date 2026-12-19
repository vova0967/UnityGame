using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class BuildingCatalogTools
    {
        const string Folder="Assets/_Game/Data/Buildings";
        const string Path=Folder+"/BuildingCatalog.asset";
        [MenuItem("Tools/City Builder/Buildings/Rebuild catalogue")]
        public static void Rebuild()
        {
            if(EditorApplication.isPlaying) { Debug.LogWarning("Stop Play Mode before rebuilding the catalogue."); return; }
            var defs=AssetDatabase.FindAssets("t:BuildingDefinition",new[]{Folder})
                .Select(g=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d=>d).OrderBy(d=>d.category).ThenBy(d=>d.id,System.StringComparer.Ordinal).ToArray();
            var ids=new HashSet<string>(System.StringComparer.Ordinal); bool valid=true;
            foreach(var d in defs)
                if(!BuildingCatalog.IsValid(d) || !ids.Add(d.id)) { Debug.LogError("Invalid or duplicate definition: "+d.name,d); valid=false; }
            if(!valid) { Debug.LogError("Catalogue unchanged. Correct invalid definitions first."); return; }
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>(Path);
            if(!catalog) { catalog=ScriptableObject.CreateInstance<BuildingCatalog>();AssetDatabase.CreateAsset(catalog,Path); }
            Undo.RecordObject(catalog,"Rebuild building catalogue");
            var serialized=new SerializedObject(catalog);var array=serialized.FindProperty("definitions");array.arraySize=defs.Length;
            for(int i=0;i<defs.Length;i++) array.GetArrayElementAtIndex(i).objectReferenceValue=defs[i];
            serialized.ApplyModifiedProperties();EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
            Debug.Log($"Catalogue rebuilt: {defs.Length} definitions.",catalog);
        }
        [MenuItem("Tools/City Builder/Buildings/Validate catalogue")]
        public static void Validate()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>(Path);
            if(!catalog) { Debug.LogError("Catalogue not found: "+Path);return; }
            var ids=new HashSet<string>(System.StringComparer.Ordinal); int errors=0;
            foreach(var d in catalog.Definitions)
            {
                if(!BuildingCatalog.IsValid(d) || !ids.Add(d.id)) { errors++; Debug.LogError("Invalid or duplicate catalogue entry",catalog);continue; }
                if(!BuildingModelFactory.TryBounds(d.prefab.transform,d.prefab.GetComponentsInChildren<Renderer>(true),out _))
                { errors++;Debug.LogError("No visible mesh: "+d.name,d); }
                if(d.showInCatalog && !d.icon) Debug.LogWarning("No icon; runtime uses a drag placeholder: "+d.name,d);
            }
            Debug.Log($"Catalogue: {catalog.Definitions.Count} entries, {errors} errors.",catalog);
        }
        [MenuItem("Tools/City Builder/Buildings/Test building balance")]
        public static void TestBalance()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            BuildingDefinition Load(string name)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Folder+"/BD_"+name+".asset");
            var rows=new (string name,int gold,int wood,int stone,int seconds,int fabric)[]{
                ("TownHall",0,0,0,0,0),
                ("House",0,20,0,15,0),
                ("WorkerHut",0,15,0,0,0),
                ("Warehouse",25,25,25,20,0),
                ("Treasury",15,10,20,35,0),
                ("Clinic",100,25,30,30,0),
                ("TradingPost",120,30,20,30,0),
                ("Farm",0,15,0,15,0),
                ("Lumberjack",10,10,5,15,0),
                ("Stonecutter",10,5,10,15,0),
                ("Forester",40,15,0,15,0),
                ("GriffinMine",50,25,25,20,0),
                ("GriffinPress",100,30,40,40,0),
                ("IronMine",50,25,0,25,0),
                ("IronSmelter",70,25,30,35,0),
                ("SheepFarm",60,30,15,25,0),
                ("Spinnery",80,20,10,20,0),
                ("Weavery",70,30,15,35,0),
                ("Barracks",50,25,25,25,0),
                ("Outpost",10,35,0,15,0),
                ("Watchtower",70,25,10,20,0),
                ("Palisade",5,5,0,5,0),
                ("WoodenGate",10,7,5,10,0),
                ("WolfPit",100,25,10,10,0),
                ("ScoutTent",150,15,0,25,5),
                ("Road",0,0,1,2,0),
                ("Bench",300,15,0,15,0),
                ("Flowerbed",400,0,30,15,0),
                ("Statue",1000,0,50,30,0),
                ("Sawmill",60,30,15,30,0),
                ("StoneWorkshop",70,20,30,35,0),
            };
            var upgrades=new (string name,int level,int gold,int wood,int stone)[]{
                ("TownHall",2,350,120,120),
                ("TownHall",3,1500,240,240),
                ("TownHall",4,6000,350,450),
                ("TownHall",5,18000,600,800),
                ("House",2,0,20,10),
                ("House",3,0,50,25),
                ("House",4,0,150,60),
                ("House",5,0,250,150),
                ("Farm",2,60,20,0),
                ("Farm",3,120,45,20),
                ("Farm",4,250,80,40),
                ("Farm",5,500,130,80),
                ("Lumberjack",2,35,20,10),
                ("Lumberjack",3,75,40,20),
                ("Lumberjack",4,160,70,40),
                ("Lumberjack",5,320,110,70),
                ("Stonecutter",2,35,10,20),
                ("Stonecutter",3,75,20,40),
                ("Stonecutter",4,160,40,70),
                ("Stonecutter",5,320,70,110),
                ("Warehouse",2,40,35,25),
                ("Warehouse",3,100,60,50),
                ("Warehouse",4,220,100,90),
                ("Warehouse",5,450,160,150),
                ("Palisade",2,15,10,15),
                ("Palisade",3,75,15,30),
                ("WoodenGate",2,0,15,20),
                ("Watchtower",2,50,30,25),
                ("Watchtower",3,150,50,60),
                ("Road",2,5,0,4),
                ("Road",3,15,0,8),
                ("GriffinMine",2,75,35,35),
                ("GriffinMine",3,150,60,55),
                ("GriffinMine",4,300,90,90),
                ("GriffinMine",5,600,140,130),
                ("GriffinPress",2,120,40,50),
                ("GriffinPress",3,240,70,80),
                ("GriffinPress",4,480,110,120),
                ("GriffinPress",5,900,170,180),
                ("IronMine",2,80,40,20),
                ("IronMine",3,160,65,35),
                ("IronMine",4,320,100,60),
                ("IronMine",5,650,150,100),
                ("IronSmelter",2,100,35,45),
                ("IronSmelter",3,200,60,70),
                ("IronSmelter",4,400,90,110),
                ("IronSmelter",5,800,140,170),
                ("SheepFarm",2,80,40,20),
                ("SheepFarm",3,160,65,35),
                ("SheepFarm",4,320,100,60),
                ("SheepFarm",5,640,150,100),
                ("Spinnery",2,100,30,20),
                ("Spinnery",3,200,50,35),
                ("Spinnery",4,400,80,60),
                ("Spinnery",5,800,120,100),
                ("Weavery",2,100,40,25),
                ("Weavery",3,200,65,40),
                ("Weavery",4,400,100,65),
                ("Weavery",5,800,150,105),
                ("Sawmill",2,90,25,20),
                ("Sawmill",3,180,40,35),
                ("Sawmill",4,360,60,55),
                ("Sawmill",5,720,90,85),
                ("StoneWorkshop",2,100,20,25),
                ("StoneWorkshop",3,200,35,40),
                ("StoneWorkshop",4,400,55,60),
                ("StoneWorkshop",5,800,85,90),
            };
            foreach(var r in rows)
            {
                var d=Load(r.name);
                if(!d||!d.TryGetCosts(out var cost)){Check(false,r.name+" missing or invalid");continue;}
                int Get(string id)=>cost.TryGetValue(id,out int value)?value:0;
                int count=(r.gold>0?1:0)+(r.wood>0?1:0)+(r.stone>0?1:0)+(r.fabric>0?1:0);
                Check(cost.Count==count&&Get(ResourceStock.Gold)==r.gold&&Get(ResourceStock.Wood)==r.wood&&Get(ResourceStock.Stone)==r.stone&&Get(ResourceStock.Fabric)==r.fabric&&Mathf.Approximately(d.constructionSeconds,r.seconds),r.name+" construction balance");
                Check(d.ValidUpgrades()&&d.MaxLevel==5,r.name+" upgrade count and validity");
            }
            foreach(var r in upgrades)
            {
                var d=Load(r.name);var u=d?d.UpgradeFor(r.level):null;
                Check(u!=null&&u.gold==r.gold&&u.wood==r.wood&&u.stone==r.stone,r.name+" level "+r.level+" balance");
            }
            Debug.Log($"Building balance: {pass} passed, {fail} failed.");
        }
        [MenuItem("Tools/City Builder/Buildings/Test placement rules")]
        public static void TestRules()
        {
            int passed=0, failed=0;
            void Check(bool ok,string label) { if(ok) passed++; else { failed++; Debug.LogError("FAIL: "+label); } }
            var d=ScriptableObject.CreateInstance<BuildingDefinition>();
            try {
                d.footprint=new Vector2Int(3,2);d.allowRotation=true;
                Check(d.RotatedFootprint(0)==new Vector2Int(3,2),"0 degrees");
                Check(d.RotatedFootprint(1)==new Vector2Int(2,3),"90 degrees");
                Check(d.RotatedFootprint(2)==new Vector2Int(3,2),"180 degrees");
                Check(d.RotatedFootprint(3)==new Vector2Int(2,3),"270 degrees");
                Check(d.NormalizeRotation(-1)==3 && d.NormalizeRotation(4)==0,"normalized rotation");
                d.allowRotation=false;Check(d.RotatedFootprint(1)==d.footprint && d.NormalizeRotation(1)==0,"rotation disabled");
                var wallet=new GoldWallet(100);
                Check(wallet.Balance==100 && wallet.CanAfford(100) && !wallet.CanAfford(101) && !wallet.CanAfford(-1),"wallet limits");
                if(EditorApplication.isPlaying)
                {
                    var grid=Object.FindFirstObjectByType<WorldGrid>();
                    if(grid && grid.Ready && grid.PlacedBuildings.Count>0)
                    {
                        var hall=grid.PlacedBuildings[0];int before=grid.Wallet.Balance, count=grid.PlacedBuildings.Count;
                        Check(grid.CheckCells(hall.Anchor,hall.Footprint)==PlacementResult.Occupied,"town hall occupation");
                        Check(grid.CheckCells(Vector2Int.zero,Vector2Int.one)==PlacementResult.Locked,"locked territory");
                        Check(grid.CheckCells(new Vector2Int(-1,0),Vector2Int.one)==PlacementResult.OutsideWorld,"map bounds");
                        Check(grid.TryPlace(hall.Definition,hall.Anchor)==PlacementResult.InvalidDefinition,"town hall cannot be built twice");
                        var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>(Path);
                        var house=catalog?catalog.Definitions.FirstOrDefault(x=>x && x.showInCatalog):null;
                        if(house) Check(grid.TryPlace(house,hall.Anchor)==(grid.StarterAvailable(house)?PlacementResult.Occupied:PlacementResult.StartupLocked),"failed paid placement");
                        Check(grid.Wallet.Balance==before && grid.PlacedBuildings.Count==count,"failed placement changes neither wallet nor buildings");
                    } else Debug.LogWarning("Open the World scene in Play Mode for grid checks.");
                }
            } finally { Object.DestroyImmediate(d); }
            Debug.Log($"Placement rules: {passed} passed, {failed} failed. Grid tests run only in Play Mode.");
        }
    }
}

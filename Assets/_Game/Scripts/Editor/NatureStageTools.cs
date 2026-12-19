using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class NatureStageTools
    {
        [MenuItem("Tools/City Builder/Nature/Validate catalogue")]
        public static void Validate()
        {
            var cat=AssetDatabase.LoadAssetAtPath<NatureCatalog>("Assets/_Game/Data/Environment/NatureCatalog.asset");
            if(!cat){Debug.LogError("Nature catalogue not found");return;}
            var ids=new HashSet<string>();int errors=0;
            foreach(var d in cat.definitions)
            {
                if(!d||!d.Valid||!ids.Add(d.id)){Debug.LogError("Invalid or duplicate nature definition",cat);errors++;continue;}
                if(!BuildingModelFactory.TryBounds(d.prefab.transform,d.prefab.GetComponentsInChildren<Renderer>(true),out _)){Debug.LogError("Missing visible mesh: "+d.id,d);errors++;}
                if(d.kind==NatureKind.Chest&&(d.rewards==null||d.rewards.Length==0)){Debug.LogError("Empty chest rewards",d);errors++;}
                foreach(var r in d.rewards ?? System.Array.Empty<ResourceReward>())if(!r.resource||string.IsNullOrWhiteSpace(r.resource.id)||r.min<0||r.max<r.min){Debug.LogError("Invalid reward: "+d.id,d);errors++;}
            }
            ids.Clear();foreach(var r in cat.resources)if(!r||string.IsNullOrWhiteSpace(r.id)||!ids.Add(r.id)){Debug.LogError("Invalid resource ID",cat);errors++;}
            foreach(var id in new[]{ResourceStock.Gold,ResourceStock.Wood,ResourceStock.Stone,ResourceStock.Food})if(!ids.Contains(id)){Debug.LogError("Missing resource: "+id,cat);errors++;}
            ids.Clear();foreach(var r in cat.relics)if(!r||string.IsNullOrWhiteSpace(r.id)||!ids.Add(r.id)||r.speedBonus<0){Debug.LogError("Invalid relic",cat);errors++;}
            Debug.Log($"Nature catalog: {cat.definitions.Length} definitions; {errors} errors.",cat);
        }
        [MenuItem("Tools/City Builder/Nature/Test single chest claim (Play Mode)")]
        static void TestChestClaim()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||grid.RaidActive||grid.Nature==null){Debug.LogWarning("Open a peaceful settlement in Play Mode.");return;}
            NatureNode chest=null;foreach(var n in grid.Nature.Nodes)if(n.Definition.kind==NatureKind.Chest&&!n.Reserved&&grid.Nature.EntirelyOpen(n)){chest=n;break;}
            if(chest==null){Debug.LogWarning("No free accessible chest.");return;}
            if(!EditorUtility.DisplayDialog("Test chest claim","This test opens an actual chest and grants its minimum rewards. Use a disposable settlement.","Run test","Cancel"))return;
            var rewards=new Dictionary<string,int>();var before=new Dictionary<string,int>();
            foreach(var r in chest.Definition.rewards){if(!r.resource)continue;rewards.TryGetValue(r.resource.id,out int sum);rewards[r.resource.id]=sum+r.min;before[r.resource.id]=grid.Stock.Get(r.resource.id);}
            bool invalidRejected=!grid.Nature.TryCollectChest(chest,new Dictionary<string,int>{{ResourceStock.Gold,-1}})&&grid.Nature.Contains(chest);
            bool reentryRejected=false;System.Action listener=()=>{reentryRejected=!grid.Nature.TryCollectChest(chest,rewards);};
            grid.Stock.Changed+=listener;bool claimed;
            try{claimed=grid.Nature.TryCollectChest(chest,rewards);}finally{grid.Stock.Changed-=listener;}
            if(!claimed){Debug.LogWarning("Chest claim did not fit storage; chest retained: "+grid.Nature.Contains(chest));return;}
            bool once=invalidRejected&&reentryRejected&&!grid.Nature.Contains(chest)&&!grid.Nature.TryCollectChest(chest,rewards);
            foreach(var pair in rewards)once&=grid.Stock.Get(pair.Key)==before[pair.Key]+pair.Value;
            if(once)Debug.Log("Chest claim passed: invalid credit rejected, reward granted once, reentry rejected, chest removed.");else Debug.LogError("Chest claim failed.");
        }
        [MenuItem("Tools/City Builder/Nature/Test resource and world rules")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            var stock=new ResourceStock();var wallet=new GoldWallet(stock,100);
            Check(stock.Credit(ResourceStock.Wood,20),"credit wood");
            Check(stock.Credit(ResourceStock.Gold,10)&&wallet.Balance==110,"shared gold");
            Check(!stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Gold,5},{ResourceStock.Wood,21}})&&wallet.Balance==110&&stock.Get(ResourceStock.Wood)==20,"atomic rejected debit");
            Check(stock.TrySpend(new Dictionary<string,int>{{ResourceStock.Gold,10},{ResourceStock.Wood,5}})&&wallet.Balance==100&&stock.Get(ResourceStock.Wood)==15,"atomic successful debit");
            Check(stock.Credit("future_upgrade_resource",3)&&stock.Get("future_upgrade_resource")==3,"extensible ID");
            Check(!stock.Credit(null,1)&&!stock.Credit(ResourceStock.Stone,-1),"invalid credit rejected");
            var relic=ScriptableObject.CreateInstance<RelicDefinition>();relic.id="test";relic.bonusKind=RelicBonusKind.Woodcutting;relic.speedBonus=.25f;
            var collection=new RelicCollection();Check(collection.Discover(relic)&&!collection.Discover(relic)&&collection.Speed(RelicBonusKind.Woodcutting)==1&&collection.Activate(relic.id)&&Mathf.Approximately(collection.Speed(RelicBonusKind.Woodcutting),1.25f),"unique relic bonus");Object.DestroyImmediate(relic);
            Check(GridRoute.Adjacent(new Vector2Int(1,2),new Vector2Int(2,2),new Vector2Int(2,2))&&!GridRoute.Adjacent(new Vector2Int(1,1),new Vector2Int(2,2),new Vector2Int(2,2)),"orthogonal approach");
            foreach(var kind in new[]{NatureKind.Tree,NatureKind.Stone})
            {
                var def=ScriptableObject.CreateInstance<NatureDefinition>();def.kind=kind;def.stock=603;
                var node=new NatureNode(def,Vector2Int.zero);
                Check(node.TakeFromPile(5)==0&&node.Remaining==603,"intact node cannot provide cargo");
                Check(node.TryBreak()&&node.IsPile&&node.Remaining==603&&!node.TryBreak(),"one conversion preserves full stock");
                foreach(int limit in new[]{5,10})
                {
                    var pile=new NatureNode(def,Vector2Int.zero);pile.TryBreak();
                    int carried=0;
                    while(pile.Remaining>0){int expected=Mathf.Min(limit,pile.Remaining);int batch=pile.TakeFromPile(limit);if(batch!=expected){Check(false,"batch limit "+limit);break;}carried+=batch;}
                    Check(carried==603&&pile.Remaining==0&&pile.TakeFromPile(limit)==0,"no loss or duplicate haul, partial last load: "+limit);
                }
                Object.DestroyImmediate(def);
            }
            if(EditorApplication.isPlaying)
            {
                var grid=Object.FindFirstObjectByType<WorldGrid>();if(grid&&grid.Nature!=null)
                {
                    bool hidden=true,index=true,blocked=true,walkable=true;
                    foreach(var n in grid.Nature.Nodes)
                    {
                        bool entirelyVisible=true;
                        for(int x=0;x<n.Footprint.x;x++)for(int y=0;y<n.Footprint.y;y++)
                        {var p=n.Anchor+new Vector2Int(x,y);if(grid.Visibility(p.x,p.y)==2)entirelyVisible=false;if(grid.Nature.At(p)!=n||grid.BuildingAt(p))index=false;}
                        if(!entirelyVisible&&n.Visual)hidden=false;
                        if(grid.Nature.EntirelyOpen(n)){if(grid.CheckCells(n.Anchor,n.Footprint)!=PlacementResult.Occupied)blocked=false;if(!grid.Walkable(n.Anchor))walkable=false;}
                    }
                    Check(hidden,"hidden objects have no visuals");Check(index,"multi-cell index and no building overlap");Check(blocked,"nature blocks building");Check(walkable,"nature does not block walking");Check(grid.Workers.HasWorkerHut||grid.Workers.EmployedCount==0,"no worker without hut");
                }else Debug.LogWarning("Open World in Play Mode for world checks.");
            }
            Debug.Log($"Nature checks: {passed} passed, {failed} failed. World checks require Play Mode.");
        }
    }
}

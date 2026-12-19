using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class TerritoryStageTools
    {
        [MenuItem("Tools/City Builder/Territory/Test territory rules")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            int a=WorldGrid.Start,p=WorldGrid.PlotSize;
            Check(WorldGrid.Size==150&&WorldGrid.StartingSize==27&&p==3,"27x27 start and 3x3 purchase");
            Check(TerritoryService.PlotFootprint==new Vector2Int(3,3),"exact plot footprint");
            var def=AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_WorkerHut.asset");
            Check(def&&def.workerRole==WorkerRole.Builder&&BuildingCatalog.IsValid(def),"worker hut definition");
            if(EditorApplication.isPlaying)
            {
                var g=Object.FindFirstObjectByType<WorldGrid>();
                if(g&&g.Ready&&g.Territory!=null)
                {
                    Check(g.Territory.Check(new Vector2Int(a,a))==PlotResult.AlreadyOwned,"initial owned plot");
                    Check(g.Territory.Check(new Vector2Int(-p,a))==PlotResult.Outside,"out of bounds");
                    Check(g.Territory.Check(new Vector2Int(a-1,a))==PlotResult.Overlap,"partial overlap rejected");
                    if(g.Territory.PurchasedCount==0)
                    {
                        Check(g.Territory.Check(new Vector2Int(a-p,a-p))==PlotResult.NotAdjacent,"corner contact rejected");
                        var expected=!g.StartupComplete?PlotResult.StartupLocked:g.Wallet.CanAfford(g.Territory.Price)?PlotResult.Available:PlotResult.InsufficientGold;
                        Check(g.Territory.Check(new Vector2Int(a-p,a))==expected,"side contact and gold check");
                    }
                    if(g.Workers!=null)Check(g.Workers.HasWorkerHut||g.Workers.SpawnedCount==0,"no workers before first hut");
                    int count=0;for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)if(g.IsUnlocked(new Vector2Int(x,y)))count++;
                    Check(count%9==0,"land consists of whole plots, including migrated saves");
                    for(int x=0;x<WorldGrid.Size;x+=p)for(int y=0;y<WorldGrid.Size;y+=p)
                    {bool owned=g.IsUnlocked(new Vector2Int(x,y));bool whole=true;for(int dx=0;dx<p;dx++)for(int dy=0;dy<p;dy++)whole &= g.IsUnlocked(new Vector2Int(x+dx,y+dy))==owned;Check(whole,"whole aligned plot "+x+","+y);}
                    for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++){var c=new Vector2Int(x,y);var anchor=TerritoryService.AlignedAnchor(c);if(!new RectInt(anchor,TerritoryService.PlotFootprint).Contains(c))throw new System.Exception("Bad plot anchor");}
                }else Debug.LogWarning("Open World in Play Mode for integration checks.");
            }
            Debug.Log($"Territory rules: {passed} passed, {failed} failed. Runtime checks require Play Mode.");
        }
        [MenuItem("Tools/City Builder/Territory/Test purchase in fresh Play Mode")]
        public static void TestPurchase()
        {
            var g=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!g||!g.Ready||g.Territory.PurchasedCount!=0||!g.StartupComplete){Debug.LogWarning("Start World in Play Mode, complete the starter building sequence, and do not buy any plots yet.");return;}
            if(!EditorUtility.DisplayDialog("Territory integration test","This test purchases one plot in the current Play Mode session. Continue?","Test","Cancel"))return;
            int a=WorldGrid.Start,p=WorldGrid.PlotSize,before=g.Wallet.Balance,price=g.Territory.Price;
            var anchor=new Vector2Int(a-p,a);var diagonal=new Vector2Int(a-p,a-p);
            if(g.Territory.Buy(diagonal)!=PlotResult.NotAdjacent||g.Wallet.Balance!=before){Debug.LogError("Rejected purchase changed state");return;}
            if(g.Territory.Check(anchor)!=PlotResult.Available){Debug.LogWarning("Test requires enough starting gold.");return;}
            var objects=new NatureNode[p,p];for(int x=0;x<p;x++)for(int y=0;y<p;y++)objects[x,y]=g.Nature?.At(anchor+new Vector2Int(x,y));
            int LandCount(){int n=0;for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)if(g.IsUnlocked(new Vector2Int(x,y)))n++;return n;}
            int initialLand=LandCount();
            bool ok=g.Territory.Buy(anchor)==PlotResult.Available&&g.Wallet.Balance==before-price&&g.FootprintOpen(anchor,TerritoryService.PlotFootprint)&&g.Territory.PurchasedCount==1;
            for(int x=0;x<p;x++)for(int y=0;y<p;y++)ok&=g.Nature?.At(anchor+new Vector2Int(x,y))==objects[x,y];
            ok&=LandCount()==initialLand+9;
            ok&=g.Territory.Buy(anchor)==PlotResult.AlreadyOwned&&g.Wallet.Balance==before-price;
            ok&=g.Visibility(anchor.x-1,anchor.y)==1&&g.Visibility(anchor.x-3,anchor.y)==2;
            if(ok)Debug.Log("PASS: purchase, gold, duplicate rejection, nature preservation and frontier.");else Debug.LogError("FAIL: territory integration test.");
        }
    }
}

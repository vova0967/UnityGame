using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class DefenseTaxStageTools
    {
        [MenuItem("Tools/City Builder/Defense/Test walls, gates and taxes")]
        public static void Test()
        {
            int passed=0,failed=0;
            void Check(bool ok,string label){if(ok)passed++;else{failed++;Debug.LogError("FAIL: "+label);}}
            var directions=new[]{Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
            for(int turn=0;turn<4;turn++)foreach(var direction in directions)
            {
                bool passage=(turn&1)==0?direction.x==0:direction.y==0;
                Check(DefenseTopology.AllowsPassage(DefenseKind.Gate,turn,direction)==passage,"gate passage "+turn+" "+direction);
                Check(DefenseTopology.Connects(DefenseKind.Gate,turn,direction)==!passage,"gate wall connection");
                Check(!DefenseTopology.AllowsPassage(DefenseKind.Wall,turn,direction),"wall blocks movement");
            }
            Check(!DefenseTopology.AllowsPassage(DefenseKind.Gate,0,Vector2Int.one),"no diagonal passage");
            BuildingDefinition Load(string name)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
            var wall=Load("Palisade");var gate=Load("WoodenGate");var treasury=Load("Treasury");
            void Price(BuildingDefinition d,int gold,int wood,int stone)
            {
                if(!d||!d.TryGetCosts(out var costs)){Check(false,"missing definition");return;}
                costs.TryGetValue(ResourceStock.Gold,out int g);costs.TryGetValue(ResourceStock.Wood,out int w);costs.TryGetValue(ResourceStock.Stone,out int s);
                Check(g==gold&&w==wood&&s==stone&&d.workerSlots==0,d.name+" price/staff");
            }
            Price(wall,5,5,0);Price(gate,10,7,5);Price(treasury,15,10,20);
            Check(wall&&BuildingCatalog.IsValid(wall)&&wall.defenseKind==DefenseKind.Wall&&wall.garrisonSlots==0,"wall definition");
            Check(gate&&BuildingCatalog.IsValid(gate)&&gate.defenseKind==DefenseKind.Gate&&gate.allowRotation,"gate definition");
            Check(treasury&&treasury.providesTaxOffice&&treasury.footprint==new Vector2Int(2,2)&&treasury.maxInstances==1,"treasury definition");
            if(wall&&wall.prefab)
            {
                var model=Object.Instantiate(wall.prefab);model.hideFlags=HideFlags.HideAndDontSave;
                try
                {
                    string[] prefixes={"Arm_E_","Arm_N_","Arm_W_","Arm_S_"};
                    for(int mask=0;mask<16;mask++)
                    {
                        DefenseTopology.Apply(model,mask);
                        for(int i=0;i<4;i++)
                        {
                            int count=0;bool ok=true;bool expected=(DefenseTopology.VisibleMask(mask)&(1<<i))!=0;
                            foreach(var t in model.GetComponentsInChildren<Transform>(true))if(t.name.StartsWith(prefixes[i],System.StringComparison.Ordinal)){count++;ok&=t.gameObject.activeSelf==expected;}
                            Check(count>0&&ok,"wall arm "+mask+" / "+i);
                        }
                    }
                }
                finally{Object.DestroyImmediate(model);}
            }
            var stock=new ResourceStock();decimal[] rates={0m,1m,2m,4.5m,7.5m};int expectedTotal=0;
            for(int i=0;i<rates.Length;i++)
            {
                var level=(TaxLevel)i;int expected=(int)(12*rates[i]);expectedTotal+=expected;
                Check(TaxPolicy.Rate(level)==rates[i]&&TaxPolicy.Income(level,12)==expected,"tax rate "+i);
                Check(TaxPolicy.Collect(stock,level,12)==expected&&stock.Get(ResourceStock.Gold)==expectedTotal,"tax credit "+i);
            }
            Check(TaxPolicy.Income(TaxLevel.High,3)==13&&TaxPolicy.Income(TaxLevel.Unbearable,3)==22,"fractional tax rounded down only after aggregation");
            Check(!TaxPolicy.Valid((TaxLevel)5)&&TaxPolicy.Income(TaxLevel.High,0)==0,"invalid/empty tax base");
            if(EditorApplication.isPlaying)
            {
                var grid=Object.FindFirstObjectByType<WorldGrid>();
                if(grid&&grid.Ready)
                {
                    foreach(var b in grid.PlacedBuildings)
                    {
                        if(b.Definition.defenseKind==DefenseKind.None)Check(grid.Walkable(b.Anchor)==!WorldGrid.BlocksWalking(b.Definition),"ordinary buildings block walking, roads and traps do not");
                        if(b.Definition.defenseKind==DefenseKind.Wall)Check(!grid.Walkable(b.Anchor),"placed wall blocks cell");
                        if(b.Definition.defenseKind==DefenseKind.Gate)
                        {
                            Check(grid.Walkable(b.Anchor)==b.IsComplete&&grid.CheckCells(b.Anchor,Vector2Int.one)==PlacementResult.Occupied,"gate passable only when completed, always occupied");
                            foreach(var d in directions)if(grid.Walkable(b.Anchor+d)&&!DefenseTopology.AllowsPassage(DefenseKind.Gate,b.QuarterTurns,d))
                                Check(!grid.CanStep(b.Anchor+d,b.Anchor)&&!grid.CanStep(b.Anchor,b.Anchor+d),"side entry/exit blocked");
                        }
                    }
                    if(!grid.Economy.HasTreasury)Check(!grid.Economy.SetTaxLevel(TaxLevel.High),"no taxes without treasury");
                    else Check(grid.Economy.NextTaxIncome==TaxPolicy.Income(grid.Economy.Taxes,grid.Economy.Residents),"live tax forecast");
                }
            }
            Debug.Log($"Defense/tax: {passed} passed, {failed} failed. Play Mode checks require placed defenses.");
        }
    }
}

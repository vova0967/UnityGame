using UnityEngine;
namespace CityBuilder
{
    // Roads are normal data-driven placed buildings; only complete roads affect traversal.
    public static class RoadNetwork
    {
        public static readonly Vector2Int[] Directions={Vector2Int.up,Vector2Int.right,Vector2Int.down,Vector2Int.left};
        public static float Speed(WorldGrid g,Vector2Int p){var b=g.RoadAt(p);return b&&b.IsComplete?b.Definition.RoadSpeedAt(b.Level):1;}
        public static int Mask(WorldGrid g,Vector2Int p)
        {
            int mask=0;var here=g.BuildingAt(p);
            for(int i=0;i<4;i++)
            {
                var d=Directions[i];var next=p+d;var b=g.BuildingAt(next);var road=g.RoadAt(next);
                // A road below a gate may connect only along the actual passage axis.
                if(here&&here.Definition.defenseKind==DefenseKind.Gate&&!DefenseTopology.AllowsPassage(DefenseKind.Gate,here.QuarterTurns,d))continue;
                if(b&&b.Definition.defenseKind==DefenseKind.Gate)
                {
                    if(DefenseTopology.AllowsPassage(DefenseKind.Gate,b.QuarterTurns,d)&&((road&&road.IsComplete)||b.IsComplete))mask|=1<<i;
                }
                else if((road&&road.IsComplete)||(b&&b.IsComplete&&BuildingEntrances.HasEntrance(b,p)))mask|=1<<i;
            }return mask;
        }
        public static void RefreshAll(WorldGrid g)
        {
            foreach(var b in g.PlacedBuildings)if(b&&b.IsComplete&&b.Definition.isRoad)Apply(b,g);
        }
        static void Apply(PlacedBuilding b,WorldGrid g)
        {
            int mask=Mask(g,b.Anchor);if(b.RoadMask==mask)return;b.RoadMask=mask;
            var old=b.transform.Find("Road_Connections");if(old){old.gameObject.SetActive(false);Object.Destroy(old.gameObject);}
            var roadModel=b.transform.GetChild(0);
            if(roadModel.Find("Road_N"))
            {
                int local=DefenseTopology.WorldToLocalMask(((mask&1)<<1)|((mask&2)>>1)|((mask&4)<<1)|((mask&8)>>1),b.QuarterTurns);
                roadModel.Find("Road_E").gameObject.SetActive((local&1)!=0);
                roadModel.Find("Road_N").gameObject.SetActive((local&2)!=0);
                roadModel.Find("Road_W").gameObject.SetActive((local&4)!=0);
                roadModel.Find("Road_S").gameObject.SetActive((local&8)!=0);
                return;
            }
            var root=new GameObject("Road_Connections");root.transform.SetParent(b.transform,false);
            for(int i=0;i<4;i++)if((mask&(1<<i))!=0)
            {
                var d=Directions[i];var go=RuntimePrimitive.Create(PrimitiveType.Cube);go.transform.SetParent(root.transform,false);
                go.transform.position=g.Center(b.Anchor,Vector2Int.one)+new Vector3(d.x*.32f,.035f,d.y*.32f)*g.cellSize;
                go.transform.rotation=Quaternion.LookRotation(new Vector3(d.x,0,d.y));go.transform.localScale=new Vector3(.64f,.035f,.36f)*g.cellSize;
                var renderer=go.GetComponent<Renderer>();var baseRenderer=b.transform.GetChild(0).GetComponentInChildren<Renderer>();if(baseRenderer)renderer.sharedMaterial=baseRenderer.sharedMaterial;
                if(b.Level>=3)
                {
                    go.transform.position=g.Center(b.Anchor,Vector2Int.one)+new Vector3(d.x*.41f,.0175f,d.y*.41f)*g.cellSize;
                    go.transform.localScale=new Vector3(.64f,.035f,.18f)*g.cellSize;
                    var sample=b.transform.GetChild(0).Find("Paving_1");
                    var stone=sample?sample.GetComponent<Renderer>():baseRenderer;
                    for(int j=-1;j<=1;j++)
                    {
                        var slab=RuntimePrimitive.Create(PrimitiveType.Cube);slab.name="Paving_Connection";slab.transform.SetParent(root.transform,false);
                        slab.transform.rotation=go.transform.rotation;slab.transform.position=go.transform.position+(Vector3.up*.0275f+go.transform.right*(j*.211f))*g.cellSize;
                        slab.transform.localScale=new Vector3(.199f,.026f,.174f)*g.cellSize;if(stone)slab.GetComponent<Renderer>().sharedMaterial=stone.sharedMaterial;
                    }
                }
            }
        }
    }
}

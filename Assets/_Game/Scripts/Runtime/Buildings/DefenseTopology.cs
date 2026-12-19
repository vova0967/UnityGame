using UnityEngine;
namespace CityBuilder
{
    // Cardinal topology. Gates span local X; the passage is along local Z.
    public static class DefenseTopology
    {
        static readonly Vector2Int[] Directions={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
        static readonly string[] Prefixes={"Arm_E_","Arm_N_","Arm_W_","Arm_S_"};
        public static bool AllowsPassage(DefenseKind kind,int turns,Vector2Int direction)
        {
            if (Mathf.Abs(direction.x)+Mathf.Abs(direction.y)!=1) return false;
            return kind==DefenseKind.None || (kind==DefenseKind.Gate && ((turns&1)==0 ? direction.x==0 : direction.y==0));
        }
        public static bool BlocksHostileEntry(DefenseKind kind)=>kind!=DefenseKind.None;
        public static bool Connects(DefenseKind kind,int turns,Vector2Int direction)
        {
            if(Mathf.Abs(direction.x)+Mathf.Abs(direction.y)!=1)return false;
            return kind==DefenseKind.Wall || kind==DefenseKind.Tower || (kind==DefenseKind.Gate && !AllowsPassage(kind,turns,direction));
        }
        public static int Mask(WorldGrid grid,Vector2Int cell)
        {
            int mask=0;
            for(int i=0;i<4;i++)
            {
                var other=grid.BuildingAt(cell+Directions[i]);
                if(other && other.IsComplete && Connects(other.Definition.defenseKind,other.QuarterTurns,-Directions[i]))mask|=1<<i;
            }
            return mask;
        }
        // The direction bits are world E,N,W,S. Positive Unity yaw maps local N to world E.
        public static int WorldToLocalMask(int worldMask,int turns)
        {
            int q=((turns%4)+4)%4;int mask=worldMask&15;
            return ((mask<<q)|(mask>>(4-q)))&15;
        }
        public static int VisibleMask(int mask)=>mask==0?5:mask; // isolated straight section
        public static void Apply(GameObject root,int mask,bool isolatedStraight=true)
        {
            if(isolatedStraight)mask=VisibleMask(mask);
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            for(int i=0;i<4;i++)if(t.name.StartsWith(Prefixes[i],System.StringComparison.Ordinal))
            {bool show=(mask&(1<<i))!=0;if(t.gameObject.activeSelf!=show)t.gameObject.SetActive(show);break;}
        }
        public static void SetGateClosed(PlacedBuilding b,bool closed)
        {
            if(!b||!b.IsComplete||b.Definition.defenseKind!=DefenseKind.Gate)return;
            foreach(var t in b.GetComponentsInChildren<Transform>(true))
            {
                if(t.name!="Open_Leaf_W"&&t.name!="Open_Leaf_E")continue;
                float sign=t.name=="Open_Leaf_W"?-1:1;
                t.localPosition=closed?new Vector3(sign*.19f,.46f,0):new Vector3(sign*.41f,.46f,.245f);
                t.localScale=closed?new Vector3(.38f,.86f,.11f):new Vector3(.11f,.86f,.49f);
            }
        }
        public static void RefreshAround(WorldGrid grid,Vector2Int cell)
        {
            Refresh(grid,cell);
            foreach(var d in Directions)Refresh(grid,cell+d);
        }
        static void Refresh(WorldGrid grid,Vector2Int p)
        {
            var b=grid.BuildingAt(p);
            if(b && b.IsComplete && (b.Definition.defenseKind==DefenseKind.Wall||b.Definition.defenseKind==DefenseKind.Tower))Apply(b.gameObject,WorldToLocalMask(Mask(grid,p),b.QuarterTurns),b.Definition.defenseKind==DefenseKind.Wall);
        }
    }
}

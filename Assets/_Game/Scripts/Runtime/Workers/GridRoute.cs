using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Eight-neighbour weighted A*, on unlocked cells, with defense-specific passage rules. Fixed-size scratch buffers.
    public sealed class GridRoute
    {
        readonly WorldGrid grid;
        readonly bool useNavigationCache;
        static readonly Unity.Profiling.ProfilerMarker SearchMarker=new Unity.Profiling.ProfilerMarker("WildTown.GridRoute.Search");
        readonly int[] visit=new int[WorldGrid.Size*WorldGrid.Size], previous=new int[WorldGrid.Size*WorldGrid.Size];
        int stamp;
        readonly float[] distance=new float[WorldGrid.Size*WorldGrid.Size];
        readonly RouteHeap heap=new RouteHeap();
        public static readonly Vector2Int[] Directions={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down,new Vector2Int(1,1),new Vector2Int(-1,1),new Vector2Int(-1,-1),new Vector2Int(1,-1)};
        public GridRoute(WorldGrid grid):this(grid,true){}
        // Uncached mode is a diagnostic reference for exact route comparisons.
        public GridRoute(WorldGrid grid,bool cacheEnabled){this.grid=grid;useNavigationCache=cacheEnabled;}
        static int Id(Vector2Int p)=>p.x*WorldGrid.Size+p.y;
        static Vector2Int Cell(int i)=>new Vector2Int(i/WorldGrid.Size,i%WorldGrid.Size);
        public List<Vector2Int> Find(Vector2Int start,Vector2Int anchor,Vector2Int size,bool scouting=false,System.Func<Vector2Int,Vector2Int,bool> allowed=null)=>Search(start,anchor,size,false,scouting:scouting,allowed:allowed);
        public List<Vector2Int> FindCell(Vector2Int start,Vector2Int goal,bool scouting=false,System.Func<Vector2Int,Vector2Int,bool> allowed=null)=>grid.Walkable(goal,scouting)?Search(start,goal,Vector2Int.one,true,scouting:scouting,allowed:allowed):null;
        public List<Vector2Int> FindAttack(Vector2Int start,Vector2Int enemy,WarriorKind kind)=>FindAttack(start,grid.Center(enemy,Vector2Int.one),kind);
        public List<Vector2Int> FindAttack(Vector2Int start,Vector3 enemy,WarriorKind kind,HashSet<Vector2Int> occupied=null,bool scouting=false,System.Func<Vector2Int,Vector2Int,bool> allowed=null)=>Search(start,grid.Cell(enemy),Vector2Int.one,true,kind,enemy,occupied,scouting,allowed);
        internal List<Vector2Int> FindCombatReturn(Vector2Int start,Vector2Int anchor,Vector2Int size,HashSet<Vector2Int> occupied,bool scouting=false)=>Search(start,anchor,size,false,null,null,occupied,scouting);
        internal List<Vector2Int> FindOpenCell(Vector2Int start,Vector2Int goal,HashSet<Vector2Int> occupied,bool avoidGates=false)=>Search(start,goal,Vector2Int.one,true,null,null,occupied,true,avoidGates?(System.Func<Vector2Int,Vector2Int,bool>)((a,b)=>!grid.IsGate(b)):null);
        public static float StepLength(Vector2Int from,Vector2Int to)=>from.x!=to.x&&from.y!=to.y?1.41421356f:1f;
        public float Cost(Vector2Int start,List<Vector2Int> path){float total=0;foreach(var p in path){total+=StepLength(start,p)/RoadNetwork.Speed(grid,p);start=p;}return total;}
        List<Vector2Int> Search(Vector2Int start,Vector2Int anchor,Vector2Int size,bool exact,WarriorKind? attackKind=null,Vector3? attackPosition=null,HashSet<Vector2Int> occupied=null,bool scouting=false,System.Func<Vector2Int,Vector2Int,bool> allowed=null)
        {
            using var profile=SearchMarker.Auto();
            if(!grid.Walkable(start,scouting))return null;
            if(stamp==int.MaxValue){System.Array.Clear(visit,0,visit.Length);stamp=0;}stamp++;
            var navigation=useNavigationCache?grid.Navigation:null;float maxSpeed=navigation!=null?navigation.BeginSearch():GridNavigationCache.ScanMaxSpeed(grid);
            // The expanded rectangle contains every legal approach cell. Its distance is a lower bound.
            var min=exact?anchor:anchor-Vector2Int.one;
            var max=exact?anchor:anchor+size;
            float Estimate(Vector2Int p)
            {
                if(attackKind.HasValue)return Mathf.Max(0,WarriorCombat.HorizontalDistance(grid.Center(p,Vector2Int.one),attackPosition.Value)/grid.cellSize-WarriorCombat.Range(attackKind.Value))/maxSpeed;
                int dx=Mathf.Max(0,Mathf.Max(min.x-p.x,p.x-max.x)),dy=Mathf.Max(0,Mathf.Max(min.y-p.y,p.y-max.y));
                int diagonal=Mathf.Min(dx,dy);return (Mathf.Max(dx,dy)+.41421356f*diagonal)/maxSpeed;
            }
            int first=Id(start);heap.Clear();heap.Push(first,Estimate(start));visit[first]=stamp;distance[first]=0;previous[first]=-1;
            while(heap.Count>0)
            {
                int id=heap.Pop(out float priority);var p=Cell(id);float cost=distance[id];if(priority>cost+Estimate(p)+.0001f)continue;
                if((occupied==null||!occupied.Contains(p))&&(attackKind.HasValue?WarriorCombat.InRange(attackKind.Value,WarriorCombat.HorizontalDistance(grid.Center(p,Vector2Int.one),attackPosition.Value)/grid.cellSize)&&(WarriorCombat.LegalAttack(grid,attackKind.Value,p,anchor)||scouting&&!WarriorCombat.Ranged(attackKind.Value)&&grid.CanStep(p,anchor,true)):exact?p==anchor:grid.CanApproach(p,anchor,size)||scouting&&grid.Nature?.At(anchor)?.Definition.kind==NatureKind.BanditCamp&&Adjacent(p,anchor,size)&&grid.Walkable(p,true)&&!grid.IsGate(p)))
                {var path=new List<Vector2Int>();for(int k=id;k!=first;k=previous[k])path.Add(Cell(k));path.Reverse();return path;}
                byte edges=navigation!=null?navigation.Edges(p,scouting):GridNavigationCache.ComputeEdges(grid,p,scouting);
                for(int direction=0;direction<Directions.Length;direction++){if((edges&(1<<direction))==0)continue;var n=p+Directions[direction];if(allowed!=null&&!allowed(p,n))continue;bool busy=occupied!=null&&occupied.Contains(n);if(id==first&&busy)continue;int ni=Id(n);float next=cost+StepLength(p,n)/(navigation!=null?navigation.Speed(n):RoadNetwork.Speed(grid,n))+(busy?4f:0f);if(visit[ni]==stamp&&next>=distance[ni]-.00001f)continue;visit[ni]=stamp;distance[ni]=next;previous[ni]=id;heap.Push(ni,next+Estimate(n));}
            }return null;
        }
        public static bool Adjacent(Vector2Int p,Vector2Int a,Vector2Int s)
        {
            return ((p.x==a.x-1||p.x==a.x+s.x)&&p.y>=a.y&&p.y<a.y+s.y)||((p.y==a.y-1||p.y==a.y+s.y)&&p.x>=a.x&&p.x<a.x+s.x);
        }
        public Vector2Int? Exit(Vector2Int a,Vector2Int s)
        {
            var b=grid.BuildingAt(a);
            if(b&&b.Anchor==a&&b.Footprint==s&&BuildingEntrances.RequiresEntrance(b.Definition))
            {var preferred=BuildingEntrances.Cell(b);if(grid.CanApproach(preferred,a,s))return preferred;}
            for(int x=-1;x<=s.x;x++)for(int y=-1;y<=s.y;y++){var p=a+new Vector2Int(x,y);if(grid.CanApproach(p,a,s))return p;}return null;
        }
    }
}

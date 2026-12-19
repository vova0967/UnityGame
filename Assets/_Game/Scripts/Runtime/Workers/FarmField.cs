using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    // Private work area of a completed farm. Never changes the public navigation grid.
    public static class FarmField
    {
        static bool Valid(PlacedBuilding farm)=>farm&&farm.IsComplete&&farm.Definition.workerRole==WorkerRole.Farmer;
        public static Vector2Int WorldCell(PlacedBuilding farm,Vector2Int local)
        {
            var size=farm.Definition.footprint;
            switch(farm.QuarterTurns%4)
            {
                case 1:local=new Vector2Int(local.y,size.x-1-local.x);break;
                case 2:local=new Vector2Int(size.x-1-local.x,size.y-1-local.y);break;
                case 3:local=new Vector2Int(size.y-1-local.y,local.x);break;
            }
            return farm.Anchor+local;
        }
        // Both existing farm prefabs have their solid shed in local (+X,+Z) corner.
        public static Vector2Int ShedCell(PlacedBuilding farm)=>WorldCell(farm,farm.Definition.footprint-Vector2Int.one);
        public static bool Contains(WorldGrid grid,PlacedBuilding farm,Vector2Int cell)
        {
            return Valid(farm)&&grid.IsUnlocked(cell)&&grid.BuildingAt(cell)==farm&&cell!=ShedCell(farm);
        }
        public static bool IsEntrance(WorldGrid grid,PlacedBuilding farm,Vector2Int cell)
            =>Valid(farm)&&grid.CanApproach(cell,farm.Anchor,farm.Footprint);
        static bool Allowed(WorldGrid grid,PlacedBuilding farm,Vector2Int cell)
            =>Contains(grid,farm,cell)||IsEntrance(grid,farm,cell);
        public static bool CanStep(WorldGrid grid,PlacedBuilding farm,Vector2Int from,Vector2Int to)
        {
            if(!Allowed(grid,farm,from)||!Allowed(grid,farm,to))return false;
            var delta=to-from;int dx=Mathf.Abs(delta.x),dy=Mathf.Abs(delta.y);
            if(dx>1||dy>1||dx+dy==0)return false;
            bool a=Contains(grid,farm,from),b=Contains(grid,farm,to);
            if(!a&&!b)return grid.CanStep(from,to);
            // Cross the boundary only directly from the reserved entrance strip.
            if(a!=b)return dx+dy==1;
            if(dx+dy==1)return true;
            // Diagonals within the field cannot cut a corner of the shed.
            return Contains(grid,farm,from+new Vector2Int(delta.x,0))&&Contains(grid,farm,from+new Vector2Int(0,delta.y));
        }
        public static bool TryWorkCell(WorldGrid grid,PlacedBuilding farm,int index,out Vector2Int cell)
        {
            cell=default;if(!Valid(farm))return false;
            var size=farm.Definition.footprint;int count=size.x*size.y-1;
            if(count<=0)return false;
            // A serpentine circuit of the eight field cells, in the farm's local orientation.
            for(int n=0;n<count;n++)
            {
                int wanted=((index%count+count)%count+n)%count;
                for(int y=0;y<size.y;y++)for(int x=0;x<size.x;x++)
                {
                    var local=new Vector2Int(y%2==0?x:size.x-1-x,y);
                    if(local==size-Vector2Int.one)continue;
                    if(wanted--!=0)continue;
                    var p=WorldCell(farm,local);if(Contains(grid,farm,p)){cell=p;return true;}
                }
            }
            return false;
        }
        public static List<Vector2Int> Find(WorldGrid grid,PlacedBuilding farm,Vector2Int start,Vector2Int goal)
            =>Allowed(grid,farm,goal)?Search(grid,farm,start,goal,false):null;
        public static List<Vector2Int> FindExit(WorldGrid grid,PlacedBuilding farm,Vector2Int start)
            =>Search(grid,farm,start,default,true);
        static List<Vector2Int> Search(WorldGrid grid,PlacedBuilding farm,Vector2Int start,Vector2Int goal,bool exit)
        {
            if(!Allowed(grid,farm,start))return null;
            // The search is confined to at most the field and its entrance strip (12 cells for 3x3).
            var queue=new List<Vector2Int>{start};var parent=new Dictionary<Vector2Int,Vector2Int>{{start,start}};
            for(int i=0;i<queue.Count;i++)
            {
                var p=queue[i];
                if(exit?IsEntrance(grid,farm,p):p==goal)
                {
                    var path=new List<Vector2Int>();for(var k=p;k!=start;k=parent[k])path.Add(k);path.Reverse();return path;
                }
                foreach(var d in GridRoute.Directions)
                {
                    var next=p+d;if(parent.ContainsKey(next)||!CanStep(grid,farm,p,next))continue;
                    parent.Add(next,p);queue.Add(next);
                }
            }
            return null;
        }
    }
}

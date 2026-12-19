using UnityEngine;
namespace CityBuilder
{
    // Shared static navigation graph, evaluated lazily per topology revision.
    // Actor occupancy, tactical predicates and attack legality remain live.
    internal sealed class GridNavigationCache
    {
        const int Cells=WorldGrid.Size*WorldGrid.Size;
        readonly WorldGrid grid;
        readonly int[] normalStamp=new int[Cells], scoutStamp=new int[Cells], speedStamp=new int[Cells];
        readonly byte[] normalEdges=new byte[Cells], scoutEdges=new byte[Cells];
        readonly float[] speeds=new float[Cells];
        int revision, generation;
        float maxSpeed=1;
        internal GridNavigationCache(WorldGrid world){grid=world;}
        static int Id(Vector2Int p)=>p.x*WorldGrid.Size+p.y;
        internal float BeginSearch()
        {
            if(generation!=0&&revision==grid.NavigationRevision)return maxSpeed;
            revision=grid.NavigationRevision;
            if(generation==int.MaxValue){System.Array.Clear(normalStamp,0,Cells);System.Array.Clear(scoutStamp,0,Cells);System.Array.Clear(speedStamp,0,Cells);generation=0;}
            generation++;
            maxSpeed=ScanMaxSpeed(grid);
            return maxSpeed;
        }
        internal static float ScanMaxSpeed(WorldGrid grid)
        {
            float speed=1;foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.Definition.isRoad)speed=Mathf.Max(speed,b.Definition.RoadSpeedAt(b.Level));return speed;
        }
        internal static byte ComputeEdges(WorldGrid grid,Vector2Int p,bool scouting)
        {
            byte mask=0;for(int d=0;d<GridRoute.Directions.Length;d++)if(grid.CanStep(p,p+GridRoute.Directions[d],scouting))mask|=(byte)(1<<d);return mask;
        }
        // BeginSearch must be called before querying; path searches are synchronous.
        internal byte Edges(Vector2Int p,bool scouting)
        {
            int id=Id(p);var stamps=scouting?scoutStamp:normalStamp;var edges=scouting?scoutEdges:normalEdges;
            if(stamps[id]==generation)return edges[id];
            byte mask=ComputeEdges(grid,p,scouting);
            stamps[id]=generation;edges[id]=mask;return mask;
        }
        internal float Speed(Vector2Int p)
        {
            int id=Id(p);if(speedStamp[id]!=generation){speedStamp[id]=generation;speeds[id]=RoadNetwork.Speed(grid,p);}return speeds[id];
        }
    }
}

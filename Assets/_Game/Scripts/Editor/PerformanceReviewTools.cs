using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
namespace CityBuilder.EditorTools
{
    public static class PerformanceReviewTools
    {
        static bool Same(List<Vector2Int> a,List<Vector2Int> b)
        {
            if(a==null||b==null)return a==b;if(a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++)if(a[i]!=b[i])return false;return true;
        }
        [MenuItem("Tools/City Builder/Diagnostics/Test 7B ground mesh (Play Mode)")]
        public static void TestGround()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||!grid.Ready){Debug.LogWarning("Start the city in Play Mode first.");return;}
            var parent=grid.transform.Find("Ground_Chunks");if(!parent){Debug.LogError("Ground chunks missing.");return;}
            int chunks=0,vertices=0;long indices=0;int failures=0;
            int perChunk=(WorldGrid.ChunkSize+1)*(WorldGrid.ChunkSize+1);
            foreach(Transform child in parent)
            {
                var filter=child.GetComponent<MeshFilter>();var mesh=filter?filter.sharedMesh:null;
                if(!mesh||mesh.subMeshCount!=3||mesh.vertexCount!=perChunk){failures++;continue;}
                chunks++;vertices+=mesh.vertexCount;long count=0;
                for(int sub=0;sub<3;sub++)count+=mesh.GetIndexCount(sub);
                indices+=count;if(count!=WorldGrid.ChunkSize*WorldGrid.ChunkSize*6)failures++;
            }
            int expected=WorldGrid.Size/WorldGrid.ChunkSize;expected*=expected;
            if(chunks!=expected||failures>0)Debug.LogError($"7B ground: {chunks}/{expected} chunks, {failures} invalid meshes.");
            else Debug.Log($"7B ground: {chunks} chunks, {vertices} vertices, {indices/3} triangles. All index counts passed.");
        }
        [MenuItem("Tools/City Builder/Diagnostics/Test 7B navigation (Play Mode)")]
        public static void TestNavigation()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||!grid.Ready){Debug.LogWarning("Start the city in Play Mode first.");return;}
            var cached=new GridRoute(grid);var reference=new GridRoute(grid,false);
            var random=new System.Random(7127);var normal=new List<Vector2Int>();var scout=new List<Vector2Int>();
            for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)
            {var p=new Vector2Int(x,y);if(grid.Walkable(p))normal.Add(p);if(grid.Walkable(p,true))scout.Add(p);}
            int checks=0,failures=0;
            // Fixed sample; repeat after placing, moving, upgrading, demolishing and unlocking.
            for(int mode=0;mode<2;mode++)
            {
                bool scouting=mode==1;var cells=scouting?scout:normal;if(cells.Count==0)continue;
                for(int i=0;i<32;i++)
                {
                    var a=cells[random.Next(cells.Count)];var b=cells[random.Next(cells.Count)];
                    var original=reference.FindCell(a,b,scouting);var actual=cached.FindCell(a,b,scouting);var repeat=cached.FindCell(a,b,scouting);
                    checks+=2;if(!Same(original,actual))failures++;if(!Same(original,repeat))failures++;
                }
            }
            if(failures>0)Debug.LogError($"7B navigation: {failures}/{checks} mismatches at revision {grid.NavigationRevision}");
            else Debug.Log($"7B navigation: {checks} comparisons passed at revision {grid.NavigationRevision}. Repeat after topology changes.");
        }
    }
}

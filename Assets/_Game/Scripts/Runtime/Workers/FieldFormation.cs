using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Numeric values are saved; zero preserves the behavior of pre-3B orders.
    public enum FieldFormation { Free, Line, Column, Guard }
    public static class FormationLayout
    {
        public static string Name(FieldFormation mode)
        {
            switch(mode){case FieldFormation.Line:return "Линия";case FieldFormation.Column:return "Колонна";case FieldFormation.Guard:return "Защитный строй";default:return "Свободный";}
        }
        public static Vector2Int Forward(Vector2Int origin,Vector2Int center)
        {
            var delta=center-origin;
            if(delta==Vector2Int.zero)return Vector2Int.up;
            return Mathf.Abs(delta.x)>Mathf.Abs(delta.y)?new Vector2Int(System.Math.Sign(delta.x),0):new Vector2Int(0,System.Math.Sign(delta.y));
        }
        // Output slots are indexed by the original roster selection. Separate ranged rows
        // ensure that archers are never assigned a nominal front-row cell ahead of infantry.
        public static Vector2Int[] Ideal(IReadOnlyList<WarriorKind> kinds,FieldFormation mode,Vector2Int center,Vector2Int forward)
        {
            int count=kinds.Count;var result=new Vector2Int[count];if(count==0)return result;
            if(mode==FieldFormation.Free){for(int i=0;i<count;i++)result[i]=center;return result;}
            var frontLine=new List<int>();var melee=new List<int>();var ranged=new List<int>();
            for(int i=0;i<count;i++)
            {
                var kind=kinds[i];
                if(WarriorCombat.Ranged(kind))ranged.Add(i);
                else if(mode==FieldFormation.Guard&&(kind==WarriorKind.Knight||kind==WarriorKind.Spearman))frontLine.Add(i);
                else melee.Add(i);
            }
            int width=mode==FieldFormation.Line?9:mode==FieldFormation.Column?2:5;
            // Widen exceptionally large columns so the footprint remains within the local order zone.
            width=Mathf.Max(width,Mathf.CeilToInt(count/14f));
            int rows=(frontLine.Count+width-1)/width+(melee.Count+width-1)/width+(ranged.Count+width-1)/width;
            int front=(rows-1)/2;var side=new Vector2Int(forward.y,-forward.x);int row=0;
            void Place(List<int> indices)
            {
                for(int start=0;start<indices.Count;start+=width,row++)
                {
                    int n=Mathf.Min(width,indices.Count-start);
                    for(int j=0;j<n;j++)result[indices[start+j]]=center+forward*(front-row)+side*(j-(n-1)/2);
                }
            }
            Place(frontLine);Place(melee);Place(ranged);return result;
        }
        // Reserve all exact positions before substituting blocked slots. The fallback prioritizes
        // cells close to the ideal row; never reserves one cell twice.
        public static bool Assign(IReadOnlyList<Vector2Int> ideal,IReadOnlyList<Vector2Int> candidates,Vector2Int forward,FieldFormation mode,out Vector2Int[] stations)
        {
            stations=new Vector2Int[ideal.Count];if(candidates.Count<ideal.Count)return false;
            var free=new HashSet<Vector2Int>(candidates);var assigned=new bool[ideal.Count];
            for(int i=0;i<ideal.Count;i++)if(free.Remove(ideal[i])){stations[i]=ideal[i];assigned[i]=true;}
            for(int i=0;i<ideal.Count;i++)if(!assigned[i])
            {
                bool found=false;int best=int.MaxValue;Vector2Int selected=default;
                foreach(var cell in free)
                {
                    var d=cell-ideal[i];int depth=d.x*forward.x+d.y*forward.y;
                    int cost=d.sqrMagnitude+(mode==FieldFormation.Free?0:depth*depth*3);
                    if(!found||cost<best||cost==best&&(cell.x<selected.x||cell.x==selected.x&&cell.y<selected.y)){found=true;best=cost;selected=cell;}
                }
                if(!found)return false;stations[i]=selected;free.Remove(selected);
            }
            return true;
        }
    }
}

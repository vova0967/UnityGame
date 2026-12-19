using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // One UI mesh for the selected route, rather than a GameObject per tile.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class GlobalRouteGraphic : MaskableGraphic
    {
        readonly List<Vector2Int> route=new List<Vector2Int>();int start;
        public void SetRoute(IReadOnlyList<Vector2Int> value,int index)
        {
            int count=value?.Count??0;index=Mathf.Clamp(index,0,Mathf.Max(0,count-1));
            bool same=start==index&&route.Count==count;
            if(same)for(int i=0;i<count;i++)if(route[i]!=value[i]){same=false;break;}
            if(same)return;
            route.Clear();for(int i=0;i<count;i++)route.Add(value[i]);start=index;SetVerticesDirty();
        }
        Vector2 Point(Vector2Int p){var r=rectTransform.rect;return new Vector2(r.xMin+(p.x+.5f)*r.width/GlobalWorld.Width,r.yMin+(p.y+.5f)*r.height/GlobalWorld.Height);}
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(route.Count==0)return;
            for(int i=start+1;i<route.Count;i++)
            {
                Vector2 a=Point(route[i-1]),b=Point(route[i]),d=b-a;var n=new Vector2(-d.y,d.x).normalized*1.6f;
                int k=vh.currentVertCount;Color32 c=new Color32(255,218,122,230);
                vh.AddVert(a+n,c,Vector2.zero);vh.AddVert(a-n,c,Vector2.zero);vh.AddVert(b-n,c,Vector2.zero);vh.AddVert(b+n,c,Vector2.zero);vh.AddTriangle(k,k+1,k+2);vh.AddTriangle(k,k+2,k+3);
            }
        }
    }
}

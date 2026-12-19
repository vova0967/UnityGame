using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    [DisallowMultipleComponent]
    public sealed class MobileScrollPage : MonoBehaviour
    {
        RectTransform view,content;ScrollRect scroll;Vector2 minimum,lastSize;
        public static MobileScrollPage Attach(RectTransform page,Vector2 minSize)
        {
            var parent=page.parent;var o=new GameObject(page.name+"Viewport",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(RectMask2D),typeof(ScrollRect));
            var r=(RectTransform)o.transform;r.SetParent(parent,false);r.SetSiblingIndex(page.GetSiblingIndex());
            r.anchorMin=page.anchorMin;r.anchorMax=page.anchorMax;r.offsetMin=page.offsetMin;r.offsetMax=page.offsetMax;
            var background=o.GetComponent<Image>();background.color=new Color(0,0,0,.06f);background.raycastTarget=true;
            var child=new GameObject("TreeContent",typeof(RectTransform));var c=(RectTransform)child.transform;c.SetParent(r,false);
            c.anchorMin=c.anchorMax=new Vector2(0,1);c.pivot=new Vector2(0,1);c.anchoredPosition=Vector2.zero;
            page.SetParent(c,false);page.anchorMin=Vector2.zero;page.anchorMax=Vector2.one;page.offsetMin=page.offsetMax=Vector2.zero;
            var sc=o.GetComponent<ScrollRect>();sc.viewport=r;sc.content=c;sc.horizontal=sc.vertical=true;sc.movementType=ScrollRect.MovementType.Clamped;
            var component=o.AddComponent<MobileScrollPage>();component.view=r;component.content=c;component.scroll=sc;component.minimum=minSize;
            return component;
        }
        void LateUpdate()
        {
            if(!view||!content||!scroll)return;var size=view.rect.size;if(size.x<=0||size.y<=0||size==lastSize)return;
            bool first=lastSize==Vector2.zero;lastSize=size;
            var target=new Vector2(Mathf.Max(minimum.x,size.x),Mathf.Max(minimum.y,size.y));
            content.sizeDelta=target;scroll.horizontal=target.x>size.x+.5f;scroll.vertical=target.y>size.y+.5f;
            if(first){scroll.StopMovement();content.anchoredPosition=Vector2.zero;}
        }
    }
}

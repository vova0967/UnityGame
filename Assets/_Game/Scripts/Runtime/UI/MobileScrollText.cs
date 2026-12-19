using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Turn an existing non-interactive label into a clipped, scrollable body.
    // The header/action buttons stay in their original positions.
    [DisallowMultipleComponent]
    public sealed class MobileScrollText : MonoBehaviour
    {
        Text label; RectTransform view,body; ScrollRect scroll;
        string lastText;Vector2 lastSize;bool dirty=true;
        public static MobileScrollText Attach(Text text,int fontSize=22)
        {
            var labelRect=text.rectTransform;var parent=labelRect.parent;
            var o=new GameObject(labelRect.name+"Viewport",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(RectMask2D),typeof(ScrollRect));
            var r=(RectTransform)o.transform;r.SetParent(parent,false);r.SetSiblingIndex(labelRect.GetSiblingIndex());
            r.anchorMin=labelRect.anchorMin;r.anchorMax=labelRect.anchorMax;r.offsetMin=labelRect.offsetMin;r.offsetMax=labelRect.offsetMax;
            var bg=o.GetComponent<Image>();bg.color=new Color(0,0,0,.08f);bg.raycastTarget=true;
            var content=new GameObject("TextContent",typeof(RectTransform));var b=(RectTransform)content.transform;b.SetParent(r,false);
            b.anchorMin=new Vector2(0,1);b.anchorMax=Vector2.one;b.pivot=new Vector2(.5f,1);b.anchoredPosition=Vector2.zero;b.sizeDelta=Vector2.zero;
            labelRect.SetParent(b,false);labelRect.anchorMin=Vector2.zero;labelRect.anchorMax=Vector2.one;labelRect.offsetMin=new Vector2(8,4);labelRect.offsetMax=new Vector2(-22,-4);
            text.fontSize=fontSize;text.resizeTextForBestFit=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Overflow;text.alignment=TextAnchor.UpperLeft;text.raycastTarget=false;
            var sc=o.GetComponent<ScrollRect>();sc.viewport=r;sc.content=b;sc.horizontal=false;sc.vertical=true;sc.movementType=ScrollRect.MovementType.Clamped;
            var bar=new GameObject("Scrollbar",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(Scrollbar));
            var br=(RectTransform)bar.transform;br.SetParent(r,false);br.anchorMin=new Vector2(1,0);br.anchorMax=Vector2.one;br.offsetMin=new Vector2(-16,3);br.offsetMax=new Vector2(-3,-3);
            var track=bar.GetComponent<Image>();track.color=new Color(0,0,0,.24f);
            var slide=new GameObject("SlidingArea",typeof(RectTransform));var sr=(RectTransform)slide.transform;sr.SetParent(br,false);sr.anchorMin=Vector2.zero;sr.anchorMax=Vector2.one;sr.offsetMin=Vector2.zero;sr.offsetMax=Vector2.zero;
            var grip=new GameObject("Handle",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));var gr=(RectTransform)grip.transform;gr.SetParent(sr,false);gr.anchorMin=Vector2.zero;gr.anchorMax=Vector2.one;gr.offsetMin=gr.offsetMax=Vector2.zero;
            var gripImage=grip.GetComponent<Image>();gripImage.color=MobileUI.Accent;var sb=bar.GetComponent<Scrollbar>();sb.handleRect=gr;sb.targetGraphic=gripImage;sb.direction=Scrollbar.Direction.BottomToTop;
            var nav=sb.navigation;nav.mode=Navigation.Mode.None;sb.navigation=nav;sc.verticalScrollbar=sb;sc.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            var component=o.AddComponent<MobileScrollText>();component.label=text;component.view=r;component.body=b;component.scroll=sc;return component;
        }
        public RectTransform Viewport=>view;
        public void ResetScroll(){dirty=true;if(scroll){scroll.StopMovement();scroll.verticalNormalizedPosition=1f;}if(body)body.anchoredPosition=Vector2.zero;}
        void LateUpdate()
        {
            if(!label||!view||!body||view.rect.width<=30||view.rect.height<=0)return;
            var size=view.rect.size;if(!dirty&&lastText==label.text&&lastSize==size)return;
            dirty=false;lastText=label.text;lastSize=size;
            float height=Mathf.Max(size.y,label.preferredHeight+12f);
            if(Mathf.Abs(body.sizeDelta.y-height)>.5f)body.sizeDelta=new Vector2(0,height);
        }
    }
}

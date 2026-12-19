using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System;
namespace CityBuilder
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class GlobalMapSurface : RawImage, IPointerClickHandler
    {
        public Action<Vector2> Click;
        public void OnPointerClick(PointerEventData e)
        {
            if(e.dragging||e.button!=PointerEventData.InputButton.Left)return;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,e.position,e.pressEventCamera,out var local))return;
            var rect=rectTransform.rect;if(rect.width<=0||rect.height<=0||!rect.Contains(local))return;
            Click?.Invoke(new Vector2((local.x-rect.xMin)/rect.width,(local.y-rect.yMin)/rect.height));
        }
    }
}

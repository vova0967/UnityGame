using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    public sealed class GriffinCollectHUD : MonoBehaviour
    {
        sealed class Marker { public RectTransform Rect; public Text Count; public float Height; public int LastCount=-1; }
        readonly Dictionary<PlacedBuilding,Marker> markers=new Dictionary<PlacedBuilding,Marker>();
        readonly List<PlacedBuilding> stale=new List<PlacedBuilding>();
        WorldGrid grid; Camera cam; RectTransform root; Font font;
        public void Initialize(WorldGrid world)
        {
            grid=world; font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go=new GameObject("Griffin_Collection",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            root=(RectTransform)go.transform;root.SetParent(transform,false);
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=-1;
        }
        Marker Create(PlacedBuilding b)
        {
            var go=new GameObject("Collect_Griffins",typeof(RectTransform),typeof(Image),typeof(Button));
            var rt=(RectTransform)go.transform;rt.SetParent(root,false);rt.anchorMin=rt.anchorMax=Vector2.zero;rt.sizeDelta=new Vector2(150,58);
            var img=go.GetComponent<Image>();img.color=MobileUI.Action;
            var border=go.AddComponent<Outline>();border.effectColor=new Color(.89f,.69f,.27f);border.effectDistance=new Vector2(2,-2);
            var button=go.GetComponent<Button>();button.targetGraphic=img;MobileUI.ButtonFeedback(button);var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;
            button.onClick.AddListener(()=>{if(b&&b.IsComplete&&!grid.RaidActive&&!grid.Economy.GameOver)b.GriffinProduction.Collect(grid.Stock);});
            var coin=new GameObject("Griffin_Icon",typeof(RectTransform),typeof(Image));var cr=(RectTransform)coin.transform;cr.SetParent(rt,false);cr.anchoredPosition=new Vector2(-49,0);cr.sizeDelta=new Vector2(25,25);var ci=coin.GetComponent<Image>();ci.sprite=BuildPanel.CreateIconSprite(BuildPanel.ResourceIconKind.Griffin);ci.preserveAspect=true;ci.raycastTarget=false;
            var label=new GameObject("Count",typeof(RectTransform),typeof(TownText));var lr=(RectTransform)label.transform;lr.SetParent(rt,false);lr.anchoredPosition=new Vector2(17,0);lr.sizeDelta=new Vector2(108,54);
            var t=label.GetComponent<Text>();t.font=font;t.fontSize=18;t.fontStyle=FontStyle.Bold;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;t.raycastTarget=false;
            float h=grid.cellSize;foreach(var renderer in b.GetComponentsInChildren<Renderer>())if(renderer.enabled)h=Mathf.Max(h,renderer.bounds.max.y-b.transform.position.y);
            return new Marker{Rect=rt,Count=t,Height=h};
        }
        void LateUpdate()
        {
            if(!grid||!root)return;if(!cam)cam=Camera.main;if(!cam)return;
            bool hide=NatureContextUI.Visible||BuildPanel.CatalogueVisible||grid.IsPaused||GlobalMapUI.IsOpen||grid.Economy.GameOver||grid.RaidActive||BuildingDrag.Active||PlacementConfirmation.IsPending;
            stale.Clear();foreach(var pair in markers)if(!pair.Key||!pair.Key.IsComplete||pair.Key.GriffinProduction.Ready<=0){Destroy(pair.Value.Rect.gameObject);stale.Add(pair.Key);}
            foreach(var b in stale)markers.Remove(b);
            if(hide){foreach(var pair in markers)pair.Value.Rect.gameObject.SetActive(false);return;}
            float scale=Mathf.Clamp(Screen.height/720f,.65f,3);
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.IsComplete||b.GriffinProduction==null||b.GriffinProduction.Ready<=0)continue;
                if(!markers.TryGetValue(b,out var m)){m=Create(b);markers.Add(b,m);}
                var screen=cam.WorldToScreenPoint(b.transform.position+Vector3.up*(m.Height+.20f*grid.cellSize));
                // The icon must stay above the model and away from the top resource HUD.
                screen.y+=40*scale;
                bool visible=screen.z>0&&screen.x>75*scale&&screen.x<Screen.width-75*scale&&screen.y>29*scale&&screen.y<Screen.height-110*scale;
                if(m.Rect.gameObject.activeSelf!=visible)m.Rect.gameObject.SetActive(visible);if(!visible)continue;
                var markerScale=Vector3.one*scale;if(m.Rect.localScale!=markerScale)m.Rect.localScale=markerScale;
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,null,out var local))
                    m.Rect.anchoredPosition=local-root.rect.min;
                int count=b.GriffinProduction.Ready;if(m.LastCount!=count){m.LastCount=count;m.Count.text="Забрать\nГрифон ×"+count;}
            }
        }
    }
}

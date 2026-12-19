using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Four real world-space canvases, not a screen-overlay approximation.
    public sealed class WallExtensionControls : MonoBehaviour
    {
        static readonly Vector2Int[] Directions={Vector2Int.up,Vector2Int.down,Vector2Int.left,Vector2Int.right};
        readonly RectTransform[] markers=new RectTransform[4];
        readonly Text[] labels=new Text[4];
        WorldGrid grid; Camera cam; PlacedBuilding selected;
        // A chain starts only with a fresh catalogue drop, for walls and roads.
        public static bool Supports(BuildingDefinition d)=>d&&(d.isRoad||d.defenseKind==DefenseKind.Wall)&&d.footprint==Vector2Int.one;
        public bool IsExtending => selected && !selected.IsComplete && selected.gameObject.activeInHierarchy;
        public static void Ensure(WorldGrid world,Camera camera)
        {
            if(!world||!camera||world.GetComponent<WallExtensionControls>())return;
            var ui=world.gameObject.AddComponent<WallExtensionControls>();ui.Init(world,camera);
        }
        void Init(WorldGrid world,Camera camera)
        {
            grid=world;cam=camera;var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for(int i=0;i<Directions.Length;i++)
            {
                int index=i;
                var go=new GameObject("Wall_Extension_"+i,typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
                var rt=(RectTransform)go.transform;rt.SetParent(transform,false);rt.sizeDelta=new Vector2(72,72);markers[i]=rt;
                var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=cam;canvas.sortingOrder=5;
                var handle=new GameObject("Button",typeof(RectTransform),typeof(Image),typeof(Button));
                var h=(RectTransform)handle.transform;h.SetParent(rt,false);h.anchorMin=Vector2.zero;h.anchorMax=Vector2.one;h.offsetMin=h.offsetMax=Vector2.zero;
                var image=handle.GetComponent<Image>();image.color=new Color(.17f,.43f,.22f,.95f);
                var button=handle.GetComponent<Button>();button.targetGraphic=image;MobileUI.ButtonFeedback(button);var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;
                button.onClick.AddListener(()=>Extend(index));
                var text=new GameObject("Arrow",typeof(RectTransform),typeof(TownText));var tr=(RectTransform)text.transform;tr.SetParent(h,false);tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.offsetMin=tr.offsetMax=Vector2.zero;
                var label=text.GetComponent<Text>();label.font=font;label.fontSize=52;label.fontStyle=FontStyle.Bold;label.alignment=TextAnchor.MiddleCenter;label.color=Color.white;label.raycastTarget=false;labels[i]=label;
                go.SetActive(false);
            }
            grid.BuildingCompleted+=OnCompleted;
        }
        public PlacementResult BeginFromCatalogue(BuildingDefinition definition, Vector2Int anchor, int turns)
        {
            EndSession();
            if(!grid||!Supports(definition))return PlacementResult.InvalidDefinition;
            var result=grid.TryPlace(definition,anchor,turns);
            if(result==PlacementResult.Success)TrackNewSite(definition,anchor);
            return result;
        }
        void TrackNewSite(BuildingDefinition definition,Vector2Int anchor)
        {
            var site=definition.isRoad?grid.RoadAt(anchor):grid.BuildingAt(anchor);
            selected=site&&!site.IsComplete&&site.Definition==definition?site:null;
            UpdateMarkers();
        }
        void OnCompleted(PlacedBuilding b)
        {
            if(b==selected)EndSession();
        }
        public void EndSession()
        {
            selected=null;
            foreach(var marker in markers)if(marker)marker.gameObject.SetActive(false);
        }
        void LateUpdate()
        {
            if(!IsExtending||BuildingDrag.Active||PlacementConfirmation.IsPending){EndSession();return;}
            UpdateMarkers();
        }
        void OnApplicationFocus(bool focus){if(!focus)EndSession();}
        void OnApplicationPause(bool pause){if(pause)EndSession();}
        void OnDisable()=>EndSession();
        void UpdateMarkers()
        {
            if(!grid||!cam)return;
            bool show=IsExtending&&!BuildingDrag.Active&&!PlacementConfirmation.IsPending;

            // Flat buttons occupy exactly the neighbouring cells, independent of zoom or yaw.
            float unit=grid.cellSize;
            for(int i=0;i<Directions.Length;i++)
            {
                if(!markers[i])continue;
                bool visible=show&&grid.CheckPlacement(selected.Definition,selected.Anchor+Directions[i],selected.QuarterTurns)==PlacementResult.Success;
                if(markers[i].gameObject.activeSelf!=visible)markers[i].gameObject.SetActive(visible);
                if(!visible)continue;
                var target=selected.Anchor+Directions[i];
                markers[i].SetPositionAndRotation(grid.Center(target,Vector2Int.one)+Vector3.up*.075f*unit,Quaternion.Euler(90f,0f,0f));
                markers[i].localScale=Vector3.one*(.82f*unit/72f);
                // Local +Y of the flat canvas points along world +Z.
                labels[i].text="↑";
                labels[i].rectTransform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(Directions[i].y,Directions[i].x)*Mathf.Rad2Deg-90f);
            }
        }
        void Extend(int i)
        {
            if(!IsExtending||BuildingDrag.Active||PlacementConfirmation.IsPending){EndSession();return;}
            var d=selected.Definition;var target=selected.Anchor+Directions[i];
            // TryPlace rechecks affordability, unit occupancy, territory and topology at click time.
            if(grid.TryPlace(d,target,selected.QuarterTurns)==PlacementResult.Success)TrackNewSite(d,target);
            else UpdateMarkers();
        }
        void OnDestroy()
        {
            
            if(grid)grid.BuildingCompleted-=OnCompleted;
            foreach(var marker in markers)if(marker)Destroy(marker.gameObject);
        }
    }
}

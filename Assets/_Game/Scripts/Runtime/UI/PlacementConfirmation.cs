using System;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Single pending placement, independent of the scroll card which may be rebuilt at any time.
    [DefaultExecutionOrder(110)]
    public sealed class PlacementConfirmation : MonoBehaviour
    {
        static PlacementConfirmation active;
        public static bool IsPending=>active!=null;
        WorldGrid grid;Camera cam;BuildingDefinition definition;Vector2Int anchor,size;int turns,beginFrame;Vector3 placementCenter;
        Action<string> report;GameObject ghost;CellSelectionVisual selection;RectTransform controls,overlay; Renderer[] previewRenderers;
        Button confirm;Text status;Font font;int lastMask=-1;
        PlacedBuilding moveSource;bool relocating;
        Renderer[] sourceRenderers;bool[] sourceVisibility;
        public static bool Begin(WorldGrid grid,Camera cam,BuildingDefinition definition,Vector2Int anchor,int turns,Action<string> report)
        {
            if(!definition||WallExtensionControls.Supports(definition))return false;
            return BeginInternal(grid,cam,definition,anchor,turns,report,null);
        }
        public static bool BeginTap(WorldGrid grid,Camera cam,BuildingDefinition definition,Vector2Int anchor,Action<string> report)
        {return BeginInternal(grid,cam,definition,anchor,0,report,null);}
        public static bool BeginMove(WorldGrid grid,Camera cam,PlacedBuilding building,Action<string> report)
        {
            if(!grid||!building||!building.IsComplete||grid.CheckMove(building,building.Anchor,building.QuarterTurns)!=PlacementResult.Success)return false;
            return BeginInternal(grid,cam,building.Definition,building.Anchor,building.QuarterTurns,report,building);
        }
        static bool BeginInternal(WorldGrid grid,Camera cam,BuildingDefinition definition,Vector2Int anchor,int turns,Action<string> report,PlacedBuilding source)
        {
            if(IsPending||PointerUI.WorldBlocked(grid)||!cam||!definition)return false;
            var go=new GameObject(source?"Pending_Move":"Pending_Placement");go.transform.SetParent(grid.transform,false);
            var p=go.AddComponent<PlacementConfirmation>();p.grid=grid;p.cam=cam;p.definition=definition;p.anchor=anchor;p.turns=definition.NormalizeRotation(turns);p.report=report;p.beginFrame=Time.frameCount;
            p.moveSource=source;p.relocating=source!=null;
            p.size=definition.RotatedFootprint(p.turns);p.placementCenter=grid.Center(anchor,p.size);
            p.ghost=BuildingModelFactory.Create(definition,grid.Center(anchor,p.size),grid.cellSize,go.transform,grid.fallbackBuildingMaterial,true,true,source?source.Definition.UpgradeFor(source.Level)?.model:null);
            if(!p.ghost){Destroy(go);return false;}
            p.previewRenderers=p.ghost.GetComponentsInChildren<Renderer>(true);
            if(p.relocating)
            {
                p.sourceRenderers=source.GetComponentsInChildren<Renderer>(true);
                p.sourceVisibility=new bool[p.sourceRenderers.Length];
                for(int i=0;i<p.sourceRenderers.Length;i++)p.sourceVisibility[i]=p.sourceRenderers[i].forceRenderingOff;
            }
            active=p;grid.GetComponent<WallExtensionControls>()?.EndSession();p.selection=new CellSelectionVisual(grid);grid.ShowGrid(true);p.BuildControls();p.Refresh();return true;
        }
        public static void MoveTo(Vector2 screen)
        {
            if(!active||Time.frameCount<=active.beginFrame)return;
            var p=active;if(p.grid.TryGroundPoint(p.cam,screen,out var point)){p.anchor=p.grid.AnchorForCenter(point,p.size);p.placementCenter=p.grid.Center(p.anchor,p.size);p.Refresh();}
        }
        void Rotate(int delta)
        {
            if(!definition.allowRotation)return;
            turns=definition.NormalizeRotation(turns+delta);size=definition.RotatedFootprint(turns);anchor=grid.AnchorForCenter(placementCenter,size);lastMask=-1;Refresh();
        }
        void BuildControls()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // A root overlay canvas is never depth-tested against the 3D world.
            var go=new GameObject("Placement_Overlay",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            overlay=(RectTransform)go.transform;
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=100;
            go.GetComponent<GraphicRaycaster>().blockingObjects=GraphicRaycaster.BlockingObjects.None;
            var panel=new GameObject("Placement_Controls",typeof(RectTransform));
            controls=(RectTransform)panel.transform;controls.SetParent(overlay,false);
            controls.anchorMin=controls.anchorMax=new Vector2(.5f,.5f);controls.pivot=new Vector2(.5f,0f);
            controls.sizeDelta=new Vector2(194,204);

            // Top row: accept/cancel; lower row: left/right rotation, immediately above the model.
            status=MakeText("Status",controls,new Vector2(0,185),new Vector2(194,36),18);
            status.rectTransform.anchorMin=status.rectTransform.anchorMax=new Vector2(.5f,0f);
            status.rectTransform.anchoredPosition=new Vector2(0,185);
            var shadow=status.gameObject.AddComponent<Shadow>();shadow.effectColor=Color.black;shadow.effectDistance=new Vector2(1,-1);
            var left=MakeActionButton("RotateLeft","Влево",new Vector2(-48,40),MobileUI.Surface,()=>Rotate(-1));
            var right=MakeActionButton("RotateRight","Вправо",new Vector2(48,40),MobileUI.Surface,()=>Rotate(1));
            confirm=MakeActionButton("Confirm",relocating?"Перенести":"Строить",new Vector2(-48,124),MobileUI.Action,Confirm);
            MakeActionButton("Cancel","Отмена",new Vector2(48,124),MobileUI.Danger,Cancel);
            left.interactable=right.interactable=definition.allowRotation;
        }
        Text MakeText(string name,Transform parent,Vector2 position,Vector2 size,int fontSize)
        {
            var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchoredPosition=position;rt.sizeDelta=size;
            var t=go.AddComponent<TownText>();t.font=font;t.fontSize=fontSize;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;t.raycastTarget=false;
            t.resizeTextForBestFit=true;t.resizeTextMinSize=12;t.resizeTextMaxSize=fontSize;return t;
        }
        Button MakeActionButton(string name,string caption,Vector2 position,Color color,UnityEngine.Events.UnityAction action)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image),typeof(Button));
            var rt=(RectTransform)go.transform;rt.SetParent(controls,false);rt.anchorMin=rt.anchorMax=new Vector2(.5f,0f);
            rt.anchoredPosition=position;rt.sizeDelta=new Vector2(88,76);
            var image=go.GetComponent<Image>();image.color=color;
            var button=go.GetComponent<Button>();button.targetGraphic=image;var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;MobileUI.ButtonFeedback(button);button.onClick.AddListener(action);
            var outline=go.AddComponent<Outline>();outline.effectColor=new Color(0f,0f,0f,.65f);outline.effectDistance=new Vector2(2f,-2f);
            var icon=new GameObject("Icon",typeof(RectTransform));var ir=(RectTransform)icon.transform;ir.SetParent(rt,false);ir.sizeDelta=new Vector2(44,44);ir.anchoredPosition=new Vector2(0,10);
            DrawIcon(ir,name);
            var captionText=MakeText("Caption",rt,new Vector2(0,-26),new Vector2(84,20),16);captionText.text=caption;captionText.fontStyle=FontStyle.Bold;
            return button;
        }
        // Draw the symbols with UI geometry, not font glyphs that may be absent on Android.
        static void Line(RectTransform parent,Vector2 a,Vector2 b,float thickness=4f)
        {
            var go=new GameObject("Stroke",typeof(RectTransform),typeof(Image));var rt=(RectTransform)go.transform;
            rt.SetParent(parent,false);rt.anchoredPosition=(a+b)*.5f;var delta=b-a;
            rt.sizeDelta=new Vector2(delta.magnitude+thickness*.55f,thickness);
            rt.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            var image=go.GetComponent<Image>();image.color=Color.white;image.raycastTarget=false;
        }
        static void DrawIcon(RectTransform parent,string name)
        {
            if(name=="Confirm") { Line(parent,new Vector2(-15,0),new Vector2(-5,-10),5);Line(parent,new Vector2(-5,-10),new Vector2(16,13),5);return; }
            if(name=="Cancel") { Line(parent,new Vector2(-13,-13),new Vector2(13,13),5);Line(parent,new Vector2(-13,13),new Vector2(13,-13),5);return; }
            float sign=name=="RotateLeft"?-1f:1f;
            Vector2 Point(float angle) { float r=angle*Mathf.Deg2Rad;return new Vector2(sign*Mathf.Cos(r),Mathf.Sin(r))*15f; }
            Vector2 previous=Point(330);
            for(int i=1;i<=19;i++) { Vector2 next=Point(Mathf.Lerp(330,45,i/19f));Line(parent,previous,next);previous=next; }
            Vector2 tip=Point(45),dir=new Vector2(sign,-1).normalized,normal=new Vector2(-dir.y,dir.x);
            Line(parent,tip,tip-dir*10+normal*7);Line(parent,tip,tip-dir*10-normal*7);
        }
        void PositionControls(Vector3 center)
        {
            // Project the actual visible renderer bounds, including roofs and tall details.
            Bounds bounds=new Bounds(center,Vector3.zero);bool found=false;
            foreach(var r in previewRenderers)
            {
                if(!r||!r.enabled||!r.gameObject.activeInHierarchy)continue;
                if(!found){bounds=r.bounds;found=true;}else bounds.Encapsulate(r.bounds);
            }
            if(!found)bounds=new Bounds(center+Vector3.up*grid.cellSize*.5f,new Vector3(size.x,1,size.y)*grid.cellSize);
            float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,maxY=float.NegativeInfinity;
            for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            {
                Vector3 screen=cam.WorldToScreenPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z)));
                minX=Mathf.Min(minX,screen.x);maxX=Mathf.Max(maxX,screen.x);maxY=Mathf.Max(maxY,screen.y);
            }
            var view=cam.pixelRect;var safe=UnityEngine.Device.Screen.safeArea;if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);
            float left=Mathf.Max(view.xMin,safe.xMin)+8, right=Mathf.Min(view.xMax,safe.xMax)-BuildPanel.CatalogueScreenWidth-8;
            float bottom=Mathf.Max(view.yMin,safe.yMin)+8,top=Mathf.Min(view.yMax,safe.yMax)-BuildPanel.HudScreenHeight-8;
            float scale=Mathf.Clamp(view.height/720f,.75f,2.1f);
            scale=Mathf.Min(scale,Mathf.Max(.1f,(right-left)/204f),Mathf.Max(.1f,(top-bottom)/214f));
            float halfWidth=97f*scale,height=204f*scale;
            float px=Mathf.Clamp((minX+maxX)*.5f,left+halfWidth,Mathf.Max(left+halfWidth,right-halfWidth));
            float py=Mathf.Clamp(maxY+12f*scale,bottom,Mathf.Max(bottom,top-height));
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay,new Vector2(px,py),null,out var local))
            { controls.anchoredPosition=local;controls.localScale=Vector3.one*scale; }
        }
        void LateUpdate(){if(active!=this)return;if(!grid||grid.Economy.GameOver){Cancel();return;}Refresh();}
        void Refresh()
        {
            if(!ghost||!grid)return;
            if(relocating&&!moveSource){Cancel();return;}
            var center=grid.Center(anchor,size);ghost.transform.SetPositionAndRotation(center,Quaternion.Euler(0,turns*90f,0));
            // Hide the source visuals only while its cells overlap the preview. Its actual
            // instance, jobs, residents and occupancy remain untouched until confirmation.
            if(relocating)SetSourceHidden(new RectInt(moveSource.Anchor,moveSource.Footprint).Overlaps(new RectInt(anchor,size)));
            if(definition.defenseKind==DefenseKind.Wall||definition.defenseKind==DefenseKind.Tower)
            {
                int mask=DefenseTopology.Mask(grid,anchor);
                if(relocating)
                {
                    var delta=moveSource.Anchor-anchor;
                    if(delta==Vector2Int.right)mask&=~1;
                    else if(delta==Vector2Int.up)mask&=~2;
                    else if(delta==Vector2Int.left)mask&=~4;
                    else if(delta==Vector2Int.down)mask&=~8;
                }
                mask=DefenseTopology.WorldToLocalMask(mask,turns);
                if(mask!=lastMask){lastMask=mask;DefenseTopology.Apply(ghost,mask,definition.defenseKind==DefenseKind.Wall);}
            }
            var result=relocating?grid.CheckMove(moveSource,anchor,turns):grid.CheckPlacement(definition,anchor,turns);bool valid=result==PlacementResult.Success;
            selection.Show(new RectInt(anchor,size),valid?CellSelectionVisual.Valid:CellSelectionVisual.Invalid);confirm.interactable=valid;
            status.text=valid?(relocating?"Подтвердите перенос":WorldGrid.CanReplaceWall(definition,grid.BuildingAt(anchor))?"Заменить частокол? Возврат 50%":"Подтвердите строительство"):BuildingDrag.Message(result);
            PositionControls(center);
        }
        void SetSourceHidden(bool hide)
        {
            if(sourceRenderers==null)return;
            for(int i=0;i<sourceRenderers.Length;i++)if(sourceRenderers[i])sourceRenderers[i].forceRenderingOff=hide||sourceVisibility[i];
        }
        void Confirm()
        {
            if(active!=this||PointerUI.WorldBlocked(grid))return;
            if(!relocating&&WallExtensionControls.Supports(definition))
            {
                var check=grid.CheckPlacement(definition,anchor,turns);if(check!=PlacementResult.Success){Refresh();return;}
                var wallCallback=report;var world=grid;var camera=cam;var d=definition;var pos=anchor;var rotation=turns;Clear();
                WallExtensionControls.Ensure(world,camera);var extension=world.GetComponent<WallExtensionControls>();
                var outcome=extension?extension.BeginFromCatalogue(d,pos,rotation):PlacementResult.NotReady;wallCallback?.Invoke(BuildingDrag.Message(outcome));return;
            }
            var result=relocating?grid.TryMove(moveSource,anchor,turns):grid.TryPlace(definition,anchor,turns);
            if(result!=PlacementResult.Success){Refresh();report?.Invoke(BuildingDrag.Message(result));return;}
            var callback=report;string label=relocating?"Здание перемещено: ":definition.constructionSeconds>0?"Строительство начато: ":"Построено: ";label+=definition.displayName;
            Clear();callback?.Invoke(label);
        }
        public static void CancelPending(){if(active)active.Cancel();}
        void Cancel(){var callback=report;Clear();callback?.Invoke(relocating?"Перенос отменён":"Строительство отменено");}
        void Clear(){SetSourceHidden(false);if(active==this)active=null;if(grid)grid.ShowGrid(false);selection?.Dispose();selection=null;if(ghost)ghost.SetActive(false);if(overlay)overlay.gameObject.SetActive(false);Destroy(gameObject);}
        void OnApplicationFocus(bool focus){if(!focus&&active==this)Cancel();}
        void OnApplicationPause(bool pause){if(pause&&active==this)Cancel();}
        void OnDestroy(){SetSourceHidden(false);if(active==this){active=null;if(grid)grid.ShowGrid(false);}selection?.Dispose();if(overlay)Destroy(overlay.gameObject);}
    }
}

using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Records are owned by WorldGrid, not by UI objects; closing the window cannot lose them.
    public sealed class LostBuildingsHUD : MonoBehaviour
    {
        static LostBuildingsHUD active;
        static int closedFrame=-1;
        public static bool IsOpen=>active&&active.isActiveAndEnabled&&active.overlay&&active.overlay.gameObject.activeInHierarchy;
        // Consume the release which closed the dialog, even if the UI updates before the world input.
        public static bool BlocksWorldInput=>IsOpen||closedFrame==Time.frameCount;
        WorldGrid grid; BuildingCatalog catalog; Font font;
        RectTransform listRoot,content,dialog,overlay,header;
        Text headerLabel,details;
        Button build;
        LostBuilding selected;
        int seen=-1;
        bool expanded=false;
        public bool ListExpanded=>expanded&&grid&&grid.LostBuildings.Count>0;
        static readonly Color Ink=MobileUI.Panel, Card=MobileUI.Surface, Accent=new Color(1f,.68f,.55f,1);
        public static void Ensure(Canvas canvas,WorldGrid grid,BuildingCatalog catalog)
        {
            if(!canvas||!grid||canvas.GetComponentInChildren<LostBuildingsHUD>(true))return;
            var root=Rect("LostBuildingsHUD",canvas.transform);Stretch(root,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            root.gameObject.AddComponent<LostBuildingsHUD>().Init(grid,catalog);
        }
        void Init(WorldGrid world,BuildingCatalog definitions)
        {
            grid=world;catalog=definitions;font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            header=Rect("LostHeader",transform);headerLabel=ButtonAt(header,"",()=>{expanded=!expanded;RefreshList();},24);
            listRoot=Rect("LostList",transform);ImageAt(listRoot,Ink,true);listRoot.gameObject.AddComponent<RectMask2D>();
            content=Rect("Entries",listRoot);content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.anchoredPosition=Vector2.zero;
            var scroll=listRoot.gameObject.AddComponent<ScrollRect>();scroll.viewport=listRoot;scroll.content=content;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            overlay=Rect("RebuildOverlay",transform);Stretch(overlay,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);ImageAt(overlay,new Color(0,0,0,.65f),true);
            dialog=Rect("RebuildDialog",overlay);ImageAt(dialog,Ink,true);
            var title=Rect("Title",dialog);Stretch(title,new Vector2(0,.84f),Vector2.one,new Vector2(12,0),new Vector2(-12,-8));Label(title,"Восстановление постройки",30,Accent);
            var body=Rect("Details",dialog);Stretch(body,new Vector2(0,.24f),new Vector2(1,.84f),new Vector2(14,4),new Vector2(-14,-4));details=Label(body,"",25,Color.white);
            var confirm=Rect("Build",dialog);Stretch(confirm,new Vector2(0,.02f),new Vector2(.5f,.22f),new Vector2(8,5),new Vector2(-4,-5));ButtonAt(confirm,"Построить",Confirm,26);build=confirm.GetComponent<Button>();
            var cancel=Rect("Cancel",dialog);Stretch(cancel,new Vector2(.5f,.02f),new Vector2(1,.22f),new Vector2(4,5),new Vector2(-8,-5));ButtonAt(cancel,"Отмена",Close,26);
            overlay.gameObject.SetActive(false);RefreshList();
        }
        void Update()
        {
            if(!grid||!grid.Ready){if(active==this)Close();return;}
            if(grid.Economy.GameOver){header.gameObject.SetActive(false);listRoot.gameObject.SetActive(false);Close();return;}
            if(seen!=grid.LostRevision)RefreshList();
            Layout();
            if(selected!=null){if(grid.IsPaused||grid.Economy.GameOver||!ContainsSelected())Close();else RefreshDialog();}
        }
        bool ContainsSelected(){foreach(var item in grid.LostBuildings)if(item==selected)return true;return false;}
        void Layout()
        {
            var size=((RectTransform)transform).rect.size;
            var screen=new Vector2(UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);
            var safe=UnityEngine.Device.Screen.safeArea;
            if(size.x<=0||size.y<=0||screen.x<=0||screen.y<=0)return;
            if(safe.width<=0||safe.height<=0)safe=new UnityEngine.Rect(0,0,screen.x,screen.y);
            var lo=new Vector2(Mathf.Clamp01(safe.xMin/screen.x),Mathf.Clamp01(safe.yMin/screen.y));
            var hi=new Vector2(Mathf.Clamp01(safe.xMax/screen.x),Mathf.Clamp01(safe.yMax/screen.y));
            float w=Mathf.Min(350f,size.x*(hi.x-lo.x)*.34f),top=BuildPanel.HudHeight+MobileUI.MenuSize+6;
            float height=Mathf.Max(0,Mathf.Min(300f,size.y*(hi.y-lo.y)-top-54f-96f));
            var anchor=new Vector2(lo.x,hi.y);
            Stretch(header,anchor,anchor,new Vector2(0,-top-48),new Vector2(w,-top));
            Stretch(listRoot,anchor,anchor,new Vector2(0,-top-48-height),new Vector2(w,-top-48));
            var half=new Vector2(Mathf.Min(680f,size.x*(hi.x-lo.x)*.88f),Mathf.Min(450f,size.y*(hi.y-lo.y)*.86f))*.5f;
            var center=(lo+hi)*.5f;Stretch(dialog,center,center,-half,half);
        }
        void RefreshList()
        {
            seen=grid.LostRevision;int count=grid.LostBuildings.Count;
            header.gameObject.SetActive(count>0&&!grid.Economy.GameOver);listRoot.gameObject.SetActive(ListExpanded&&!grid.Economy.GameOver);
            headerLabel.text=(expanded?"▼ ":"▶ ")+"Разрушено: "+count;
            foreach(Transform child in content){child.gameObject.SetActive(false);Destroy(child.gameObject);}
            if(!ListExpanded)return;
            const float row=64;
            for(int i=0;i<count;i++)
            {
                var item=grid.LostBuildings[count-i-1];var d=grid.LostDefinition(item,catalog);if(!d)continue;
                var rt=Rect("Lost_"+i,content);Stretch(rt,new Vector2(0,1),Vector2.one,new Vector2(4,-(i+1)*row+3),new Vector2(-4,-i*row-3));
                ButtonAt(rt,d.displayName+" · ур. "+item.level,()=>Open(item),23);
            }
            content.sizeDelta=new Vector2(0,count*row);content.anchoredPosition=Vector2.zero;
        }
        void Open(LostBuilding item)
        {
            if(!grid||!grid.Ready||grid.IsPaused||grid.Economy.GameOver||item==null)return;
            selected=item;if(BuildingDrag.Active)BuildingDrag.Active.Cancel();PlacementConfirmation.CancelPending();
            active=this;transform.SetAsLastSibling();overlay.gameObject.SetActive(true);RefreshDialog();
        }
        void RefreshDialog()
        {
            var d=grid.LostDefinition(selected,catalog);if(!d){Close();return;}
            var reason=grid.RebuildBlock(selected,catalog);
            string value=$"{d.displayName} · разрушен уровень {selected.level}\nВосстановить уровень {d.BaseLevel} на прежнем месте\nКлетка: {selected.anchor.x}, {selected.anchor.y}\nСтоимость: {d.CostLabel()}\nСтроительство: {Mathf.CeilToInt(d.constructionSeconds/grid.Economy.Research.ConstructionSpeed)} сек."+(reason==null?"":"\n"+reason);
            if(details.text!=value)details.text=value;
            build.interactable=reason==null;
        }
        void Confirm(){if(selected!=null&&grid.TryRebuild(selected,catalog,out _)){Close();RefreshList();SettlementSave.Write(grid,out _);}else if(selected!=null)RefreshDialog();}
        void Close()
        {
            selected=null;
            if(active==this){active=null;closedFrame=Time.frameCount;}
            if(overlay)overlay.gameObject.SetActive(false);
        }
        void OnDisable()=>Close();
        Text ButtonAt(RectTransform rt,string text,UnityEngine.Events.UnityAction click,int size)
        {
            var img=ImageAt(rt,Card,true);var button=rt.gameObject.AddComponent<Button>();button.targetGraphic=img;MobileUI.ButtonFeedback(button);var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;button.onClick.AddListener(click);
            var child=Rect("Label",rt);Stretch(child,Vector2.zero,Vector2.one,new Vector2(4,3),new Vector2(-4,-3));return Label(child,text,size,Color.white);
        }
        Text Label(RectTransform rt,string value,int size,Color color){var t=rt.gameObject.AddComponent<TownText>();t.font=font;t.text=value;t.color=color;t.fontSize=size;t.alignment=TextAnchor.MiddleCenter;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.raycastTarget=false;return t;}
        static Image ImageAt(RectTransform rt,Color color,bool raycast){var i=MobileUI.Skin(rt.gameObject.AddComponent<Image>());i.color=color;i.raycastTarget=raycast;return i;}
        static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.layer=parent.gameObject.layer;var rt=(RectTransform)go.transform;rt.SetParent(parent,false);return rt;}
        static void Stretch(RectTransform rt,Vector2 min,Vector2 max,Vector2 low,Vector2 high){rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=low;rt.offsetMax=high;}
    }
}

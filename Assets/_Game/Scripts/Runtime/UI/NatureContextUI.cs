using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
namespace CityBuilder
{
    // Independent of the build catalogue; remains active when its panel is closed.
    [DefaultExecutionOrder(320)]
    public sealed class NatureContextUI : MonoBehaviour
    {
        WorldGrid grid; Camera cam; Font font; RectTransform panel;
        Text title, details, actionLabel, secondaryLabel;
        Text levelLabel;
        Button levelButton,action, secondary, ordersButton, staffMinus, staffPlus, moveButton, demolishButton, closeButton;
        RectTransform artwork, summaryArea, costArea, detailViewport, detailContent, divider, titleRule, summaryRule, headerRule;
        Text summary, costCaption, artFallback, moveLabel, demolishLabel;
        Image artImage; RawImage artRaw; ScrollRect detailScroll;
        Texture2D baseAtlas, levelAtlas,wallL3Preview,advancedAtlas,textileAtlas,scoutTradeAtlas;
        RectTransform stockTable;Text stockHeader;readonly Text[] stockValues=new Text[ResourceStock.MaterialIds.Length];
        static readonly string[] UpgradeResourceIds={ResourceStock.Wood,ResourceStock.Stone,ResourceStock.Gold,ResourceStock.Planks,ResourceStock.StoneBlocks,ResourceStock.Tools};
        readonly Text[] costValues=new Text[UpgradeResourceIds.Length]; readonly RectTransform[] costItems=new RectTransform[UpgradeResourceIds.Length];
        PlacedBuilding lastArtBuilding; int lastArtLevel=-1; bool lastFull, lastUpgrade, lastConfirm;
        
        static readonly Color ContextColor=MobileUI.Panel, LineColor=new Color(.35f,.62f,.79f,.43f);
        RectTransform editRow,branchRow; bool confirmDemolition, upgradePage;
        TowerBranch selectedBranch;
        readonly Button[] branchButtons=new Button[3];
        RectTransform staffRow; Text staffLabel;
        NatureNode node; PlacedBuilding building; GameObject inspectedUnit;
        Vector2Int? plot;
        WorkerService.Worker zoning;
        static NatureContextUI instance;
        internal static bool Visible=>instance&&instance.panel&&instance.panel.gameObject.activeInHierarchy;
        List<BarracksRoster.Warrior> fieldMembers;FieldFormation fieldFormation;
        bool FieldChoosing=>fieldMembers!=null;
        float markerRefresh;long selectedSquad;float lastTap=-1;Vector2 lastScreen;FieldFormation squadFormation;
        RectTransform markerRoot;readonly Dictionary<long,Button> squadMarkers=new Dictionary<long,Button>();
        readonly Dictionary<long,List<GuardService.Soldier>> visibleSquads=new Dictionary<long,List<GuardService.Soldier>>();
        
        bool guardZoning,scoutChoosing; WarriorKind guardKind;
        bool ChoosingZone=>zoning!=null||guardZoning||scoutChoosing||FieldChoosing;
        Vector2Int? first;
        Vector2 press; bool tracking, blocked, touchSequence=false;
        float refresh; string feedback="";
        CellSelectionVisual selection; 
        public static void Ensure(Canvas canvas,WorldGrid grid,Camera cam)
        {
            if(!canvas||grid.Nature==null||grid.Workers==null||canvas.GetComponentInChildren<NatureContextUI>(true))return;
            var go=new GameObject("World_Context",typeof(RectTransform));go.transform.SetParent(canvas.transform,false);
            var ui=go.AddComponent<NatureContextUI>();ui.Init(grid,cam);
        }
        void Init(WorldGrid world,Camera camera)
        {
            instance=this;grid=world;cam=camera;font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var rt=(RectTransform)transform;
            panel=Make("Panel",rt,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            MobileUI.Skin(panel.gameObject.AddComponent<Image>()).color=ContextColor;
            title=Label("Title",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,34);title.fontStyle=FontStyle.Bold;
            closeButton=ButtonAt("Close",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,"×",()=>{PointerUI.ConsumeModalRelease();Close();},out var closeLabel);closeLabel.fontSize=38;closeLabel.resizeTextMaxSize=38;
            artwork=Make("BuildingArtwork",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            var imageRect=Make("Icon",artwork,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);artImage=imageRect.gameObject.AddComponent<Image>();artImage.preserveAspect=true;artImage.raycastTarget=false;
            var rawRect=Make("ModelPreview",artwork,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);artRaw=rawRect.gameObject.AddComponent<RawImage>();artRaw.raycastTarget=false;
            var aspect=rawRect.gameObject.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=1;
            artFallback=Label("Fallback",artwork,Vector2.zero,Vector2.one,new Vector2(12,12),new Vector2(-12,-12),26);
            baseAtlas=Resources.Load<Texture2D>("BuildingCardAtlas");levelAtlas=Resources.Load<Texture2D>("BuildingContextAtlas");wallL3Preview=Resources.Load<Texture2D>("WallL3Preview");advancedAtlas=Resources.Load<Texture2D>("TowerRoadL3Atlas");textileAtlas=Resources.Load<Texture2D>("TextileAtlas");scoutTradeAtlas=Resources.Load<Texture2D>("ScoutTradeAtlas");
            summaryArea=Make("BuildingSummary",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            summary=Label("Summary",summaryArea,Vector2.zero,Vector2.one,new Vector2(8,6),new Vector2(-8,-6),29);summary.fontStyle=FontStyle.Bold;summary.alignment=TextAnchor.UpperLeft;
            costArea=Make("UpgradeCosts",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            costCaption=Label("Caption",costArea,new Vector2(0,.52f),Vector2.one,Vector2.zero,Vector2.zero,25);costCaption.text="Ресурсы для улучшения:";costCaption.alignment=TextAnchor.MiddleLeft;
            for(int i=0;i<UpgradeResourceIds.Length;i++)
            {
                var item=costItems[i]=Make("Cost_"+i,costArea,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
                var ir=Make("Icon",item,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(0,-18),new Vector2(36,18));
                var icon=ir.gameObject.AddComponent<Image>();icon.sprite=BuildPanel.CreateIconSprite(BuildPanel.CostIcon(UpgradeResourceIds[i]));icon.preserveAspect=true;icon.raycastTarget=false;
                costValues[i]=Label("Amount",item,Vector2.zero,Vector2.one,new Vector2(40,0),Vector2.zero,27);costValues[i].alignment=TextAnchor.MiddleLeft;costValues[i].fontStyle=FontStyle.Bold;
            }
            // Scroll body, not the header or action buttons; long production/upgrade information remains readable.
            detailViewport=Make("DetailViewport",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            var scrollBg=detailViewport.gameObject.AddComponent<Image>();scrollBg.color=Color.clear;scrollBg.raycastTarget=true;detailViewport.gameObject.AddComponent<RectMask2D>();
            detailScroll=detailViewport.gameObject.AddComponent<ScrollRect>();detailScroll.horizontal=false;detailScroll.vertical=true;detailScroll.movementType=ScrollRect.MovementType.Clamped;detailScroll.viewport=detailViewport;
            detailContent=Make("DetailContent",detailViewport,new Vector2(0,1),Vector2.one,Vector2.zero,Vector2.zero);detailContent.pivot=new Vector2(.5f,1);detailContent.anchoredPosition=Vector2.zero;
            details=Label("Details",detailContent,Vector2.zero,Vector2.one,new Vector2(0,4),new Vector2(-4,-4),26);details.alignment=TextAnchor.UpperLeft;details.resizeTextForBestFit=false;details.horizontalOverflow=HorizontalWrapMode.Wrap;details.verticalOverflow=VerticalWrapMode.Overflow;
            detailScroll.content=detailContent;
            stockTable=Make("DepotInventory",detailContent,new Vector2(0,1),Vector2.one,Vector2.zero,Vector2.zero);
            stockHeader=Label("Capacity",stockTable,new Vector2(0,1),Vector2.one,new Vector2(0,-38),Vector2.zero,25);stockHeader.alignment=TextAnchor.MiddleLeft;stockHeader.fontStyle=FontStyle.Bold;
            var header=Make("Header",stockTable,new Vector2(0,1),Vector2.one,new Vector2(0,-73),new Vector2(0,-38));header.gameObject.AddComponent<Image>().color=MobileUI.Well;
            var hName=Label("Resource",header,Vector2.zero,new Vector2(.66f,1),new Vector2(7,0),Vector2.zero,22);hName.text="Ресурс";hName.alignment=TextAnchor.MiddleLeft;
            var hAmount=Label("Amount",header,new Vector2(.66f,0),Vector2.one,Vector2.zero,new Vector2(-7,0),22);hAmount.text="Количество";hAmount.alignment=TextAnchor.MiddleRight;
            for(int i=0;i<stockValues.Length;i++)
            {
                float y=73+i*34;var row=Make("Stock_"+ResourceStock.MaterialIds[i],stockTable,new Vector2(0,1),Vector2.one,new Vector2(0,-y-33),new Vector2(0,-y));row.gameObject.AddComponent<Image>().color=i%2==0?MobileUI.Surface:MobileUI.Panel;
                var label=Label("Name",row,Vector2.zero,new Vector2(.70f,1),new Vector2(7,0),Vector2.zero,22);label.text=ResourceStock.Name(ResourceStock.MaterialIds[i]);label.alignment=TextAnchor.MiddleLeft;
                stockValues[i]=Label("Value",row,new Vector2(.70f,0),Vector2.one,Vector2.zero,new Vector2(-7,0),22);stockValues[i].alignment=TextAnchor.MiddleRight;
            }
            stockTable.gameObject.SetActive(false);
            staffRow=Make("StaffControls",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            staffMinus=ButtonAt("Minus",staffRow,Vector2.zero,new Vector2(.18f,1),Vector2.zero,new Vector2(-4,0),"−",()=>ChangeStaff(-1),out _);
            staffLabel=Label("Staff",staffRow,new Vector2(.18f,0),new Vector2(.82f,1),Vector2.zero,Vector2.zero,25);
            staffPlus=ButtonAt("Plus",staffRow,new Vector2(.82f,0),Vector2.one,new Vector2(4,0),Vector2.zero,"+",()=>ChangeStaff(1),out _);
            staffRow.gameObject.SetActive(false);
            branchRow=Make("TowerBranches",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            for(int i=0;i<3;i++)
            {
                var branch=(TowerBranch)(i+1);
                branchButtons[i]=ButtonAt("Branch_"+branch,branchRow,new Vector2(i/3f,0),new Vector2((i+1)/3f,1),new Vector2(2,0),new Vector2(-2,0),TowerCombat.Name(branch),()=>{selectedBranch=branch;Refresh();},out _);
            }
            branchRow.gameObject.SetActive(false);
            action=ButtonAt("Action",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,"",OnAction,out actionLabel);
            levelButton=ButtonAt("LevelUp",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,"Улучшить",()=>{
                if(!building||!building.IsComplete||ChoosingZone||confirmDemolition)return;
                upgradePage=true;selectedBranch=TowerBranch.None;Refresh();
            },out levelLabel);
            levelButton.gameObject.SetActive(false);
            secondary=ButtonAt("Secondary",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,"",OnSecondary,out secondaryLabel);
            ordersButton=ButtonAt("FieldOrders",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,"Собрать отряд",OpenFieldOrders,out _);
            ordersButton.targetGraphic.color=MobileUI.Surface;ordersButton.gameObject.SetActive(false);
            editRow=Make("BuildingEdit",panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            demolishButton=ButtonAt("Demolish",editRow,Vector2.zero,new Vector2(.5f,1),Vector2.zero,new Vector2(-2,0),"Снести",BeginDemolish,out demolishLabel);
            moveButton=ButtonAt("Move",editRow,new Vector2(.5f,0),Vector2.one,new Vector2(2,0),Vector2.zero,"Перенести",BeginMove,out moveLabel);
            InstallToolbarIcon(demolishButton,demolishLabel,13,true);InstallToolbarIcon(moveButton,moveLabel,14,true);InstallToolbarIcon(closeButton,closeLabel,15,false);
            divider=Rule("ColumnDivider");titleRule=Rule("TitleDivider");summaryRule=Rule("SummaryDivider");headerRule=Rule("HeaderDivider");
            editRow.gameObject.SetActive(false);grid.BuildingPlaced+=OnPlaced;
            selection=new CellSelectionVisual(grid);

            
            markerRoot=Make("FieldSquadMarkers",rt.parent,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);markerRoot.SetSiblingIndex(rt.GetSiblingIndex());
            panel.gameObject.SetActive(false);
        }
        internal static bool BeginFieldOrder(WorldGrid world,PlacedBuilding source,IReadOnlyList<BarracksRoster.Warrior> members,bool defend,FieldFormation formation=FieldFormation.Free)
        {
            var ui=instance;if(!ui||ui.grid!=world||!source||world.IsPaused||BuildingDrag.Active||PlacementConfirmation.IsPending)return false;
            ui.Close();ui.building=source;ui.fieldMembers=new List<BarracksRoster.Warrior>(members);ui.fieldFormation=formation;
            ui.tracking=false;ui.ordersButton.gameObject.SetActive(false);ui.panel.gameObject.SetActive(true);ui.editRow.gameObject.SetActive(false);ui.staffRow.gameObject.SetActive(false);ui.branchRow.gameObject.SetActive(false);
            ui.title.text="Отряд · "+members.Count;
            ui.lastTap=-1;ui.details.text="Дважды нажмите на точку назначения.";
            ui.action.gameObject.SetActive(true);ui.action.interactable=true;ui.actionLabel.text="Отменить выбор";ui.secondary.gameObject.SetActive(false);ui.grid.ShowGrid(true);ui.LayoutContext();ui.ResizeDetails();return true;
        }
        void OpenSquad(long id)
        {
            if(grid.IsPaused||grid.Economy.GameOver||ChoosingZone||BuildingDrag.Active||PlacementConfirmation.IsPending||grid.Guards.Squad(id).Count==0)return;
            Close();selectedSquad=id;squadFormation=grid.Guards.Squad(id)[0].Formation;tracking=false;panel.gameObject.SetActive(true);Refresh();
        }

        void RefreshSquad()
        {
            var members=grid.Guards.Squad(selectedSquad);if(members.Count==0){Close();return;}
            title.text="Отряд №"+selectedSquad;
            details.text="Дважды нажмите на точку назначения.";
            action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Строй · "+FormationLayout.Name(squadFormation);
            secondary.gameObject.SetActive(true);secondary.interactable=true;secondaryLabel.text="Отозвать в казарму";
        }
        void UpdateSquadMarkers(bool allowed)
        {
            if(!markerRoot)return;
            if(markerRoot.gameObject.activeSelf!=allowed)markerRoot.gameObject.SetActive(allowed);
            if(!allowed)return;
            foreach(var group in visibleSquads.Values)group.Clear();
            foreach(var s in grid.Guards.Soldiers)if(GuardService.IsCommandable(s)&&s.Body&&s.Body.activeInHierarchy)
            {if(!visibleSquads.TryGetValue(s.FormationGroup,out var members)){members=new List<GuardService.Soldier>();visibleSquads.Add(s.FormationGroup,members);}members.Add(s);}
            foreach(var pair in squadMarkers)if(!visibleSquads.TryGetValue(pair.Key,out var set)||set.Count==0)pair.Value.gameObject.SetActive(false);
            var canvas=markerRoot.GetComponentInParent<Canvas>();var uiCamera=canvas&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            foreach(var pair in visibleSquads)
            {
                if(pair.Value.Count==0)continue;
                var center=Vector3.zero;foreach(var s in pair.Value)center+=s.Body.transform.position;center=center/pair.Value.Count+Vector3.up*grid.cellSize*1.52f;
                var screen=cam.WorldToScreenPoint(center);bool on=screen.z>0&&Screen.safeArea.Contains(new Vector2(screen.x,screen.y));
                if(!squadMarkers.TryGetValue(pair.Key,out var button)){
                    long id=pair.Key;button=ButtonAt("Squad_"+id,markerRoot,new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero,"",()=>OpenSquad(id),out var count);squadMarkers[id]=button;
                    var icon=Make("Portrait",button.transform,new Vector2(.04f,.04f),new Vector2(.76f,.96f),Vector2.zero,Vector2.zero).gameObject.AddComponent<RawImage>();
                    icon.texture=Resources.Load<Texture2D>("RecruitmentIcons");icon.uvRect=RecruitmentUI.UV(pair.Value[0].Kind,RecruitmentSymbol.Warrior);icon.raycastTarget=false;
                    count.rectTransform.anchorMin=new Vector2(.61f,0);count.rectTransform.anchorMax=new Vector2(1,.58f);count.rectTransform.offsetMin=count.rectTransform.offsetMax=Vector2.zero;
                    count.transform.SetAsLastSibling();count.fontStyle=FontStyle.Bold;count.fontSize=24;count.color=MobileUI.Accent;
                }
                button.gameObject.SetActive(on);if(!on)continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(markerRoot,new Vector2(screen.x,screen.y),uiCamera,out var local);
                var rect=new Rect(local.x-39,local.y-29,78,58);
                var rt=(RectTransform)button.transform;rt.sizeDelta=rect.size;rt.anchoredPosition=rect.center-markerRoot.rect.center;button.targetGraphic.color=pair.Key==selectedSquad?new Color(.25f,.53f,.23f,.98f):new Color(.16f,.32f,.48f,.94f);
                var num=button.GetComponentInChildren<Text>();if(num.text!=pair.Value.Count.ToString())num.text=pair.Value.Count.ToString();
            }
            // Remove dead/returned squads rather than keep unused UI objects indefinitely.
            if(Time.unscaledTime>=markerRefresh){
                markerRefresh=Time.unscaledTime+1;var stale=new List<long>();
                foreach(var pair in squadMarkers)if(grid.Guards.Squad(pair.Key).Count==0)stale.Add(pair.Key);
                foreach(long id in stale){Destroy(squadMarkers[id].gameObject);squadMarkers.Remove(id);visibleSquads.Remove(id);}
            }
        }
        void LateUpdate()
        {
            UpdateSquadMarkers(cam&&!PointerUI.WorldBlocked(grid)&&!ChoosingZone&&!BuildingDrag.Active&&!PlacementConfirmation.IsPending&&!confirmDemolition);
        }
        void Update()
        {
            bool ready=cam&&!PointerUI.WorldBlocked(grid);
            if(!ready){tracking=false;return;}
            if(selectedSquad>0&&grid.Guards.Squad(selectedSquad).Count==0){Close();return;}
            if(FieldChoosing&&(!building||!building.IsComplete)){Close();return;}
            if(scoutChoosing&&(!building||!grid.Workers.ScoutReady(building))){CancelZone();if(building){feedback="Разведчик недоступен";Refresh();}else Close();}
            if(PlacementConfirmation.IsPending){if(panel.gameObject.activeSelf)Close();ReadTap();return;}
            if(BuildingDrag.Active&&(ChoosingZone||selectedSquad>0||plot.HasValue||confirmDemolition)){Close();feedback="Выбор отменён";}
            if(BuildingDrag.Active){tracking=false;selection.Hide();return;}
            ReadTap();
            refresh-=Time.unscaledDeltaTime;if(refresh>0)return;refresh=.15f;
            if(!ChoosingZone&&node!=null&&!grid.Nature.Contains(node)){node=null;selection.Hide();panel.gameObject.SetActive(false);}
            if(panel.gameObject.activeSelf&&selectedSquad==0&&node==null&&!plot.HasValue&&!inspectedUnit&&(!building||!building.gameObject.activeSelf)){Close();return;}
            if(panel.gameObject.activeSelf&&!ChoosingZone){Refresh();if(building&&!confirmDemolition)details.text=(building.NeedsRepair&&!building.IsUpgrading?(grid.RaidActive?"Ремонт после рейда\n":building.RepairMaterials==null?"Ожидает ремонта\n":building.RepairMaterials.Ready?$"Ремонт: {Mathf.CeilToInt(building.RepairRemaining/grid.Economy.Research.ConstructionSpeed)} сек.\n":building.RepairMaterials.Summary(grid.Stock)+"\n"):"")+(BuildingEntrances.RequiresEntrance(building.Definition)&&!grid.EntrancesClear(building.Definition,building.Anchor,building.QuarterTurns,building)?"Вход перекрыт: освободите полосу\n":"")+details.text;}
            if(panel.gameObject.activeSelf&&building&&!ChoosingZone&&!string.IsNullOrEmpty(feedback)&&building.Definition!=grid.townHall)
                details.text+="\n"+feedback;
            if(panel.gameObject.activeSelf){if(ChoosingZone)LayoutContext();ResizeDetails();}
        }
        void InstallToolbarIcon(Button button,Text label,int index,bool caption)
        {
            if(!levelAtlas)return;
            var r=Make("ActionIcon",button.transform,new Vector2(.20f,caption ? .30f : .18f),new Vector2(.80f,.94f),Vector2.zero,Vector2.zero);
            var image=r.gameObject.AddComponent<RawImage>();image.texture=levelAtlas;image.uvRect=new Rect((index%4)/4f,(3-index/4)/4f,.25f,.25f);image.raycastTarget=false;
            if(caption){label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=new Vector2(1,.30f);label.rectTransform.offsetMin=Vector2.zero;label.rectTransform.offsetMax=Vector2.zero;label.fontSize=16;label.resizeTextMinSize=10;label.resizeTextMaxSize=16;}
            else label.enabled=false;
        }
        RectTransform Rule(string name)
        {
            var r=Make(name,panel,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);var image=r.gameObject.AddComponent<Image>();image.color=LineColor;image.raycastTarget=false;return r;
        }
        static void SetRect(RectTransform r,float x0,float y0,float x1,float y1)
        {
            r.anchorMin=r.anchorMax=Vector2.zero;r.pivot=Vector2.zero;
            r.anchoredPosition=new Vector2(x0,y0);r.sizeDelta=new Vector2(Mathf.Max(0,x1-x0),Mathf.Max(0,y1-y0));
        }
        static void SetVisible(Component c,bool visible){if(c.gameObject.activeSelf!=visible)c.gameObject.SetActive(visible);}
        void LayoutContext()
        {
            var root=(RectTransform)transform;var parent=root.parent as RectTransform;if(!parent)return;
            var size=parent.rect.size;var screen=new Vector2(UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);var safe=UnityEngine.Device.Screen.safeArea;
            if(size.x<=0||size.y<=0||screen.x<=0||screen.y<=0)return;
            if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,screen.x,screen.y);
            float left=Mathf.Clamp01(safe.xMin/screen.x)*size.x,right=(1-Mathf.Clamp01(safe.xMax/screen.x))*size.x;
            float top=(1-Mathf.Clamp01(safe.yMax/screen.y))*size.y+BuildPanel.HudHeight,bottom=Mathf.Clamp01(safe.yMin/screen.y)*size.y;
            bool full=building&&node==null&&!plot.HasValue&&!ChoosingZone&&!inspectedUnit;
            float availableW=Mathf.Max(1,size.x-left-right),availableH=Mathf.Max(1,size.y-top-bottom);
            bool tall=availableH>availableW;
            float w=full?Mathf.Min(availableW*(tall?.98f:.69f),890):Mathf.Min(390,availableW*(tall?.88f:.43f));
            float h=full?Mathf.Min(availableH*(tall?.54f:.89f),635):Mathf.Min(availableH*.62f,385);
            bool command=selectedSquad>0||ChoosingZone;
            if(!full){w=Mathf.Min(480,availableW*.90f);h=Mathf.Min(availableH-8,command?235:inspectedUnit?206:plot.HasValue?188:node!=null&&node.Definition.kind==NatureKind.Bush?149:node!=null&&WorkerService.IsHarvestable(node)?198:255);}
            h=Mathf.Max(1,h);float x=tall?left+(availableW-w)*.5f:left+10;
            float baseY=bottom+(tall?10:(availableH-h)*.5f);if(!full){x=left+(availableW-w)*.5f;baseY=command?bottom+5:bottom+(availableH+BuildPanel.HudHeight-h)*.5f;}
            SetRect(root,x,baseY,x+w,baseY+h);
            bool selectionChanged=lastFull!=full||lastArtBuilding!=building||lastUpgrade!=upgradePage||lastConfirm!=confirmDemolition;
            if(full&&selectionChanged)transform.SetAsLastSibling();
            lastFull=full;lastUpgrade=upgradePage;lastConfirm=confirmDemolition;
            SetVisible(artwork,full);SetVisible(summaryArea,full);SetVisible(divider,full);SetVisible(titleRule,full);SetVisible(summaryRule,full);SetVisible(headerRule,full);
            bool canLevel=full&&building.IsComplete&&!upgradePage&&!confirmDemolition;
            levelButton.gameObject.SetActive(canLevel);
            if(canLevel)
            {
                levelButton.interactable=building.IsUpgrading||building.NextUpgrade!=null;
                levelLabel.text=building.IsUpgrading?"Ход работ":building.NextUpgrade==null?"Уровень 5":$"Улучшить   ↑ {building.Level+1}";
            }
            bool showCosts=upgradePage&&full&&building.IsComplete&&!building.IsUpgrading&&!confirmDemolition&&building.NextUpgrade!=null;
            SetVisible(costArea,showCosts);
            float header=Mathf.Min(82,h*.16f),btnH=Mathf.Min(64,h*.12f),gap=5;
            float col=full?w*.285f:0;
            if(!full){header=Mathf.Min(61,h*.32f);btnH=Mathf.Min(60,h*.26f);}
            float closeW=Mathf.Min(header,w*.18f);
            SetRect(closeButton.transform as RectTransform,w-closeW,h-closeW,w,h);
            if(full)
            {
                SetRect(title.rectTransform,8,h-header,col-8,h);
                float summaryH=Mathf.Min(132,h*.26f);
                SetRect(artwork,10,summaryH+8,col-10,h-header-8);
                SetRect(summaryArea,8,4,col-8,summaryH);
                SetRect(divider,col-1,0,col+1,h);SetRect(titleRule,0,h-header-1,col,h-header+1);
                SetRect(summaryRule,0,summaryH,col,summaryH+2);SetRect(headerRule,col,h-header-1,w,h-header+1);
                float edits=editRow.gameObject.activeSelf?Mathf.Min(158,(w-col)*.34f):0;
                SetRect(editRow,w-closeW-edits,h-header,w-closeW,h);
                moveLabel.text="Перенести";demolishLabel.text="Снести";
                // Header is reserved for upgrade/back; zone selection stays in the footer.
                if(canLevel)SetRect((RectTransform)levelButton.transform,col+6,h-header+4,w-closeW-edits-5,h-4);
                bool headerSecondary=secondary.gameObject.activeSelf&&(confirmDemolition||upgradePage);
                if(headerSecondary)SetRect(secondary.transform as RectTransform,col+4,h-header+4,w-closeW-edits-4,h-4);
                float y=8;
                if(action.gameObject.activeSelf)
                {
                    if(ordersButton.gameObject.activeSelf)
                    {
                        float mid=(col+w)*.5f;
                        SetRect(action.transform as RectTransform,col+10,y,mid-3,y+btnH);
                        SetRect(ordersButton.transform as RectTransform,mid+3,y,w-10,y+btnH);
                    }
                    else SetRect(action.transform as RectTransform,col+10,y,w-10,y+btnH);
                    y+=btnH+gap;
                }
                if(branchRow.gameObject.activeSelf){SetRect(branchRow,col+10,y,w-10,y+btnH);y+=btnH+gap;}
                if(staffRow.gameObject.activeSelf){SetRect(staffRow,col+10,y,w-10,y+btnH);y+=btnH+gap;}
                if(secondary.gameObject.activeSelf&&!headerSecondary){SetRect(secondary.transform as RectTransform,col+10,y,w-10,y+btnH);y+=btnH+gap;}
                float bodyTop=h-header-8;
                if(showCosts)
                {
                    float costH=Mathf.Min(86,h*.18f);SetRect(costArea,col+12,bodyTop-costH,w-12,bodyTop);
                    UpdateCosts();bodyTop-=costH+6;
                }
                SetRect(detailViewport,col+12,y,w-12,Mathf.Max(y+1,bodyTop));details.fontSize=22;
                UpdateArtwork();UpdateSummary();
            }
            else
            {
                SetRect(title.rectTransform,8,h-header,w-closeW-4,h);float y=8;
                if(action.gameObject.activeSelf){SetRect(action.transform as RectTransform,8,y,w-8,y+btnH);y+=btnH+gap;}
                if(secondary.gameObject.activeSelf){SetRect(secondary.transform as RectTransform,8,y,w-8,y+btnH);y+=btnH+gap;}
                if(staffRow.gameObject.activeSelf){SetRect(staffRow,8,y,w-8,y+btnH);y+=btnH+gap;}
                SetRect(detailViewport,10,y,w-10,Mathf.Max(y+1,h-header-5));details.fontSize=22;
                lastArtBuilding=null;lastArtLevel=-1;
            }
            if(selectionChanged){detailScroll.StopMovement();detailContent.anchoredPosition=Vector2.zero;}
        }
        void UpdateCosts()
        {
            var u=building.NextUpgrade;if(u==null)return;
            var costs=u.Costs();int Amount(int i)=>costs.TryGetValue(UpgradeResourceIds[i],out int amount)?amount:0;
            int count=0;for(int i=0;i<UpgradeResourceIds.Length;i++)if(Amount(i)>0)count++;
            int slot=0;float w=costArea.rect.width;
            for(int i=0;i<UpgradeResourceIds.Length;i++)
            {
                SetVisible(costItems[i],Amount(i)>0);if(Amount(i)<=0)continue;
                float cell=w/Mathf.Max(1,count);SetRect(costItems[i],slot*cell,0,(slot+1)*cell-4,costArea.rect.height*.52f);slot++;
                costValues[i].fontSize=count>3?19:27;costValues[i].text=Amount(i).ToString();costValues[i].color=grid.Stock.Get(UpgradeResourceIds[i])>=Amount(i)?Color.white:new Color(1,.48f,.42f);
            }
        }
        static readonly string[] SunvaleKeys={"academy", "armorsmith", "bakery", "barracks", "bench", "blacksmith", "clinic", "farm", "flowerbed", "forester", "grain_field", "grain_mill", "griffin_mine", "griffin_press", "house", "iron_mine", "iron_smelter", "lumberjack", "outpost", "palisade", "road", "sawmill", "scout_tent", "sheep_farm", "spinnery", "statue", "stone_workshop", "stonecutter", "tavern", "town_hall", "trading_post", "treasury", "warehouse", "watchtower", "weaponsmith", "weavery", "well", "wolf_pit", "wooden_gate", "worker_hut"};
        static Texture2D sunvaleLevels;
        void UpdateArtwork()
        {
            if(lastArtBuilding==building&&lastArtLevel==building.Level)return;
            lastArtBuilding=building;lastArtLevel=building.Level;
            var def=building.Definition;string key=def.id+"_"+building.Level;
            int modelIndex=System.Array.IndexOf(SunvaleKeys,def.id);
            if(!sunvaleLevels)sunvaleLevels=Resources.Load<Texture2D>("SunvaleLevels");
            if(sunvaleLevels && modelIndex>=0 && building.Level>=1 && building.Level<=5 && !building.IsSpecialized)
            {
                int frame=modelIndex*5+building.Level-1;
                artRaw.enabled=true;artImage.enabled=false;artFallback.gameObject.SetActive(false);
                artRaw.texture=sunvaleLevels;
                artRaw.uvRect=new Rect(frame%15/15f,(13-frame/15)/14f,1f/15,1f/14);
                return;
            }
            int scoutTrade=System.Array.IndexOf(BuildPanel.ScoutTradeIds,def.id);
            if(scoutTrade>=0&&scoutTradeAtlas){artRaw.enabled=true;artImage.enabled=false;artFallback.gameObject.SetActive(false);artRaw.texture=scoutTradeAtlas;artRaw.uvRect=new Rect(scoutTrade*.5f,0,.5f,1);return;}
            int textile=System.Array.IndexOf(BuildPanel.TextileIds,def.id);
            if(textile>=0&&textileAtlas){artRaw.enabled=true;artImage.enabled=false;artFallback.gameObject.SetActive(false);artRaw.texture=textileAtlas;artRaw.uvRect=new Rect(textile%2*.5f,(1-textile/2)*.5f,.5f,.5f);return;}
            if(key=="palisade_3"&&wallL3Preview)
            {artRaw.enabled=true;artImage.enabled=false;artFallback.gameObject.SetActive(false);artRaw.texture=wallL3Preview;artRaw.uvRect=new Rect(0,0,1,1);return;}
            if(advancedAtlas&&(building.IsSpecialized||key=="road_3"))
            {
                int tile=building.IsSpecialized?(int)building.Specialization-1:3;
                artRaw.enabled=true;artImage.enabled=false;artFallback.gameObject.SetActive(false);artRaw.texture=advancedAtlas;artRaw.uvRect=new Rect((tile%2)*.5f,(1-tile/2)*.5f,.5f,.5f);return;
            }
            int extra=System.Array.IndexOf(ExtraPreviews,key);
            if(extra<0&&def==grid.townHall)extra=0;
            int index=System.Array.IndexOf(BuildPanel.ThumbnailIds,def.id);
            bool advanced=levelAtlas&&extra>=0,baseImage=baseAtlas&&index>=0;
            artRaw.enabled=advanced||(!def.icon&&baseImage);artImage.enabled=!artRaw.enabled&&def.icon;
            artFallback.gameObject.SetActive(!artRaw.enabled&&!artImage.enabled);
            if(advanced){artRaw.texture=levelAtlas;artRaw.uvRect=new Rect((extra%4)/4f,(3-extra/4)/4f,.25f,.25f);}
            else if(baseImage){artRaw.texture=baseAtlas;artRaw.uvRect=new Rect((index%6)/6f,(3-index/6)/4f,1f/6f,1f/4f);}
            artImage.sprite=def.icon;artFallback.text=def.displayName;
        }
        static readonly string[] ExtraPreviews={"town_hall_1","house_2","house_3","house_4","house_5","farm_2","lumberjack_2","stonecutter_2","warehouse_2","watchtower_2","palisade_2","wooden_gate_2","road_2"};
        void UpdateSummary()
        {
            var def=building.Definition;
            if(!building.IsComplete){summary.text="Строительство\n"+$"{building.Footprint.x} × {building.Footprint.y} клетки\nПрочность: {Mathf.CeilToInt(building.Health)}/{Mathf.CeilToInt(building.MaxHealth)} HP";return;}
            string value=building.HousingCapacity>0?$"Жителей: {grid.Economy.Occupants(building)}/{building.HousingCapacity}":def.workerSlots>0?$"Работников: {grid.Workers.Staff(building)}/{def.workerSlots}":building.Roster!=null?$"Воинов: {building.Roster.Count}/{building.Roster.Capacity}":def.outpostCapacity>0||building.GarrisonCapacity>0?$"Гарнизон: {grid.Guards.Count(building)}/{Mathf.Max(building.PostCapacity,building.GarrisonCapacity)}":building.StorageCapacity>0?$"Вместимость: {building.StorageCapacity}":$"Размер: {building.Footprint.x} × {building.Footprint.y}";
            summary.text=value+$"\nПрочность: {Mathf.CeilToInt(building.Health)}/{Mathf.CeilToInt(building.MaxHealth)} HP";
            if(grid.Economy.Research.BuildingDamageMultiplier(building.Definition.defenseKind)<1f)summary.text+="\nИнженерия укреплений: −15% входящего урона";
        }
        void ResizeDetails()
        {
            float textHeight=details.preferredHeight+12;
            var depot=building&&building.IsComplete&&!confirmDemolition&&!ChoosingZone&&(building.Definition!=grid.townHall||upgradePage&&building.NextUpgrade==null)&&(!upgradePage||building.NextUpgrade==null&&!building.IsUpgrading)?grid.Stock.AtDepot(building):null;
            bool show=depot!=null;stockTable.gameObject.SetActive(show);
            if(show)
            {
                stockHeader.text=$"Местный склад: {depot.Used}/{depot.Capacity}";
                for(int i=0;i<stockValues.Length;i++)stockValues[i].text=depot.GetExact(ResourceStock.MaterialIds[i]).ToString("0.##");
                stockTable.offsetMin=new Vector2(0,-textHeight-73-stockValues.Length*34);stockTable.offsetMax=new Vector2(-4,-textHeight);
            }
            float height=Mathf.Max(detailViewport.rect.height,textHeight+(show?77+stockValues.Length*34:0));
            if(Mathf.Abs(detailContent.sizeDelta.y-height)>.5f)detailContent.sizeDelta=new Vector2(0,height);
        }
        void ReadTap()
        {
            Vector2 p=default;bool down=false,held=false,up=false,multi=false;
#if ENABLE_INPUT_SYSTEM
            var ts=Touchscreen.current;
            if(ts!=null)
            {
                int count=0;foreach(var t in ts.touches)if(t.press.isPressed)count++;
                var t0=ts.primaryTouch;bool active=t0.press.isPressed||t0.press.wasReleasedThisFrame||count>0;
                if(active||touchSequence)
                {
                    touchSequence=active; p=t0.position.ReadValue();down=t0.press.wasPressedThisFrame;held=t0.press.isPressed;up=t0.press.wasReleasedThisFrame;multi=count>1;
                    if(!active){tracking=false;return;}
                }
                else ReadMouse(out p,out down,out held,out up);
            }else ReadMouse(out p,out down,out held,out up);
#elif ENABLE_LEGACY_INPUT_MANAGER
            if(UnityEngine.Input.touchCount>0)
            {var t=UnityEngine.Input.GetTouch(0);p=t.position;down=t.phase==TouchPhase.Began;up=t.phase==TouchPhase.Ended;held=!up;multi=UnityEngine.Input.touchCount>1||t.phase==TouchPhase.Canceled;}
            else {p=UnityEngine.Input.mousePosition;down=UnityEngine.Input.GetMouseButtonDown(0);held=UnityEngine.Input.GetMouseButton(0);up=UnityEngine.Input.GetMouseButtonUp(0);}
#endif
            if(down){press=p;tracking=true;blocked=PointerUI.IsOver(p)||BuildingDrag.Active;}
            if(!tracking)
            {
                // Mouse hover previews the second corner. On Android, preview on the second touch.
                if(!Application.isMobilePlatform&&ChoosingZone&&first.HasValue&&!touchSequence&&!multi&&!held&&!PointerUI.IsOver(p))
                {
#if ENABLE_INPUT_SYSTEM
                    if(Mouse.current!=null&&(Touchscreen.current==null||!Touchscreen.current.primaryTouch.press.isPressed)) PreviewZone(p);
#elif ENABLE_LEGACY_INPUT_MANAGER
                    if(UnityEngine.Input.touchCount==0) PreviewZone(p);
#endif
                }
                return;
            }
            float threshold=PointerUI.DragThresholdPixels;
            if(multi||BuildingDrag.Active||(p-press).sqrMagnitude>threshold*threshold)blocked=true;
            if(!blocked&&ChoosingZone&&first.HasValue&&held&&!PointerUI.IsOver(p))PreviewZone(p);
            if(up){tracking=false;if(!blocked&&!PointerUI.IsOver(p))Tap(p);}
            else if(!held&&!down)tracking=false;
        }
#if ENABLE_INPUT_SYSTEM
        static void ReadMouse(out Vector2 p,out bool down,out bool held,out bool up)
        {var m=Mouse.current;p=m!=null?m.position.ReadValue():Vector2.zero;down=m!=null&&m.leftButton.wasPressedThisFrame;held=m!=null&&m.leftButton.isPressed;up=m!=null&&m.leftButton.wasReleasedThisFrame;}
#endif
        void Tap(Vector2 screen)
        {
            if(PlacementConfirmation.IsPending){PlacementConfirmation.MoveTo(screen);return;}
            if(!grid.TryGroundPoint(cam,screen,out var point))return;var cell=grid.Cell(point);
            if(confirmDemolition){CancelEdit();return;}
            grid.GetComponent<WallExtensionControls>()?.EndSession();
            if(selectedSquad>0||FieldChoosing)
            {
                if(Time.unscaledTime-lastTap>.42f||(screen-lastScreen).magnitude>Mathf.Max(28,Screen.width*.032f)){
                    lastTap=Time.unscaledTime;lastScreen=screen;
                    if(grid.Inside(cell))selection.Show(new RectInt(TerritoryService.AlignedAnchor(cell),TerritoryService.PlotFootprint),CellSelectionVisual.Source);
                    return;
                }
                lastTap=-1;
                if(!grid.IsExplored(cell)){TownShell.Toast("Выберите разведанную клетку.");return;}
                if(grid.Valley.Owns(cell)&&!grid.Valley.state.war){TownShell.Toast("Сначала объявите войну");return;}
                if(!grid.IsUnlocked(cell)&&grid.IsExplored(TerritoryService.AlignedAnchor(cell)+Vector2Int.one)&&grid.Nature.At(cell)?.Definition.kind!=NatureKind.BanditCamp)cell=TerritoryService.AlignedAnchor(cell)+Vector2Int.one;
                string msg;
                bool ok=selectedSquad>0?grid.Guards.RedirectSquad(selectedSquad,cell,1,squadFormation,out msg):
                    grid.Guards.SendFieldOrder(building,fieldMembers,cell,false,out msg,fieldFormation);
                if(ok){Close();SettlementSave.Write(grid,out _);}else TownShell.Toast(msg);
                return;
            }
            if(scoutChoosing)
            {
                if(grid.Workers.SendScout(building,cell,out var report)){CancelZone();feedback=report;Refresh();}else {feedback=report;details.text="Нажмите клетку за пределами владений.\n"+report;ResizeDetails();}return;
            }
            if(ChoosingZone)
            {
                if(!first.HasValue)
                {
                    if(!grid.IsUnlocked(cell)){feedback="Выберите открытую клетку";return;}
                    first=cell;selection.Show(new RectInt(cell,Vector2Int.one),guardZoning?GuardColor:CellSelectionVisual.Planting);details.text="Первый угол выбран.\nВыберите противоположный угол.";feedback="Выберите противоположный угол";return;
                }
                var rect=ZoneRect(first.Value,cell);
                ShowZoneCandidate(rect);
                if(!ZoneValid(rect)||(guardZoning?!grid.Guards.SetZone(building,rect):!grid.Workers.SetZone(zoning,rect))){feedback=guardZoning?"Зона охраны должна быть на открытой территории":"Зона должна быть открытой, не больше 10×10";return;}
                bool guard=guardZoning;var home=guard?building:zoning.Home;CancelZone();building=home;node=null;panel.gameObject.SetActive(true);feedback=guard?"Зона охраны назначена":"Зона посадки назначена";selection.Show(rect,guard?GuardColor:CellSelectionVisual.Planting);Refresh();return;
            }
            selectedSquad=0;detailScroll.StopMovement();detailContent.anchoredPosition=Vector2.zero;
            selectedBranch=TowerBranch.None;upgradePage=false;plot=null;node=null;building=null;inspectedUnit=null;selection.Hide();float best=float.PositiveInfinity;var ray=cam.ScreenPointToRay(screen);
            foreach(var n in grid.Nature.Nodes)if(n.Visual&&Hit(n.Visual,ray,ref best)){node=n;building=null;}
            var under=grid.BuildingAt(cell);
            foreach(var bld in grid.PlacedBuildings)if(bld){
                var id=bld.Definition.id;
                if((id=="farm"||id=="sheep_farm")&&under!=bld)continue;
                if(Hit(bld.gameObject,ray,ref best)){building=bld;node=null;}
            }
            if(under&&!under.Definition.isRoad){building=under;node=null;}
            inspectedUnit=UnitInspection.Pick(grid,ray,best);
            if(inspectedUnit){node=null;building=null;feedback="";panel.gameObject.SetActive(true);Refresh();return;}
            if(grid.Valley.Owns(cell)){Close();TownShell.Neighbor();return;}
            if(node==null&&!building){node=grid.Nature.At(cell);if(node!=null&&!node.Visual)node=null;if(node==null)building=under;}
            if(node!=null&&grid.Nature.CampDiscovered(node)&&BanditCampUI.Open(grid,node)){Close();return;}
            // A visible locked object may be selected by its roof/canopy, not just ground.
            var landCell=cell;
            if(node!=null&&!grid.Nature.EntirelyOpen(node))
            {
                if(!grid.IsUnlocked(cell)&&grid.Inside(cell)&&grid.Visibility(cell.x,cell.y)==1)landCell=cell;
                else landCell=node.Anchor;
                if(grid.Territory.FindPlot(landCell).HasValue&&node.Definition.kind!=NatureKind.BanditCamp){SelectPlot(landCell);return;}
            }
            if(node==null&&!building)
            {
                if(grid.Inside(cell)&&!grid.IsUnlocked(cell)&&grid.Visibility(cell.x,cell.y)==1){SelectPlot(cell);return;}
                Close();return;
            }
            if(node!=null&&node.Definition.kind==NatureKind.BanditCamp&&grid.Nature.CampDiscovered(node)&&BanditCampUI.Open(grid,node)){Close();return;}
            feedback="";panel.gameObject.SetActive(true);
            Refresh();
        }
        void SelectPlot(Vector2Int cell)
        {
            plot=grid.Territory.FindPlot(cell);node=null;building=null;feedback="";
            if(!plot.HasValue){Close();feedback="Здесь нет свободного участка 3×3";return;}
            panel.gameObject.SetActive(true);selection.Show(new RectInt(plot.Value,TerritoryService.PlotFootprint),CellSelectionVisual.Territory);Refresh();
        }
        static bool Hit(GameObject go,Ray ray,ref float best)
        {bool hit=false;foreach(var r in go.GetComponentsInChildren<Renderer>())if(r.enabled&&!(r is LineRenderer)&&!(r is ParticleSystemRenderer)&&r.bounds.IntersectRay(ray,out float d)&&d<best){best=d;hit=true;}return hit;}
        static string Signed(int n)=>n>0?"+"+n:n.ToString();
        void ChangeStaff(int delta)
        {
            if(!building||node!=null||plot.HasValue||ChoosingZone)return;
            if((building.Definition.outpostCapacity>0||building.GarrisonCapacity>0)&&building.IsComplete)
            {bool ok=delta>0?grid.Guards.Assign(building,guardKind):grid.Guards.Unassign(building,guardKind);feedback=ok?"Гарнизон обновлён":"Нет доступного воина или свободного места";Refresh();return;}
            if(building.Definition==grid.townHall)
            {grid.Economy.SetRations((RationLevel)Mathf.Clamp((int)grid.Economy.Rations+delta,0,4));Refresh();return;}
            if(building.Definition.providesTaxOffice)
            {grid.Economy.SetTaxLevel((TaxLevel)Mathf.Clamp((int)grid.Economy.Taxes+delta,0,4));Refresh();return;}
            grid.Workers.SetDesiredStaff(building,building.DesiredStaff+delta);Refresh();
        }
        void Refresh()
        {
            RefreshContent();
            if(panel.gameObject.activeSelf){LayoutContext();ResizeDetails();}
        }
        void RefreshContent()
        {
            ordersButton.gameObject.SetActive(false);
            staffRow.gameObject.SetActive(false);
            branchRow.gameObject.SetActive(false);
            editRow.gameObject.SetActive(building&&node==null&&!plot.HasValue&&!confirmDemolition&&!ChoosingZone);
            if(building&&editRow.gameObject.activeSelf){moveButton.interactable=building.IsComplete&&!building.IsUpgrading&&!grid.RaidActive&&!building.Definition.isIronMine;demolishButton.interactable=!grid.RaidActive&&building.Definition!=grid.townHall;}
            if(selectedSquad>0){RefreshSquad();return;}
            if(inspectedUnit)
            {
                if(!UnitInspection.Describe(grid,inspectedUnit,out string unitTitle,out string unitDetails,out _)){Close();return;}
                title.text=unitTitle;details.text=unitDetails;
                secondary.gameObject.SetActive(false);action.gameObject.SetActive(false);return;
            }
            if(confirmDemolition)
            {
                if(!building){Close();return;}
                title.text="Снос: "+building.Definition.displayName;
                action.gameObject.SetActive(true);secondary.gameObject.SetActive(true);secondary.interactable=true;secondaryLabel.text="Отмена";
                string reason=grid.DemolitionBlock(building);details.text="Вернётся: "+PlacedBuilding.RefundLabel(grid.DemolitionRefund(building))+(reason==null?"\nСнос необратим":"\n"+reason);
                actionLabel.text="Подтвердить снос";action.interactable=reason==null;
                return;
            }
            if(plot.HasValue)
            {
                var result=grid.Territory.Check(plot.Value);
                title.text="Расширение территории";
                details.text=$"Цена · {grid.Territory.Price} золота";
                action.gameObject.SetActive(true);actionLabel.text="Купить участок";action.interactable=result==PlotResult.Available;
                secondary.gameObject.SetActive(false);return;
            }
            if(node!=null)
            {
                secondary.gameObject.SetActive(false);
                var d=node.Definition;title.text=node.DisplayName;
                bool open=grid.Nature.EntirelyOpen(node);details.text="";
                if(d.kind==NatureKind.Tree||d.kind==NatureKind.Stone)details.text=$"Запас · {node.Remaining}";
                if(d.kind==NatureKind.BanditCamp){bool discovered=grid.Nature.CampDiscovered(node);details.text=BanditExpedition.Description(node,grid);action.gameObject.SetActive(discovered);actionLabel.text="Выбрать отряд";action.interactable=discovered&&!grid.RaidActive&&!grid.IsPaused;return;}
                if(d.kind==NatureKind.IronDeposit){details.text+=$"\nЗапас руды: {node.Remaining}/{node.InitialStock}\nПостройте железную шахту на этой клетке. Требуется ратуша 2 ур.";action.gameObject.SetActive(false);return;}
                bool harvest=WorkerService.IsHarvestable(node);
                if(harvest)
                {

                    action.gameObject.SetActive(open);actionLabel.text=node.Priority?"Снять приоритет":"Приоритетная цель";
                    action.interactable=open;
                    return;
                }
                details.text=(d.kind==NatureKind.Ruin?"В древних руинах могут быть реликвии.\n":d.kind==NatureKind.Chest?"В сундуке могут быть сокровища.\n":"")+
                    (d.kind==NatureKind.Bush?"":$"Время · {Mathf.CeilToInt(grid.Workers.WorkRemaining(node))} с");
                action.gameObject.SetActive(open);
                actionLabel.text=d.kind==NatureKind.Bush?"Расчистить":d.kind==NatureKind.Ruin?"Отправить рабочего на раскопки":"Отправить рабочего";
                action.interactable=open&&!grid.Workers.BuilderAssigned(node)&&!node.Reserved&&grid.Workers.FreeBuilderCount>0;
                return;
            }
            if(!building)return;title.text=building.Definition.displayName;
            title.text+=$" · ур. {building.Level}";if(building.IsSpecialized)title.text+=" · "+TowerCombat.Name(building.Specialization);
            if(upgradePage&&building.IsComplete&&building.Definition.MaxLevel>building.Definition.BaseLevel)
            {ShowUpgrade();return;}
            if(!building.IsComplete)
            {
                moveButton.interactable=false;
                var materials=building.Materials;
                int staff=grid.Workers.SiteStaff(building);
                string phase=materials!=null&&!materials.Ready?(materials.WaitingForStock(grid.Stock)?"Доставка / ожидание ресурсов":"Доставка материалов"):staff>0?"Строительство / подход рабочего":"Ожидает строителя";
                details.text=$"{phase} · рабочих: {staff}\n"+(materials!=null&&!materials.Ready?materials.Summary(grid.Stock)+"\n":"")+$"Осталось работы: {Mathf.CeilToInt(building.ConstructionRemaining/grid.Economy.Research.ConstructionSpeed)} сек.\nГотовность: {(1-building.ConstructionRemaining/building.ConstructionDuration)*100:0}%";
                action.gameObject.SetActive(false);secondary.gameObject.SetActive(false);return;
            }
            var w=grid.Workers.ForBuilding(building);
            if(building.Definition==grid.townHall)
            {
                action.gameObject.SetActive(false);secondary.gameObject.SetActive(false);
                var e=grid.Economy;var level=e.Rations;
                staffRow.gameObject.SetActive(true);staffLabel.text=RationPolicy.Name(level);
                staffMinus.interactable=level!=RationLevel.VeryLow;staffPlus.interactable=level!=RationLevel.Double;
                details.text=$"Довольствие · {e.Happiness:0}%\nЖители · {e.Residents}/{e.HousingCapacity}     Свободно · {e.FreeResidents}\nЕда в минуту · {e.NextFoodDemand:0.#}     Содержание · {e.NextUpkeep}";
                action.gameObject.SetActive(true);actionLabel.text=$"Реликвии   {grid.Relics.Items.Count}/{grid.natureCatalog.relics.Length}";action.interactable=true;
                secondary.gameObject.SetActive(false);
                return;
            }
            var def=building.Definition;
            if(def.id==MerchantService.BuildingId)
            {details.text=grid.Merchant.Status(building);action.gameObject.SetActive(true);actionLabel.text="Торговать";action.interactable=grid.Merchant.Available(building);secondary.gameObject.SetActive(false);return;}
            if(building.Roster!=null)
            {
                details.text=$"В строю   {building.Roster.Count-building.Roster.Wounded}    Ранены   {building.Roster.Wounded}\nСвободно мест   {building.Roster.Free}    Резерв   {building.Roster.Recruitment.PendingCardCount}";
                action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Карточки воинов";ordersButton.gameObject.SetActive(true);ordersButton.interactable=true;ordersButton.GetComponentInChildren<Text>().text="Собрать отряд";secondary.gameObject.SetActive(true);secondary.interactable=true;secondaryLabel.text="Нанять воинов";return;
            }
            if(def.outpostCapacity>0)
            {
                var guards=grid.Guards;var zone=guards.Zone(building);
                details.text=$"Гарнизон: {guards.Count(building)}/{building.PostCapacity} · вне заставы: {guards.DeployedCount(building)} · ранены: {guards.WoundedCount(building)}\n"+guards.Summary(building)+"\n"+(zone.HasValue?$"Зона охраны: {zone.Value.width}×{zone.Value.height}":"Зона охраны не назначена")+$"\nСодержание: {def.upkeepGold} зол. / мин.";
                if(zone.HasValue)selection.Show(zone.Value,GuardColor);else selection.Hide();
                staffRow.gameObject.SetActive(true);staffLabel.text=$"{BarracksRoster.Name(guardKind)}: {guards.Count(building,guardKind)}\nВ казармах свободно: {guards.Available(guardKind)}";
                staffMinus.interactable=guards.CanUnassign(building,guardKind);staffPlus.interactable=!grid.RaidActive&&guards.Available(guardKind)>0&&guards.Count(building)<building.PostCapacity;
                action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Выбрать тип воина →";
                secondary.gameObject.SetActive(true);secondary.interactable=true;secondaryLabel.text="Выбрать зону охраны";return;
            }
            if(def.providesTaxOffice)
            {
                var economy=grid.Economy;var level=economy.Taxes;
                details.text=$"{TaxPolicy.Name(level)}\nС жителя: {TaxPolicy.Rate(level)} зол. / мин.\nДоход · {economy.NextTaxIncome} зол. / мин.\nДовольствие: {Signed(economy.TaxComfort)}\nСодержание: {building.Definition.upkeepGold} зол. / мин.";
                staffRow.gameObject.SetActive(true);staffLabel.text=$"Налоги: {(int)level+1}/5";
                staffMinus.interactable=level!=TaxLevel.None;staffPlus.interactable=level!=TaxLevel.Unbearable;
                action.gameObject.SetActive(false);secondary.gameObject.SetActive(false);return;
            }
            if(def.defenseKind!=DefenseKind.None)
            {
                details.text=def.defenseKind==DefenseKind.Gate?(grid.RaidActive?"Ворота закрыты":"Ворота открыты"):def.defenseKind==DefenseKind.Wall?"Места гарнизона · "+building.GarrisonCapacity:"";
                if(def.defenseKind==DefenseKind.Tower)
                {
                    details.text=$"Содержание: {def.upkeepGold} зол. / мин.\nДальность атаки: {building.AttackRange:0.#} кл.\nСнарядов за залп: {building.ArrowsPerAttack}\nУрон за снаряд: {building.AttackDamage*grid.Economy.Research.TowerDamageMultiplier(building.Specialization):0.#}\nПерезарядка: {building.AttackInterval:0.#} сек.";
                    
                }
                
                action.gameObject.SetActive(false);
                if(def.defenseKind==DefenseKind.Wall&&building.GarrisonCapacity>0)
                {
                    var guards=grid.Guards;
                    if(!WarriorCombat.Ranged(guardKind))guardKind=guards.Count(building,WarriorKind.Crossbowman)>0?WarriorKind.Crossbowman:WarriorKind.Archer;
                    details.text+=$"\nСтрелок: {guards.Count(building)}/{building.GarrisonCapacity}\nДальность атаки: +2 клетки\nЛучник: 8 кл. · арбалетчик: 7 кл.";
                    staffRow.gameObject.SetActive(true);staffLabel.text=$"{BarracksRoster.Name(guardKind)}: {guards.Count(building,guardKind)}\nВ казармах свободно: {guards.Available(guardKind)}";
                    staffMinus.interactable=guards.CanUnassign(building,guardKind);staffPlus.interactable=!grid.RaidActive&&guards.Count(building)<building.GarrisonCapacity&&guards.Available(guardKind)>0;
                    action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Выбрать стрелка →";
                }
                // Every configured defense upgrade uses the same details and confirmation page.
                secondary.gameObject.SetActive(false);return;
            }
            if(building.HousingCapacity>0)
            {
                int occupants=grid.Economy.Occupants(building);var e=grid.Economy;
                details.text=$"Еда в минуту · {RationPolicy.Demand(e.Rations,occupants):0.##}\n{e.SupplyStatus(building)}";
                action.gameObject.SetActive(false);secondary.gameObject.SetActive(false);return;
            }
            if(w!=null)
            {
                staffRow.gameObject.SetActive(true);
                staffLabel.text=$"Штат · {building.DesiredStaff}/{def.workerSlots}";
                staffMinus.interactable=building.DesiredStaff>0;
                staffPlus.interactable=building.DesiredStaff<def.workerSlots;
            }
            details.text=w!=null?$"{grid.Workers.Status(w)}":"";
            if(def.workerRole==WorkerRole.Scout)
            {details.text+="\nОбзор · 9 клеток";action.gameObject.SetActive(true);actionLabel.text="Отправить разведчика";action.interactable=grid.Workers.ScoutReady(building);secondary.gameObject.SetActive(w!=null&&w.ScoutGoal.HasValue);secondaryLabel.text="Отозвать";secondary.interactable=!grid.RaidActive;return;}
            if(def.workerRole==WorkerRole.Farmer)details.text=$"На поле: {grid.Workers.ActiveStaff(building)} · Назначено: {grid.Workers.Staff(building)}/{building.DesiredStaff}\n{grid.Economy.FarmStatus(building)}\n{grid.Economy.FieldClimateStatus}\nУрожай: {grid.Economy.FarmYield(def,grid.Workers.ActiveStaff(building),building.Level)} ед. / мин. ({ResourceStock.Name(FoodProduction.HarvestResource(def))})";
            if(def.workerRole==WorkerRole.Lumberjack||def.workerRole==WorkerRole.Stonecutter)
                details.text+=$"\nГруз за рейс: до {def.WorkerCarryLimitAt(building.Level)+grid.Economy.Research.HarvestCarryBonus} ед. на рабочего\nДобыча: {def.HarvestSecondsAt(building.Level)/grid.Workers.GatherSpeed(def,false):0.#} сек. / объект\nСбор: {def.PileCollectionSecondsAt(building.Level)/grid.Workers.GatherSpeed(def,true):0.#} сек. / партия\nОбработка: {def.ProcessingSecondsAt(building.Level)/grid.Economy.Research.HarvestSpeed:0.#} сек. / партия";
            if(def.treatmentSlots>0)details.text+=$"\nПациенты: {grid.Workers.ClinicLoad(building)}/{def.treatmentSlots}\nНа лечении: {grid.Workers.ClinicTreating(building)}\nЛечение жителей: {grid.treatmentSeconds/grid.Economy.Research.CivilRecoverySpeed/def.WorkSpeedAt(building.Level):0.#} сек.";
            if(def.isRoad)details.text=$"Скорость: +{(def.RoadSpeedAt(building.Level)-1)*100:0}%";
            if(grid.Stock.AtDepot(building)!=null)details.text=$"Хранилище материалов: {grid.Stock.AtDepot(building).Used}/{building.StorageCapacity}\nЗапасы учитываются отдельно от ратуши и других складов.";
            if(TextileProduction.IsRole(def.workerRole))details.text+="\n"+TextileProduction.Status(grid,building);
            if(RefinedProduction.IsRole(def.workerRole))details.text+="\n"+RefinedProduction.Status(grid,building);
            if(FoodProduction.IsWorkshop(def.workerRole))details.text+="\n"+FoodProduction.Status(grid,building);
            if(SmithingProduction.IsRole(def.workerRole))details.text+="\n"+SmithingProduction.Status(grid,building);
            if(LeisureService.IsRole(def.workerRole))details.text+="\n"+LeisureService.Status(grid,building);
            if(WaterSupply.IsRole(def.workerRole))details.text+="\n"+WaterSupply.Status(grid,building);
            if(def.category==BuildingCategory.Decoration)details.text+=$"\nДовольствие: {Signed(building.Comfort)}";
            if(building.IronProduction!=null)details.text=$"Работники: {grid.Workers.Staff(building)}/{building.DesiredStaff}\n{grid.Workers.IronStaffSummary(building)}\n{building.IronProduction.Status}";
            if(def.isWolfPit)details.text=building.TrapArmed?"Ловушка готова":"Нужен ремонт";
            if(building.GriffinProduction!=null)details.text+="\n"+building.GriffinProduction.Status(grid.Stock);
            if(def.treatmentSlots>0)details.text+=$"\nДовольствие: +5 · {(grid.Economy.IsOperating(building)?"Работает":"Не работает")}";
            if(def.upkeepGold>0)details.text+=$"\nСодержание: {(grid.Economy.IsOperating(building)?def.upkeepGold:0)} зол. / мин.";
            if(ResearchService.IsRole(def.workerRole))
            {
                var research=grid.Economy.Research;details.text+=$"\nУчёные на месте: {grid.Workers.ActiveStaff(building)}/{building.DesiredStaff}\nВыработка: {research.Capacity(building)} оч. / мин.\n"+research.Status;
                action.gameObject.SetActive(true);action.interactable=!grid.RaidActive&&!grid.IsPaused;actionLabel.text="Дерево технологий";
                ordersButton.gameObject.SetActive(w!=null);ordersButton.interactable=!grid.RaidActive;ordersButton.GetComponentInChildren<Text>().text=w!=null&&w.Enabled?"Приостановить":"Возобновить";secondary.gameObject.SetActive(false);return;
            }
            if(w==null||w.Builder){if(w!=null&&w.Builder)details.text+="\n"+grid.Workers.BuilderSummary;action.gameObject.SetActive(false);secondary.gameObject.SetActive(false);return;}
            if(w.Zone.HasValue){var z=w.Zone.Value;details.text+=$"\nЗона {z.width}×{z.height}";if(zoning==null)selection.Show(z,CellSelectionVisual.Planting);}
            action.gameObject.SetActive(true);action.interactable=grid.Workers.HasWorkerHut;actionLabel.text=LeisureService.IsRole(def.workerRole)?(w.Enabled?"Приостановить обслуживание":"Возобновить обслуживание"):(w.Enabled?"Приостановить производство":"Возобновить производство");
            secondary.gameObject.SetActive(w.Role==WorkerRole.Forester);
            if(w.Role==WorkerRole.Forester)
            {secondary.interactable=grid.Workers.HasWorkerHut;secondaryLabel.text="Зона посадки";}
        }
        static string Requirement(string name,int current,int needed)
            => $"{(current>=needed?"✓":"—")} {name}: {current:N0} / {needed:N0}";
        void ShowUpgrade()
        {
            staffRow.gameObject.SetActive(false);editRow.gameObject.SetActive(false);
            secondary.gameObject.SetActive(true);secondary.interactable=true;secondaryLabel.text="Назад";
            var u=building.NextUpgrade;
            if(building.IsUpgrading)
            {
                var ledger=building.UpgradeMaterials;
                string phase=grid.RaidActive?"Пауза: рейд":!ledger.Ready?"Доставка материалов":grid.Workers.SiteStaff(building)>0?"Работы / подход строителя":"Ожидает строителя";
                string branchText=building.NeedsTowerChoice?TowerCombat.Name(building.PendingSpecialization)+"\n":"";
                details.text=$"Улучшение до ур. {building.Level+1} · {phase}\n{branchText}{ledger.Summary(grid.Stock)}\nОсталось работы: {Mathf.CeilToInt(building.UpgradeRemaining/grid.Economy.Research.ConstructionSpeed)} сек.\nГотовность работ: {(1-building.UpgradeRemaining/building.UpgradeDuration)*100:0}%";
                action.gameObject.SetActive(false);return;
            }
            if(u==null)
            {
                details.text=$"Максимальный уровень {building.Level}\n"+(building.HousingCapacity>0?$"Жилых мест: {building.HousingCapacity}\n":"");
                var currentDef=building.Definition;
                
                if(currentDef.workerRole==WorkerRole.Lumberjack||currentDef.workerRole==WorkerRole.Stonecutter)
                    details.text+=$"Груз на рабочего: до {currentDef.WorkerCarryLimitAt(building.Level)+grid.Economy.Research.HarvestCarryBonus} ед.\nСкорость добычи и обработки: +{(currentDef.WorkSpeedAt(building.Level)*grid.Economy.Research.HarvestSpeed-1f)*100:0}%";
                if(building.StorageCapacity>0)details.text+=$"Вместимость: {building.StorageCapacity} ед.\n";
                if(currentDef.workerRole==WorkerRole.Farmer)
                    details.text+=$"Урожай в текущем сезоне при полном штате: {grid.Economy.FarmYield(currentDef,currentDef.workerSlots,building.Level)} ед. / мин. ({ResourceStock.Name(FoodProduction.HarvestResource(currentDef))})";
                details.text+="\n"+AdvancedProductionSummary(currentDef,building.Level);
                action.gameObject.SetActive(false);return;
            }
            int newStorage=building.Definition.StorageBonus(building.Level+1)-building.Definition.StorageBonus(building.Level);
            float newHealth=building.Definition.HealthBonus(building.Level+1)-building.Definition.HealthBonus(building.Level);
            int newHousing=building.Definition.HousingAt(building.Level+1);
            var info=new StringBuilder();info.AppendLine($"Уровень {building.Level} → {building.Level+1}");
            if(u.residents>0)info.AppendLine(Requirement("Жители",grid.Economy.Residents,u.residents));
            if(u.requiredTownHallLevel>0)info.AppendLine(Requirement("Уровень ратуши",grid.TownHallLevel,u.requiredTownHallLevel));
            if(building.Definition==grid.townHall)
            {
                string research=ResearchService.HallRequirement(building.Level+1);
                if(research!=null)info.AppendLine((grid.Economy.Research.HallUpgradeBlock(building.Level+1)==null?"✓ ":"• ")+research);
            }
            if(newHousing!=building.HousingCapacity)info.AppendLine($"Жилых мест: {building.HousingCapacity} → {newHousing}");
            if(building.HousingCapacity>0&&building.Definition!=grid.townHall)
            {
                info.AppendLine($"Комфорт жилья: +{HousingComfort.Quality(building.Level)} → +{HousingComfort.Quality(building.Level+1)} на жителя");
                info.AppendLine($"Базовая теплоизоляция: 1 дерева на {HousingComfort.PeoplePerWood(building.Level,grid.Economy.Research.HeatCapacityBonus)} → {HousingComfort.PeoplePerWood(building.Level+1,grid.Economy.Research.HeatCapacityBonus)} жителей · текущий расход {grid.Economy.HeatFuelPercent}%");
            }
            if(newHealth>0)info.AppendLine($"Прочность: {building.MaxHealth:0} → {building.MaxHealth+newHealth:0} HP");
            if(newStorage>0)info.AppendLine(building.Definition==grid.townHall?$"Вместимость склада: +{newStorage}":$"Вместимость склада: {building.StorageCapacity} → {building.StorageCapacity+newStorage} (+{newStorage})");
            var def=building.Definition;
            if(def.CarryBonus(building.Level+1)>def.CarryBonus(building.Level))
                {
                int bonus=(def.workerRole==WorkerRole.Lumberjack||def.workerRole==WorkerRole.Stonecutter)?grid.Economy.Research.HarvestCarryBonus:0;
                info.AppendLine($"Груз на рабочего: {def.WorkerCarryLimitAt(building.Level)+bonus} → {def.WorkerCarryLimitAt(building.Level+1)+bonus} ед.");
            }
            if((def.workerRole==WorkerRole.Lumberjack||def.workerRole==WorkerRole.Stonecutter)&&def.WorkSpeedAt(building.Level+1)>def.WorkSpeedAt(building.Level))
            {
                int next=building.Level+1;
                info.AppendLine($"Добыча: {def.HarvestSecondsAt(building.Level)/grid.Workers.GatherSpeed(def,false):0.#} → {def.HarvestSecondsAt(next)/grid.Workers.GatherSpeed(def,false):0.#} сек.");
                info.AppendLine($"Сбор: {def.PileCollectionSecondsAt(building.Level)/grid.Workers.GatherSpeed(def,true):0.#} → {def.PileCollectionSecondsAt(next)/grid.Workers.GatherSpeed(def,true):0.#} сек.");
                info.AppendLine($"Обработка: {def.ProcessingSecondsAt(building.Level)/grid.Economy.Research.HarvestSpeed:0.#} → {def.ProcessingSecondsAt(next)/grid.Economy.Research.HarvestSpeed:0.#} сек.");
            }
            int extraFood=def.ExtraFoodPerWorker(building.Level+1)-def.ExtraFoodPerWorker(building.Level);
            if(extraFood>0&&def.workerRole==WorkerRole.Farmer)info.AppendLine($"Урожай: +{extraFood} ед. / мин. на работника ({ResourceStock.Name(FoodProduction.HarvestResource(def))})");
            if(AdvancedProductionSummary(def,building.Level)!="")
                info.AppendLine(AdvancedProductionSummary(def,building.Level)+"\nПосле улучшения: "+AdvancedProductionSummary(def,building.Level+1));
            if(def.category==BuildingCategory.Decoration)info.AppendLine($"Довольствие   {building.Comfort} → {building.Comfort+1}");
            if(def.barracksCapacity>0)info.AppendLine($"Места для воинов   {def.BarracksAt(building.Level)} → {def.BarracksAt(building.Level+1)}");
            if(def.outpostCapacity>0)info.AppendLine($"Гарнизон   {building.PostCapacity} → {building.PostCapacity+1}");
            if(def.workerRole==WorkerRole.Scout)info.AppendLine($"Скорость разведчика   ×{def.WorkSpeedAt(building.Level):0.##} → ×{def.WorkSpeedAt(building.Level+1):0.##}");
            if(u.extraWorkSpeed>0&&(def.treatmentSlots>0||def.workerRole==WorkerRole.Forester||def.workerRole==WorkerRole.Builder))
                info.AppendLine($"Темп работы   ×{def.WorkSpeedAt(building.Level):0.##} → ×{def.WorkSpeedAt(building.Level+1):0.##}");
            if(def.isRoad)info.AppendLine($"Скорость: +{(def.RoadSpeedAt(building.Level)-1)*100:0}% → +{(def.RoadSpeedAt(building.Level+1)-1)*100:0}%");
            if(building.NeedsTowerChoice)
            {
                branchRow.gameObject.SetActive(true);
                for(int i=0;i<branchButtons.Length;i++)branchButtons[i].interactable=selectedBranch!=(TowerBranch)(i+1);
                info.AppendLine("Выберите специализацию (необратимо):");
                foreach(var branch in new[]{TowerBranch.Archers,TowerBranch.Ballista,TowerBranch.Catapult})
                    info.AppendLine((selectedBranch==branch?"✓ ":"")+TowerCombat.Description(branch));
            }
            else if(building.IsSpecialized)info.AppendLine("Остаётся специализация «"+TowerCombat.Name(building.Specialization)+"»");
            else if(u.extraArrows>0)info.AppendLine($"Стрел за залп: {building.ArrowsPerAttack} → {1+u.extraArrows}");
            info.AppendLine($"Работы: {u.seconds/grid.Economy.Research.ConstructionSpeed:0.#} сек. + доставка материалов");
            info.Append(grid.UpgradeBlock(building)??"Все требования выполнены");details.text=info.ToString();
            action.gameObject.SetActive(true);action.interactable=grid.UpgradeBlock(building)==null&&(!building.NeedsTowerChoice||TowerCombat.IsChoice(selectedBranch));actionLabel.text=building.NeedsTowerChoice&&!TowerCombat.IsChoice(selectedBranch)?"Выберите специализацию":"Подтвердить улучшение";
        }
        string AdvancedProductionSummary(BuildingDefinition d,int level)
        {
            float speed=d.WorkSpeedAt(level);
            switch(d.workerRole)
            {
                case WorkerRole.GriffinMiner:return $"Порошок: {d.PowderPerWorkerAt(level)} / мин. на рабочего";
                case WorkerRole.GriffinPresser:return $"Пресс: {d.griffinPressSeconds/speed:0.#} сек. / грифон; запас {d.GriffinCapacityAt(level)}";
                case WorkerRole.IronMiner:return $"Руда: 20 за {IronProduction.MineSeconds/speed:0.#} сек.; буфер {IronProduction.BufferAt(d,level)}";
                case WorkerRole.IronSmelter:return $"Плавка: {IronProduction.SmeltSeconds/speed:0.#} сек. / слиток";
                case WorkerRole.Sawyer:case WorkerRole.BlockMason:return $"До {(RefinedProduction.BatchesPerWorker(d,level)+grid.Economy.Research.WorkshopBatchBonus)*RefinedProduction.BatchOutput} ед. / мин. на рабочего ({ResourceStock.Name(RefinedProduction.Output(d.workerRole))})";
                case WorkerRole.Miller:case WorkerRole.Baker:return FoodProduction.Summary(d,level);
                case WorkerRole.Blacksmith:case WorkerRole.Weaponsmith:case WorkerRole.Armorsmith:return SmithingProduction.Summary(d,level);
                case WorkerRole.WaterCarrier:return WaterSupply.Summary(d,level,grid.Economy.Research.WaterOutputBonus);
                case WorkerRole.Scholar:return $"Исследования: {grid.Economy.Research.PerWorker(d,level)} оч. / мин. на учёного";
                case WorkerRole.TavernKeeper:return LeisureService.Summary(d,level,grid.Economy.Research.LeisureCapacityBonus);
                case WorkerRole.Shepherd:return $"На рабочего / мин.: {TextileProduction.FoodPerShepherd(d,level)} мяса, {TextileProduction.WoolPerShepherd(d,level)} шерсти";
                case WorkerRole.Spinner:return $"До {TextileProduction.BatchesPerWorker(d,level)} ткани / мин. на рабочего";
                case WorkerRole.Weaver:return $"До {TextileProduction.BatchesPerWorker(d,level)} одежды / мин. на рабочего";
                default:return "";
            }
        }
        void BeginMove()
        {
            if(!building||!building.IsComplete||building.Definition.isIronMine)return;
            var source=building;
            if(!PlacementConfirmation.BeginMove(grid,cam,source,text=>feedback=text)){feedback="Перенос невозможен";return;}
            Close();feedback="Выберите место и подтвердите перенос";
        }
        void BeginDemolish(){if(!building)return;confirmDemolition=true;grid.GetComponent<WallExtensionControls>()?.EndSession();selection.Hide();Refresh();}
        void CancelEdit(){confirmDemolition=false;selection.Hide();if(!BuildingDrag.Active&&!PlacementConfirmation.IsPending)grid.ShowGrid(false);Refresh();}
        void OnPlaced(PlacedBuilding b){if(confirmDemolition||ChoosingZone)return;selectedSquad=0;lastArtBuilding=null;lastArtLevel=-1;inspectedUnit=null;plot=null;node=null;building=null;selection.Hide();panel.gameObject.SetActive(false);}
        void OpenFieldOrders()
        {
            if(building&&building.IsComplete&&ResearchService.IsRole(building.Definition.workerRole)&&!confirmDemolition&&!ChoosingZone){if(!grid.RaidActive)grid.Workers.Toggle(grid.Workers.ForBuilding(building));Refresh();return;}
            if(!building||!building.IsComplete||building.Roster==null||confirmDemolition||ChoosingZone)return;
            if(WarriorCardsUI.Open(grid,building,true))Close();
        }
        void OnAction()
        {
            if(selectedSquad>0){
                squadFormation=(FieldFormation)(((int)squadFormation+1)%4);
                var members=grid.Guards.Squad(selectedSquad);
                if(members.Count>0&&members[0].Expedition==null&&grid.Guards.RedirectSquad(selectedSquad,members[0].OrderCenter,1,squadFormation,out _))SettlementSave.Write(grid,out _);
                Refresh();return;
            }
            if(inspectedUnit)return;
            if(upgradePage&&building&&!confirmDemolition)
            {
                if(grid.TryUpgrade(building,out var text,selectedBranch))
                {
                    feedback=text;
                    if(!SettlementSave.Write(grid,out var saveMessage))feedback+=" · "+saveMessage;
                }
                else feedback=text;
                Refresh();return;
            }
            if(FieldChoosing){Close();return;}
            if(scoutChoosing){CancelZone();feedback="Выбор цели отменён";Refresh();return;}
            if(building&&building.IsComplete&&!confirmDemolition&&ResearchService.IsRole(building.Definition.workerRole)){if(ResearchUI.Open(grid))Close();return;}
            if(building&&building.IsComplete&&!confirmDemolition&&building.Definition.id==MerchantService.BuildingId){if(MerchantUI.Open(grid,building))Close();return;}
            if(building&&building.IsComplete&&!confirmDemolition&&building.Definition.workerRole==WorkerRole.Scout)
            {if(!grid.Workers.ScoutReady(building))return;scoutChoosing=true;first=null;editRow.gameObject.SetActive(false);staffRow.gameObject.SetActive(false);secondary.gameObject.SetActive(false);selection.Hide();title.text="Разведка";details.text="Переместите камеру и нажмите на некупленную клетку. Разведчик откроет местность в радиусе 9 клеток.";actionLabel.text="Отменить выбор";action.interactable=true;feedback="";LayoutContext();ResizeDetails();return;}
            if(building&&building.Definition==grid.townHall&&!confirmDemolition){Close();TownShell.Relics(true);return;}
            if(building&&building.IsComplete&&building.Roster!=null&&!confirmDemolition){if(WarriorCardsUI.Open(grid,building))Close();return;}
            if(confirmDemolition){if(grid.TryDemolish(building,out var text)){Close();feedback=text;}else{feedback=text;Refresh();}return;}
            if(plot.HasValue){var result=grid.Territory.Buy(plot.Value);if(result==PlotResult.Available){Close();feedback="Куплен участок 3×3. Расчистите препятствия.";}else{feedback=TerritoryService.Message(result);Refresh();}return;}if(ChoosingZone){CancelZone();feedback="Выбор зоны отменён";Refresh();return;}if(building&&building.Definition.outpostCapacity>0){guardKind=(WarriorKind)(((int)guardKind+1)%BarracksRoster.KindCount);Refresh();return;}if(building&&building.Definition.defenseKind==DefenseKind.Wall&&building.GarrisonCapacity>0){guardKind=guardKind==WarriorKind.Archer?WarriorKind.Crossbowman:WarriorKind.Archer;Refresh();return;}if(node!=null&&node.Definition.kind==NatureKind.BanditCamp){if(BanditCampUI.Open(grid,node))Close();return;}if(node!=null)TownShell.Toast(WorkerService.IsHarvestable(node)?grid.Workers.TogglePriority(node):grid.Workers.SendBuilder(node));else if(building)grid.Workers.Toggle(grid.Workers.ForBuilding(building));Refresh();}
        void OnSecondary()
        {
            if(selectedSquad>0)
            {

                if(grid.Guards.RecallSquad(selectedSquad)){Close();SettlementSave.Write(grid,out _);}return;
            }

            if(confirmDemolition){CancelEdit();return;}
            if(!building)return;
            if(upgradePage){upgradePage=false;selectedBranch=TowerBranch.None;Refresh();return;}
            if(building.IsComplete&&building.Definition.workerRole==WorkerRole.Scout){grid.Workers.RecallScout(building);feedback="Разведчик возвращается";Refresh();return;}
            if(building.IsComplete&&building.Roster!=null){if(RecruitmentUI.Open(grid,building))Close();return;}
            if(building.IsComplete&&building.Definition.outpostCapacity>0)
            {
                editRow.gameObject.SetActive(false);staffRow.gameObject.SetActive(false);guardZoning=true;first=null;selection.Hide();panel.gameObject.SetActive(true);title.text="Зона охраны";details.text="Выберите два противоположных угла на открытой территории.";action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Отменить выбор";secondary.gameObject.SetActive(false);grid.ShowGrid(true);feedback="Выберите первый угол зоны охраны";LayoutContext();ResizeDetails();return;
            }
            var w=grid.Workers.ForBuilding(building);if(w==null||w.Role!=WorkerRole.Forester)return;
            editRow.gameObject.SetActive(false);staffRow.gameObject.SetActive(false);zoning=w;first=null;selection.Hide();panel.gameObject.SetActive(true);title.text="Зона посадки";details.text="Нажмите две клетки на карте.\nРазмер до 10×10.";action.gameObject.SetActive(true);action.interactable=true;actionLabel.text="Отменить выбор";secondary.gameObject.SetActive(false);grid.ShowGrid(true);feedback="Выберите первый угол зоны; затем второй";LayoutContext();ResizeDetails();
        }
        void CancelZone(){fieldMembers=null;scoutChoosing=false;guardZoning=false;zoning=null;first=null;selection.Hide();if(!BuildingDrag.Active&&!PlacementConfirmation.IsPending)grid.ShowGrid(false);}
        void Close(){selectedSquad=0;lastTap=-1;ordersButton.gameObject.SetActive(false);lastArtBuilding=null;lastArtLevel=-1;upgradePage=false;confirmDemolition=false;grid.GetComponent<WallExtensionControls>()?.EndSession();CancelZone();plot=null;node=null;building=null;inspectedUnit=null;panel.gameObject.SetActive(false);feedback="";}
        static RectInt ZoneRect(Vector2Int first,Vector2Int second)
        {
            var a=Vector2Int.Min(first,second);var b=Vector2Int.Max(first,second);
            return new RectInt(a,b-a+Vector2Int.one);
        }
        static readonly Color GuardColor=new Color(.32f,.65f,1f);
        bool ZoneValid(RectInt rect)=>(guardZoning||(rect.width<=10&&rect.height<=10))&&grid.FootprintOpen(rect.position,rect.size);
        void ShowZoneCandidate(RectInt rect)
        {
            bool valid=ZoneValid(rect);
            // Cap the rendered preview to the world to avoid excessive geometry outside the map.
            int x0=Mathf.Clamp(rect.xMin,0,WorldGrid.Size),y0=Mathf.Clamp(rect.yMin,0,WorldGrid.Size);
            int x1=Mathf.Clamp(rect.xMax,0,WorldGrid.Size),y1=Mathf.Clamp(rect.yMax,0,WorldGrid.Size);
            if(x1>x0&&y1>y0)selection.Show(new RectInt(x0,y0,x1-x0,y1-y0),valid?(guardZoning?GuardColor:CellSelectionVisual.Planting):CellSelectionVisual.Invalid);
            else selection.Hide();
            details.text=$"Зона: {rect.width}×{rect.height}\n"+(valid?"Нажмите для подтверждения":(guardZoning?"Нужна открытая территория":"Нужна открытая зона до 10×10"));
        }
        void PreviewZone(Vector2 screen)
        {
            if(first.HasValue&&grid.TryGroundPoint(cam,screen,out var point))ShowZoneCandidate(ZoneRect(first.Value,grid.Cell(point)));
        }
        static RectTransform Make(string name,Transform parent,Vector2 min,Vector2 max,Vector2 low,Vector2 high)
        {var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=low;rt.offsetMax=high;return rt;}
        Text Label(string name,Transform parent,Vector2 min,Vector2 max,Vector2 low,Vector2 high,int size)
        {var rt=Make(name,parent,min,max,low,high);var t=rt.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.color=Color.white;t.alignment=TextAnchor.MiddleCenter;t.raycastTarget=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;return t;}
        Button ButtonAt(string name,Transform parent,Vector2 min,Vector2 max,Vector2 low,Vector2 high,string text,UnityEngine.Events.UnityAction listener,out Text label)
        {var rt=Make(name,parent,min,max,low,high);var i=rt.gameObject.AddComponent<Image>();i.color=MobileUI.Action;var b=rt.gameObject.AddComponent<Button>();b.targetGraphic=i;var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;MobileUI.ButtonFeedback(b);b.onClick.AddListener(listener);label=Label("Label",rt,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero,23);label.text=text;return b;}
        void OnDestroy(){if(instance==this)instance=null;if(grid)grid.BuildingPlaced-=OnPlaced;selection?.Dispose();if(markerRoot)Destroy(markerRoot.gameObject);}
    }
}

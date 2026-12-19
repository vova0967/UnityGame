using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Landscape-friendly paged tree; service owns all unlock and payment rules.
    public sealed class ResearchUI : MonoBehaviour
    {
        static ResearchUI active;
        public static bool IsOpen=>active!=null;
        WorldGrid grid;Font font;Text balance,notice,activeLabel,hallProgress;Button cancel,overviewTab,economyTab,armyTab,socialTab,specialTab,confirmSpecial;Text specialLabel,confirmCaption;Technology pendingSpecial;
        RectTransform panel,overview,economy,army,social,special;
        readonly Button[] nodes=new Button[ResearchService.Tree.Length];
        readonly Text[] captions=new Text[ResearchService.Tree.Length];
        float nextRefresh;string feedback="";
        ResearchService Research=>grid.Economy.Research;
        public static bool Open(WorldGrid world)
        {
            if(active||!world||!world.Ready||world.Economy.GameOver||world.IsPaused||world.RaidActive||!world.Economy.Research.HasAcademy)return false;
            var go=new GameObject("Research_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(world.transform,false);active=go.AddComponent<ResearchUI>();active.grid=world;active.Build();return true;
        }
        RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {var o=new GameObject(name,typeof(RectTransform));var r=(RectTransform)o.transform;r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;return r;}
        Image Back(RectTransform r,Color color){var img=MobileUI.Skin(r.gameObject.AddComponent<Image>());img.color=color;return img;}
        Text Label(Transform p,string text,int size,Vector2 min,Vector2 max)
        {var r=Rect("Text",p,min,max);var t=r.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.color=new Color(.94f,.92f,.86f);t.alignment=TextAnchor.MiddleCenter;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.raycastTarget=false;t.text=text;return t;}
        Button Btn(Transform p,string name,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction click,out Text label)
        {var r=Rect(name,p,min,max);var i=Back(r,MobileUI.Action);var b=r.gameObject.AddComponent<Button>();b.targetGraphic=i;var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;MobileUI.ButtonFeedback(b);b.onClick.AddListener(click);label=Label(r,name,24,new Vector2(.025f,.03f),new Vector2(.975f,.97f));return b;}
        void Line(Transform p,Vector2 min,Vector2 max){var i=Back(Rect("Dependency",p,min,max),new Color(.57f,.51f,.37f));i.raycastTarget=false;}
        readonly MobileScrollPage[] pages=new MobileScrollPage[5];
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");var c=GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=205;
            var s=GetComponent<CanvasScaler>();s.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;s.referenceResolution=new Vector2(1280,720);s.matchWidthOrHeight=.5f;
            var bg=Rect("Backdrop",transform,Vector2.zero,Vector2.one);Back(bg,new Color(.055f,.06f,.065f,.95f));
            var p=panel=Rect("Tree",bg,new Vector2(.04f,.04f),new Vector2(.96f,.96f));Back(p,MobileUI.Panel);MobileUI.SafePanel(panel);
            Label(p,"Академия   /   Исследования",30,new Vector2(.02f,.90f),new Vector2(.81f,.99f));
            Btn(p,"Закрыть",new Vector2(.84f,.90f),new Vector2(.98f,.99f),Close,out _);
            balance=Label(p,"",24,new Vector2(.02f,.82f),new Vector2(.98f,.90f));
            overviewTab=Btn(p,"Обзор",new Vector2(.02f,.74f),new Vector2(.19f,.81f),()=>Page(0),out _);
            economyTab=Btn(p,"Экономика",new Vector2(.20f,.74f),new Vector2(.39f,.81f),()=>Page(1),out _);
            armyTab=Btn(p,"Армия",new Vector2(.40f,.74f),new Vector2(.56f,.81f),()=>Page(2),out _);
            socialTab=Btn(p,"Население",new Vector2(.57f,.74f),new Vector2(.75f,.81f),()=>Page(3),out _);
            specialTab=Btn(p,"Специализация",new Vector2(.76f,.74f),new Vector2(.98f,.81f),()=>Page(4),out _);
            overview=Rect("Overview",p,new Vector2(.02f,.20f),new Vector2(.98f,.73f));
            economy=Rect("Economy",p,new Vector2(.02f,.20f),new Vector2(.98f,.73f));
            Line(overview,new Vector2(.498f,.45f),new Vector2(.502f,.58f));Line(overview,new Vector2(.17f,.447f),new Vector2(.83f,.453f));
            foreach(float x in new[]{.17f,.5f,.83f})Line(overview,new Vector2(x-.002f,.40f),new Vector2(x+.002f,.45f));
            hallProgress=Label(overview,"",18,new Vector2(.01f,.88f),new Vector2(.99f,1));
            Node(overview,Technology.Literacy,.34f,.58f,.66f,.87f);
            Node(overview,Technology.MaterialEfficiency,.02f,.02f,.32f,.40f);
            Node(overview,Technology.MilitaryTheory,.35f,.02f,.65f,.40f);
            Node(overview,Technology.Hygiene,.68f,.02f,.98f,.40f);
            // MaterialEfficiency also appears on the overview page; the economic tree uses a proxy
            // node with independent label, but the same technology ID and research transaction.
            Label(economy,"Все направления требуют письменность (вкладка «Обзор»)",18,new Vector2(.01f,.90f),new Vector2(.99f,1));
            for(int col=0;col<2;col++)
            {
                float x=.17f+col*.33f;
                Line(economy,new Vector2(x-.002f,.575f),new Vector2(x+.002f,.62f));
                Line(economy,new Vector2(x-.002f,.285f),new Vector2(x+.002f,.33f));
            }
            Node(economy,Technology.MasonryPlanning,.02f,.62f,.32f,.89f);
            Node(economy,Technology.Logistics,.02f,.33f,.32f,.575f);
            Node(economy,Technology.TradeAgreements,.02f,.04f,.32f,.285f);
            materialProxy=Btn(economy,"Рациональный раскрой",new Vector2(.35f,.62f),new Vector2(.65f,.89f),()=>StartResearch(Index(Technology.MaterialEfficiency)),out materialCaption);
            Node(economy,Technology.ImprovedTools,.35f,.33f,.65f,.575f);
            Node(economy,Technology.WorkshopOrganization,.35f,.04f,.65f,.285f);
            Node(economy,Technology.CropRotation,.68f,.62f,.98f,.89f);
            Label(economy,"Сельское хозяйство",21,new Vector2(.68f,.36f),new Vector2(.98f,.58f));
            army=Rect("Army",p,new Vector2(.02f,.20f),new Vector2(.98f,.73f));
            Label(army,"Требуется военная теория (вкладка «Обзор»)",18,new Vector2(.01f,.90f),new Vector2(.99f,1));
            Line(army,new Vector2(.168f,.46f),new Vector2(.172f,.50f));
            Line(army,new Vector2(.828f,.46f),new Vector2(.832f,.50f));
            Node(army,Technology.WeaponCraft,.02f,.50f,.32f,.89f);
            Node(army,Technology.ArmorCraft,.02f,.05f,.32f,.46f);
            Node(army,Technology.MarksmanTraining,.35f,.50f,.65f,.89f);
            Node(army,Technology.FieldMedicine,.35f,.05f,.65f,.46f);
            Node(army,Technology.FortificationEngineering,.68f,.50f,.98f,.89f);
            Node(army,Technology.SiegeDefense,.68f,.05f,.98f,.46f);
            social=Rect("Population",p,new Vector2(.02f,.20f),new Vector2(.98f,.73f));
            Label(social,"Гигиена / письменность — вкладка «Обзор»",18,new Vector2(.01f,.90f),new Vector2(.99f,1));
            Line(social,new Vector2(.498f,.46f),new Vector2(.502f,.50f));
            Line(social,new Vector2(.828f,.46f),new Vector2(.832f,.50f));
            Node(social,Technology.WaterEngineering,.02f,.50f,.32f,.89f);
            Node(social,Technology.CivilMedicine,.02f,.05f,.32f,.46f);
            Node(social,Technology.ThermalInsulation,.35f,.50f,.65f,.89f);
            Node(social,Technology.ClothingQuality,.35f,.05f,.65f,.46f);
            Node(social,Technology.PublicEducation,.68f,.50f,.98f,.89f);
            Node(social,Technology.PublicLeisure,.68f,.05f,.98f,.46f);
            special=Rect("Specialization",p,new Vector2(.02f,.20f),new Vector2(.98f,.73f));
            specialLabel=Label(special,"",19,new Vector2(.01f,.88f),new Vector2(.99f,1));
            Node(special,Technology.IndustrySpecialization,.02f,.51f,.49f,.87f);
            Node(special,Technology.TradeSpecialization,.51f,.51f,.98f,.87f);
            Node(special,Technology.MilitarySpecialization,.02f,.14f,.49f,.50f);
            Node(special,Technology.WelfareSpecialization,.51f,.14f,.98f,.50f);
            confirmSpecial=Btn(special,"Подтвердить выбор",new Vector2(.18f,.01f),new Vector2(.82f,.13f),ConfirmSpecial,out confirmCaption);
            activeLabel=Label(p,"",22,new Vector2(.02f,.10f),new Vector2(.72f,.19f));
            cancel=Btn(p,"Отменить",new Vector2(.75f,.10f),new Vector2(.98f,.19f),Cancel,out _);
            var pageRects=new[]{overview,economy,army,social,special};
            for(int i=0;i<pageRects.Length;i++)pages[i]=MobileScrollPage.Attach(pageRects[i],new Vector2(860,390));
            Page(0);
            notice=Label(p,"",20,new Vector2(.02f,.01f),new Vector2(.98f,.095f));Refresh();
        }
        Button materialProxy;Text materialCaption;
        static int Index(Technology id)=>System.Array.FindIndex(ResearchService.Tree,d=>d.Id==id);
        void Node(Transform parent,Technology id,float x0,float y0,float x1,float y1)
        {
            int i=Index(id);nodes[i]=Btn(parent,"Technology_"+id,new Vector2(x0,y0),new Vector2(x1,y1),()=>ChooseNode(i),out captions[i]);
        }
        void Page(int page)
        {
            for(int i=0;i<pages.Length;i++)pages[i].gameObject.SetActive(page==i);pendingSpecial=Technology.None;
            overviewTab.interactable=page!=0;economyTab.interactable=page!=1;armyTab.interactable=page!=2;socialTab.interactable=page!=3;specialTab.interactable=page!=4;
            SetTab(overviewTab,page==0);SetTab(economyTab,page==1);SetTab(armyTab,page==2);SetTab(socialTab,page==3);SetTab(specialTab,page==4);
        }
        static void SetTab(Button b,bool selected)
        {b.targetGraphic.color=selected?MobileUI.Highlight:MobileUI.Action;var c=b.colors;c.disabledColor=Color.white;b.colors=c;}
        void ChooseNode(int i)
        {
            var id=ResearchService.Tree[i].Id;
            if(!ResearchService.IsSpecialization(id)){StartResearch(i);return;}
            pendingSpecial=id;feedback="После завершения направление нельзя изменить. Подтвердите выбор.";Refresh();
        }
        void ConfirmSpecial()
        {
            if(!ResearchService.IsSpecialization(pendingSpecial))return;
            var id=pendingSpecial;pendingSpecial=Technology.None;StartResearch(Index(id));
        }
        void StartResearch(int i){if(Research.Start(ResearchService.Tree[i].Id,out feedback))SettlementSave.Write(grid,out _);Refresh();}
        void Cancel(){if(Research.Cancel()){feedback="Исследование отменено, очки возвращены";SettlementSave.Write(grid,out _);}Refresh();}
        void Refresh()
        {
            balance.text=$"Очки: {Research.Points}/{ResearchService.BankLimit}   ·   +{Research.Rate} / мин.   ·   Ратуша ур. {grid.TownHallLevel}   ·   Изучено: {Research.OrdinaryCount}/{ResearchService.OrdinaryTotal}";
            activeLabel.text=Research.Active==Technology.None?"Выберите доступную технологию":$"Исследуется: {ResearchService.Find(Research.Active).Name} · {Research.Progress}/{ResearchService.Find(Research.Active).Cost} оч."+(Research.Rate==0?" · Пауза":"");
            cancel.interactable=Research.Active!=Technology.None&&!grid.RaidActive&&!grid.IsPaused;
            int next=grid.TownHallLevel+1;string requirement=ResearchService.HallRequirement(next);
            hallProgress.text=next>5?"Ратуша: максимальный уровень":requirement==null?$"Ратуша ур. {next}: без требований к технологиям":$"Ратуша ур. {next}: "+(Research.HallUpgradeBlock(next)==null?"✓ ":"• ")+requirement;
            for(int i=0;i<nodes.Length;i++)
            {
                UpdateNode(ResearchService.Tree[i],nodes[i],captions[i]);
            }
            UpdateNode(ResearchService.Find(Technology.MaterialEfficiency),materialProxy,materialCaption);
            specialLabel.text=Research.Specialization==Technology.None?"Выберите одно направление. После завершения выбор постоянный.":"Направление: "+Research.SpecializationName;
            confirmSpecial.interactable=ResearchService.IsSpecialization(pendingSpecial)&&Research.Block(pendingSpecial)==null;
            confirmCaption.text=pendingSpecial==Technology.None?"Подтвердить выбор":"Подтвердить: "+ResearchService.Find(pendingSpecial).Name;
            notice.text=string.IsNullOrEmpty(feedback)?"Если дерево не помещается, проведите по нему пальцем.":feedback;
        }
        void UpdateNode(TechnologyDefinition d,Button node,Text caption)
        {
            string block=Research.Block(d.Id);bool done=Research.Has(d.Id),running=Research.Active==d.Id;
            node.interactable=block==null;
            var color=done?MobileUI.Action:running?MobileUI.Highlight:block==null?MobileUI.Surface:new Color(.24f,.24f,.26f);
            node.targetGraphic.color=color;var colors=node.colors;colors.disabledColor=Color.white;node.colors=colors;
            string state=done?"Изучено":ResearchService.IsSpecialization(d.Id)&&Research.Specialization!=Technology.None?"Закрыто выбором направления":running?$"{Research.Progress}/{d.Cost}":block==null?"Начать":(d.Requires!=Technology.None&&!Research.Has(d.Requires)?"Нужно: "+ResearchService.Find(d.Requires).Name:grid.TownHallLevel<d.HallLevel?"Закрыто уровнем ратуши":"Недоступно сейчас");
            if(pendingSpecial==d.Id&&block==null){node.targetGraphic.color=new Color(.40f,.43f,.24f);state="Выбрано — подтвердите";}
            caption.text=$"{d.Name}\n{d.Effect}\n{d.Cost} оч. · Ратуша {d.HallLevel}\n{state}";
        }
        void Update()
        {
            if(!grid||grid.Economy.GameOver||grid.RaidActive){Close();return;}
            MobileUI.SafePanel(panel);
            if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.25f;Refresh();}
        }
        void Close(){PointerUI.ConsumeModalRelease();if(active==this)active=null;gameObject.SetActive(false);Destroy(gameObject);}
        void OnDestroy(){if(active==this)active=null;}
    }
}

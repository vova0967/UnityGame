using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    public sealed class BanditCampUI : MonoBehaviour
    {
        static BanditCampUI active;
        public static bool IsOpen=>active!=null;
        WorldGrid grid;NatureNode camp;Font font;RectTransform panel,content;Text status,selection;Button attack;float nextRefresh;
        readonly List<BanditExpedition.Member> selected=new List<BanditExpedition.Member>();
        readonly List<BanditExpedition.Member> offered=new List<BanditExpedition.Member>();
        readonly List<Image> tiles=new List<Image>();readonly List<Button> tileButtons=new List<Button>();
        
        public static bool Open(WorldGrid grid,NatureNode camp)
        {
            if(active||!grid||grid.RaidActive||grid.IsPaused||grid.Economy.GameOver||!grid.Nature.CampDiscovered(camp))return false;
            var go=new GameObject("BanditCamp_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(grid.transform,false);
            var ui=go.AddComponent<BanditCampUI>();active=ui;ui.grid=grid;ui.camp=camp;ui.Build();return true;
        }
        static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;return r;}
        static Image Background(RectTransform r,Color color){var img=MobileUI.Skin(r.gameObject.AddComponent<Image>());img.color=color;return img;}
        Text Label(RectTransform parent,string value,int size,Vector2 min,Vector2 max,TextAnchor anchor=TextAnchor.MiddleCenter)
        {var r=Rect("Label",parent,min,max);var t=r.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.color=Color.white;t.alignment=anchor;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.raycastTarget=false;t.text=value;return t;}
        Button ButtonAt(RectTransform parent,string text,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction click)
        {var r=Rect("Button",parent,min,max);var img=Background(r,MobileUI.Action);var b=r.gameObject.AddComponent<Button>();b.targetGraphic=img;MobileUI.ButtonFeedback(b);b.onClick.AddListener(click);Label(r,text,24,Vector2.zero,Vector2.one);return b;}
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=205;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=.5f;
            var root=Rect("Backdrop",transform,Vector2.zero,Vector2.one);Background(root,new Color(.05f,.05f,.06f,.88f));
            panel=Rect("Panel",root,new Vector2(.05f,.05f),new Vector2(.95f,.95f));Background(panel,MobileUI.Panel);MobileUI.SafePanel(panel);
            Label(panel,"Отряд для похода",30,new Vector2(.02f,.88f),new Vector2(.78f,.99f),TextAnchor.MiddleLeft);ButtonAt(panel,"Закрыть",new Vector2(.81f,.89f),new Vector2(.98f,.99f),Close);
            MobileScrollText.Attach(Label(panel,BanditExpedition.Description(camp,grid),23,new Vector2(.02f,.22f),new Vector2(.34f,.88f),TextAnchor.UpperLeft),22);
            var view=Rect("Viewport",panel,new Vector2(.35f,.22f),new Vector2(.98f,.88f));Background(view,MobileUI.Well);view.gameObject.AddComponent<RectMask2D>();
            var scroll=view.gameObject.AddComponent<ScrollRect>();scroll.viewport=view;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            content=Rect("Cards",view,new Vector2(0,1),Vector2.one);content.pivot=new Vector2(.5f,1);content.anchoredPosition=Vector2.zero;scroll.content=content;
            offered.AddRange(BanditExpedition.Available(grid));const float height=98;content.sizeDelta=new Vector2(0,Mathf.Max(1,Mathf.CeilToInt(offered.Count/2f)*height));
            var atlas=Resources.Load<Texture2D>("RecruitmentIcons");
            for(int i=0;i<offered.Count;i++)
            {
                var member=offered[i];int row=i/2,col=i%2;var card=Rect("Card",content,new Vector2(col*.5f,1),new Vector2((col+1)*.5f,1));card.offsetMin=new Vector2(4,-(row+1)*height+4);card.offsetMax=new Vector2(-4,-row*height-4);
                var img=Background(card,MobileUI.Surface);tiles.Add(img);var b=card.gameObject.AddComponent<Button>();b.targetGraphic=img;MobileUI.ButtonFeedback(b);b.transition=Selectable.Transition.None;b.onClick.AddListener(()=>Toggle(member));tileButtons.Add(b);
                if(atlas){var r=Rect("Portrait",card,new Vector2(.02f,.1f),new Vector2(.35f,.9f));var raw=r.gameObject.AddComponent<RawImage>();raw.texture=atlas;raw.uvRect=RecruitmentUI.UV(member.Unit.Kind,RecruitmentSymbol.Warrior);raw.raycastTarget=false;var fit=r.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=1;}
                var u=member.Unit;Label(card,$"{BarracksRoster.Name(u.Kind)} · ур. {u.Level}\nHP {u.Health:0}/{u.MaxHealth:0}\nУрон {u.Damage*grid.Economy.Research.DamageMultiplier(u.HasWeapon):0.#} · Бр. {grid.Economy.Research.Armor(u.Kind,u.HasArmor)}%\n{CombatRules.Advantage(CombatRules.ClassOf(u.Kind))}",22,new Vector2(.36f,.04f),new Vector2(.98f,.96f),TextAnchor.MiddleLeft);
            }
            selection=Label(panel,"",24,new Vector2(.02f,.10f),new Vector2(.34f,.22f),TextAnchor.MiddleLeft);
            status=Label(panel,"",21,new Vector2(.02f,.01f),new Vector2(.73f,.10f),TextAnchor.MiddleLeft);
            attack=ButtonAt(panel,"Напасть",new Vector2(.75f,.025f),new Vector2(.98f,.18f),Attack);Refresh();
        }
        void Toggle(BanditExpedition.Member m){if(!m.Available)return;if(!selected.Remove(m))selected.Add(m);Refresh();}
        void Refresh()
        {
            selected.RemoveAll(m=>!m.Available);float hp=0,dps=0;foreach(var m in selected){hp+=m.Unit.Health;dps+=m.Unit.Damage*grid.Economy.Research.DamageMultiplier(m.Unit.HasWeapon)/grid.Economy.Research.AttackInterval(m.Unit.Kind);}
            selection.text=$"Отряд: {selected.Count}\nHP: {hp:0} · Баз. урон/с: {dps:0.#}";
            for(int i=0;i<offered.Count;i++){tileButtons[i].interactable=offered[i].Available;tiles[i].color=selected.Contains(offered[i])?new Color(.31f,.49f,.31f):offered[i].Available?MobileUI.Surface:new Color(.17f,.17f,.18f);}
            attack.interactable=BanditExpedition.CanAttack(grid,camp,selected,out var reason);status.text=attack.interactable?"В бою возможны ранения и гибель воинов.":reason;
        }
        void Attack()
        {
            if(!BanditExpedition.Attack(grid,camp,selected,out var report)){status.text=report;return;}
            Close();
        }
        void Update(){if(!grid||grid.Economy.GameOver){Close();return;}MobileUI.SafePanel(panel);if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.25f;Refresh();}}
        void Close(){PointerUI.ConsumeModalRelease();if(active==this)active=null;gameObject.SetActive(false);Destroy(gameObject);}
        void OnDestroy(){if(active==this)active=null;}
    }
}

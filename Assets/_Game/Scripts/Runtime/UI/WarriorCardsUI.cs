using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Each tile represents one actual roster entry, never a stack or a duplicate combat unit.
    public sealed class WarriorCardsUI : MonoBehaviour
    {
        static WarriorCardsUI active;
        public static bool IsOpen=>active!=null;
        static readonly Color CardColor=MobileUI.Surface, SelectedColor=MobileUI.Action, DisabledColor=new Color(.085f,.15f,.23f), Gold=MobileUI.Accent;
        bool confirming;
        int filter=-1;
        Text filterText;
        readonly List<BarracksRoster.Warrior> shown=new List<BarracksRoster.Warrior>();
        WorldGrid grid;PlacedBuilding barracks;Font font;Texture2D atlas;
        RectTransform content,safePanel;ScrollRect scroll;MobileScrollText previewBody;int cardColumns=4;Text balance,notice,preview,modeLabel;Button mergeButton,collectButton,recruitButton,weaponButton,armorButton;
        BarracksRoster.Warrior first,second;bool merging;float refreshAt;string feedback="";
        FieldFormation formation=FieldFormation.Line;Button formationButton;Text formationLabel;
        bool orders;Button ordersTab,collectionTab,upgradeTab,attackOrder,recallOrder;readonly List<BarracksRoster.Warrior> selectedOrder=new List<BarracksRoster.Warrior>();
        readonly List<Tile> tiles=new List<Tile>();
        sealed class Tile {public BarracksRoster.Warrior Unit;public Image Background;public Text Stats,State;public Button Button;}
        BarracksRoster Roster=>barracks.Roster;

        public static bool Open(WorldGrid grid,PlacedBuilding building,bool openOrders=false)
        {
            if(RecruitmentUI.IsOpen||!grid||grid.Economy==null||grid.Economy.GameOver||!building||!building.IsComplete||building.Roster==null)return false;
            var go=new GameObject("WarriorCards_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(grid.transform,false);var ui=go.AddComponent<WarriorCardsUI>();active=ui;ui.grid=grid;ui.barracks=building;ui.Build();if(openOrders)ui.SetOrdersMode();return true;
        }
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");atlas=Resources.Load<Texture2D>("RecruitmentIcons");
            var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=201;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1170,660);scaler.matchWidthOrHeight=.5f;
            var backdrop=Rect("Backdrop",transform,Vector2.zero,Vector2.one);Background(backdrop,new Color(.06f,.06f,.07f,.88f));
            var p=safePanel=Rect("Cards",backdrop,new Vector2(.055f,.05f),new Vector2(.945f,.95f));Background(p,MobileUI.Panel);MobileUI.SafePanel(safePanel);
            Label(p,"Казарма",30,new Vector2(.02f,.90f),new Vector2(.81f,.99f),TextAnchor.MiddleLeft);
            ButtonAt(p,"Закрыть",new Vector2(.83f,.90f),new Vector2(.99f,.99f),Close);
            balance=Label(p,"",21,new Vector2(.02f,.83f),new Vector2(.71f,.90f),TextAnchor.MiddleLeft);
            filterText=ButtonAt(p,"Все классы  ›",new Vector2(.715f,.834f),new Vector2(.99f,.907f),()=>{
                filter=filter+1>=BarracksRoster.KindCount?-1:filter+1;
                filterText.text=filter<0?"Все классы  ›":BarracksRoster.Name((WarriorKind)filter)+"  ›";
                confirming=false;first=second=null;feedback="";Refresh();scroll.verticalNormalizedPosition=1;
            }).GetComponentInChildren<Text>();
            collectionTab=ButtonAt(p,"Отряд",new Vector2(.01f,.73f),new Vector2(.20f,.83f),()=>SetMode(false));
            upgradeTab=ButtonAt(p,"Слияние",new Vector2(.20f,.73f),new Vector2(.39f,.83f),()=>SetMode(true));
            ordersTab=ButtonAt(p,"Отряд",new Vector2(.39f,.73f),new Vector2(.59f,.83f),SetOrdersMode);
            ordersTab.gameObject.name="FieldOrdersTab";
            recruitButton=ButtonAt(p,"Найм",new Vector2(.59f,.73f),new Vector2(.79f,.83f),OpenRecruitment);
            collectButton=ButtonAt(p,"Резерв",new Vector2(.79f,.73f),new Vector2(.99f,.83f),Collect);
            modeLabel=Label(p,"",20,new Vector2(.02f,.67f),new Vector2(.98f,.73f),TextAnchor.MiddleLeft);
            var viewport=Rect("Viewport",p,new Vector2(.02f,.32f),new Vector2(.98f,.67f));Background(viewport,MobileUI.Well);viewport.gameObject.AddComponent<RectMask2D>();
            scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.viewport=viewport;
            content=Rect("CardList",viewport,new Vector2(0,1),Vector2.one);content.pivot=new Vector2(.5f,1);content.anchoredPosition=Vector2.zero;scroll.content=content;
            preview=Label(p,"",22,new Vector2(.02f,.09f),new Vector2(.72f,.24f),TextAnchor.MiddleLeft);
            mergeButton=ButtonAt(p,"Объединить",new Vector2(.74f,.10f),new Vector2(.99f,.23f),Merge);
            weaponButton=ButtonAt(p,"Оружие (+20%)",new Vector2(.64f,.10f),new Vector2(.81f,.23f),()=>Equip(false));
            armorButton=ButtonAt(p,"Доспех (+25% HP)",new Vector2(.82f,.10f),new Vector2(.99f,.23f),()=>Equip(true));
            attackOrder=ButtonAt(p,"На поле",new Vector2(.34f,.10f),new Vector2(.77f,.23f),()=>BeginOrder(false));
            recallOrder=ButtonAt(p,"Отозвать",new Vector2(.78f,.10f),new Vector2(.99f,.23f),RecallOrders);
            formationButton=ButtonAt(p,"Строй",new Vector2(.34f,.235f),new Vector2(.77f,.32f),()=>{formation=(FieldFormation)(((int)formation+1)%4);Refresh();});formationLabel=formationButton.GetComponentInChildren<Text>();
            notice=Label(p,"",18,new Vector2(.02f,.01f),new Vector2(.98f,.09f),TextAnchor.MiddleLeft);
            previewBody=MobileScrollText.Attach(preview,22);Canvas.ForceUpdateCanvases();cardColumns=Columns();
            SetMode(false);
        }
        void SetMode(bool value){confirming=false;orders=false;selectedOrder.Clear();merging=value;first=second=null;feedback="";Refresh();}
        void SetOrdersMode(){orders=true;merging=false;first=second=null;selectedOrder.Clear();feedback="";Refresh();}
        void Close(){PointerUI.ConsumeModalRelease();if(active==this)active=null;gameObject.SetActive(false);Destroy(gameObject);}
        void OpenRecruitment(){if(grid.RaidActive)return;var b=barracks;var g=grid;Close();RecruitmentUI.Open(g,b);}
        void Collect(){if(grid.RaidActive)return;int n=Roster.Recruitment.CollectCards(Roster);feedback=$"Получено карточек: {n}";if(n>0&&!SettlementSave.Write(grid,out string message))feedback+=" · "+message;Refresh();}
        void Choose(BarracksRoster.Warrior unit)
        {
            confirming=false;feedback="";previewBody?.ResetScroll();
            if(orders){if(!unit.Assigned&&!unit.NeedsTreatment){if(!selectedOrder.Remove(unit))selectedOrder.Add(unit);}else feedback="Воин уже назначен или ранен.";}
            else if(!merging){first=unit;second=null;}
            else if(first==unit){first=second;second=null;}
            else if(second==unit)second=null;
            else if(unit.Assigned||unit.NeedsTreatment||unit.Level>=BarracksRoster.Warrior.MaxLevel)feedback="Эта карточка недоступна для объединения.";
            else if(first==null){first=unit;second=null;}
            else if(Roster.CanMerge(first,unit))second=unit;
            else{first=unit;second=null;feedback="Выберите вторую карточку того же класса и уровня.";}
            Refresh();
        }
        void BeginOrder(bool defend)
        {
            if(selectedOrder.Count==0)return;
            if(NatureContextUI.BeginFieldOrder(grid,barracks,selectedOrder,defend,formation))Close();else{feedback="Выбор точки сейчас недоступен.";Refresh();}
        }
        void RecallOrders(){int n=grid.Guards.RecallField(barracks);feedback=$"Возвращаются в казарму: {n}";if(n>0&&!SettlementSave.Write(grid,out var message))feedback+=" · "+message;Refresh();}
        void Equip(bool armor)
        {
            if(orders||merging||grid.RaidActive||grid.IsPaused||grid.Economy.GameOver||!Has(first))return;
            if(Roster.Equip(first,grid.Stock,armor))
            {feedback=armor?"Доспех выдан: +25% максимального HP и +10 п.п. брони.":"Оружие выдано: +20% урона.";if(!SettlementSave.Write(grid,out string message))feedback+=" · "+message;}
            else feedback="Нужен свободный здоровый воин и предмет на складе.";
            Refresh();
        }
        void Merge()
        {
            if(grid.RaidActive||grid.Economy.GameOver||!merging||!Roster.CanMerge(first,second))return;
            if(grid.IsPaused)return;
            if(!confirming){confirming=true;feedback="При неудаче карта №2 исчезнет. Подтвердите риск.";Refresh();return;}
            confirming=false;
            var outcome=Roster.Resolve(first,second,grid.Stock);
            if(outcome==BarracksRoster.MergeResult.Unavailable){feedback="Объединение недоступно";Refresh();return;}
            bool won=outcome==BarracksRoster.MergeResult.Improved;
            SunvaleAudio.Play(won?"rise":"fail");
            feedback=won?$"{BarracksRoster.Name(first.Kind)}   •   Уровень {first.Level}":"Неудача. Вторая карта потеряна, её вещи возвращены.";
            second=null;
            if(!SettlementSave.Write(grid,out string message))feedback+=" · "+message;
            Refresh();
        }
        int Columns()=>MobileUI.WarriorColumns(scroll.viewport.rect.width);
        void Rebuild()
        {
            float previous=tiles.Count==0?1:scroll.verticalNormalizedPosition;
            foreach(Transform child in content){child.gameObject.SetActive(false);Destroy(child.gameObject);}tiles.Clear();
            int columns=cardColumns;const float height=94f;
            var list=shown;content.sizeDelta=new Vector2(0,Mathf.Max(1,Mathf.CeilToInt(list.Count/(float)columns)*height));
            for(int i=0;i<list.Count;i++)
            {
                var unit=list[i];int col=i%columns,row=i/columns;
                var card=Rect("Card_"+i,content,new Vector2(col/(float)columns,1),new Vector2((col+1)/(float)columns,1));card.offsetMin=new Vector2(4,-(row+1)*height+4);card.offsetMax=new Vector2(-4,-row*height-4);
                var tile=new Tile{Unit=unit,Background=Background(card,CardColor)};tile.Button=card.gameObject.AddComponent<Button>();Configure(tile.Button,tile.Background,()=>Choose(unit));
                var holder=Rect("PortraitArea",card,new Vector2(.015f,.22f),new Vector2(.42f,.96f));
                var image=Rect("Portrait",holder,Vector2.zero,Vector2.one);
                var raw=image.gameObject.AddComponent<RawImage>();raw.texture=atlas;raw.uvRect=RecruitmentUI.UV(unit.Kind,RecruitmentSymbol.Warrior);raw.raycastTarget=false;if(!atlas)raw.color=Color.clear;
                var fitter=image.gameObject.AddComponent<AspectRatioFitter>();fitter.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fitter.aspectRatio=1;
                var name=Label(card,BarracksRoster.Name(unit.Kind),18,new Vector2(.40f,.56f),new Vector2(.98f,.99f));name.fontStyle=FontStyle.Bold;
                tile.Stats=Label(card,"",18,new Vector2(.40f,.27f),new Vector2(.98f,.61f));
                tile.State=Label(card,"",15,new Vector2(.02f,.01f),new Vector2(.98f,.29f));tiles.Add(tile);
            }
            Canvas.ForceUpdateCanvases();scroll.StopMovement();scroll.verticalNormalizedPosition=Mathf.Clamp01(previous);
        }
        bool Has(BarracksRoster.Warrior unit){if(unit==null)return false;foreach(var w in Roster.Units)if(w==unit)return true;return false;}
        void Refresh()
        {
            if(!barracks||barracks.Roster==null)return;
            selectedOrder.RemoveAll(w=>!Has(w)||w.Assigned||w.NeedsTreatment);
            if(!Has(first))first=null;if(!Has(second))second=null;
            shown.Clear();
            for(int i=0;i<Roster.Count;i++)
            {
                var w=Roster.Units[i];
                if(filter>=0&&(int)w.Kind!=filter)continue;
                if(orders&&(w.Assigned||w.NeedsTreatment))continue;
                if(merging&&(w.Assigned||w.NeedsTreatment||w.Level>=BarracksRoster.Warrior.MaxLevel))continue;
                shown.Add(w);
            }
            if(merging)shown.Sort((a,b)=>{
                int diff=a.Kind.CompareTo(b.Kind);if(diff!=0)return diff;
                diff=a.Level.CompareTo(b.Level);if(diff!=0)return diff;
                return b.Experience.CompareTo(a.Experience);
            });
            bool changed=tiles.Count!=shown.Count;
            if(!changed)for(int i=0;i<tiles.Count;i++)if(tiles[i].Unit!=shown[i]){changed=true;break;}
            if(changed)Rebuild();
            balance.text=$"Воины   {Roster.Count}/{Roster.Capacity}    •    Резерв   {Roster.Recruitment.PendingCardCount}    •    Грифоны   {grid.Stock.Get(ResourceStock.Griffin)}";
            collectionTab.targetGraphic.color=!orders&&!merging?SelectedColor:CardColor;
            upgradeTab.targetGraphic.color=merging?SelectedColor:CardColor;
            ordersTab.targetGraphic.color=orders?SelectedColor:CardColor;
            modeLabel.text=orders?"Выберите бойцов":merging?"Две свободные карты одного класса и уровня":"Выберите бойца для снаряжения";
            if(shown.Count==0)modeLabel.text=Roster.Count==0?"Отряд пуст. Откройте найм.":"Нет подходящих бойцов";
            foreach(var tile in tiles)
            {
                var w=tile.Unit;bool chosen=orders?selectedOrder.Contains(w):w==first||w==second;bool locked=w.Assigned||w.NeedsTreatment||w.Level>=BarracksRoster.Warrior.MaxLevel;
                tile.Background.color=chosen?SelectedColor:merging&&first!=null&&Roster.CanMerge(first,w)?MobileUI.Highlight:(merging&&locked||orders&&(w.Assigned||w.NeedsTreatment))?DisabledColor:CardColor;
                tile.Stats.text=$"Ур. {w.Level}";
                tile.State.text=(chosen?(orders?"Выбран":w==first?"№1   ":"№2   "):"")+
                    (w.Assigned?"На службе":w.NeedsTreatment?"Лечение":orders&&chosen?"":$"HP {w.Health:0} / {w.MaxHealth:0}");
                tile.State.color=chosen?Gold:MobileUI.TextColor;
            }
            mergeButton.gameObject.SetActive(merging);bool canMerge=Roster.CanMerge(first,second);mergeButton.interactable=canMerge&&!grid.RaidActive&&!grid.Economy.GameOver;
            collectButton.interactable=!grid.RaidActive&&Roster.Free>0&&Roster.Recruitment.PendingCardCount>0;recruitButton.interactable=!grid.RaidActive;
            if(first==null)preview.text=Roster.Count==0?"Карточек пока нет. Выиграйте их в слотах.":merging?"Выберите первую карточку.":"Выберите карточку.";
            else if(merging&&canMerge)
            {
                int rate=BarracksRoster.Chance(first.Level);
                mergeButton.GetComponentInChildren<Text>().text=confirming?"Подтвердить":$"Слияние  {rate}%";
                preview.text=$"{BarracksRoster.Name(first.Kind)}   •   {first.Level} → {first.Level+1}   •   Успех {rate}%\nРиск {100-rate}%   •   Карта №2 исчезнет без улучшения.";
            }
            else preview.text=merging?$"{BarracksRoster.Name(first.Kind)}   ·   Ур. {first.Level}   ·   Шанс {BarracksRoster.Chance(first.Level)}%\nВыберите вторую карту":$"{BarracksRoster.Name(first.Kind)}   ·   Ур. {first.Level}   ·   Опыт {first.Experience}\nУрон {first.Damage*grid.Economy.Research.DamageMultiplier(first.HasWeapon):0.#}   ·   Броня {grid.Economy.Research.Armor(first.Kind,first.HasArmor)}%";
            if(!canMerge){confirming=false;mergeButton.GetComponentInChildren<Text>().text="Слияние";}
            formationButton.gameObject.SetActive(orders);formationLabel.text="Строй   "+FormationLayout.Name(formation)+"  ›";
            attackOrder.gameObject.SetActive(orders);recallOrder.gameObject.SetActive(orders);
            attackOrder.interactable=selectedOrder.Count>0&&!grid.IsPaused;recallOrder.interactable=grid.Guards.FieldCount(barracks)>0;
            bool equipment=!orders&&!merging;
            weaponButton.gameObject.SetActive(equipment);armorButton.gameObject.SetActive(equipment);
            bool equipAvailable=equipment&&!grid.RaidActive&&!grid.IsPaused&&!grid.Economy.GameOver;
            weaponButton.interactable=equipAvailable&&Roster.CanEquip(first,grid.Stock,false);
            armorButton.interactable=equipAvailable&&Roster.CanEquip(first,grid.Stock,true);
            previewBody.Viewport.anchorMax=new Vector2(orders ? .33f : equipment ? .63f : .72f,.32f);
            if(equipment){preview.text+=$"\nОружие: {grid.Stock.Get(ResourceStock.Weapons)} · Доспехи: {grid.Stock.Get(ResourceStock.Armor)}";}
            if(orders)preview.text=Roster.Count==0?"Нет воинов. Наймите их в слотах.":$"Выбрано: {selectedOrder.Count}\nВ поле: {grid.Guards.FieldCount(barracks)}\nСтрой: {FormationLayout.Name(formation)}";
            notice.text=orders?feedback:grid.RaidActive?"Рейд: объединение и получение наград временно недоступны.":feedback;
        }
        void Update(){if(!grid||!barracks||!barracks.IsComplete||grid.Economy.GameOver){Close();return;}MobileUI.SafePanel(safePanel);int columns=Columns();if(columns!=cardColumns){cardColumns=columns;Rebuild();Refresh();}if(Time.unscaledTime>=refreshAt){refreshAt=Time.unscaledTime+.25f;Refresh();}}
        void OnDestroy(){if(active==this)active=null;}
        static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max){var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=rt.offsetMax=Vector2.zero;return rt;}
        static Image Background(RectTransform rt,Color color){var img=MobileUI.Skin(rt.gameObject.AddComponent<Image>());img.color=color;return img;}
        Text Label(Transform parent,string value,int size,Vector2 min,Vector2 max,TextAnchor align=TextAnchor.MiddleCenter)
        {var r=Rect("Label",parent,min,max);r.offsetMin=new Vector2(4,2);r.offsetMax=new Vector2(-4,-2);var t=r.gameObject.AddComponent<TownText>();t.font=font;t.text=value;t.fontSize=size;t.alignment=align;t.color=Color.white;t.raycastTarget=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=12;t.resizeTextMaxSize=size;return t;}
        static void Configure(Button b,Image img,UnityEngine.Events.UnityAction action){b.targetGraphic=img;var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;MobileUI.ButtonFeedback(b);b.onClick.AddListener(action);}
        Button ButtonAt(Transform parent,string value,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction action){var r=Rect("Button",parent,min,max);r.offsetMin=new Vector2(3,3);r.offsetMax=new Vector2(-3,-3);var bg=Background(r,CardColor);var b=r.gameObject.AddComponent<Button>();Configure(b,bg,action);Label(r,value,24,Vector2.zero,Vector2.one);return b;}
    }
}

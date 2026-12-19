using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Real moving reel strips, clipped by RectMask2D; gameplay randomness is separate from visual filler.
    public sealed class RecruitmentUI : MonoBehaviour
    {
        static RecruitmentUI active;
        public static bool IsOpen=>active!=null||WarriorCardsUI.IsOpen;
        static readonly Color Ink=MobileUI.Well, Brass=MobileUI.Surface, Green=MobileUI.Action;
        readonly bool[] winning=new bool[RecruitmentGame.Columns];
        int choiceA=-1,choiceB=-1;
        Button turn,accept;
        Text turnText;
        WorldGrid grid; PlacedBuilding barracks; Font font; Texture2D atlas;
        GameObject chooser,machine,paytable; Text[] payRows; Text payTitle; Text balance,heading,resultLabel,pendingLabel,help,chooserNotice; Button spin,back,close,collect,rules; Text spinLabel;
        readonly Button[] reroll=new Button[RecruitmentGame.Columns];
        readonly Reel[] reels=new Reel[RecruitmentGame.Columns];
        readonly System.Random visualRandom=new System.Random();
        WarriorKind kind; bool spinning; string message=""; float elapsed,refreshAt;
        RecruitmentGame Game=>barracks.Roster.Recruitment;
        static int Draw(int max)=>UnityEngine.Random.Range(0,max);

        sealed class Tile { public RectTransform Root; public RawImage Icon; public Text Name; }
        sealed class Reel
        {
            public Button Select;
            public RectTransform Window; public Image Frame; public Tile Current,Next;
            public RecruitmentSymbol Shown; public RecruitmentSymbol[] Strip; public float Duration;
            public int LastStep=-1; public bool Moving;
        }
        public static bool Open(WorldGrid grid,PlacedBuilding building)
        {
            if(active||WarriorCardsUI.IsOpen||!grid||grid.Economy==null||grid.Economy.GameOver||!building||!building.IsComplete||building.Roster==null)return false;
            var go=new GameObject("Recruitment_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(grid.transform,false);var ui=go.AddComponent<RecruitmentUI>();active=ui;ui.grid=grid;ui.barracks=building;ui.Build();return true;
        }
        RectTransform safePanel;
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");atlas=Resources.Load<Texture2D>("RecruitmentIcons");
            var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=200;
            GetComponent<GraphicRaycaster>().blockingObjects=GraphicRaycaster.BlockingObjects.None;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1440,810);scaler.matchWidthOrHeight=.5f;
            var backdrop=Rect("Backdrop",transform,Vector2.zero,Vector2.one);ImageAt(backdrop,new Color(.035f,.04f,.035f,.95f));
            var panel=safePanel=Rect("Cabinet",backdrop,new Vector2(.045f,.055f),new Vector2(.955f,.945f));ImageAt(panel,Brass);MobileUI.SafePanel(safePanel);
            var interior=Rect("Wood",panel,new Vector2(.006f,.012f),new Vector2(.994f,.988f));ImageAt(interior,MobileUI.Panel);
            heading=Label(interior,"Дом найма",42,new Vector2(.025f,.89f),new Vector2(.79f,.99f));
            close=ButtonAt(interior,"Закрыть",new Vector2(.80f,.89f),new Vector2(.985f,.99f),CloseRecruitment,MobileUI.Surface);
            balance=Label(interior,"",29,new Vector2(.025f,.82f),new Vector2(.975f,.89f));
            var ch=Rect("ChooseClass",interior,new Vector2(.025f,.19f),new Vector2(.975f,.81f));chooser=ch.gameObject;
            Label(ch,"Кого пригласить в отряд?",34,new Vector2(0,.84f),new Vector2(1,1));
            for(int i=0;i<BarracksRoster.KindCount;i++)
            {
                var selected=(WarriorKind)i;float width=1f/BarracksRoster.KindCount;float x=i*width+.006f;
                var card=Rect("Class_"+selected,ch,new Vector2(x,.13f),new Vector2(x+width-.012f,.82f));var img=ImageAt(card,Green);
                var b=card.gameObject.AddComponent<Button>();Configure(b,img,()=>Select(selected));
                Icon(card,selected,RecruitmentSymbol.Warrior,new Vector2(.18f,.32f),new Vector2(.82f,.92f));
                Label(card,BarracksRoster.Name(selected),36,new Vector2(.03f,.14f),new Vector2(.97f,.32f));
                Label(card,"Шанс знака   "+RecruitmentGame.Chance(selected,RecruitmentSymbol.Warrior)+"%",25,new Vector2(.02f,.01f),new Vector2(.98f,.14f));
            }
            chooserNotice=Label(ch,"1 грифон за раунд   •   Три одинаковых портрета дают бойца",28,new Vector2(0,0),new Vector2(1,.12f));
            var m=Rect("Machine",interior,new Vector2(.025f,.19f),new Vector2(.975f,.82f));machine=m.gameObject;
            back=ButtonAt(m,"К выбору",new Vector2(0,.80f),new Vector2(.20f,.995f),ShowChooser,Green);
            help=Label(m,"",25,new Vector2(.21f,.80f),new Vector2(.77f,.995f));
            rules=ButtonAt(m,"Награды",new Vector2(.78f,.80f),new Vector2(1,.995f),ShowPaytable,Green);
            for(int i=0;i<reels.Length;i++)
            {
                int index=i;float x=.004f+i*.2f;
                var frame=Rect("Reel_"+i,m,new Vector2(x,.40f),new Vector2(x+.192f,.79f));
                var r=new Reel();reels[i]=r;r.Frame=ImageAt(frame,Brass);
                r.Window=Rect("ClippedWindow",frame,new Vector2(.025f,.025f),new Vector2(.975f,.975f));ImageAt(r.Window,Ink);r.Window.gameObject.AddComponent<RectMask2D>();
                r.Select=frame.gameObject.AddComponent<Button>();
                Configure(r.Select,r.Frame,()=>StartReroll(index));
                r.Current=CreateTile(r.Window);r.Next=CreateTile(r.Window);r.Next.Root.gameObject.SetActive(false);
                reroll[i]=ButtonAt(m,"Сменить",new Vector2(x,.24f),new Vector2(x+.192f,.395f),()=>StartReroll(index),MobileUI.Surface);
            }
            resultLabel=Label(m,"",30,new Vector2(0,.14f),new Vector2(1,.24f));
            spin=ButtonAt(m,"Играть • 1 грифон",new Vector2(0,0),new Vector2(.49f,.14f),StartSpin,Green);
            accept=ButtonAt(m,"Забрать",new Vector2(.51f,0),new Vector2(1,.14f),()=>{
                if(SettleBeforeLeaving(out var receipt)){message=receipt;choiceA=choiceB=-1;Refresh();}
            },MobileUI.Action);
            turn=ButtonAt(interior,"",new Vector2(.03f,.025f),new Vector2(.68f,.155f),FinishReroll,MobileUI.Action);
            turnText=turn.GetComponentInChildren<Text>();
            spinLabel=spin.GetComponentInChildren<Text>();spinLabel.fontSize=44;spinLabel.resizeTextMaxSize=44;
            pendingLabel=Label(interior,"",24,new Vector2(.025f,.015f),new Vector2(.72f,.175f));
            collect=ButtonAt(interior,"Забрать остаток",new Vector2(.72f,.025f),new Vector2(.985f,.175f),()=>{if(grid.RaidActive)return;Game.Collect(grid.Stock);Game.CollectCards(barracks.Roster);SettlementSave.Write(grid,out _);Refresh();},Green);
            BuildPaytable(interior);
            if(Game.Active)Select(Game.Kind);else ShowChooser();Refresh();
        }
        void Select(WarriorKind selected)
        {
            if(spinning||(Game.Active&&Game.Kind!=selected))return;
            choiceA=choiceB=-1;kind=selected;chooser.SetActive(false);machine.SetActive(true);heading.text="НАЙМ • "+BarracksRoster.Name(kind).ToUpperInvariant();
            help.text="3 / 4 / 5 портретов   →   1 / 3 / 5 бойцов";
            message="Совпадения в любых ячейках";
            for(int i=0;i<reels.Length;i++)SetRest(reels[i],Game.Active?Game.Line[i]:(RecruitmentSymbol)((i+1)%RecruitmentGame.SymbolCount));
            if(Game.Active)Reveal();Refresh();
        }
        // The round is paid for already. Leaving the machine settles its actual
        // class and final line, without charging for or generating a new spin.
        bool SettleBeforeLeaving(out string receipt)
        {
            receipt="";
            if(spinning||!grid||!barracks||barracks.Roster==null||grid.Economy.GameOver)return false;
            if(!Game.Active)return true;
            // Preserve the existing raid pause; the pending round survives a close.
            if(grid.RaidActive)return false;
            var previousKind=Game.Kind;
            var prize=RecruitmentGame.Evaluate(Game.Line);
            if(!Game.Accept(barracks.Roster,grid.Stock,out int count,out int overflow))return false;
            receipt=Receipt(previousKind,prize,count,overflow);
            if(!SettlementSave.Write(grid,out string saveMessage))receipt+=" · "+saveMessage;
            return true;
        }
        void ShowChooser()
        {
            if(!SettleBeforeLeaving(out string receipt))return;
            chooserNotice.text=string.IsNullOrEmpty(receipt)?"1 грифон за раунд   •   Три одинаковых портрета дают бойца":receipt;
            chooser.SetActive(true);machine.SetActive(false);heading.text="Дом найма";Refresh();
        }
        void CloseRecruitment()
        {
            if(spinning)return;
            // During a raid recruitment is paused, but closing the overlay is
            // allowed: the paid result remains in the barracks for later.
            if(grid&&grid.RaidActive){PointerUI.ConsumeModalRelease();Destroy(gameObject);return;}
            if(SettleBeforeLeaving(out _)){PointerUI.ConsumeModalRelease();Destroy(gameObject);}
        }
        void StartSpin()
        {
            if(spinning||!barracks||grid.Economy.GameOver||grid.RaidActive){Refresh();return;}
            var previous=Game.Active?RecruitmentGame.Evaluate(Game.Line):null;
            bool started=Game.Continue(barracks.Roster,grid.Stock,kind,Draw,out bool settled,out int count,out int overflow);
            string receipt=settled?Receipt(kind,previous,count,overflow):"";
            if(settled&&!SettlementSave.Write(grid,out string saveMessage))receipt+=" · "+saveMessage;
            if(!started){if(settled)message=receipt;Refresh();return;}
            foreach(var reel in reels)reel.Frame.color=Brass;
            choiceA=choiceB=-1;SunvaleAudio.Play("spin");if(!settled)SettlementSave.Write(grid,out _);
            spinning=true;elapsed=0;message=settled?receipt+" • Новая игра…":"Барабаны вращаются…";
            for(int i=0;i<reels.Length;i++)Prepare(reels[i],Game.Line[i],10+i*2,.68f+i*.13f);
            Refresh();
        }
        void StartReroll(int i)
        {
            if(spinning||grid.RaidActive||Game.Rerolled||!Game.Active)return;
            if(i==choiceA){choiceA=choiceB;choiceB=-1;}
            else if(i==choiceB)choiceB=-1;
            else if(choiceA<0)choiceA=i;
            else choiceB=i;
            Refresh();
        }
        void FinishReroll()
        {
            if(spinning||grid.RaidActive||grid.IsPaused||!Game.Reroll(choiceA,choiceB,Draw))return;
            SettlementSave.Write(grid,out _);
            SunvaleAudio.Play("spin");
            spinning=true;elapsed=0;message="Новые знаки…";
            Prepare(reels[choiceA],Game.Line[choiceA],12,.86f);
            if(choiceB>=0)Prepare(reels[choiceB],Game.Line[choiceB],15,1.03f);
            choiceA=choiceB=-1;Refresh();
        }
        void Prepare(Reel r,RecruitmentSymbol final,int steps,float duration)
        {
            r.Strip=new RecruitmentSymbol[steps+1];r.Strip[0]=r.Shown;
            for(int i=1;i<steps;i++)r.Strip[i]=(RecruitmentSymbol)visualRandom.Next(RecruitmentGame.SymbolCount);
            r.Strip[steps]=final;r.Duration=duration;r.LastStep=-1;r.Moving=true;r.Frame.color=Brass;r.Next.Root.gameObject.SetActive(true);
        }
        void Update()
        {
            if(!grid||!barracks||!barracks.IsComplete||grid.Economy.GameOver){Destroy(gameObject);return;}
            MobileUI.SafePanel(safePanel);
            if(spinning)
            {
                elapsed+=grid.IsPaused?0f:Time.unscaledDeltaTime;bool moving=false;
                foreach(var r in reels)
                {
                    if(!r.Moving)continue;
                    float t=Mathf.Clamp01(elapsed/r.Duration);if(t>=1){SunvaleAudio.Play("tick",.07f);SetRest(r,r.Strip[r.Strip.Length-1]);continue;}
                    float distance=(r.Strip.Length-1)*(1-(1-t)*(1-t)*(1-t));int step=Mathf.Min(r.Strip.Length-2,Mathf.FloorToInt(distance));float part=Mathf.Clamp01(distance-step);
                    if(step!=r.LastStep){Show(r.Current,r.Strip[step]);Show(r.Next,r.Strip[step+1]);r.LastStep=step;}
                    float height=r.Window.rect.height;r.Current.Root.anchoredPosition=new Vector2(0,-part*height);r.Next.Root.anchoredPosition=new Vector2(0,(1-part)*height);moving=true;
                }
                if(!moving){spinning=false;Reveal();if(RecruitmentGame.Evaluate(Game.Line).Warriors>0)SunvaleAudio.Play("rise");Refresh();}
            }
            if(Time.unscaledTime>=refreshAt){refreshAt=Time.unscaledTime+.15f;Refresh();}
        }
        void Reveal()
        {
            var prize=RecruitmentGame.Evaluate(Game.Line);System.Array.Copy(prize.Winning,winning,winning.Length);for(int i=0;i<reels.Length;i++){SetRest(reels[i],Game.Line[i]);reels[i].Frame.color=prize.Winning[i]?new Color(.53f,.78f,.36f):Brass;}
            var text=new StringBuilder();if(prize.Warriors>0)text.Append("Карточки: ").Append(BarracksRoster.Name(kind)).Append(" ур. 1 ×").Append(prize.Warriors).Append("   ");
            foreach(var pair in prize.Resources)text.Append(RecruitmentGame.ResourceName(pair.Key)).Append(" +").Append(pair.Value).Append("   ");
            message=text.Length==0?"Нет совпадений":text.ToString();if(prize.Warriors>barracks.Roster.Free)message+=" | лишние карты сохранятся в резерве";
        }
        string Receipt(WarriorKind rewardedKind,RecruitmentPrize prize,int count,int overflow)
        {
            var receipt=new StringBuilder("Награда: ");
            if(count>0)receipt.Append("Карточки: ").Append(BarracksRoster.Name(rewardedKind)).Append(" ур. 1 ×").Append(count).Append("   ");
            foreach(var pair in prize.Resources)receipt.Append(RecruitmentGame.ResourceName(pair.Key)).Append(" +").Append(pair.Value).Append("   ");
            if(count==0&&overflow==0&&prize.Resources.Count==0)receipt.Append("нет выигрыша");
            if(overflow>0)receipt.Append(" | Карточки в резерве: ").Append(overflow);
            if(Game.PendingResources.Count>0)receipt.Append(" | Часть материалов ожидает места");
            return receipt.ToString();
        }
        void Refresh()
        {
            if(!barracks||barracks.Roster==null)return;
            var roster=barracks.Roster;balance.text=$"Грифоны   {grid.Stock.Get(ResourceStock.Griffin)}      •      Отряд   {roster.Count}/{roster.Capacity}";
            close.interactable=!spinning;back.interactable=!spinning&&(!Game.Active||!grid.RaidActive);rules.interactable=!spinning;
            bool canSpin=roster.Free>0&&grid.Stock.CanAfford(ResourceStock.Griffin,RecruitmentGame.SpinCost);
            spin.interactable=!spinning&&!grid.RaidActive&&(Game.Active||canSpin);
            spinLabel.text=Game.Active?"Забрать и сыграть   •   1":"Играть   •   1 грифон";
            spin.interactable&=canSpin;
            accept.interactable=Game.Active&&!spinning&&!grid.RaidActive;
            bool select=machine.activeSelf&&Game.Active&&!Game.Rerolled&&!spinning&&!grid.RaidActive;
            turn.gameObject.SetActive(select);
            turn.interactable=choiceA>=0;
            turnText.text=choiceA<0?"Отметьте 1–2 ячейки":choiceB<0?"Сменить одну бесплатно":"Сменить две бесплатно";
            for(int i=0;i<reroll.Length;i++)
            {
                var b=reroll[i];b.interactable=select;reels[i].Select.interactable=select;
                bool chosen=i==choiceA||i==choiceB;
                b.targetGraphic.color=chosen?MobileUI.Highlight:Brass;
                if(!Game.Active)reels[i].Frame.color=Brass;
                if(select)reels[i].Frame.color=chosen?MobileUI.Accent:winning[i]?new Color(.36f,.91f,.65f):Brass;
                b.GetComponentInChildren<Text>().text=chosen?"Выбрано":select?"Сменить":Game.Active&&Game.Rerolled?"Готово":"•";
            }
            resultLabel.text=grid.RaidActive?"Рейд: найм приостановлен. Результат сохранён.":message;
            if(!spinning&&!Game.Active&&roster.Free==0)resultLabel.text="Казарма заполнена. "+message;
            else if(!spinning&&!Game.Active&&grid.Stock.Get(ResourceStock.Griffin)==0)resultLabel.text="Нет грифонов. "+message;
            var pending=new StringBuilder();foreach(var pair in Game.PendingResources)pending.Append(RecruitmentGame.ResourceName(pair.Key)).Append(": ").Append(pair.Value).Append("   ");
            if(Game.PendingCardCount>0)pending.Append("Карточки в резерве: ").Append(Game.PendingCardCount);
            pendingLabel.text=pending.Length>0&&!select?"Награды в резерве: "+pending:"";collect.gameObject.SetActive(pending.Length>0);collect.interactable=!spinning&&!grid.RaidActive&&(Game.PendingResources.Count>0||roster.Free>0);
        }
        void BuildPaytable(Transform parent)
        {
            var p=Rect("Paytable",parent,new Vector2(.012f,.02f),new Vector2(.988f,.985f));paytable=p.gameObject;ImageAt(p,Brass);
            var panel=Rect("PaytableInner",p,new Vector2(.007f,.012f),new Vector2(.993f,.988f));ImageAt(panel,Ink);
            payTitle=Label(panel,"",37,new Vector2(.02f,.87f),new Vector2(.78f,.98f));
            ButtonAt(panel,"Назад",new Vector2(.80f,.88f),new Vector2(.98f,.98f),()=>paytable.SetActive(false),Green);
            Label(panel,"Символ                     Шанс в ячейке                 2 / 3 / 4 / 5 совпадений",30,new Vector2(.02f,.77f),new Vector2(.98f,.87f));
            payRows=new Text[RecruitmentGame.SymbolCount];
            for(int i=0;i<payRows.Length;i++)
            {
                float y=.76f-i*.092f;
                var row=Rect("Reward_"+i,panel,new Vector2(.035f,y-.087f),new Vector2(.965f,y));
                ImageAt(row,i%2==0?MobileUI.Panel:MobileUI.Surface);
                payRows[i]=Label(row,"",30,Vector2.zero,Vector2.one);
            }
            Label(panel,"Совпадения суммируются независимо от положения символов. Один бесплатный переброс до двух ячеек за раунд.",24,new Vector2(.025f,.02f),new Vector2(.975f,.10f));
            paytable.SetActive(false);
        }
        void ShowPaytable()
        {
            if(spinning)return;
            payTitle.text="ТАБЛИЦА НАГРАД • "+BarracksRoster.Name(kind).ToUpperInvariant();
            for(int i=0;i<payRows.Length;i++)
            {
                var symbol=(RecruitmentSymbol)i;
                payRows[i].text=$"{RecruitmentGame.Name(symbol,kind)}     •     {RecruitmentGame.Chance(kind,symbol)}%     •     {RecruitmentGame.Reward(symbol,2)} / {RecruitmentGame.Reward(symbol,3)} / {RecruitmentGame.Reward(symbol,4)} / {RecruitmentGame.Reward(symbol,5)}";
            }
            paytable.SetActive(true);
        }
        Tile CreateTile(RectTransform parent)
        {
            var t=new Tile();t.Root=Rect("SymbolTile",parent,Vector2.zero,Vector2.one);ImageAt(t.Root,new Color(.33f,.23f,.14f));
            t.Icon=Icon(t.Root,kind,RecruitmentSymbol.Warrior,new Vector2(.13f,.23f),new Vector2(.87f,.95f));
            t.Name=Label(t.Root,"",27,new Vector2(.02f,.01f),new Vector2(.98f,.23f));return t;
        }
        void SetRest(Reel r,RecruitmentSymbol symbol){r.Moving=false;r.Shown=symbol;r.Current.Root.anchoredPosition=Vector2.zero;Show(r.Current,symbol);r.Next.Root.gameObject.SetActive(false);r.Frame.color=Brass;}
        void Show(Tile tile,RecruitmentSymbol symbol){tile.Name.text=symbol==RecruitmentSymbol.Warrior?BarracksRoster.Name(kind)+" · карта ур. 1":RecruitmentGame.Name(symbol,kind);tile.Icon.uvRect=UV(kind,symbol);}
        internal static UnityEngine.Rect UV(WarriorKind kind,RecruitmentSymbol symbol){int index=symbol==RecruitmentSymbol.Warrior?(int)kind:BarracksRoster.KindCount-1+(int)symbol;float width=1f/(BarracksRoster.KindCount+RecruitmentGame.SymbolCount-1);return new UnityEngine.Rect(index*width,0,width,1);}
        RawImage Icon(Transform parent,WarriorKind kind,RecruitmentSymbol s,Vector2 min,Vector2 max)
        {
            var holder=Rect("IconArea",parent,min,max);var rt=Rect("Icon",holder,Vector2.zero,Vector2.one);var icon=rt.gameObject.AddComponent<RawImage>();icon.texture=atlas;icon.uvRect=UV(kind,s);icon.raycastTarget=false;
            if(!atlas)icon.color=Color.clear;var aspect=rt.gameObject.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=1;return icon;
        }
        static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=rt.offsetMax=Vector2.zero;return rt;}
        static Image ImageAt(RectTransform rt,Color color){var img=MobileUI.Skin(rt.gameObject.AddComponent<Image>());img.color=color;return img;}
        Text Label(Transform parent,string value,int size,Vector2 min,Vector2 max)
        {var rt=Rect("Label",parent,min,max);rt.offsetMin=new Vector2(3,2);rt.offsetMax=new Vector2(-3,-2);var t=rt.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.text=value;t.alignment=TextAnchor.MiddleCenter;t.color=new Color(.98f,.92f,.77f);t.raycastTarget=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=12;t.resizeTextMaxSize=size;return t;}
        static void Configure(Button b,Image image,UnityEngine.Events.UnityAction action){b.targetGraphic=image;var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;MobileUI.ButtonFeedback(b);b.onClick.AddListener(action);}
        Button ButtonAt(Transform parent,string text,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction action,Color color)
        {var rt=Rect("Button",parent,min,max);rt.offsetMin=new Vector2(4,3);rt.offsetMax=new Vector2(-4,-3);var image=ImageAt(rt,color);var b=rt.gameObject.AddComponent<Button>();Configure(b,image,action);Label(rt,text,38,Vector2.zero,Vector2.one);return b;}
        void OnDestroy(){if(active==this)active=null;}
    }
}

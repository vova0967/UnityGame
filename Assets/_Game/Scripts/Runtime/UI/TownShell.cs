using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // All coordinates are canvas units. The safe area and scale are recalculated on rotation.
    public sealed class TownShell : MonoBehaviour
    {
        static TownShell live;
        WorldGrid grid;
        Canvas canvas;
        RectTransform root,safe,shade,sheet,badge,dryBadge,toast,progress;
        Text badgeLabel,dryLabel,notice,progressLabel;
        ValleyGlyph eventIcon;
        Font font;
        bool playing,hasSave,ownsPause;
        float expires,next;
        readonly Queue<string> messages=new Queue<string>();
        readonly Queue<int> events=new Queue<int>();
        int lastSeason,lastWeather,currentEvent;
        static readonly Vector2 Half=new Vector2(.5f,.5f);
        static string Timer(float time){int n=Mathf.CeilToInt(Mathf.Max(0,time));return $"{n/60:00}:{n%60:00}";}
        static RectTransform Box(Transform parent,string name,float x,float y,float width,float height)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=r.pivot=Half;r.sizeDelta=new Vector2(width,height);r.anchoredPosition=new Vector2(x,y);return r;
        }
        static void Fill(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;}
        static Image Tint(RectTransform r,Color color,bool block=true)
        {
            var image=MobileUI.Skin(r.gameObject.AddComponent<Image>());image.color=color;image.raycastTarget=block;return image;
        }
        Text TextAt(Transform parent,string value,float x,float y,float w,float h,int size,Color color,bool bold=false)
        {
            var t=Box(parent,"Label",x,y,w,h).gameObject.AddComponent<TownText>();
            t.font=font;t.fontSize=size;t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;t.alignment=TextAnchor.MiddleCenter;
            t.resizeTextForBestFit=true;t.resizeTextMaxSize=size;t.resizeTextMinSize=14;t.raycastTarget=false;t.color=color;t.text=value;return t;
        }
        Button ButtonAt(Transform parent,string text,float x,float y,float w,float h,UnityEngine.Events.UnityAction click,Color color,out Text label)
        {
            var r=Box(parent,"Choice",x,y,w,h);var bg=Tint(r,color);var b=r.gameObject.AddComponent<Button>();b.targetGraphic=bg;
            MobileUI.ButtonFeedback(b);b.onClick.AddListener(click);
            label=TextAt(r,text,0,0,w-18,h-8,25,MobileUI.TextColor,true);return b;
        }
        Button Choice(string text,float y,UnityEngine.Events.UnityAction click,bool primary=false)
            =>ButtonAt(sheet,text,0,y,476,70,click,primary?MobileUI.Action:MobileUI.Surface,out _);
        void Body(string text,float y,float h=86)=>TextAt(sheet,text,0,y,470,h,24,MobileUI.TextColor);
        internal void Init(WorldGrid world,bool saved,bool fresh)
        {
            grid=world;live=this;hasSave=saved;playing=fresh;
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root=Box(null,"WildTown UI",0,0,0,0);
            canvas=root.gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=510;
            var scaler=root.gameObject.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(960,960);scaler.matchWidthOrHeight=.5f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            safe=Box(root,"Safe",0,0,0,0);Fit();
            toast=Box(safe,"Notice",0,54,500,67);toast.anchorMin=toast.anchorMax=new Vector2(.5f,0);Tint(toast,MobileUI.Panel,false);
            notice=TextAt(toast,"",0,0,472,58,23,MobileUI.Accent,true);toast.gameObject.SetActive(false);
            badge=(RectTransform)ButtonAt(safe,"",0,-115,163,58,()=>Event(currentEvent),MobileUI.Well,out badgeLabel).transform;
            badge.anchorMin=badge.anchorMax=new Vector2(.5f,1);badgeLabel.rectTransform.anchoredPosition=new Vector2(25,0);
            badgeLabel.rectTransform.sizeDelta=new Vector2(96,48);badge.gameObject.SetActive(false);
            eventIcon=Box(badge,"Season", -48,0,43,43).gameObject.AddComponent<ValleyGlyph>();eventIcon.raycastTarget=false;
            dryBadge=(RectTransform)ButtonAt(safe,"",0,-115,163,58,()=>Event(6),MobileUI.Well,out dryLabel).transform;
            dryBadge.anchorMin=dryBadge.anchorMax=new Vector2(.5f,1);dryLabel.rectTransform.anchoredPosition=new Vector2(25,0);
            dryLabel.rectTransform.sizeDelta=new Vector2(96,48);dryBadge.gameObject.SetActive(false);
            var sun=Box(dryBadge,"Drought",-48,0,43,43).gameObject.AddComponent<ValleyGlyph>();sun.Kind=6;sun.raycastTarget=false;
            progress=Box(safe,"Occupation",0,-180,325,48);progress.anchorMin=progress.anchorMax=new Vector2(.5f,1);
            Tint(progress,MobileUI.Panel,false);progressLabel=TextAt(progress,"",0,0,312,44,21,MobileUI.Accent,true);progress.gameObject.SetActive(false);
            grid.BuildingPlaced+=Started;grid.BuildingCompleted+=Completed;
            if(!fresh)Main();
        }
        void Started(PlacedBuilding b)=>Toast("Строительство начато · "+b.Definition.displayName);
        void Completed(PlacedBuilding b)=>Toast("Построено · "+b.Definition.displayName);
        public static void Menu(){if(live)live.Main();}
        public static void Neighbor(){if(live)live.Foreign();}
        public static void Relics(bool hall){if(live)live.Collection(hall);}
        public static void Toast(string value)
        {
            if(!live||string.IsNullOrEmpty(value))return;
            if(live.messages.Count>=5)live.messages.Dequeue();live.messages.Enqueue(value);
        }
        static string T(string ru,string en)=>TownText.English?en:ru;
        void Fit()
        {
            MobileUI.SafePanel(safe,0);
            if(shade&&sheet)sheet.anchoredPosition=safe.anchoredPosition+(safe.anchorMax+safe.anchorMin-Vector2.one)*root.rect.size*.5f;
            if(sheet)sheet.localScale=Vector3.one*Mathf.Clamp(Mathf.Min((safe.rect.width-24)/548,(safe.rect.height-20)/sheet.sizeDelta.y),.1f,1.08f);
            if(toast)toast.localScale=Vector3.one*Mathf.Clamp01((safe.rect.width-12)/500);
        }
        void Page(string title,float height,bool dismiss=true)
        {
            PointerUI.ConsumeModalRelease();
            if(shade){shade.gameObject.SetActive(false);Destroy(shade.gameObject);}
            else {ownsPause=!grid.IsPaused;if(ownsPause)grid.SetPaused(true);}
            shade=Box(root,"Backdrop",0,0,0,0);Fill(shade);
            Tint(shade,new Color(.024f,.062f,.129f,playing?.62f:.78f));
            sheet=Box(shade,"Panel",0,0,548,height);Tint(sheet,MobileUI.Panel);
            TextAt(sheet,title,dismiss?-19:0,height*.5f-54,dismiss?411:500,70,36,MobileUI.Accent,true);
            Tint(Box(sheet,"Rule",0,height*.5f-101,460,3),new Color(.82f,.62f,.34f,.65f),false);
            if(dismiss)ButtonAt(sheet,"×",222,height*.5f-52,62,62,Close,MobileUI.Well,out _);
            Fit();
        }
        void Close()
        {
            PointerUI.ConsumeModalRelease();if(shade){shade.gameObject.SetActive(false);Destroy(shade.gameObject);}shade=null;sheet=null;
            if(ownsPause)grid.SetPaused(false);ownsPause=false;
        }
        void Main()
        {
            Page("WildTown",playing?721:649,false);
            if(grid.townHall&&grid.townHall.icon){
                var art=Box(sheet,"Town Hall",0,playing?180:146,154,144).gameObject.AddComponent<Image>();art.sprite=grid.townHall.icon;art.preserveAspect=true;
            }
            float y=playing?63:24;
            Choice(T("Продолжить","Continue"),y,()=>{playing=true;Close();if(grid.Valley.state.victory>0)ShowVictory(grid.Valley.state.victory);},true).interactable=hasSave||playing;
            Choice(T("Новая игра","New game"),y-81,NewGame).interactable=!grid.RaidActive;
            Choice(T("Настройки","Settings"),y-162,Settings);
            Choice(T("Об авторах","Credits"),y-243,Credits);
            if(playing){
                ButtonAt(sheet,T("Сохранить","Save"),-122,-261,232,70,()=>{hasSave=SettlementSave.Write(grid,out var info)||hasSave;Close();Toast(info);},MobileUI.Action,out _).interactable=!grid.RaidActive;
                ButtonAt(sheet,T("Загрузить","Load"),122,-261,232,70,()=>{if(!SettlementSave.Reload()){Close();Toast("Нет сохранения");}},MobileUI.Surface,out _).interactable=SettlementSave.Exists&&!grid.RaidActive;
                ButtonAt(sheet,T("Реликвии","Relics")+"    "+grid.Relics.Items.Count+"/"+grid.natureCatalog.relics.Length,0,-328,476,50,()=>Collection(false),MobileUI.Well,out _);
            }
        }
        void NewGame()
        {
            if(!playing&&!hasSave){playing=true;Close();SettlementSave.Write(grid,out _);return;}
            Page(T("Новая игра","New game"),395,false);
            Body(T("Текущая игра останется в резервной копии. Начать заново?","The current game will be backed up. Start over?"),39);
            Choice(T("Начать заново","Start over"),-50,()=>{
                if(!SettlementSave.NewGame(grid,out string info)){Page(T("Новая игра","New game"),355,false);Body(info,5);Choice(T("Назад","Back"),-109,Main);}
            },true);Choice(T("Назад","Back"),-132,Main);
        }
        void Settings()
        {
            Page(T("Настройки","Settings"),520,false);
            Choice(T("Язык    Русский  ›","Language    English  ›"),81,()=>{TownText.Switch();Settings();},true);
            Choice(SunvaleAudio.Setting(true),-1,()=>{SunvaleAudio.Cycle(true);Settings();});
            Choice(SunvaleAudio.Setting(false),-83,()=>{SunvaleAudio.Cycle(false);Settings();});
            Choice(T("Назад","Back"),-183,Main);
        }
        void Credits()
        {
            Page(T("Об авторах","Credits"),416,false);
            Body(T("WildTown   ·   Версия 3\n\nПроект — WildTown\nГрафика, музыка и программирование обновления — OpenAI Codex\nДвижок — Unity",
                "WildTown   ·   Version 3\n\nProject — WildTown\nUpdate art, music and programming — OpenAI Codex\nEngine — Unity"),-1,184);
            Choice(T("Назад","Back"),-144,Main);
        }
        void Collection(bool hall)
        {
            var list=grid.Relics.Items;
            Page(T("Реликвии","Relics")+"   "+list.Count+"/"+grid.natureCatalog.relics.Length,590);
            Body(list.Count==0?T("Отправьте рабочего на раскопки древних руин.","Send a worker to explore ancient ruins."):
                hall?T("Выберите одну реликвию для ратуши.","Choose one relic for the town hall."):T("Активируйте находки в ратуше.","Activate your finds in the town hall."),139);
            int i=0;
            foreach(var r in list){
                bool on=grid.Relics.Active==r.id;
                string effect=r.bonusKind==RelicBonusKind.Woodcutting?T("Рубка леса","Woodcutting"):r.bonusKind==RelicBonusKind.Stonecutting?T("Добыча камня","Quarrying"):T("Посадка леса","Tree planting");
                var b=ButtonAt(sheet,(on?"◆  ":"")+r.displayName+"\n"+effect+"  +"+Mathf.RoundToInt(r.speedBonus*100)+"%",0,28-i++*102,480,91,()=>{
                    if(!hall)return;grid.Relics.Activate(on?null:r.id);SunvaleAudio.Play("quest");
                    SettlementSave.Write(grid,out _);Collection(true);
                },on?MobileUI.Action:MobileUI.Surface,out var cap);
                cap.rectTransform.anchoredPosition=new Vector2(32,0);cap.rectTransform.sizeDelta=new Vector2(384,77);
                var gem=Box(b.transform,"Gem",-182,0,60,60).gameObject.AddComponent<ValleyGlyph>();gem.Kind=7+(int)r.bonusKind;gem.raycastTarget=false;
            }
        }
        void Visit(Vector3 p){Close();var camera=Camera.main;if(camera)camera.GetComponent<IsometricCameraController>()?.Visit(p);}
        void Foreign()
        {
            var v=grid.Valley;var s=v.state;
            Page(T("Соседнее селение","Neighboring town"),710);
            if(!grid.StartupComplete||s.land.Count==0){Body(T("Завершите начальное строительство.","Finish building the starter town."),84);return;}
            string status=s.war?T("Война","War"):s.truce>0?T("Перемирие","Truce")+" "+Timer(s.truce):T("Мир","Peace");
            Body(status+"    ·    "+T("Участки","Plots")+" "+s.land.Count+"    ·    "+T("Воины","Troops")+" "+(s.units.Count+s.reserve)+"\n"+
                T("Ваша земля","Your territory")+"   "+v.PlayerLand+" / "+Valley.Total+(s.war?"\n"+T("Следующий поход","Next sortie")+"   "+Timer(s.raid):""),192,110);
            Body(T("Дважды нажмите отрядом на участок 3×3. Удерживайте его 4 минуты. Защитники останавливают отсчёт, отступление сбрасывает его. Для захвата чужой земли нужна война.",
                "Select a squad and double-tap a 3×3 plot. Hold it for 4 minutes. Defenders pause the timer. Leaving resets it. Rival land requires war."),60,144);
            Body(T("Победа за всю землю, все реликвии или захват вражеской ратуши.","Win by owning all land, finding every relic or taking the rival town hall."),-66,84);
            ButtonAt(sheet,T("К соседу","Visit rival"),-122,-159,232,73,()=>Visit(grid.Center(v.Center,Vector2Int.one)),MobileUI.Surface,out _);
            ButtonAt(sheet,T("Домой","Home"),122,-159,232,73,()=>Visit(grid.VillageCenter),MobileUI.Surface,out _);
            var button=Choice(s.war?T("Перемирие на 3 минуты","Truce for 3 minutes"):T("Объявить войну","Declare war"),-251,()=>{
                if(s.war)v.Peace();else v.Declare();SettlementSave.Write(grid,out _);Foreign();
            },s.war);
            if(!s.war)button.targetGraphic.color=MobileUI.Danger;
            button.interactable=s.truce<=0&&!grid.RaidActive;
        }
        internal static void Victory(int reason)
        {
            if(!live)return;SettlementSave.Write(live.grid,out _);live.ShowVictory(reason);
        }
        void ShowVictory(int reason)
        {
            Page(T("Победа!","Victory!"),432,false);SunvaleAudio.Play("quest");
            Body(reason==1?T("Вся долина принадлежит вам.","The entire valley is yours."):reason==2?T("Найдены все древние реликвии.","Every ancient relic is yours."):T("Ратуша противника пала.","The rival town hall has fallen."),26);
            Choice(T("Новая игра","New game"),-58,NewGame,true);Choice(T("Главное меню","Main menu"),-146,Main);
        }
        void Event(int key)
        {
            if(key<=0)return;bool dry=key==6;
            Page(dry?T("Засуха","Drought"):SeasonalEvents.Name((SeasonalEventKind)key),374);
            var icon=Box(sheet,"Event",0,33,78,78).gameObject.AddComponent<ValleyGlyph>();icon.Kind=key;
            Body(dry?T("Поля дают на 40% меньше урожая.","Crops yield 40% less."):SeasonalEvents.Effect((SeasonalEventKind)key),-42,65);
            Choice(T("Понятно","Got it"),-127,Close,true);
        }
        void Update()
        {
            Fit();if(!playing||shade||grid.IsPaused||grid.Economy.GameOver)return;
            if(Time.unscaledTime>=expires){
                toast.gameObject.SetActive(messages.Count>0);
                if(messages.Count>0){notice.text=messages.Dequeue();expires=Time.unscaledTime+2.7f;}
            }
            if(next>Time.unscaledTime)return;next=Time.unscaledTime+.2f;
            var e=grid.Economy.SeasonalEvent;var w=grid.Economy.Weather;
            int season=(int)e.Active,weather=w.Kind==WeatherKind.Drought?6:0;
            if(season!=0&&lastSeason!=season)events.Enqueue(season);
            if(weather!=0&&lastWeather!=weather)events.Enqueue(weather);
            lastSeason=season;lastWeather=weather;
            currentEvent=season;
            badge.gameObject.SetActive(currentEvent!=0);
            float top=BuildPanel.HudScreenHeight/Mathf.Max(.01f,canvas.scaleFactor)+43+(safe.rect.width<850?92:0);
            dryBadge.gameObject.SetActive(weather!=0);
            if(weather!=0){dryBadge.anchoredPosition=new Vector2(season==0?0:86,-top);dryLabel.text=Timer(w.SecondsUntilChange);}
            if(currentEvent!=0){
                badge.anchoredPosition=new Vector2(weather==0?0:-86,-top);eventIcon.Kind=currentEvent;
                badgeLabel.text=Timer(season!=0?e.SecondsRemaining:w.SecondsUntilChange);
            }
            var claims=grid.Valley.state.claims;
            progress.gameObject.SetActive(claims.Count>0);
            if(claims.Count>0){
                var c=claims[(int)(Time.unscaledTime/3)%claims.Count];progress.anchoredPosition=new Vector2(0,-top-65);
                progressLabel.text=(c.contested?T("Бой","Contested"):T("Захват","Capture"))+"  "+c.cell.x+", "+c.cell.y+"    "+Timer(Valley.Hold-c.held);
            }
            if(events.Count>0&&!PointerUI.WorldBlocked(grid)&&!PlacementConfirmation.IsPending&&!BuildingDrag.Active)Event(events.Dequeue());
        }
        void OnDestroy(){if(live==this)live=null;if(root)Destroy(root.gameObject);}
    }
}

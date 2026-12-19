using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Sibling of BuildPanel: remains visible when the construction list is closed.
    public sealed class QuestHUD : MonoBehaviour
    {
        WorldGrid grid; Font font; LostBuildingsHUD losses;
        RectTransform tracker,modal,dialog;
        Text heading,reward,progress,modalTitle,story,objectives,modalReward,previousReward,collapseLabel;
        bool collapsed=true;float expandedHeight=338f;
        readonly Text[] tasks=new Text[5]; readonly RectTransform[] strikes=new RectTransform[5];
        int lastIndex=-1,lastMask=-1,lastResearchCount=-1;float finalNoticeUntil;
        Vector2 lastDialogSize; Rect lastSafe; Vector2 lastScreen;
        static readonly Color Ink=MobileUI.Panel, Gold=MobileUI.Accent, Done=new Color(.60f,.80f,.58f);
        static QuestHUD active;
        public static bool BlocksWorldInput=>active&&active.modal&&active.modal.gameObject.activeInHierarchy;
        void OnDestroy(){if(active==this)active=null;}
        public static void Ensure(Canvas canvas,WorldGrid grid)
        {
            if(!canvas||!grid||grid.Quests==null||canvas.GetComponentInChildren<QuestHUD>(true))return;
            var root=new GameObject("Quest_HUD",typeof(RectTransform));root.transform.SetParent(canvas.transform,false);
            root.AddComponent<QuestHUD>().Init(grid);
        }
        void Init(WorldGrid world)
        {
            active=this;grid=world;font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root=(RectTransform)transform;Stretch(root,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            tracker=Rect("QuestTracker",root);tracker.anchorMin=tracker.anchorMax=new Vector2(0,1);tracker.pivot=new Vector2(0,1);tracker.anchoredPosition=new Vector2(16,-246);tracker.sizeDelta=new Vector2(350,338);ImageAt(tracker,Ink,false);
            heading=Label(tracker,"Heading",25,new Vector2(12,-52),new Vector2(286,-8),Gold);
            var fold=Rect("Collapse",tracker);fold.anchorMin=fold.anchorMax=new Vector2(1,1);fold.pivot=new Vector2(1,1);fold.anchoredPosition=new Vector2(-4,-4);fold.sizeDelta=new Vector2(46,46);var foldBg=ImageAt(fold,MobileUI.Surface,true);var foldButton=fold.gameObject.AddComponent<Button>();foldButton.targetGraphic=foldBg;MobileUI.ButtonFeedback(foldButton);var foldText=Rect("Label",fold);Stretch(foldText,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);collapseLabel=MakeText(foldText,28,Color.white,TextAnchor.MiddleCenter);collapseLabel.text="−";foldButton.onClick.AddListener(()=>{collapsed=!collapsed;ApplyTrackerLayout();});
            progress=Label(tracker,"Progress",20,new Vector2(12,-80),new Vector2(338,-53),Color.white);
            for(int i=0;i<tasks.Length;i++)
            {
                float y=-88-i*37;tasks[i]=Label(tracker,"Task_"+i,22,new Vector2(14,y-34),new Vector2(336,y),Color.white);
                var line=Rect("Strike",tasks[i].transform);line.anchorMin=line.anchorMax=new Vector2(0,.5f);line.pivot=new Vector2(0,.5f);line.anchoredPosition=new Vector2(0,0);line.sizeDelta=new Vector2(0,2);ImageAt(line,Done,false);strikes[i]=line;
            }
            reward=Label(tracker,"Reward",20,new Vector2(12,-330),new Vector2(338,-280),Gold);
            modal=Rect("QuestIntro",root);Stretch(modal,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);ImageAt(modal,new Color(.025f,.035f,.025f,.78f),true);
            dialog=Rect("StoryPanel",modal);Stretch(dialog,new Vector2(.5f,.5f),new Vector2(.5f,.5f),new Vector2(-370,-290),new Vector2(370,290));ImageAt(dialog,new Color(.18f,.24f,.18f,1),true);
            modalTitle=DialogText("Title",30,.85f,.98f,Gold);story=DialogText("Story",24,.64f,.85f,Color.white);
            objectives=DialogText("Objectives",24,.27f,.64f,Color.white);modalReward=DialogText("Reward",23,.18f,.27f,Gold);
            previousReward=DialogText("PreviousReward",19,.12f,.18f,Done);
            var button=Rect("Continue",dialog);Stretch(button,new Vector2(.16f,.025f),new Vector2(.84f,.12f),Vector2.zero,Vector2.zero);
            var img=ImageAt(button,MobileUI.Action,true);var b=button.gameObject.AddComponent<Button>();b.targetGraphic=img;MobileUI.ButtonFeedback(b);
            var label=Rect("Label",button);Stretch(label,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);MakeText(label,26,Color.white,TextAnchor.MiddleCenter).text="Принять задание";
            b.onClick.AddListener(()=>{PointerUI.ConsumeModalRelease();grid.Quests.Acknowledge();modal.gameObject.SetActive(false);SettlementSave.Write(grid,out _);});modal.gameObject.SetActive(false);
            Refresh();
        }
        void Update(){if(grid&&grid.Quests!=null){Refresh();ApplyTrackerLayout();if(modal.gameObject.activeSelf)LayoutDialog();}}
        void ApplyTrackerLayout()
        {
            if(!tracker||!grid||grid.Quests==null)return;
            var root=(RectTransform)transform;var screen=new Vector2(UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);var safe=UnityEngine.Device.Screen.safeArea;
            if(screen.x>0&&screen.y>0&&safe.width>0&&safe.height>0)
            {
                var size=root.rect.size;float left=safe.xMin/screen.x*size.x,top=(1-safe.yMax/screen.y)*size.y;
                var pos=new Vector2(left+8,-top-BuildPanel.HudHeight-MobileUI.MenuSize-8-(grid.LostBuildings.Count>0?52:0));if(tracker.anchoredPosition!=pos)tracker.anchoredPosition=pos;
                float scale=Mathf.Clamp((safe.width/screen.x*size.x-32)*.34f/350f,.65f,1f);
                float heightLimit=(safe.height/screen.y*size.y-BuildPanel.HudHeight-MobileUI.MenuSize-100-(grid.LostBuildings.Count>0?52:0));
                if(!collapsed)scale=Mathf.Min(scale,Mathf.Max(.35f,heightLimit/Mathf.Max(1,expandedHeight)));var factor=new Vector3(scale,scale,1);if(tracker.localScale!=factor)tracker.localScale=factor;
            }
            if(progress.gameObject.activeSelf==collapsed)progress.gameObject.SetActive(!collapsed);
            float height=collapsed?58:expandedHeight;if(Mathf.Abs(tracker.sizeDelta.y-height)>.1f)tracker.sizeDelta=new Vector2(350,height);
            if(collapseLabel){string caption=collapsed?"+":"−";if(collapseLabel.text!=caption)collapseLabel.text=caption;}
            var q=grid.Quests;for(int i=0;i<tasks.Length;i++){bool show=!collapsed&&!q.Finished&&q.Current!=null&&i<q.Current.Tasks.Length;if(tasks[i].gameObject.activeSelf!=show)tasks[i].gameObject.SetActive(show);}
            if(reward.gameObject.activeSelf==collapsed)reward.gameObject.SetActive(!collapsed);
        }
        void LayoutDialog()
        {
            var size=modal.rect.size;
            var screen=new Vector2(UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);
            var safe=UnityEngine.Device.Screen.safeArea;
            if(size.x<=0||size.y<=0||screen.x<=0||screen.y<=0)return;
            if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,screen.x,screen.y);
            if(size==lastDialogSize&&safe==lastSafe&&screen==lastScreen)return;
            lastDialogSize=size;lastSafe=safe;lastScreen=screen;
            var low=new Vector2(Mathf.Clamp01(safe.xMin/screen.x),Mathf.Clamp01(safe.yMin/screen.y));
            var high=new Vector2(Mathf.Clamp01(safe.xMax/screen.x),Mathf.Clamp01(safe.yMax/screen.y));
            var center=(low+high)*.5f;
            var available=Vector2.Scale(size,high-low);
            // Cap both dimensions independently, including landscape cutouts.
            var half=new Vector2(Mathf.Min(740f,available.x*.86f),Mathf.Min(580f,available.y*.86f))*.5f;
            Stretch(dialog,center,center,-half,half);
        }
        void Refresh()
        {
            var q=grid.Quests;
            if(grid.Economy.GameOver){tracker.gameObject.SetActive(false);modal.gameObject.SetActive(false);return;}
            if(q.Finished&&lastIndex>=0&&lastIndex<q.CurrentIndex)
            {
                lastIndex=q.CurrentIndex;finalNoticeUntil=Time.unscaledTime+6f;
                heading.text="Путь развития завершён";progress.text=$"Выполнено {q.CurrentIndex}/{QuestProgress.Definitions.Length} заданий";
                foreach(var task in tasks)task.gameObject.SetActive(false);
                reward.text="Награда получена: "+QuestProgress.Definitions[q.CurrentIndex-1].RewardLabel;
                expandedHeight=150;tracker.sizeDelta=new Vector2(350,150);reward.rectTransform.anchoredPosition=new Vector2(12,-88);
            }
            if(!losses)losses=transform.parent.GetComponentInChildren<LostBuildingsHUD>(true);
            bool trackerVisible=!NatureContextUI.Visible&&!BuildPanel.CatalogueVisible&&!grid.IsPaused&&(!q.Finished||Time.unscaledTime<finalNoticeUntil)&&(!losses||!losses.ListExpanded);
            if(tracker.gameObject.activeSelf!=trackerVisible)tracker.gameObject.SetActive(trackerVisible);
            if(q.Finished){modal.gameObject.SetActive(false);return;}
            int index=q.CurrentIndex,mask=q.CompletedMask;
            int researchCount=index>=QuestProgress.StarterQuestCount?grid.Economy.Research.OrdinaryCount:-1;
            if(index!=lastIndex||mask!=lastMask||researchCount!=lastResearchCount)
            {
                bool advanced=lastIndex>=0&&index>lastIndex;if(advanced)SunvaleAudio.Play("quest");
                lastIndex=index;lastMask=mask;lastResearchCount=researchCount;
                var d=q.Current;heading.text=$"{index+1}/{QuestProgress.Definitions.Length} · {d.Title}";int count=0;
                for(int i=0;i<tasks.Length;i++){bool show=i<d.Tasks.Length;tasks[i].gameObject.SetActive(show);if(show){bool done=(mask&(1<<i))!=0;if(done)count++;SetTask(i,d.Tasks[i],done);}}
                int needed=0;
                foreach(var goal in d.ResearchGoals)
                    switch(goal){case ResearchQuestGoal.FourTechnologies:needed=4;break;case ResearchQuestGoal.EightTechnologies:needed=8;break;case ResearchQuestGoal.TwelveTechnologies:needed=12;break;}
                progress.text=$"Выполнено: {count}/{d.Tasks.Length}"+(needed>0?$" · Наука: {researchCount}/{needed}":"");reward.text="Награда: "+d.RewardLabel;
                float bottom=-88-d.Tasks.Length*37;expandedHeight=-bottom+64;tracker.sizeDelta=new Vector2(350,expandedHeight);reward.rectTransform.anchoredPosition=new Vector2(12,bottom-4);
                modalTitle.text=$"Задание {index+1}/{QuestProgress.Definitions.Length}\n{d.Title}";story.text=d.Story;objectives.text="Задачи:\n• "+string.Join("\n• ",d.Tasks);modalReward.text="Награда: "+d.RewardLabel;
                previousReward.text=advanced?"Предыдущее задание выполнено. Награда получена!":"";
            }
            bool showModal=!grid.IsPaused&&!GlobalMapUI.IsOpen&&!BuildPanel.BlocksWorldInput&&!WarriorCardsUI.IsOpen&&!RecruitmentUI.IsOpen&&!MerchantUI.IsOpen&&!BanditCampUI.IsOpen&&!LostBuildingsHUD.BlocksWorldInput&&!q.Finished&&!q.IntroSeen&&!grid.RaidActive&&!ResearchUI.IsOpen&&!BuildingDrag.Active&&!PlacementConfirmation.IsPending;
            if(modal.gameObject.activeSelf!=showModal){if(showModal){transform.SetAsLastSibling();LayoutDialog();}modal.gameObject.SetActive(showModal);}
        }
        void SetTask(int i,string value,bool done)
        {
            var t=tasks[i];t.text=(done?"✓  ":"•  ")+value;t.color=done?Done:Color.white;
            strikes[i].sizeDelta=new Vector2(Mathf.Min(t.preferredWidth,t.rectTransform.rect.width),2);strikes[i].gameObject.SetActive(done);
        }
        Text DialogText(string name,int size,float y0,float y1,Color color)
        {var r=Rect(name,dialog);Stretch(r,new Vector2(0,y0),new Vector2(1,y1),new Vector2(20,2),new Vector2(-20,-2));return MakeText(r,size,color,TextAnchor.MiddleLeft);}
        Text Label(RectTransform parent,string name,int size,Vector2 min,Vector2 max,Color color)
        {var r=Rect(name,parent);r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(min.x,max.y);r.sizeDelta=max-min;return MakeText(r,size,color,TextAnchor.MiddleLeft);}
        Text MakeText(RectTransform r,int size,Color color,TextAnchor align)
        {var t=r.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.alignment=align;t.color=color;t.raycastTarget=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=16;t.resizeTextMaxSize=size;return t;}
        static Image ImageAt(RectTransform r,Color color,bool raycast){var img=MobileUI.Skin(r.gameObject.AddComponent<Image>());img.color=color;img.raycastTarget=raycast;return img;}
        static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.layer=parent.gameObject.layer;var r=(RectTransform)go.transform;r.SetParent(parent,false);return r;}
        static void Stretch(RectTransform r,Vector2 a,Vector2 b,Vector2 low,Vector2 high){r.anchorMin=a;r.anchorMax=b;r.offsetMin=low;r.offsetMax=high;}
    }
}

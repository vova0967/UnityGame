using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Independent of the construction panel and its lifetime while closed.
    // Non-interactive graphics do not intercept camera gestures or world selection.
    public sealed class DebuffHUD : MonoBehaviour
    {
        const float NotificationSeconds=5f;
        SettlementEconomy economy;
        RectTransform badge,notice;
        Text badgeText,noticeText;
        Font font;
        float noticeUntil;
        int recentDeaths;
        public static void Ensure(Canvas canvas,WorldGrid grid)
        {
            if(!canvas||!grid||grid.Economy==null||canvas.GetComponentInChildren<DebuffHUD>(true))return;
            var go=new GameObject("Settlement_Debuffs",typeof(RectTransform));
            go.transform.SetParent(canvas.transform,false);
            go.AddComponent<DebuffHUD>().Init(grid.Economy);
        }
        void Init(SettlementEconomy value)
        {
            economy=value;font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root=(RectTransform)transform;root.anchorMin=root.anchorMax=new Vector2(0,1);
            root.pivot=new Vector2(0,1);root.anchoredPosition=new Vector2(16,-168);root.sizeDelta=new Vector2(1000,70);
            badge=Box(root,"Death_Debuff",new Vector2(0,0),new Vector2(300,70),MobileUI.Danger);
            Skull(badge,new Vector2(10,-12));
            badgeText=Label(badge,"Remaining",new Vector2(66,-4),new Vector2(226,62),24);
            notice=Box(root,"Debuff_Notification",new Vector2(310,0),new Vector2(690,70),MobileUI.Danger);
            Skull(notice,new Vector2(10,-12));
            noticeText=Label(notice,"Message",new Vector2(66,-4),new Vector2(616,62),24);
            badge.gameObject.SetActive(false);notice.gameObject.SetActive(false);
            economy.Debuffs.Added+=OnAdded;
            RefreshBadge();
        }
        void OnAdded(SettlementDebuffKind kind)
        {
            if(kind!=SettlementDebuffKind.ResidentDeath)return;
            if(Time.unscaledTime>=noticeUntil)recentDeaths=0;
            recentDeaths++;noticeUntil=Time.unscaledTime+NotificationSeconds;
            noticeText.text=recentDeaths==1?"Житель умер: −10 довольствия на 5 мин.":$"Смерти жителей: {recentDeaths} · −10 за каждую на 5 мин.";
            notice.gameObject.SetActive(true);RefreshBadge();
        }
        void Update()
        {
            if(economy==null)return;
            if(economy.GameOver){badge.gameObject.SetActive(false);notice.gameObject.SetActive(false);return;}
            var root=(RectTransform)transform;var parent=root.parent as RectTransform;
            if(parent){var safe=MobileUI.SafeNormalized();var size=parent.rect.size;float width=size.x*safe.width;
                float scale=Mathf.Min(1,Mathf.Max(.3f,(width-16)/1000f));
                root.anchorMin=root.anchorMax=new Vector2((safe.xMin+safe.xMax)*.5f,safe.yMin);root.pivot=new Vector2(.5f,1);
                root.anchoredPosition=new Vector2(0,Mathf.Min(240,Mathf.Max(80,size.y*safe.height-BuildPanel.HudHeight-8)));root.localScale=new Vector3(scale,scale,1);
            }
            RefreshBadge();
            if(notice.gameObject.activeSelf&&Time.unscaledTime>=noticeUntil){notice.gameObject.SetActive(false);recentDeaths=0;}
        }
        int lastCount=-1,lastPenalty,lastFirst,lastLast;
        void RefreshBadge()
        {
            var s=economy.Debuffs.GetSummary(SettlementDebuffKind.ResidentDeath,economy.CycleNumber);
            if(s.Count==lastCount&&s.Penalty==lastPenalty&&s.FirstRemaining==lastFirst&&s.LastRemaining==lastLast)return;
            lastCount=s.Count;lastPenalty=s.Penalty;lastFirst=s.FirstRemaining;lastLast=s.LastRemaining;
            badge.gameObject.SetActive(s.Count>0);
            if(s.Count==0)return;
            string duration=s.FirstRemaining==s.LastRemaining?$"{s.LastRemaining}":$"{s.FirstRemaining}–{s.LastRemaining}";
            badgeText.text=$"Смерть ×{s.Count}: {s.Penalty}\nОсталось: {duration} мин.";
        }
        void OnDestroy(){if(economy!=null)economy.Debuffs.Added-=OnAdded;}
        static RectTransform Rect(Transform parent,string name,Vector2 position,Vector2 size)
        {
            var go=new GameObject(name,typeof(RectTransform));go.layer=parent.gameObject.layer;
            var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=position;rt.sizeDelta=size;return rt;
        }
        static RectTransform Box(Transform parent,string name,Vector2 position,Vector2 size,Color color)
        {
            var rt=Rect(parent,name,position,size);var image=MobileUI.Skin(rt.gameObject.AddComponent<Image>());image.color=color;image.raycastTarget=false;return rt;
        }
        Text Label(Transform parent,string name,Vector2 position,Vector2 size,int fontSize)
        {
            var rt=Rect(parent,name,position,size);var label=rt.gameObject.AddComponent<TownText>();label.font=font;label.fontSize=fontSize;label.color=Color.white;label.alignment=TextAnchor.MiddleLeft;label.resizeTextForBestFit=true;label.resizeTextMinSize=14;label.resizeTextMaxSize=fontSize;label.raycastTarget=false;return label;
        }
        // Simple skull pictogram assembled from UI geometry, independent of font glyph support.
        static void Skull(Transform parent,Vector2 position)
        {
            var icon=Rect(parent,"Death_Icon",position,new Vector2(46,46));
            var bone=new Color(1f,.91f,.87f,1f);var dark=new Color(.27f,.10f,.10f,1f);
            Box(icon,"Crown",new Vector2(7,0),new Vector2(32,8),bone);
            Box(icon,"Head",new Vector2(2,-8),new Vector2(42,23),bone);
            Box(icon,"Jaw",new Vector2(10,-31),new Vector2(26,11),bone);
            Box(icon,"Eye_L",new Vector2(9,-12),new Vector2(10,10),dark);
            Box(icon,"Eye_R",new Vector2(27,-12),new Vector2(10,10),dark);
            Box(icon,"Nose",new Vector2(20,-24),new Vector2(6,6),dark);
            Box(icon,"Tooth_L",new Vector2(17,-35),new Vector2(3,7),dark);
            Box(icon,"Tooth_R",new Vector2(26,-35),new Vector2(3,7),dark);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // One visiting merchant for the whole settlement. The overlay never owns inventory.
    public sealed class MerchantUI : MonoBehaviour
    {
        static MerchantUI active;
        public static bool IsOpen=>active!=null;
        WorldGrid grid;PlacedBuilding post;Font font;RectTransform panel,content;
        Text wallet,status,quantityLabel;int quantity=1;string lastMessage="";
        readonly List<Row> rows=new List<Row>();
        readonly Dictionary<int,Button> quantityButtons=new Dictionary<int,Button>();
        sealed class Row {public MerchantService.Offer Offer;public Text Stock,Owned,BuyText,SellText;public Button Buy,Sell;}
        public static bool Open(WorldGrid grid,PlacedBuilding post)
        {
            if(active||!grid||grid.Merchant==null||!grid.Merchant.Available(post))return false;
            var go=new GameObject("Merchant_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(grid.transform,false);
            var ui=go.AddComponent<MerchantUI>();active=ui;ui.grid=grid;ui.post=post;ui.Build();return true;
        }
        static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;r.offsetMin=r.offsetMax=Vector2.zero;return r;}
        static Image Background(RectTransform r,Color color){var img=MobileUI.Skin(r.gameObject.AddComponent<Image>());img.color=color;return img;}
        Text Label(RectTransform parent,string value,int size,Vector2 min,Vector2 max,TextAnchor anchor=TextAnchor.MiddleCenter)
        {var r=Rect("Label",parent,min,max);var t=r.gameObject.AddComponent<TownText>();t.font=font;t.fontSize=size;t.color=Color.white;t.alignment=anchor;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;t.raycastTarget=false;t.text=value;return t;}
        Button ButtonAt(RectTransform parent,string text,Vector2 min,Vector2 max,UnityEngine.Events.UnityAction click,out Text label)
        {var r=Rect("Button",parent,min,max);var img=Background(r,MobileUI.Action);var b=r.gameObject.AddComponent<Button>();b.targetGraphic=img;var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;MobileUI.ButtonFeedback(b);b.onClick.AddListener(click);label=Label(r,text,24,Vector2.zero,Vector2.one);return b;}
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=206;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=.5f;
            var root=Rect("Backdrop",transform,Vector2.zero,Vector2.one);Background(root,new Color(.04f,.04f,.05f,.90f));
            panel=Rect("Panel",root,new Vector2(.04f,.04f),new Vector2(.96f,.96f));Background(panel,MobileUI.Panel);MobileUI.SafePanel(panel);
            Label(panel,"ТОРГОВЫЙ ПУНКТ",32,new Vector2(.02f,.88f),new Vector2(.54f,.99f),TextAnchor.MiddleLeft);
            wallet=Label(panel,"",24,new Vector2(.53f,.88f),new Vector2(.80f,.99f));
            ButtonAt(panel,"Закрыть",new Vector2(.82f,.89f),new Vector2(.98f,.99f),Close,out _);
            Label(panel,"Количество за сделку:",23,new Vector2(.02f,.77f),new Vector2(.34f,.87f),TextAnchor.MiddleLeft);
            foreach(int n in new[]{1,5,10}){int amount=n;float x=n==1?.35f:n==5?.46f:.57f;quantityButtons[n]=ButtonAt(panel,n.ToString(),new Vector2(x,.775f),new Vector2(x+.10f,.865f),()=>{quantity=amount;Refresh();},out _);}
            quantityLabel=Label(panel,"",23,new Vector2(.69f,.77f),new Vector2(.98f,.87f));
            Label(panel,"Ресурс",23,new Vector2(.02f,.68f),new Vector2(.31f,.77f),TextAnchor.MiddleLeft);
            Label(panel,"У торговца",22,new Vector2(.31f,.68f),new Vector2(.44f,.77f));
            Label(panel,"У вас",22,new Vector2(.44f,.68f),new Vector2(.55f,.77f));
            Label(panel,"Купить · зол.",22,new Vector2(.55f,.68f),new Vector2(.765f,.77f));
            Label(panel,"Продать · зол.",22,new Vector2(.77f,.68f),new Vector2(.98f,.77f));
            var view=Rect("Viewport",panel,new Vector2(.02f,.12f),new Vector2(.98f,.68f));Background(view,MobileUI.Well);view.gameObject.AddComponent<RectMask2D>();
            var scroll=view.gameObject.AddComponent<ScrollRect>();scroll.viewport=view;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            content=Rect("Offers",view,new Vector2(0,1),Vector2.one);content.pivot=new Vector2(.5f,1);content.anchoredPosition=Vector2.zero;scroll.content=content;
            var offers=grid.Merchant.Offers;const float rowHeight=84;content.sizeDelta=new Vector2(0,Mathf.Max(1,offers.Count*rowHeight));
            for(int i=0;i<offers.Count;i++)
            {
                var offer=offers[i];var r=Rect("Offer",content,new Vector2(0,1),Vector2.one);r.offsetMin=new Vector2(0,-(i+1)*rowHeight+3);r.offsetMax=new Vector2(0,-i*rowHeight-3);Background(r,i%2==0?MobileUI.Surface:MobileUI.Panel);
                var icon=Rect("ResourceIcon",r,new Vector2(.015f,.16f),new Vector2(.075f,.84f));var img=icon.gameObject.AddComponent<Image>();img.sprite=BuildPanel.CreateIconSprite(BuildPanel.CostIcon(offer.Resource));img.preserveAspect=true;img.raycastTarget=false;
                Label(r,ResourceStock.Name(offer.Resource),24,new Vector2(.085f,0),new Vector2(.30f,1),TextAnchor.MiddleLeft);
                var row=new Row{Offer=offer};row.Stock=Label(r,"",24,new Vector2(.30f,0),new Vector2(.44f,1));row.Owned=Label(r,"",24,new Vector2(.44f,0),new Vector2(.55f,1));
                row.Buy=ButtonAt(r,"",new Vector2(.56f,.08f),new Vector2(.765f,.92f),()=>Trade(offer,true),out row.BuyText);
                row.Sell=ButtonAt(r,"",new Vector2(.78f,.08f),new Vector2(.99f,.92f),()=>Trade(offer,false),out row.SellText);rows.Add(row);
            }
            status=Label(panel,"",23,new Vector2(.02f,.01f),new Vector2(.98f,.11f),TextAnchor.MiddleLeft);Refresh();
        }
        void Trade(MerchantService.Offer offer,bool buy){if(grid.Merchant.Trade(post,offer,quantity,buy,out lastMessage))SunvaleAudio.Play("trade");Refresh();}
        void Refresh()
        {
            foreach(var pair in quantityButtons)pair.Value.targetGraphic.color=pair.Key==quantity?MobileUI.Highlight:MobileUI.Action;
            wallet.text=$"Золото: {grid.Stock.Get(ResourceStock.Gold)}";quantityLabel.text=$"Выбрано: ×{quantity}"+(grid.Economy.Research.TradeDiscount>0?$" · скидка до {grid.Economy.Research.TradeDiscount}%":"");
            status.text=string.IsNullOrEmpty(lastMessage)?grid.Merchant.Status(post):lastMessage;
            foreach(var r in rows)
            {
                r.Stock.text=r.Offer.Stock.ToString();r.Owned.text=grid.Stock.Get(r.Offer.Resource).ToString();
                r.BuyText.text=$"Купить {quantity}\n{grid.Merchant.TotalPrice(r.Offer,quantity,true)} зол.";r.SellText.text=$"Продать {quantity}\n{grid.Merchant.TotalPrice(r.Offer,quantity,false)} зол.";
                r.Buy.interactable=grid.Merchant.Block(post,r.Offer,quantity,true)==null;r.Sell.interactable=grid.Merchant.Block(post,r.Offer,quantity,false)==null;
            }
        }
        float refresh;
        void Update()
        {
            if(!grid||grid.Merchant==null||!grid.Merchant.Available(post)){Close();return;}
            MobileUI.SafePanel(panel);
            refresh-=Time.unscaledDeltaTime;if(refresh<=0){refresh=.2f;Refresh();}
        }
        void Close(){PointerUI.ConsumeModalRelease();if(active==this)active=null;gameObject.SetActive(false);Destroy(gameObject);}
        void OnDestroy(){if(active==this)active=null;}
    }
}

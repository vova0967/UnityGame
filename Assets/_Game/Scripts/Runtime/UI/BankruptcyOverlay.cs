using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
namespace CityBuilder
{
    public sealed class BankruptcyOverlay : MonoBehaviour
    {
        WorldGrid grid; Canvas canvas; Text summary;
        public static void Ensure(WorldGrid grid)
        {
            if(!grid||grid.GetComponent<BankruptcyOverlay>())return;
            var overlay=grid.gameObject.AddComponent<BankruptcyOverlay>();overlay.grid=grid;
        }
        void Update()
        {
            if(!grid||grid.Economy==null||!grid.Economy.GameOver||canvas)return;
            if(BuildingDrag.Active)BuildingDrag.Active.Cancel();
            PlacementConfirmation.CancelPending();grid.GetComponent<WallExtensionControls>()?.EndSession();
            var go=new GameObject("Bankruptcy_Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(transform,false);canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30000;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            var backdrop=Rect("Backdrop",go.transform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);backdrop.gameObject.AddComponent<Image>().color=new Color(.05f,.06f,.07f,.92f);
            var panel=Rect("Panel",backdrop,new Vector2(.5f,.5f),new Vector2(.5f,.5f),new Vector2(-340,-200),new Vector2(340,200));MobileUI.Skin(panel.gameObject.AddComponent<Image>()).color=MobileUI.Panel;
            TextAt(panel,"Поражение",48,new Vector2(0,.72f),Vector2.one);
            summary=TextAt(panel,$"{grid.Economy.DefeatReason}\nБаланс: {grid.Wallet.Balance} золота\nПрожито экономических минут: {grid.Economy.CycleNumber}",32,new Vector2(0,.30f),new Vector2(1,.72f));
            var btn=Rect("Restart",panel,new Vector2(.18f,.08f),new Vector2(.82f,.28f),Vector2.zero,Vector2.zero);var image=btn.gameObject.AddComponent<Image>();image.color=MobileUI.Action;
            var button=btn.gameObject.AddComponent<Button>();button.targetGraphic=image;MobileUI.ButtonFeedback(button);var scene=SceneManager.GetActiveScene();button.interactable=scene.buildIndex>=0;
            TextAt(btn,scene.buildIndex>=0?"Начать заново":"Сцена не добавлена в Build Profiles",27,Vector2.zero,Vector2.one);
            button.onClick.AddListener(()=>{if(scene.buildIndex>=0){SettlementSave.StartFreshOnce();SceneManager.LoadScene(scene.buildIndex);}});
        }
        static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max,Vector2 low,Vector2 high)
        {var go=new GameObject(name,typeof(RectTransform));var rt=(RectTransform)go.transform;rt.SetParent(parent,false);rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=low;rt.offsetMax=high;return rt;}
        static Text TextAt(Transform parent,string value,int size,Vector2 min,Vector2 max)
        {var rt=Rect("Label",parent,min,max,new Vector2(12,4),new Vector2(-12,-4));var t=rt.gameObject.AddComponent<TownText>();t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=size;t.text=value;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;t.raycastTarget=false;return t;}
    }
}

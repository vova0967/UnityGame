using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Independent sibling of the construction panel. Only the buttons intercept input.
    [DisallowMultipleComponent]
    public sealed class CameraRotationControls : MonoBehaviour
    {
        public const string ObjectName = "CameraRotationControls";
        IsometricCameraController controller;
        RectTransform root;
        Button left, right,zoomIn,zoomOut,capital;
        Rect previousSafeArea;
        Vector2Int previousScreen;

        public static void Ensure(Canvas canvas, Camera worldCamera)
        {
            if(!canvas || !worldCamera || !worldCamera.TryGetComponent<IsometricCameraController>(out var camera)) return;
            canvas=canvas.rootCanvas;
            var existing=canvas.transform.Find(ObjectName);
            if(existing && existing.TryGetComponent<CameraRotationControls>(out var controls))
            { controls.controller=camera; return; }
            if(existing) { Debug.LogWarning("Camera controls name is already in use.",existing); return; }
            var obj=new GameObject(ObjectName,typeof(RectTransform));
            obj.layer=canvas.gameObject.layer;
            obj.transform.SetParent(canvas.transform,false);
            obj.AddComponent<CameraRotationControls>().Initialize(camera);
        }
        void Initialize(IsometricCameraController camera)
        {
            controller=camera;
            root=(RectTransform)transform;
            root.pivot=Vector2.zero; root.sizeDelta=Vector2.zero;
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            left=MakeButton("RotateLeft", "−45°", new Vector2(76,12), font, ()=> { if(controller) controller.RotateLeft(); });
            right=MakeButton("RotateRight", "+45°", new Vector2(12,12), font, ()=> { if(controller) controller.RotateRight(); });
            zoomIn=MakeButton("ZoomIn","+",new Vector2(140,12),font,()=>{if(controller)controller.ZoomIn();});
            zoomOut=MakeButton("ZoomOut","−",new Vector2(204,12),font,()=>{if(controller)controller.ZoomOut();});
            capital=MakeButton("Capital","Дом",new Vector2(268,12),font,()=>{if(controller)controller.FocusCapital();});
            UpdateSafeArea();
        }
        Button MakeButton(string name,string label,Vector2 position,Font font,UnityEngine.Events.UnityAction click)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Image),typeof(Button));
            obj.layer=gameObject.layer; obj.transform.SetParent(transform,false);
            var rt=(RectTransform)obj.transform;
            rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.zero;
            rt.anchoredPosition=position; rt.sizeDelta=new Vector2(58,58);
            var image=obj.GetComponent<Image>(); image.color=Color.white; image.raycastTarget=true;
            var button=obj.GetComponent<Button>(); button.targetGraphic=image;
            var navigation=button.navigation; navigation.mode=Navigation.Mode.None; button.navigation=navigation;
            image.color=name=="Capital"?MobileUI.Action:MobileUI.Surface;
            MobileUI.ButtonFeedback(button);
            button.onClick.AddListener(click);
            var textObj=new GameObject("Label",typeof(RectTransform),typeof(TownText));
            textObj.layer=gameObject.layer; textObj.transform.SetParent(rt,false);
            var tr=(RectTransform)textObj.transform;
            tr.anchorMin=Vector2.zero; tr.anchorMax=Vector2.one; tr.offsetMin=tr.offsetMax=Vector2.zero;
            var text=textObj.GetComponent<Text>(); text.font=font; text.fontSize=24; text.fontStyle=FontStyle.Bold;
            text.text=label; text.color=Color.white; text.alignment=TextAnchor.MiddleCenter; text.raycastTarget=false;
            return button;
        }
        void UpdateSafeArea()
        {
            if(!root || UnityEngine.Device.Screen.width<=0 || UnityEngine.Device.Screen.height<=0) return;
            var safe=UnityEngine.Device.Screen.safeArea;if(safe.width<=0||safe.height<=0)safe=new Rect(0,0,UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height);
            previousScreen=new Vector2Int(UnityEngine.Device.Screen.width,UnityEngine.Device.Screen.height); previousSafeArea=safe;
            root.anchorMin=root.anchorMax=new Vector2(safe.xMin/UnityEngine.Device.Screen.width,safe.yMin/UnityEngine.Device.Screen.height);
            root.anchoredPosition=Vector2.zero;
            var parent=root.parent as RectTransform;float width=parent?parent.rect.width*safe.width/UnityEngine.Device.Screen.width:480f;
            // Keep the five controls accessible on narrow displays without extending beyond the safe area.
            if(zoomOut&&capital){bool wrap=width<344f;((RectTransform)zoomOut.transform).anchoredPosition=wrap?new Vector2(12,76):new Vector2(204,12);((RectTransform)capital.transform).anchoredPosition=wrap?new Vector2(76,76):new Vector2(268,12);}
        }
        void Update()
        {
            if(!left || !right) return;
            if(previousScreen.x!=UnityEngine.Device.Screen.width || previousScreen.y!=UnityEngine.Device.Screen.height || previousSafeArea!=UnityEngine.Device.Screen.safeArea) UpdateSafeArea();
            bool show=!NatureContextUI.Visible&&!BuildPanel.CatalogueVisible&&!PlacementConfirmation.IsPending;
            if(left.gameObject.activeSelf!=show)
            {
                left.gameObject.SetActive(show);right.gameObject.SetActive(show);
                zoomIn.gameObject.SetActive(show);zoomOut.gameObject.SetActive(show);capital.gameObject.SetActive(show);
            }
            bool available=controller && controller.CanRotate;
            left.interactable=right.interactable=zoomIn.interactable=zoomOut.interactable=capital.interactable=available;
        }
    }
}

using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    // Shared palette and geometry for runtime-built uGUI. No scene changes.
    public static class MobileUI
    {
        public static readonly Color Panel = new Color32(23,43,73,251);
        public static readonly Color Well = new Color32(13,30,55,248);
        public static readonly Color Surface = new Color32(48,80,113,255);
        public static readonly Color Action = new Color32(16,123,128,255);
        public static readonly Color Accent = new Color32(255,215,128,255);
        public static readonly Color TextColor = new Color32(238,248,255,255);
        public static readonly Color Danger = new Color32(166,65,75,255);
        public static readonly Color Highlight = new Color32(125,84,38,255);
        public const float MenuSize=88f, RowHeight=54f, WideHudWidth=1050f;
        // One small nine-slice shared by every overlay. Edges remain crisp when resized.
        static Sprite frame;
        public static Image Skin(Image image)
        {
            if(!image||image.sprite||image.name=="Backdrop"||image.name=="Dependency")return image;
            if(!frame)
            {
                const int n=48;
                var tex=new Texture2D(n,n,TextureFormat.RGBA32,false){name="TownFrame",hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
                var pixels=new Color32[n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++)
                {
                    float u=Mathf.Abs(x-23.5f)-12,v=Mathf.Abs(y-23.5f)-12;
                    float dist=Mathf.Sqrt(Mathf.Pow(Mathf.Max(0,u),2)+Mathf.Pow(Mathf.Max(0,v),2))+Mathf.Min(Mathf.Max(u,v),0)-11;
                    float light=dist> -1?.66f:dist> -2.35f&&y>20?1:y<5?.69f:.91f+.08f*y/47;
                    pixels[y*n+x]=new Color(light,light,light,Mathf.Clamp01(.5f-dist));
                }
                tex.SetPixels32(pixels);tex.Apply(false,true);
                frame=Sprite.Create(tex,new Rect(0,0,n,n),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(14,14,14,14));
                frame.name="TownFrame";frame.hideFlags=HideFlags.HideAndDontSave;
            }
            image.sprite=frame;image.type=Image.Type.Sliced;return image;
        }
        public static float HudHeight(float width)=>width>=WideHudWidth?RowHeight:RowHeight*2;
        public static float CalendarWidth(float width,float max)=>Mathf.Min(max,Mathf.Max(0,width)*(HudHeight(width)>RowHeight?.36f:.20f));
        public static float InventoryWidth(float width)=>Mathf.Min(96f,Mathf.Max(0,width)*.15f);
        public static int WarriorColumns(float width)=>Mathf.Clamp(Mathf.FloorToInt(width/165f),2,7);
        public static Rect SafeNormalized()
        {
            float w=UnityEngine.Device.Screen.width,h=UnityEngine.Device.Screen.height;
            var s=UnityEngine.Device.Screen.safeArea;
            if(w<=0||h<=0||s.width<=0||s.height<=0)return new Rect(0,0,1,1);
            return Rect.MinMaxRect(Mathf.Clamp01(s.xMin/w),Mathf.Clamp01(s.yMin/h),Mathf.Clamp01(s.xMax/w),Mathf.Clamp01(s.yMax/h));
        }
        public static void SafePanel(RectTransform panel,float inset=.02f)
        {
            if(!panel)return;var s=SafeNormalized();
            var lo=new Vector2(s.xMin+s.width*inset,s.yMin+s.height*inset);
            var hi=new Vector2(s.xMax-s.width*inset,s.yMax-s.height*inset);
            if(panel.anchorMin!=lo)panel.anchorMin=lo;if(panel.anchorMax!=hi)panel.anchorMax=hi;
        }
        public static void ButtonFeedback(Button button)
        {
            if(button.targetGraphic is Image bg)
            {
                Skin(bg);
                if(button.name=="Demolish"||button.name=="DeclareWar"||button.name=="Отказ")bg.color=Danger;
                if(button.name=="LevelUp"||button.name=="Посольство"||button.name=="Neighbor")bg.color=Highlight;
            }
            button.onClick.AddListener(()=>SunvaleAudio.Play("tap"));
            var c=button.colors;c.normalColor=Color.white;c.selectedColor=Color.white;
            c.highlightedColor=new Color(.94f,.99f,.94f);c.pressedColor=new Color(.66f,.84f,.82f);
            c.disabledColor=new Color(.64f,.65f,.62f,.78f);c.fadeDuration=.08f;button.colors=c;
            var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;
        }
        // Food combines the three ready-to-eat stocks.
        public static int ResourceWeight(int index)=>index==5?2:1;
        public static float SlotWidth(float rowWidth,int weight,int totalWeight)=>Mathf.Max(0,rowWidth)*weight/Mathf.Max(1,totalWeight);
    }
}

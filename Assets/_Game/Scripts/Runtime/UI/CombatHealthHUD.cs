using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    // Screen-space, non-interactive bars: no world depth or raycast interference.
    public sealed class CombatHealthHUD : MonoBehaviour
    {
        WorldGrid grid;Camera cam;
        readonly Dictionary<PlacedBuilding,float> heights=new Dictionary<PlacedBuilding,float>();
        readonly List<Renderer> renderers=new List<Renderer>();
        float refreshAt,noticeAt=-100f;
        string notice;Color noticeColor;
        GUIStyle alertStyle,indicatorStyle;
        readonly int[] offscreen=new int[8];
        static readonly string[] Arrows={"→","↘","↓","↙","←","↖","↑","↗"};
        public void ShowRaidNotice(bool attack){notice=attack?(grid&&grid.Raids!=null&&grid.Raids.Active?"Поселение атакуют!\n"+RaidDoctrine.Name(grid.Raids.CurrentType):"Поселение атакуют!"):"Поселение спасено";noticeColor=attack?new Color(1f,.30f,.23f):Color.white;noticeAt=Time.unscaledTime;}

        internal void ShowVictoryNotice(int gold){ShowRaidNotice(false);if(gold>0)notice+="\nНаграда: +"+gold+" зол.";}
        internal void ShowBanditNotice(string text){notice=text;noticeColor=Color.white;noticeAt=Time.unscaledTime;}
        public void Initialize(WorldGrid world){grid=world;}
        void LateUpdate()
        {
            if(!grid)return;if(!cam)cam=Camera.main;
            if(Time.unscaledTime<refreshAt)return;refreshAt=Time.unscaledTime+1;
            heights.Clear();
        }
        float Height(PlacedBuilding b)
        {
            if(heights.TryGetValue(b,out float height))return height;
            height=grid.cellSize*.5f;renderers.Clear();b.GetComponentsInChildren<Renderer>(false,renderers);
            foreach(var r in renderers)if(r&&r.enabled)height=Mathf.Max(height,r.bounds.max.y-b.transform.position.y);
            renderers.Clear();heights[b]=height;return height;
        }
        void OnGUI()
        {
            if(Event.current.type!=EventType.Repaint||!grid||!cam||grid.Economy==null||grid.Economy.GameOver||GlobalMapUI.IsOpen)return;
            var previous=GUI.color;float scale=Mathf.Clamp(Screen.height/720f,.65f,3);
            foreach(var b in grid.PlacedBuildings)
            {
                if(!b||!b.gameObject.activeInHierarchy)continue;
                // Healthy buildings never need a health bar, even during raids.
                if(b.Health>=b.MaxHealth)continue;
                float height=Height(b);
                Bar(b.transform.position+Vector3.up*(height+.16f*grid.cellSize),b.Health,b.MaxHealth,40*scale,5*scale,new Color(.30f,.78f,.36f));
            }
            if(grid.Guards!=null)
            {
                foreach(var e in grid.Guards.Enemies)if(e&&e.IsAlive&&e.IsVisible)Bar(e.transform.position+Vector3.up*.48f*grid.cellSize,e.Health,e.MaxHealth,34*scale,5*scale,new Color(.93f,.25f,.19f));
                foreach(var s in grid.Guards.Soldiers)if(s.Body&&s.Body.activeInHierarchy)Bar(s.Body.transform.position+Vector3.up*.75f*grid.cellSize,s.Unit.Health,s.Unit.MaxHealth,34*scale,5*scale,new Color(.28f,.66f,.98f));
            }
            GUI.color=previous;
            DrawLoot(scale);
            if(grid.RaidActive)DrawOffscreen(scale);
            DrawNotice(scale);
            GUI.color=previous;
        }
        GUIStyle lootStyle;
        void DrawLoot(float scale)
        {
            if(grid.Loot==null)return;
            if(lootStyle==null)lootStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")};
            lootStyle.fontSize=Mathf.RoundToInt(13*scale);lootStyle.normal.textColor=new Color(1f,.88f,.54f);
            var previous=GUI.color;
            foreach(var p in grid.Loot.Caches)
            {
                if(!grid.IsExplored(p.Key))continue;
                var at=cam.WorldToScreenPoint(grid.Center(p.Key,Vector2Int.one)+Vector3.up*.28f*grid.cellSize);
                if(at.z<=0||!Screen.safeArea.Contains(new Vector2(at.x,at.y)))continue;
                var rect=new Rect(at.x-36*scale,Screen.height-at.y-12*scale,72*scale,24*scale);
                GUI.color=new Color(.20f,.14f,.07f,.88f);GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;
                GUI.Label(rect,"Трофеи "+WarLoot.Total(p.Value),lootStyle);
            }
            GUI.color=previous;
        }
        void DrawNotice(float scale)
        {
            float age=Time.unscaledTime-noticeAt;if(age<0||age>=4.5f||string.IsNullOrEmpty(notice))return;
            if(alertStyle==null)alertStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")};
            alertStyle.fontSize=Mathf.RoundToInt(48*scale);
            float alpha=1-Mathf.SmoothStep(0,1,Mathf.Clamp01((age-1.6f)/2.9f));
            var rect=new Rect(0,Screen.height*.5f-65*scale,Screen.width,130*scale);
            alertStyle.normal.textColor=new Color(0,0,0,.8f*alpha);GUI.Label(new Rect(rect.x+2*scale,rect.y+2*scale,rect.width,rect.height),notice,alertStyle);
            alertStyle.normal.textColor=new Color(noticeColor.r,noticeColor.g,noticeColor.b,alpha);GUI.Label(rect,notice,alertStyle);
        }
        void DrawOffscreen(float scale)
        {
            if(grid.Guards==null)return;System.Array.Clear(offscreen,0,offscreen.Length);
            var safe=Screen.safeArea;float left=safe.xMin+40*scale,right=safe.xMax-40*scale,top=Screen.height-safe.yMax+90*scale,bottom=Screen.height-safe.yMin-45*scale;
            if(right<=left||bottom<=top)return;var center=new Vector2((left+right)*.5f,(top+bottom)*.5f);
            foreach(var e in grid.Guards.Enemies)
            {
                if(!e||!e.IsAlive||e.IsCampPatrol||!e.IsVisible)continue;var p=cam.WorldToScreenPoint(e.transform.position);
                if(p.z>0&&p.x>=0&&p.x<=Screen.width&&p.y>=0&&p.y<=Screen.height)continue;
                var d=new Vector2(p.x-Screen.width*.5f,Screen.height*.5f-p.y);if(p.z<0)d=-d;
                if(d.sqrMagnitude<.001f)d=Vector2.down;
                int index=(Mathf.RoundToInt(Mathf.Atan2(d.y,d.x)*4/Mathf.PI)+8)%8;offscreen[index]++;
            }
            if(indicatorStyle==null)indicatorStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            indicatorStyle.fontSize=Mathf.RoundToInt(25*scale);indicatorStyle.normal.textColor=Color.white;
            for(int i=0;i<8;i++)if(offscreen[i]>0)
            {
                float angle=i*Mathf.PI/4;var d=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                float t=Mathf.Min((right-left)*.5f/Mathf.Max(.0001f,Mathf.Abs(d.x)),(bottom-top)*.5f/Mathf.Max(.0001f,Mathf.Abs(d.y)));
                var at=center+d*t;var rect=new Rect(at.x-30*scale,at.y-19*scale,60*scale,38*scale);
                GUI.color=new Color(.65f,.10f,.08f,.92f);GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;
                GUI.Label(rect,Arrows[i]+" "+offscreen[i],indicatorStyle);
            }
        }
        void Bar(Vector3 world,float hp,float max,float width,float height,Color tint)
        {
            var point=cam.WorldToScreenPoint(world);if(point.z<=0||point.x<0||point.x>Screen.width||point.y<0||point.y>Screen.height)return;
            var rect=new Rect(point.x-width*.5f,Screen.height-point.y-height*.5f,width,height);
            GUI.color=new Color(.07f,.07f,.07f,.92f);GUI.DrawTexture(rect,Texture2D.whiteTexture);
            float fraction=Mathf.Clamp01(hp/Mathf.Max(1,max));GUI.color=tint;
            GUI.DrawTexture(new Rect(rect.x+1,rect.y+1,Mathf.Max(0,width-2)*fraction,Mathf.Max(1,height-2)),Texture2D.whiteTexture);
        }
    }
}

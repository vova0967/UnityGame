using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CityBuilder
{
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(100)]
    public sealed class IsometricCameraController : MonoBehaviour
    {
        public WorldGrid grid;
        [Header("View (in cells)")]
        public float pitch=35.264f, yaw=45f, startZoom=18f, minZoom=2.5f, maxZoom=38f, distance=100f;
        [Header("Zoom sensitivity")]
        [Min(.1f)] public float pinchSensitivity=1.8f, wheelSensitivity=.24f;
        [Header("Rotation buttons and touch gesture")]
        [Range(.05f,1f)] public float rotationDuration=.65f;
        [Header("Movement")]
        public float inertiaDamping=8f, maxInertiaSpeed=35f, edgeSize=45f, edgeSpeed=9f, extraPanCells=0f;
        [Min(.01f)] public float cameraSmoothTime=.065f;
        Vector3 displayedFocus;
        float displayedYaw,displayedZoom,targetZoom;
        Camera cam;
        Vector3 focus, velocity;
        Vector2 lastA,lastB;
        float rotationFrom, rotationTo, rotationElapsed;
        bool rotating;
        int oldA=int.MinValue,oldB=int.MinValue,oldCount;
        bool blocked, mouseHeld, mouseBlocked;
        Vector2 lastMouse, gestureStart;
        bool panStarted;
        [Header("Mobile gestures")] public bool twistRotation=false;
        struct Contact { public int id; public Vector2 pos; }
        void Start()
        {
            cam=GetComponent<Camera>(); if(!grid) { enabled=false; return; }
            focus=grid.VillageCenter; cam.orthographic=true; cam.orthographicSize=Mathf.Clamp(startZoom,minZoom,maxZoom)*grid.cellSize; Apply();displayedFocus=focus;displayedYaw=yaw;displayedZoom=targetZoom=cam.orthographicSize;
        }
        void Apply()
        {
            focus=grid.ClampFocus(focus,extraPanCells);
            var rotation=Quaternion.Euler(pitch,yaw,0);
            transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance*grid.cellSize,rotation);
        }
        void Pan(Vector2 from,Vector2 to,bool record)
        {
            if(!grid.TryGroundPoint(cam,from,out var a) || !grid.TryGroundPoint(cam,to,out var b)) return;
            var before=focus; focus+=a-b; Apply();
            if(record) velocity=Vector3.ClampMagnitude((focus-before)/Mathf.Max(.001f,Time.unscaledDeltaTime),maxInertiaSpeed*grid.cellSize);
        }
        void Zoom(float size,Vector2 pivot)
        {
            bool ok=grid.TryGroundPoint(cam,pivot,out var before);
            cam.orthographicSize=Mathf.Clamp(size,minZoom*grid.cellSize,maxZoom*grid.cellSize); Apply();
            if(ok && grid.TryGroundPoint(cam,pivot,out var after)) { focus+=before-after; Apply(); }
        }
        public bool CanRotate => isActiveAndEnabled && cam && !PointerUI.WorldBlocked(grid) && !rotating && !BuildingDrag.Active;
        public void ZoomIn()=>ButtonZoom(.8f);
        public void ZoomOut()=>ButtonZoom(1.25f);
        internal void Visit(Vector3 point)
        {
            velocity=Vector3.zero;focus=displayedFocus=point;Apply();
        }
        public void FocusCapital()
        {
            if(!CanRotate)return;velocity=Vector3.zero;focus=grid.VillageCenter;Apply();
        }
        void ButtonZoom(float factor)
        {
            if(!CanRotate)return;
            velocity=Vector3.zero;cam.orthographicSize=targetZoom;Apply();Zoom(targetZoom*factor,cam.pixelRect.center);targetZoom=cam.orthographicSize;
        }
        public void RotateLeft() => TryRotate(-1);
        public void RotateRight() => TryRotate(1);
        public bool TryRotate(int direction)
        {
            if(!CanRotate || direction==0) return false;
            velocity=Vector3.zero;
            rotationFrom=yaw; rotationTo=yaw+45f*Mathf.Sign(direction); rotationElapsed=0f; rotating=true;
            return true;
        }
        void TickTurn()
        {
            if(!rotating) return;
            rotationElapsed+=Time.unscaledDeltaTime;
            float t=Mathf.Clamp01(rotationElapsed/Mathf.Max(.01f,rotationDuration));
            yaw=Mathf.Lerp(rotationFrom,rotationTo,t*t*(3f-2f*t));
            if(t>=1f) FinishTurn(); else Apply();
        }
        void FinishTurn()
        {
            if(!rotating) return;
            yaw=Mathf.Repeat(rotationTo,360f); rotating=false; Apply();
        }
        void RememberTouches(int count,Contact a,Contact b)
        {
            oldCount=count; oldA=a.id; oldB=b.id; lastA=a.pos; lastB=b.pos;
        }
        void LateUpdate()
        {
            if(!cam||!grid||!grid.Ready||grid.Economy.GameOver)return;
            if(grid.IsPaused||GlobalMapUI.IsOpen){int contacts=ReadTouches(out var a,out var b);SuppressInput(contacts,a,b);return;}
            // Evaluate input against the logical camera, then damp the displayed pose.
            // The input solver is independent of the smoothing delay.
            cam.orthographicSize=targetZoom;Apply();TickInput();targetZoom=cam.orthographicSize;
            float blend=1f-Mathf.Exp(-Time.unscaledDeltaTime/Mathf.Max(.01f,cameraSmoothTime));
            displayedFocus=Vector3.Lerp(displayedFocus,focus,blend);
            displayedYaw=Mathf.LerpAngle(displayedYaw,yaw,blend);
            displayedZoom=Mathf.Lerp(displayedZoom,targetZoom,blend);
            cam.orthographicSize=displayedZoom;
            var q=Quaternion.Euler(pitch,displayedYaw,0);
            transform.SetPositionAndRotation(displayedFocus-q*Vector3.forward*distance*grid.cellSize,q);
            if(BuildingDrag.Active)BuildingDrag.Active.RefreshPreview();
        }
        void Twist(float angle,Vector2 pivot)
        {
            bool ok=grid.TryGroundPoint(cam,pivot,out var before);
            yaw=Mathf.Repeat(yaw+angle,360f);Apply();
            if(ok&&grid.TryGroundPoint(cam,pivot,out var after)){focus+=before-after;Apply();}
        }
        void SuppressInput(int count,Contact a,Contact b)
        {
            velocity=Vector3.zero;
            blocked=count>0;
            RememberTouches(count,a,b);
            ReadMouse(out var p,out var down,out _);
            lastMouse=p;mouseHeld=down;mouseBlocked=down;
        }
        bool SharesPreviousTouch(int count,Contact a,Contact b)
        {
            if(count==0||oldCount==0)return false;
            return a.id==oldA||(oldCount>1&&a.id==oldB)||
                   (count>1&&(b.id==oldA||(oldCount>1&&b.id==oldB)));
        }
        void TickInput()
        {
            int count=ReadTouches(out var a,out var b);
            if(PointerUI.WorldBlocked(grid))
            {
                TickTurn();SuppressInput(count,a,b);return;
            }
            if(BuildingDrag.Active)
            {
                TickTurn();SuppressInput(count,a,b);
                if(!rotating)EdgeMove(BuildingDrag.Active.PointerPosition); return;
            }
            bool wasRotating=rotating;
            TickTurn();
            if(count>0)
            {
                mouseHeld=false;
                // A new finger can replace the old one between frames, without a sampled zero-touch frame.
                // Re-evaluate only a genuinely new gesture, never one still held over a UI control.
                if(!SharesPreviousTouch(count,a,b)) blocked=wasRotating || rotating || PointerUI.IsOver(a.pos) || (count>1 && PointerUI.IsOver(b.pos));
                bool changed=count!=oldCount || a.id!=oldA || (count>1 && b.id!=oldB);
                if(changed)
                {
                    velocity=Vector3.zero;gestureStart=a.pos;panStarted=false;
                    if(count>=3 || (count>1 && (PointerUI.IsOver(a.pos)||PointerUI.IsOver(b.pos)))) blocked=true;
                }
                else if(!blocked && !wasRotating && !rotating)
                {
                    if(count==1) { if(!panStarted && (a.pos-gestureStart).sqrMagnitude>=PointerUI.DragThresholdPixels*PointerUI.DragThresholdPixels)panStarted=true; if(panStarted)Pan(lastA,a.pos,true); }
                    else if(count==2)
                    {
                        // Two fingers pan, pinch and rotate around their shared midpoint.
                        float prev=Vector2.Distance(lastA,lastB), now=Vector2.Distance(a.pos,b.pos);
                        var previousMid=(lastA+lastB)*.5f; var mid=(a.pos+b.pos)*.5f;
                        Pan(previousMid,mid,false);
                        if(prev>4f && now>4f)
                        {
                            Zoom(cam.orthographicSize*Mathf.Pow(prev/now,pinchSensitivity),mid);
                            if(twistRotation&&prev>12f&&now>12f)Twist(Vector2.SignedAngle(lastB-lastA,b.pos-a.pos),mid);
                        }
                        velocity=Vector3.zero;
                    }
                }
                RememberTouches(count,a,b); return;
            }
            if(oldCount>0) { oldCount=0; if(blocked) velocity=Vector3.zero; blocked=false; mouseHeld=false; return; }
            ReadMouse(out var pos,out bool down,out float wheel);
            if(wasRotating || rotating)
            {
                mouseHeld=down; lastMouse=pos; mouseBlocked=down; velocity=Vector3.zero; return;
            }
            int keyboardTurn=ReadKeyboardTurn();
            if(keyboardTurn!=0 && !down && !PointerUI.IsOver(pos)) { TryRotate(keyboardTurn); return; }
            if(down)
            {
                if(!mouseHeld) { mouseBlocked=PointerUI.IsOver(pos); velocity=Vector3.zero;gestureStart=pos;panStarted=false; }
                else if(!mouseBlocked){if(!panStarted&&(pos-gestureStart).sqrMagnitude>=PointerUI.DragThresholdPixels*PointerUI.DragThresholdPixels)panStarted=true;if(panStarted)Pan(lastMouse,pos,true);}
                mouseHeld=true; lastMouse=pos;
            }
            else { if(mouseHeld && mouseBlocked) velocity=Vector3.zero; mouseHeld=false; mouseBlocked=false; }
            if(Mathf.Abs(wheel)>.001f && !PointerUI.IsOver(pos)) { Zoom(cam.orthographicSize*Mathf.Exp(-wheel*wheelSensitivity),pos); velocity=Vector3.zero; }
            if(!down) { focus+=velocity*Time.unscaledDeltaTime; velocity*=Mathf.Exp(-inertiaDamping*Time.unscaledDeltaTime); Apply(); }
        }
        void EdgeMove(Vector2 p)
        {
            if(PointerUI.IsOver(p)) return;
            float band=Mathf.Max(1,edgeSize*Screen.height/1080f);
            float x=Mathf.Clamp01((p.x-(Screen.width-band))/band)-Mathf.Clamp01((band-p.x)/band);
            float y=Mathf.Clamp01((p.y-(Screen.height-band))/band)-Mathf.Clamp01((band-p.y)/band);
            var mid=new Vector2(Screen.width*.5f,Screen.height*.5f);
            Pan(mid+new Vector2(x,y)*edgeSpeed*Screen.height*.05f*Time.unscaledDeltaTime,mid,false);
        }
        static int ReadTouches(out Contact a,out Contact b)
        {
            a=default; b=default; int n=0;
#if ENABLE_INPUT_SYSTEM
            var screen=Touchscreen.current;
            if(screen!=null) foreach(var t in screen.touches)
            {
                if(!t.press.isPressed) continue;
                var c=new Contact{id=t.touchId.ReadValue(),pos=t.position.ReadValue()};
                if(n==0) a=c; else if(n==1) b=c; n++; if(n==3) break;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            for(int i=0;i<UnityEngine.Input.touchCount;i++)
            {
                var t=UnityEngine.Input.GetTouch(i); if(t.phase==UnityEngine.TouchPhase.Ended || t.phase==UnityEngine.TouchPhase.Canceled) continue;
                var c=new Contact{id=t.fingerId,pos=t.position}; if(n==0) a=c; else if(n==1) b=c; n++; if(n==3) break;
            }
#endif
            if(n>=2 && a.id>b.id) { var tmp=a; a=b; b=tmp; } return n;
        }
        static void ReadMouse(out Vector2 p,out bool down,out float wheel)
        {
            p=default; down=false; wheel=0;
#if ENABLE_INPUT_SYSTEM
            var mouse=Mouse.current; if(mouse!=null) { p=mouse.position.ReadValue(); down=mouse.leftButton.isPressed || mouse.middleButton.isPressed; wheel=mouse.scroll.ReadValue().y/120f; }
#elif ENABLE_LEGACY_INPUT_MANAGER
            p=UnityEngine.Input.mousePosition; down=UnityEngine.Input.GetMouseButton(0)||UnityEngine.Input.GetMouseButton(2); wheel=UnityEngine.Input.mouseScrollDelta.y;
#endif
        }
        static int ReadKeyboardTurn()
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard=Keyboard.current;
            return keyboard==null?0:(keyboard.eKey.wasPressedThisFrame?1:0)-(keyboard.qKey.wasPressedThisFrame?1:0);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return (UnityEngine.Input.GetKeyDown(KeyCode.E)?1:0)-(UnityEngine.Input.GetKeyDown(KeyCode.Q)?1:0);
#else
            return 0;
#endif
        }
        void ResetInput()
        {
            velocity=Vector3.zero; oldCount=0; mouseHeld=false; mouseBlocked=false; blocked=false;
            if(cam && grid) FinishTurn();
        }
        void OnApplicationFocus(bool focusChanged) { if(!focusChanged) ResetInput(); }
        void OnApplicationPause(bool paused) { if(paused) ResetInput(); }
    }
}

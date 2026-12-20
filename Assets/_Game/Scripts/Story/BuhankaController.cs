using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed class BuhankaController : MonoBehaviour
{
    [Header("Связи сцены")]
    [SerializeField] VillageJourney story;
    [SerializeField] RailwayDraisineBoardingInteractor rider;
    [SerializeField] CameraRayManager ray;
    [SerializeField] Rigidbody chassis;
    [SerializeField] NavMeshObstacle obstacle;
    [Header("Кабина")]
    [SerializeField] Transform seat, eyes, exit;
    [SerializeField] Transform gear, transfer, key, steering, needle;
    [SerializeField] bool inserted = true;
    [Header("Двери — левая, правая, боковая, задние левая и правая")]
    [SerializeField] Transform[] doors;
    [SerializeField] float[] openAngles = { 73,-73,-86,104,-104 };
    [SerializeField, Min(1)] float openingSpeed = 110f;
    [Header("Колёса — передние Л/П, задние Л/П")]
    [SerializeField] WheelCollider[] wheels;
    [SerializeField] Transform[] rims;
    [SerializeField, Range(1,55)] float steeringLimit = 34;
    [Header("Трансмиссия — задняя, нейтраль, I–IV")]
    [SerializeField] float[] ratios = { -4.1f, 0, 4.12f, 2.64f, 1.58f, 1 };
    [SerializeField, Min(0)] float finalDrive = 4.625f;
    [SerializeField, Min(1)] float lowRatio = 1.94f;
    [SerializeField, Min(0)] float peakTorque = 175;
    [SerializeField, Min(0)] float maxBrakeTorque = 2600;

    readonly Quaternion[] wheelRest = new Quaternion[4], doorRest = new Quaternion[5];
    readonly bool[] opened = new bool[5];
    readonly float[] angles = new float[5];
    Quaternion gearRest, transferRest, keyRest, steeringRest, needleRest;
    [SerializeField] Light[] headlights, signals;
    [SerializeField, Range(1,2)] float lowGrip = 1.32f;
    readonly float[] load = new float[4], grip = new float[4];
    bool driving, engine, low, shifting, belt, lights;
    bool parking = true;
    Vector2 shift;
    int indicator;
    float clutch, noticeUntil;
    string notice;
    int selected = 1;
    float throttle, brake, steer, speed, rpm;
    string prompt;

    static bool Complete<T>(T[] parts, int count) where T : Object =>
        parts != null && parts.Length == count && System.Array.TrueForAll(parts, part => part != null);

    void Awake()
    {
        if (!Complete(headlights,2) || !Complete(signals,4) || !story || !rider || !ray || !chassis || !obstacle || !gear || !transfer || !key ||
            !steering || !needle || !seat || !eyes || !exit || !Complete(wheels,4) ||
            !Complete(rims,4) || !Complete(doors,5) || openAngles == null || openAngles.Length != 5 ||
            ratios == null || ratios.Length != 6)
        {
            Debug.LogError("Буханка — проверьте ссылки и размеры массивов в BuhankaController.", this);
            enabled = false;
            return;
        }
        gearRest = gear.localRotation;
        transferRest = transfer.localRotation;
        keyRest = key.localRotation;
        steeringRest = steering.localRotation;
        needleRest = needle.localRotation;
        for (int i = 0; i < doors.Length; i++)
            doorRest[i] = doors[i].localRotation;
        for (int i = 0; i < wheels.Length; i++)
        {
            grip[i] = wheels[i].forwardFriction.stiffness;
            wheelRest[i] = Quaternion.Inverse(wheels[i].transform.rotation) * rims[i].rotation;
            wheels[i].ConfigureVehicleSubsteps(5,6,3);
        }
    }

    internal void Park()
    {
        driving=engine=shifting=belt=false;
        parking=true;
        clutch=0;
        indicator=0;
        selected=1;
        throttle=steer=0;
        brake=1;
        if(obstacle)obstacle.carving=true;
    }

    void Update()
    {
        prompt=null;
        if (!rider || !ray || !chassis)
        {
            if (driving) Park();
            return;
        }
        if (Time.timeScale<=0) return;
        speed=chassis.linearVelocity.magnitude*3.6f;
        if(!driving)
        {
            if(rider.IsSeated || !ray.isActiveAndEnabled || ray.HasBusyHands || story.JournalOpen) return;
            if(!Physics.Raycast(ray.transform.position,ray.transform.forward,out var hit,3.4f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.rigidbody!=chassis)return;
            if(!story.HasVan){prompt="Буханка   •   Сначала договорись с Борисом (Y)";return;}
            int i=System.Array.IndexOf(doors,hit.collider.transform);
            bool driver=Vector3.Distance(ray.transform.position,seat.position)<2.05f &&
                transform.InverseTransformPoint(ray.transform.position).x<-.65f;
            if(i<0 && driver)i=0;
            if(i<0)return;
            prompt=opened[i] ? "V — закрыть дверь" : "V — открыть дверь";
            if(Input.GetKeyDown(KeyCode.V))opened[i]=!opened[i];
            if(driver && opened[0] && angles[0]>45 && speed<2)
            {
                prompt+="    F — за руль";
                if(Input.GetKeyDown(KeyCode.F) && rider.BoardVan(this,seat,eyes,exit))
                {
                    driving=true;
                    obstacle.carving=false;
                    for(int j=0;j<5;j++)opened[j]=false;
                }
            }
            return;
        }
        if(PlayerNeedsSystem.Instance && PlayerNeedsSystem.Instance.IsDead){rider.ForceExit();return;}
        if(Input.GetKeyDown(KeyCode.B))belt=!belt;
        if(Input.GetKeyDown(KeyCode.F))
        {
            if(speed>=2.2f)Tell("Сначала остановитесь");
            else if(belt)Tell("B — отстегнуть ремень");
            else if(TryLeave())return;
            else Tell("Нет свободного места для выхода");
        }
        if(Input.GetKeyDown(KeyCode.G) && !engine && speed<1)inserted=!inserted;
        if(Input.GetKeyDown(KeyCode.I) && inserted && story.HasVan)engine=!engine;
        if(Input.GetKeyDown(KeyCode.Space))parking=!parking;
        if(Input.GetKeyDown(KeyCode.L))lights=!lights;
        if(Input.GetKeyDown(KeyCode.Q))indicator=indicator==-1?0:-1;
        if(Input.GetKeyDown(KeyCode.E))indicator=indicator==1?0:1;
        if(Input.GetKeyDown(KeyCode.R))
        {
            if(speed<2)low=!low;
            else Tell("Остановитесь для переключения раздатки");
        }
        bool pressed=Input.GetKey(KeyCode.LeftShift);
        if(pressed)
        {
            if(!shifting)shift=Vector2.zero;
            shifting=true;
            shift=Vector2.ClampMagnitude(shift+new Vector2(Input.GetAxis("Mouse X"),
                Input.GetAxis("Mouse Y"))*.13f,1);
        }
        else if(shifting)
        {
            int next=Gate();
            if(clutch<.92f)Tell("Выжмите сцепление до конца");
            else if(next==0 && speed>3.6f)Tell("Остановитесь перед включением задней");
            else selected=next;
            shifting=false;
        }
        clutch=Mathf.MoveTowards(clutch,pressed?1:0,Time.deltaTime*(pressed?6:3));
        throttle=Input.GetKey(KeyCode.W)?1:0;
        brake=Input.GetKey(KeyCode.S)?1:0;
        steer=Mathf.MoveTowards(steer,Input.GetAxisRaw("Horizontal"),Time.deltaTime*3);
        prompt=Time.time<noticeUntil ? notice :
            (inserted ? engine?"Двигатель работает":"I — пуск":"G — вставить ключ")+
            "    "+GearName(shifting?Gate():selected)+(low?" ↓":"")+
            (parking?"   Ручник [Пробел]":"")+(belt?"   Ремень [B]":"")+
            "   "+Mathf.RoundToInt(speed)+" км/ч   Shift + мышь — КПП   R — ряд   F — выйти";
    }

    int Gate()
    {
        if(Mathf.Abs(shift.y)<.31f)return 1;
        if(shift.x>.33f)return shift.y<0?0:1;
        return (shift.x<-.33f?2:4)+(shift.y<0?1:0);
    }

    static string GearName(int value) => value==0?"ЗХ":value==1?"Н":(value-1).ToString();
    void Tell(string text) { notice=text; noticeUntil=Time.time+2; }

    bool TryLeave()
    {
        Quaternion yaw=Quaternion.Euler(0,transform.eulerAngles.y,0);
        Vector3 anchor=Vector3.Scale(transform.InverseTransformPoint(exit.position),transform.lossyScale);
        float lengthScale=Mathf.Abs(transform.lossyScale.z);
        for(int ring=0;ring<3;ring++)
        {
            float side=Mathf.Max(1.6f,Mathf.Abs(anchor.x))+.55f*ring;
            for(int i=0;i<10;i++)
            {
                float z=i<2 ? anchor.z : i<4 ? .1f : i<6 ? -1.35f*lengthScale :
                    i<8 ? -2.2f*lengthScale-.85f-ring*.5f : 2.15f*lengthScale+.85f+ring*.5f;
                Vector3 p=transform.position+yaw*new Vector3((i%2==0?-1:1)*(i<6?side:.55f),0,z);
                if(!Physics.Raycast(p+Vector3.up*2.4f,Vector3.down,out var hit,4.6f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    hit.normal.y<.72f || hit.rigidbody || !rider.VanExitClear(hit.point))continue;
                // Keep the player outside the sweep of the hinged door.
                if(i<4 && z<.45f*lengthScale)opened[i%2]=true;
                rider.LeaveVan(hit.point,yaw);
                return true;
            }
        }
        return false;
    }

    void FixedUpdate()
    {
        float ratio=ratios[selected]*finalDrive*(low?lowRatio:1);
        float wheelRpm=0,totalLoad=0;
        for(int i=0;i<4;i++)
        {
            var w=wheels[i];
            load[i]=w.GetGroundHit(out var contact)?Mathf.Clamp(contact.force/4700f,.3f,1.4f):0;
            totalLoad+=load[i];
            wheelRpm+=Mathf.Abs(w.rpm)*load[i];
            var friction=w.forwardFriction;
            float stiffness=grip[i]*(low?lowGrip:1);
            if(!Mathf.Approximately(stiffness,friction.stiffness))
            {
                friction.stiffness=stiffness;
                w.forwardFriction=friction;
            }
        }
        wheelRpm/=Mathf.Max(.01f,totalLoad);
        rpm=engine?Mathf.Max(820,wheelRpm*Mathf.Abs(ratio)*(1-clutch)):0;
        float torque=driving && engine && brake==0 && !parking ? peakTorque*throttle*ratio*.9f*
            (1-clutch)*Mathf.Clamp01((4300-rpm)/650f) : 0;
        for(int i=0;i<4;i++)
        {
            var w=wheels[i];
            w.motorTorque=torque*load[i]/Mathf.Max(.01f,totalLoad);
            w.brakeTorque=!driving || (parking && i>=2)?3400:brake*maxBrakeTorque;
            if(i<2)w.steerAngle=steer*Mathf.Lerp(steeringLimit,steeringLimit*.35f,speed/90);
        }
    }

    void LateUpdate()
    {
        for(int i=0;i<4;i++)
        {
            wheels[i].GetWorldPose(out Vector3 position,out Quaternion rotation);
            rims[i].SetPositionAndRotation(position,rotation*wheelRest[i]);
        }
        for(int i=0;i<5;i++)
        {
            angles[i]=Mathf.MoveTowards(angles[i],opened[i]?openAngles[i]:0,Time.deltaTime*openingSpeed);
            Rotate(doors[i],doorRest[i],Vector3.up,angles[i]);
        }
        foreach(var lamp in headlights)if(lamp && lamp.enabled!=lights)lamp.enabled=lights;
        for(int i=0;i<signals.Length;i++)
        {
            bool flash=indicator==(i%2==0?-1:1) && Time.time%1<.5f;
            if(signals[i] && signals[i].enabled!=flash)signals[i].enabled=flash;
        }
        Rotate(steering,steeringRest,new Vector3(0,.805f,-.594f),steer*480);
        Rotate(needle,needleRest,new Vector3(0,.23f,-.973f),125-Mathf.Clamp(speed,0,160)*1.56f);
        Rotate(key,keyRest,Vector3.forward,engine?48:0);
        if(key.gameObject.activeSelf!=inserted)key.gameObject.SetActive(inserted);
        float gate=selected==1?0:selected==0?-13:selected<=3?10:0;
        if(shifting)gate=-shift.x*13;
        var gearRotation=Quaternion.Euler(shifting?shift.y*11:selected==1?0:selected==0?-11:selected%2==0?11:-11,0,gate);
        Quaternion frame = Quaternion.Inverse(gear.parent.rotation) * transform.rotation;
        var target = frame * gearRotation * Quaternion.Inverse(frame) * gearRest;
        gear.localRotation=Quaternion.Slerp(gear.localRotation,target,Time.deltaTime*14);
        Rotate(transfer,transferRest,Vector3.right,low?14:0);
    }

    void Rotate(Transform t,Quaternion rest,Vector3 axis,float angle)
    {
        t.localRotation=Quaternion.AngleAxis(angle,t.parent.InverseTransformDirection(transform.TransformDirection(axis)))*rest;
    }

    void OnGUI()
    {
        if(!string.IsNullOrEmpty(prompt)) GUI.Box(new Rect(Screen.width*.5f-355,Screen.height-98,710,28),prompt);
        if(driving && shifting)
        {
            var centre=new Vector2(Screen.width*.5f,Screen.height-168);
            GUI.Box(new Rect(centre.x-72,centre.y-56,144,112),"1          3             –\n\nН\n\n2          4          ЗХ");
            GUI.Label(new Rect(centre.x+shift.x*52-5,centre.y-shift.y*43-11,20,22),"●");
        }
    }

    void OnDisable(){if(driving && rider)rider.ForceExit();}
}

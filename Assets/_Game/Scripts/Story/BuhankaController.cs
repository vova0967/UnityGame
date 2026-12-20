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
    bool driving, engine, low;
    int selected = 1;
    float throttle, brake, steer, speed, rpm;
    string prompt;

    static bool Complete<T>(T[] parts, int count) where T : Object =>
        parts != null && parts.Length == count && System.Array.TrueForAll(parts, part => part != null);

    void Awake()
    {
        if (!story || !rider || !ray || !chassis || !obstacle || !gear || !transfer || !key ||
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
            wheelRest[i] = Quaternion.Inverse(wheels[i].transform.rotation) * rims[i].rotation;
            wheels[i].ConfigureVehicleSubsteps(5,6,3);
        }
    }

    internal void Park()
    {
        driving=engine=false;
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
        if(Input.GetKeyDown(KeyCode.F) && speed<2)
        {
            if(TryLeave())return;
            prompt="Выход заблокирован";
        }
        if(Input.GetKeyDown(KeyCode.G) && !engine && speed<1)inserted=!inserted;
        if(Input.GetKeyDown(KeyCode.R) && inserted && story.HasVan)engine=!engine;
        if(Input.GetKeyDown(KeyCode.L) && speed<2)low=!low;
        if(Input.GetKeyDown(KeyCode.Q) && (selected>1 || speed<2))selected=Mathf.Max(0,selected-1);
        if(Input.GetKeyDown(KeyCode.E) && (selected!=0 || speed<2))selected=Mathf.Min(5,selected+1);
        throttle=Input.GetKey(KeyCode.W)?1:0;
        brake=Input.GetKey(KeyCode.Space)?1:Input.GetKey(KeyCode.S) ? .68f : 0;
        steer=Mathf.MoveTowards(steer,Input.GetAxisRaw("Horizontal"),Time.deltaTime*3);
        if(prompt==null)prompt=(inserted ? engine?"Двигатель работает":"R — пуск":"G — вставить ключ")+
            "    "+(selected==0?"ЗХ":selected==1?"Н":(selected-1).ToString())+(low?" ↓":"")+
            "   "+Mathf.RoundToInt(speed)+" км/ч   Q/E — КПП   L — ряд   F — выйти";
    }

    bool TryLeave()
    {
        for(int i=0;i<2;i++)
        {
            Vector3 p=exit.position+transform.right*(i*3.3f);
            if(!Physics.Raycast(p+Vector3.up*1.1f,Vector3.down,out var hit,3,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || hit.normal.y<.65f || hit.rigidbody==chassis)continue;
            if(Physics.CheckCapsule(hit.point+Vector3.up*.4f,hit.point+Vector3.up*1.6f,.32f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            opened[i]=true;
            rider.LeaveVan(hit.point,Quaternion.Euler(0,transform.eulerAngles.y,0));
            return true;
        }
        return false;
    }

    void FixedUpdate()
    {
        float ratio=ratios[selected]*finalDrive*(low?lowRatio:1);
        float wheelRpm=0;
        foreach(var w in wheels)wheelRpm+=Mathf.Abs(w.rpm)*.25f;
        rpm=engine?Mathf.Max(820,wheelRpm*Mathf.Abs(ratio)):0;
        float torque=driving && engine && brake==0 ? peakTorque*throttle*ratio*.21f*
            Mathf.Clamp01((4300-rpm)/650f) : 0;
        for(int i=0;i<4;i++)
        {
            var w=wheels[i];
            w.motorTorque=torque;
            w.brakeTorque=driving?brake*maxBrakeTorque:3400;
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
        Rotate(steering,steeringRest,new Vector3(0,.805f,-.594f),steer*480);
        Rotate(needle,needleRest,new Vector3(0,.23f,-.973f),125-Mathf.Clamp(speed,0,160)*1.56f);
        Rotate(key,keyRest,Vector3.forward,engine?48:0);
        if(key.gameObject.activeSelf!=inserted)key.gameObject.SetActive(inserted);
        float gate=selected==1?0:selected==0?-17:selected<=3?-8:8;
        var shift=Quaternion.Euler(selected==1?0:selected%2==0?11:-11,0,gate);
        Quaternion frame = Quaternion.Inverse(gear.parent.rotation) * transform.rotation;
        var target = frame * shift * Quaternion.Inverse(frame) * gearRest;
        gear.localRotation=Quaternion.Slerp(gear.localRotation,target,Time.deltaTime*14);
        Rotate(transfer,transferRest,Vector3.right,low?14:0);
    }

    void Rotate(Transform t,Quaternion rest,Vector3 axis,float angle)
    {
        t.localRotation=Quaternion.AngleAxis(angle,t.parent.InverseTransformDirection(transform.TransformDirection(axis)))*rest;
    }

    void OnGUI()
    {
        if(!string.IsNullOrEmpty(prompt)) GUI.Box(new Rect(Screen.width*.5f-280,Screen.height-98,560,28),prompt);
    }

    void OnDisable(){if(driving && rider)rider.ForceExit();}
}

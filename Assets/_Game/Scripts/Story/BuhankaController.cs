using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed class BuhankaController : MonoBehaviour
{
    static readonly string[] WheelNames = { "FrontL", "FrontR", "RearL", "RearR" };
    static readonly string[] DoorNames = { "DoorL", "DoorR", "DoorSide", "TailL", "TailR" };
    static readonly float[] Swing = { 73,-73,-86,104,-104 };
    static readonly float[] Ratios = { -4.1f, 0, 4.12f, 2.64f, 1.58f, 1 };
    readonly WheelCollider[] wheels = new WheelCollider[4];
    readonly Transform[] rims = new Transform[4], doors = new Transform[5];
    readonly Quaternion[] wheelRest = new Quaternion[4], doorRest = new Quaternion[5];
    readonly bool[] opened = new bool[5];
    readonly float[] angles = new float[5];
    Transform gear, transfer, key, steering, needle, seat, eyes, exit;
    Quaternion gearRest, transferRest, keyRest, steeringRest, needleRest;
    VillageJourney story;
    RailwayDraisineBoardingInteractor rider;
    CameraRayManager ray;
    Rigidbody chassis;
    NavMeshObstacle obstacle;
    bool driving, engine, inserted = true, low;
    int selected = 1;
    float throttle, brake, steer, speed, rpm;
    string prompt;
    Material rubber, orange;

    internal static void Install(GameObject original, VillageJourney journey,
        RailwayDraisineBoardingInteractor rider, CameraRayManager ray)
    {
        var prefab = Resources.Load<GameObject>("BuhankaRig");
        if (!prefab) { Debug.LogError("Не найден BuhankaRig.fbx"); return; }
        var root = new GameObject("Буханка");
        root.transform.SetPositionAndRotation(original.transform.position + Vector3.up * .09f, original.transform.rotation);
        var rig = Instantiate(prefab,root.transform,false).transform;
        var car = root.AddComponent<BuhankaController>();
        car.story = journey;
        car.ray = ray;
        car.rider = rider;
        if (!car.Build(rig))
        {
            Debug.LogError("Буханка — проверьте узлы и масштаб FBX.",original);
            Destroy(root);
            return;
        }
        original.SetActive(false);
    }

    Transform Part(string id)
    {
        foreach(var child in GetComponentsInChildren<Transform>())
            if(child.name == id) return child;
        return null;
    }

    bool Build(Transform rig)
    {
        for(int i=0;i<4;i++) if (!(rims[i]=Part(WheelNames[i]))) return false;
        for(int i=0;i<5;i++) if (!(doors[i]=Part(DoorNames[i]))) return false;
        gear=Part("Gear"); transfer=Part("Transfer"); key=Part("Keys");
        steering=Part("Steering"); needle=Part("Needle");
        if(!gear || !key || !transfer || !needle || !steering || !Part("Trim")) return false;
        Vector3 forward=rims[0].position-rims[2].position;
        Vector3 left=rims[0].position-rims[1].position;
        if(forward.sqrMagnitude<.0001f) return false;
        rig.rotation=transform.rotation * Quaternion.Inverse(Quaternion.LookRotation(forward,Vector3.Cross(left,forward))) * rig.rotation;
        rig.localScale*=2.30f/forward.magnitude;
        Vector3 center=(rims[0].position+rims[1].position+rims[2].position+rims[3].position)*.25f;
        rig.position+=transform.position+transform.up*.395f-center;
        if(transform.InverseTransformPoint(steering.position).y<1f) return false;
        gearRest=gear.localRotation; transferRest=transfer.localRotation; keyRest=key.localRotation;
        steeringRest=steering.localRotation; needleRest=needle.localRotation;
        var shader=Shader.Find("HDRP/Lit");
        if(shader)
        {
            rubber=new Material(shader); rubber.SetColor("_BaseColor",new Color(.024f,.024f,.022f));
            orange=new Material(shader); orange.SetColor("_BaseColor",new Color(1f,.14f,.025f));
            Part("Trim").GetComponent<Renderer>().sharedMaterial=rubber;
            needle.GetComponent<Renderer>().sharedMaterial=orange;
        }
        chassis=gameObject.AddComponent<Rigidbody>();
        chassis.mass=1920;
        chassis.interpolation=RigidbodyInterpolation.Interpolate;
        chassis.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        Box(new Vector3(0,.61f,-.08f),new Vector3(1.75f,.39f,4.23f));
        Box(new Vector3(-.55f,.94f,1.04f),new Vector3(.51f,.28f,.48f));
        Box(new Vector3(0,1.9f,-.12f),new Vector3(1.73f,.16f,3.72f));
        Box(new Vector3(0,1.26f,1.90f),new Vector3(1.7f,.99f,.21f));
        Box(new Vector3(-.84f,1.31f,-1.23f),new Vector3(.10f,1.06f,1.26f));
        Box(new Vector3(.84f,1.31f,-1.23f),new Vector3(.10f,1.06f,1.26f));
        Box(new Vector3(.84f,1.29f,.55f),new Vector3(.1f,1f,.47f));
        Box(new Vector3(-.84f,1.29f,.08f),new Vector3(.1f,1f,1.43f));
        for(int i=0;i<5;i++)
        {
            doorRest[i]=doors[i].localRotation;
            var col=doors[i].gameObject.AddComponent<BoxCollider>();
            var size=col.size;
            // Keep the mirror and rear ladder out of the panel collision volume.
            Vector3 axis=doors[i].InverseTransformDirection(i<3?transform.right:transform.forward);
            int thin=Mathf.Abs(axis.x)>.7f ? 0 : Mathf.Abs(axis.y)>.7f ? 1 : 2;
            size[thin]=.078f/Mathf.Abs(doors[i].lossyScale[thin]);
            col.size=size;
        }
        for(int i=0;i<4;i++)
        {
            wheelRest[i]=Quaternion.Inverse(transform.rotation)*rims[i].rotation;
            var mount=Anchor(WheelNames[i]+" suspension",transform.InverseTransformPoint(rims[i].position)+Vector3.up*.12f);
            var wheel=wheels[i]=mount.gameObject.AddComponent<WheelCollider>();
            wheel.mass=38;
            wheel.radius=.395f;
            wheel.suspensionDistance=.25f;
            // Static load per corner compresses a 40 kN/m spring by about 0.118 m.
            wheel.suspensionSpring=new JointSpring{spring=40000,damper=4900,targetPosition=.08f};
            wheel.ConfigureVehicleSubsteps(5,6,3);
        }
        chassis.centerOfMass=new Vector3(0,.81f,.08f);
        chassis.ResetInertiaTensor();
        obstacle=gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape=NavMeshObstacleShape.Box;
        obstacle.center=Vector3.up;
        obstacle.size=new Vector3(1.86f,2,4.3f);
        obstacle.carving=true;
        seat=Anchor("Driver",new Vector3(-.55f,.96f,1.05f));
        eyes=Anchor("Eyes",new Vector3(-.55f,1.64f,1.08f));
        exit=Anchor("Exit",new Vector3(-1.65f,.2f,1.04f));
        return true;
    }

    Transform Anchor(string id,Vector3 position)
    {
        var t=new GameObject(id).transform;
        t.SetParent(transform,false);
        t.localPosition=position;
        return t;
    }

    void Box(Vector3 center,Vector3 size)
    {
        var panel=gameObject.AddComponent<BoxCollider>();
        panel.center=center;
        panel.size=size;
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
        float ratio=Ratios[selected]*4.625f*(low?1.94f:1);
        float wheelRpm=0;
        foreach(var w in wheels)wheelRpm+=Mathf.Abs(w.rpm)*.25f;
        rpm=engine?Mathf.Max(820,wheelRpm*Mathf.Abs(ratio)):0;
        float torque=driving && engine && brake==0 ? 175*throttle*ratio*.21f*
            Mathf.Clamp01((4300-rpm)/650f) : 0;
        for(int i=0;i<4;i++)
        {
            var w=wheels[i];
            w.motorTorque=torque;
            w.brakeTorque=driving?brake*2600:3400;
            if(i<2)w.steerAngle=steer*Mathf.Lerp(34,12,speed/90);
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
            angles[i]=Mathf.MoveTowards(angles[i],opened[i]?Swing[i]:0,Time.deltaTime*110);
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
    void OnDestroy(){if(rubber)Destroy(rubber);if(orange)Destroy(orange);}
}

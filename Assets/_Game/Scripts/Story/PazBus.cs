using UnityEngine;

// Route points describe the centre of the right lane, in world space.
[DisallowMultipleComponent]
public sealed class PazBus : MonoBehaviour
{
    [Header("Кольцо № 17")]
    [SerializeField] Vector3[] lane;
    [SerializeField] int[] stops;
    [SerializeField, Min(1)] float cruiseKmh = 45;
    [SerializeField, Min(0)] float dwellSeconds = 30;
    [SerializeField, Min(1)] float recoverySeconds = 300;
    [Header("Шасси — передние Л/П, задние Л/П")]
    [SerializeField] Rigidbody chassis;
    [SerializeField] WheelCollider[] wheels;
    [SerializeField] Transform[] rims;
    [SerializeField] Light[] headlights;
    [SerializeField, Min(1)] float driveTorque = 4300;
    [SerializeField, Min(1)] float serviceBrake = 5800;
    [Header("Створки попарно от неподвижных петель")]
    [SerializeField] Transform[] leaves;
    [SerializeField] Transform cabDoor;
    [SerializeField, Min(.1f)] float foldSeconds = 1.25f;
    [SerializeField] bool openCabAtStops;

    enum Phase { Driving, Opening, Waiting, Closing }
    Phase phase;
    Vector3[] closed;
    Quaternion[] rest;
    Quaternion cabRest;
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly Quaternion[] rimRest = new Quaternion[4];
    int node, nextStop, completedLaps;
    float[] distance;
    float lap, progress, best, overdue, door, wait, lateral, passEnd, blocked, backing, wheelbase;
    bool passing;
    internal bool BoardingOpen => isActiveAndEnabled && phase == Phase.Waiting &&
        door >= .999f && chassis.linearVelocity.sqrMagnitude < .16f && transform.up.y > .85f;

    public float Steering => wheels[0].steerAngle;
    public int Gear { get; private set; } = 1;

    static bool Complete<T>(T[] a,int n) where T : Object =>
        a != null && a.Length == n && System.Array.TrueForAll(a,x=>x != null);

    void Awake()
    {
        if (!chassis || !Complete(wheels,4) || !Complete(rims,4) || !Complete(leaves,8) ||
            !Complete(headlights,2) || !cabDoor || lane == null || lane.Length<20 ||
            stops == null || stops.Length == 0 || !ValidStops())
        {
            Debug.LogError("ПАЗ — проверьте шасси, створки, маршрут и порядок остановок.",this);
            enabled=false;
            return;
        }
        closed=System.Array.ConvertAll(leaves,t=>t.localPosition);
        rest=System.Array.ConvertAll(leaves,t=>t.localRotation);
        cabRest=cabDoor.localRotation;
        for(int i=0;i<4;i++)
        {
            rimRest[i]=Quaternion.Inverse(wheels[i].transform.rotation)*rims[i].rotation;
            wheels[i].ConfigureVehicleSubsteps(6,6,3);
        }
        wheelbase=Vector3.Distance(wheels[0].transform.position,wheels[2].transform.position);
        distance=new float[lane.Length+1];
        for(int i=0;i<lane.Length;i++)
            distance[i+1]=distance[i]+Vector3.Distance(lane[i],Point(i+1));
        lap=distance[lane.Length];
    }

    bool ValidStops()
    {
        int previous=-1;
        foreach(int s in stops)
        {
            if(s<=previous || s>=lane.Length)return false;
            previous=s;
        }
        return true;
    }

    int Index(int i) => (i+lane.Length)%lane.Length;
    Vector3 Point(int i) => lane[Index(i)];

    // Project on nearby segments only. Unwrap the distance across the lap seam
    // so rocking back and forth against a fence cannot reset the watchdog.
    float Locate(Vector3 p)
    {
        float nearest=float.MaxValue, along=0;
        int choice=node;
        for(int j=node-6;j<=node+8;j++)
        {
            int k=Index(j);
            Vector3 segment=Point(k+1)-lane[k];
            float t=Mathf.Clamp01(Vector3.Dot(p-lane[k],segment)/Mathf.Max(.001f,segment.sqrMagnitude));
            float error=(p-lane[k]-segment*t).sqrMagnitude;
            if(error>=nearest)continue;
            nearest=error;
            choice=k;
            along=Mathf.Lerp(distance[k],distance[k+1],t);
        }
        node=choice;
        return along+lap*Mathf.Round((progress-along)/lap);
    }

    void FixedUpdate()
    {
        float dt=Time.fixedDeltaTime;
        float speed=Vector3.Dot(chassis.linearVelocity,transform.forward);
        bool overturned=transform.up.y<.35f;
        progress=Locate(chassis.position);
        if (!overturned && (phase!=Phase.Driving || progress>best+3f))
        {
            overdue=0;
            best=Mathf.Max(progress,best);
        }
        else overdue+=dt;
        if(overdue>=recoverySeconds) { ResetTrip(); return; }
        if(overturned) { Drive(0,speed,0); return; }
        if(phase!=Phase.Driving)
        {
            Drive(0,speed,0);
            ServiceStop(dt);
            return;
        }

        float remaining=distance[stops[nextStop]] + completedLaps*lap - progress;
        if(remaining<=.65f && Mathf.Abs(speed)<.18f)
        {
            if(Vector3.Distance(chassis.position,lane[stops[nextStop]])>4)
            {
                Drive(0,speed,0);
                return;
            }
            passing=false;
            phase=Phase.Opening;
            backing=blocked=0;
            Drive(0,speed,0);
            return;
        }

        Vector3 tangent=(Point(node+1)-Point(node)).normalized;
        Vector3 right=Vector3.Cross(Vector3.up,tangent).normalized;
        float offset=Vector3.Dot(chassis.position-Point(node),right);
        float target=Mathf.Min(cruiseKmh/3.6f, Mathf.Sqrt(4.2f*Mathf.Max(0,remaining-.3f)));
        if(remaining<=.65f)target=0;
        // Look ahead through the entire braking distance. Reduce speed for bends.
        for(int i=0;i<=18;i+=3)
        {
            int k=node+i;
            float bend=Vector3.Angle(Point(k)-Point(k-3),Point(k+3)-Point(k))*Mathf.Deg2Rad;
            if(bend>.01f)target=Mathf.Min(target,Mathf.Sqrt(11f/bend+7f*Mathf.Max(0,i-3)));
        }
        Avoid(speed,offset,remaining,dt,ref target);
        int look=Mathf.Clamp(Mathf.RoundToInt(3+Mathf.Abs(speed)*.25f),3,7);
        Vector3 goal=Point(node+look);
        Vector3 side=Vector3.Cross(Vector3.up,Point(node+look+1)-Point(node+look-1)).normalized;
        Vector3 rear=(wheels[2].transform.position+wheels[3].transform.position)*.5f;
        Vector3 local=transform.InverseTransformDirection(goal+side*lateral-rear);
        float steering=Mathf.Atan2(2*wheelbase*local.x,local.x*local.x+local.z*local.z)*Mathf.Rad2Deg;
        if(target<0)steering=Mathf.Clamp((lateral-offset)*10,-23,23);
        Drive(target,speed,Mathf.Clamp(steering,-39,39));
    }

    void ServiceStop(float dt)
    {
        if(phase==Phase.Opening)
        {
            door=Mathf.MoveTowards(door,1,dt/foldSeconds);
            if(door==1) { wait=dwellSeconds; phase=Phase.Waiting; }
        }
        else if(phase==Phase.Waiting)
        {
            wait-=dt;
            if(wait<=0)phase=Phase.Closing;
        }
        else
        {
            door=Mathf.MoveTowards(door,0,dt/foldSeconds);
            if(door>0)return;
            if(++nextStop==stops.Length) { nextStop=0; completedLaps++; }
            phase=Phase.Driving;
        }
    }

    float Clearance(float x,bool reverse,float range,out bool pedestrian)
    {
        Vector3 origin=transform.TransformPoint(x,1.42f,reverse?-3.38f:4.05f);
        Vector3 halfSize=Vector3.Scale(new Vector3(1.48f,1.02f,.21f),transform.lossyScale);
        int count=Physics.BoxCastNonAlloc(origin,halfSize,
            reverse?-transform.forward:transform.forward,hits,transform.rotation,range,
            Physics.AllLayers,QueryTriggerInteraction.Ignore); // Player uses Ignore Raycast.
        pedestrian=false;
        float free=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];
            if(hit.rigidbody==chassis || hit.collider is TerrainCollider || hit.normal.y>.65f)continue;
            if(hit.collider is CharacterController || hit.collider.GetComponentInParent<NPCReactionController>() ||
                hit.collider.GetComponentInParent<TestCharecterController>())pedestrian=true;
            free=Mathf.Min(free,hit.distance);
        }
        return free;
    }

    bool SideClear(int side)
    {
        Vector3 centre=transform.TransformPoint(side*3.35f,1.42f,.35f);
        return !Physics.CheckBox(centre,new Vector3(1.69f,.92f,4.2f),transform.rotation,
            Physics.AllLayers,QueryTriggerInteraction.Ignore);
    }

    void Avoid(float speed,float offset,float remaining,float dt,ref float target)
    {
        if(backing>0)
        {
            backing-=dt;
            target=Clearance(0,true,6,out _)>2.5f ? -1.6f : 0;
            return;
        }
        float free=Clearance(0,false,Mathf.Max(14,speed*speed/6+6),out bool pedestrian);
        // Stay in the other lane until the rear overhang has cleared the obstruction.
        // A timer alone would steer us back into the obstruction while braking.
        if(!passing && !pedestrian && free<16 && remaining>free+24 && offset> -1 &&
            Clearance(-3.78f-offset,false,25,out _)>24 && SideClear(-1))
        {
            passing=true;
            passEnd=progress+free+11;
        }
        if(passing && progress>=passEnd && SideClear(1) &&
            Clearance(-offset,false,10,out _)>9)passing=false;
        lateral=Mathf.MoveTowards(lateral,passing?-3.78f:0,dt*2);
        if(passing)target=Mathf.Min(target,4);
        target=Mathf.Min(target,Mathf.Sqrt(5.5f*Mathf.Max(0,free-2)));
        if(free<2.2f)target=0;
        if(!pedestrian && remaining>3 && Mathf.Abs(speed)<.35f && free<4)
        {
            blocked+=dt;
            if(blocked>3 && Clearance(0,true,7,out _)>5)
            {
                backing=2.4f;
                blocked=0;
            }
        }
        else blocked=0;
    }

    void Drive(float target,float speed,float degrees)
    {
        float steer=Mathf.MoveTowards(Steering,degrees,Time.fixedDeltaTime*75);
        float error=target<0 ? speed-target : target-speed;
        bool stop=target==0 || target*speed<-.35f;
        float brake=stop ? 1 : Mathf.Clamp01(-error*.52f);
        float motor=stop ? 0 : Mathf.Sign(target)*driveTorque*Mathf.Clamp01(error*.85f);
        for(int i=0;i<4;i++)
        {
            if(i<2)wheels[i].steerAngle=steer;
            wheels[i].motorTorque=i>=2 ? motor : 0;
            wheels[i].brakeTorque=serviceBrake*brake;
        }
        if(target<0)Gear=-1;
        else if(target==0 && Mathf.Abs(speed)<.25f)Gear=0;
        else if(Gear<1)Gear=1;
        else if(Gear<4 && speed>Gear*3.6f)Gear++;
        else if(Gear>1 && speed<(Gear-1)*3.6f-1.1f)Gear--;
    }

    void ResetTrip()
    {
        chassis.linearVelocity=chassis.angularVelocity=Vector3.zero;
        chassis.position=lane[0]+Vector3.up*.12f;
        chassis.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(lane[1]-lane[0],Vector3.up));
        node=nextStop=completedLaps=0;
        best=progress=overdue=door=wait=blocked=backing=passEnd=lateral=0;
        passing=false;
        phase=Phase.Driving;
        foreach(var w in wheels)w.steerAngle=0;
        Drive(0,0,0);
    }

    void LateUpdate()
    {
        for(int i=0;i<4;i++)
        {
            wheels[i].GetWorldPose(out Vector3 p,out Quaternion q);
            rims[i].SetPositionAndRotation(p,q*rimRest[i]);
        }
        float angle=84*Mathf.SmoothStep(0,1,door);
        for(int i=0;i<8;i+=2)
        {
            Quaternion turn=Quaternion.AngleAxis(i%4==0 ? angle : -angle,Vector3.up);
            leaves[i].localRotation=turn*rest[i];
            leaves[i+1].localPosition=closed[i]+turn*(closed[i+1]-closed[i]);
            leaves[i+1].localRotation=Quaternion.Inverse(turn)*rest[i+1];
        }
        if(openCabAtStops)cabDoor.localRotation=Quaternion.AngleAxis(angle*.82f,Vector3.up)*cabRest;
        var clock=GameTimeSystem.Instance;
        if(clock)
        {
            bool night=clock.CurrentHour>=18 || clock.CurrentHour<7;
            foreach(var lamp in headlights)if(lamp.enabled!=night)lamp.enabled=night;
        }
    }
}

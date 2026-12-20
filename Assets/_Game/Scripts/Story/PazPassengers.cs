using UnityEngine;

// Run after the walking motor. The boarding interactor applies this local
// passenger pose to the player and camera together in LateUpdate.
[DefaultExecutionOrder(-75), DisallowMultipleComponent]
public sealed class PazPassengers : MonoBehaviour
{
    [Header("ПАЗ и игрок")]
    [SerializeField] PazBus bus;
    [SerializeField] RailwayDraisineBoardingInteractor rider;
    [SerializeField] CameraRayManager ray;
    [SerializeField] VillageJourney story;
    [SerializeField] VehicleImpact impact;
    [SerializeField] Collider[] vehicleColliders;
    [Header("Салон в координатах кузова")]
    [SerializeField] Transform passenger, eyes, emergencyExit;
    [SerializeField] Transform[] doors, seats;
    [SerializeField] Vector2 aisleEnds = new Vector2(-2.44f,1.76f);
    [SerializeField, Min(.1f)] float walkSpeed = 1.65f;
    [SerializeField, Min(.1f)] float seatedEyeHeight = .8f;
    [SerializeField] Vector3 hullCenter = new Vector3(0,1.84f,.34f);
    [SerializeField] Vector3 hullExtents = new Vector3(1.48f,1.55f,3.92f);

    readonly Collider[] overlaps = new Collider[24];
    Vector3 standing, eyeRest, aisle;
    Transform seat;
    string prompt;
    float blockedUntil;
    bool[] ignored;
    CharacterController walker;

    void Awake()
    {
        if (!bus || !rider || !rider.Walker || !ray || !impact || !passenger || !eyes ||
            !emergencyExit || doors == null || doors.Length != 2 || !doors[0] || !doors[1] ||
            seats == null || seats.Length == 0 || vehicleColliders == null || vehicleColliders.Length == 0)
        {
            Debug.LogError("ПАЗ — проверьте ссылки пассажира, дверей и мест.",this);
            enabled=false;
            return;
        }
        walker=rider.Walker;
        standing=passenger.localPosition;
        eyeRest=eyes.localPosition;
        ignored=new bool[vehicleColliders.Length];
    }

    // CharacterController is kinematic. Keep only its contacts with this bus
    // out of the solver. Reapply after a vehicle or respawn re-enables it.
    void OnEnable() => FilterPlayer();
    void FixedUpdate() => FilterPlayer();

    void FilterPlayer()
    {
        if (!walker || !walker.enabled || !walker.gameObject.activeInHierarchy) return;
        for(int i=0;i<vehicleColliders.Length;i++)
        {
            var part=vehicleColliders[i];
            if (!part || !part.enabled || !part.gameObject.activeInHierarchy ||
                Physics.GetIgnoreCollision(walker,part)) continue;
            Physics.IgnoreCollision(walker,part,true);
            ignored[i]=true;
        }
    }

    void OnDisable()
    {
        if(rider && rider.Riding(this)) rider.ForceExit();
        if(!walker || ignored==null)return;
        for(int i=0;i<ignored.Length;i++)
        {
            if(ignored[i] && walker.enabled && walker.gameObject.activeInHierarchy &&
                vehicleColliders[i] && vehicleColliders[i].gameObject.activeInHierarchy)
                Physics.IgnoreCollision(walker,vehicleColliders[i],false);
            ignored[i]=false;
        }
    }

    void Update()
    {
        prompt=null;
        if(!rider || !walker || Time.deltaTime<=0)return;
        if(rider.Riding(this))
        {
            if(!bus || !bus.isActiveAndEnabled || (PlayerNeedsSystem.Instance && PlayerNeedsSystem.Instance.IsDead))
                rider.ForceExit();
            else Ride();
            return;
        }
        if(rider.IsSeated || !walker.enabled || !walker.gameObject.activeInHierarchy)return;

        Vector3 p=transform.InverseTransformPoint(walker.transform.TransformPoint(walker.center));
        Vector3 delta=p-hullCenter;
        float radius=walker.radius/transform.lossyScale.x;
        float halfHeight=walker.height*.5f/transform.lossyScale.y;
        if(Mathf.Abs(delta.z)>hullExtents.z+radius || Mathf.Abs(delta.y)>hullExtents.y+halfHeight ||
            Mathf.Abs(delta.x)>hullExtents.x+radius+1.6f)return;

        bool inCabin=Mathf.Abs(p.x)<1.22f && p.z>-2.85f && p.z<2 &&
            p.y-halfHeight>.7f && p.y-halfHeight<1.3f;
        Transform door=NearestDoor(p.z);
        bool beside=p.x>1.1f && Mathf.Abs(p.z-door.localPosition.z)<.78f &&
            p.x<2.86f && p.y-halfHeight<.95f && p.y-halfHeight>-.8f;
        if(bus && bus.isActiveAndEnabled && ray && ray.isActiveAndEnabled && !(story && story.JournalOpen) &&
            !(PlayerNeedsSystem.Instance && PlayerNeedsSystem.Instance.IsDead) && (beside || inCabin))
        {
            bool open=bus.BoardingOpen;
            prompt=ray.HasBusyHands ? "Освободите руки" : open ? "F — войти в автобус" : "Дождитесь открытия дверей";
            if(!ray.HasBusyHands && (inCabin || (open && Input.GetKeyDown(KeyCode.F))))
            {
                seat=null;
                blockedUntil=0;
                aisle=standing;
                aisle.z=Mathf.Clamp(inCabin?p.z:door.localPosition.z,aisleEnds.x,aisleEnds.y);
                passenger.localPosition=aisle;
                eyes.localPosition=eyeRest;
                if(rider.BoardBus(this,passenger,eyes,emergencyExit))
                {
                    prompt=null;
                    return;
                }
            }
        }
        ResolveExterior(delta,radius);
    }

    // One-way contact. Move the walker out along the nearest hull normal and
    // use that same normal for impact damage, without pushing the rigidbody.
    void ResolveExterior(Vector3 delta,float radius)
    {
        Vector3 edge=new Vector3(Mathf.Clamp(delta.x,-hullExtents.x,hullExtents.x),0,
            Mathf.Clamp(delta.z,-hullExtents.z,hullExtents.z));
        Vector3 normal=new Vector3(delta.x,0,delta.z)-edge;
        float distance=normal.magnitude;
        if(distance>=radius)return;
        if(distance>.0001f)normal/=distance;
        else
        {
            float x=hullExtents.x-Mathf.Abs(delta.x), z=hullExtents.z-Mathf.Abs(delta.z);
            normal=x<z ? Vector3.right*Mathf.Sign(delta.x) : Vector3.forward*Mathf.Sign(delta.z);
            distance=-Mathf.Min(x,z);
        }
        Vector3 push=transform.TransformVector(normal*(radius-distance+.003f));
        if(walker.TryGetComponent<TestCharecterController>(out var player))
            impact.HitWalker(player,push.normalized);
        if(walker.enabled)walker.Move(push);
    }

    Transform NearestDoor(float z) => Mathf.Abs(doors[0].localPosition.z-z) <
        Mathf.Abs(doors[1].localPosition.z-z) ? doors[0] : doors[1];

    Vector3 SeatPoint(Transform place) => passenger.parent.InverseTransformPoint(place.position);

    void Ride()
    {
        if(seat && (!seat.gameObject.activeInHierarchy || Input.GetKeyDown(KeyCode.E)))
        {
            aisle.z=Mathf.Clamp(SeatPoint(seat).z,aisleEnds.x,aisleEnds.y);
            seat=null;
        }
        else if(!seat)
        {
            Vector3 input=Vector3.ClampMagnitude(new Vector3(Input.GetAxisRaw("Horizontal"),0,
                Input.GetAxisRaw("Vertical")),1);
            Vector3 step=Quaternion.Euler(0,rider.PassengerLook.eulerAngles.y,0)*input;
            aisle+=step*(walkSpeed*Time.deltaTime/transform.lossyScale.z);
            aisle.x=Mathf.Clamp(aisle.x,standing.x-.12f,standing.x+.12f);
            aisle.z=Mathf.Clamp(aisle.z,aisleEnds.x,aisleEnds.y);

            Transform door=NearestDoor(aisle.z);
            bool nearby=Mathf.Abs(door.localPosition.z-aisle.z)<.82f;
            if(nearby && bus.BoardingOpen && Input.GetKeyDown(KeyCode.F))
            {
                if(TryLeave(door))return;
                blockedUntil=Time.time+2;
            }
            int choice=FindSeat();
            if(choice>=0 && Input.GetKeyDown(KeyCode.E))seat=seats[choice];
            prompt=choice>=0 ? "E — сесть на место "+(choice+1) : "WASD — пройти по салону";
            if(nearby)prompt+=bus.BoardingOpen?"    F — выйти":"    Выход на остановке";
            if(Time.time<blockedUntil)prompt="Выход занят. Попробуйте другую дверь";
        }
        if(seat)prompt="Место "+(System.Array.IndexOf(seats,seat)+1)+"    E — встать";
        float t=1-Mathf.Exp(-12*Time.deltaTime);
        passenger.localPosition=Vector3.Lerp(passenger.localPosition,seat?SeatPoint(seat):aisle,t);
        eyes.localPosition=Vector3.Lerp(eyes.localPosition,seat?Vector3.up*seatedEyeHeight:eyeRest,t);
    }

    int FindSeat()
    {
        int choice=-1;
        float best=float.PositiveInfinity;
        Vector3 forward=rider.PassengerLook*Vector3.forward;
        for(int i=0;i<seats.Length;i++)
        {
            Transform place=seats[i];
            if(!place || !place.gameObject.activeInHierarchy)continue;
            Vector3 offset=SeatPoint(place)+Vector3.up*.27f-passenger.localPosition-eyes.localPosition;
            float depth=Vector3.Dot(offset,forward);
            if(depth<=0 || offset.sqrMagnitude>4.5f)continue;
            float miss=(offset-forward*depth).sqrMagnitude;
            float score=miss+.035f*depth;
            if(miss>.16f || score>=best || Occupied(place))continue;
            best=score;
            choice=i;
        }
        return choice;
    }

    bool Occupied(Transform place)
    {
        int count=Physics.OverlapCapsuleNonAlloc(place.TransformPoint(0,.18f,0),
            place.TransformPoint(0,.75f,0),.19f*transform.lossyScale.x,overlaps,
            Physics.AllLayers,QueryTriggerInteraction.Ignore);
        for(int i=0;i<count;i++)
            if(overlaps[i]!=walker && System.Array.IndexOf(vehicleColliders,overlaps[i])<0)return true;
        return count==overlaps.Length;
    }

    bool TryLeave(Transform door)
    {
        for(int i=0;i<5;i++)
        {
            Vector3 start=door.position+transform.right*(walker.radius+.48f+.35f*(i/3))
                +transform.forward*(i==0?0:i%2==1?.5f:-.5f);
            if(!Physics.Raycast(start+Vector3.up,Vector3.down,out var hit,3.9f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.rigidbody || hit.normal.y<.72f || !rider.VanExitClear(hit.point))continue;
            rider.LeaveBus(this,hit.point,Quaternion.Euler(0,transform.eulerAngles.y+90,0));
            FilterPlayer();
            return true;
        }
        return false;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if(seats==null || doors==null)return;
        var previous=Gizmos.color;
        foreach(var place in seats)
        {
            if(!place)continue;
            Gizmos.color=place.gameObject.activeInHierarchy ? Color.green : Color.gray;
            Gizmos.DrawWireSphere(place.position,.15f);
            Gizmos.DrawLine(place.position,place.TransformPoint(0,seatedEyeHeight,0));
        }
        Gizmos.color=Color.cyan;
        foreach(var door in doors)
            if(door)Gizmos.DrawLine(door.position,door.TransformPoint(1,0,0));
        Gizmos.color=previous;
    }
#endif

    void OnGUI()
    {
        if(string.IsNullOrEmpty(prompt))return;
        if(rider && rider.Riding(this) && !seat)
            GUI.DrawTexture(new Rect(Screen.width*.5f-2,Screen.height*.5f-2,4,4),Texture2D.whiteTexture);
        GUI.Box(new Rect(Screen.width*.5f-240,Screen.height-135,480,28),prompt);
    }
}

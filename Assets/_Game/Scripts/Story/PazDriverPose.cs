using UnityEngine;

[DefaultExecutionOrder(200)]
public sealed class PazDriverPose : MonoBehaviour
{
    [SerializeField] PazBus bus;
    [SerializeField] Transform driver, wheel, lever;
    [SerializeField] Vector3 wheelAxis = new Vector3(0,.866f,-.5f);
    [SerializeField] Vector3 knob = new Vector3(0,.467f,0);

    sealed class Arm
    {
        Transform upper, fore, hand;
        Vector3 grip;
        Quaternion wrist;
        float a,b;

        public bool Bind(Transform[] bones,string suffix,Transform rim)
        {
            upper=System.Array.Find(bones,t=>t.name=="DEF-upper_arm."+suffix);
            fore=System.Array.Find(bones,t=>t.name=="DEF-forearm."+suffix);
            hand=System.Array.Find(bones,t=>t.name=="DEF-hand."+suffix);
            if(!upper || !fore || !hand)return false;
            grip=rim.InverseTransformPoint(hand.position);
            wrist=Quaternion.Inverse(rim.rotation)*hand.rotation;
            a=Vector3.Distance(upper.position,fore.position);
            b=Vector3.Distance(fore.position,hand.position);
            return Mathf.Min(a,b)>.01f;
        }

        public void Place(Transform rim,Vector3 pole,Vector3 shiftTarget,float blend)
        {
            Vector3 delta=Vector3.Lerp(rim.TransformPoint(grip),shiftTarget,blend)-upper.position;
            float d=Mathf.Clamp(delta.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
            Vector3 axis=delta.normalized;
            float along=(a*a-b*b+d*d)/(2*d);
            Vector3 elbow=axis*along+Vector3.ProjectOnPlane(pole,axis).normalized*
                Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            upper.rotation=Quaternion.FromToRotation(fore.position-upper.position,elbow)*upper.rotation;
            fore.rotation=Quaternion.FromToRotation(hand.position-fore.position,axis*d-elbow)*fore.rotation;
            hand.rotation=rim.rotation*wrist;
        }
    }

    readonly Arm left=new Arm(), right=new Arm();
    Quaternion wheelRest, leverRest, shiftFrom;
    int gear;
    float shift=1;

    void Awake()
    {
        if(!driver || !bus || !wheel || !lever) { enabled=false; return; }
        var bones=driver.GetComponentsInChildren<Transform>(true);
        if(!left.Bind(bones,"L",wheel) || !right.Bind(bones,"R",wheel))
        {
            Debug.LogError("ПАЗ — не найдены цепочки рук Бориса.",this);
            enabled=false;
            return;
        }
        wheelRest=wheel.localRotation;
        leverRest=lever.localRotation;
        gear=bus.Gear;
    }

    void LateUpdate()
    {
        if(!bus.isActiveAndEnabled)return;
        if(gear!=bus.Gear)
        {
            shift=0;
            shiftFrom=lever.localRotation;
            gear=bus.Gear;
        }
        shift=Mathf.Min(1,shift+Time.deltaTime/.85f);
        float reach=Mathf.SmoothStep(0,1,Mathf.Min(shift,1-shift)*3);
        float row=gear==0?0:gear%2==1?10:-10;
        float column=gear==0?0:gear<0?-13:gear<3?7:-7;
        lever.localRotation=Quaternion.Slerp(shiftFrom,Quaternion.Euler(row,0,column)*leverRest,
            Mathf.SmoothStep(0,1,(shift-.33f)*3));
        wheel.localRotation=Quaternion.AngleAxis(-bus.Steering*1.35f,wheelAxis)*wheelRest;
        left.Place(wheel,-transform.right*.55f-transform.up,Vector3.zero,0);
        right.Place(wheel,transform.right*.55f-transform.up,
            lever.TransformPoint(knob)-transform.forward*.08f+transform.up*.035f,reach);
    }
}

using UnityEngine;
namespace CityBuilder
{
    public sealed class TowerMotion : MonoBehaviour
    {
        float shot=-10;
        Quaternion aim;
        internal static void Launch(Transform head,Vector3 direction)
        {
            if(!head.TryGetComponent<TowerMotion>(out var m))m=head.gameObject.AddComponent<TowerMotion>();
            m.shot=Time.time;m.aim=Quaternion.LookRotation(-direction);head.rotation=m.aim;
        }
        void LateUpdate()
        {
            float t=Time.time-shot;
            if(t<1.6f){
                transform.rotation=aim;
                transform.localPosition=transform.localRotation*Vector3.forward*(.108f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.34f)));
            }else{
                transform.localPosition=Vector3.zero;
                transform.localRotation=Quaternion.RotateTowards(transform.localRotation,Quaternion.Euler(0,32*Mathf.Sin(Time.time*.55f+transform.position.x),0),Time.deltaTime*55);
            }
        }
    }
}

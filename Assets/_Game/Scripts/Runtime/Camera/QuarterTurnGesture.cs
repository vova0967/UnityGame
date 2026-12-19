using UnityEngine;

namespace CityBuilder
{
    // One gesture is classified once. Pinch and rotation cannot overlap.
    public sealed class QuarterTurnGesture
    {
        public enum Mode { Pending, Pinch, Pan, Rotated }
        public bool Active { get; private set; }
        public Mode Current { get; private set; }
        Vector2 startA, startB;
        public Vector2 StartA => startA;
        public Vector2 StartB => startB;
        float startDistance, swipeThreshold, pinchThreshold, panThreshold;

        public void Begin(Vector2 a, Vector2 b, float shortSide, float swipeFraction)
        {
            startA=a; startB=b; startDistance=Vector2.Distance(a,b);
            swipeThreshold=Mathf.Max(24f,shortSide*swipeFraction);
            pinchThreshold=Mathf.Max(6f,Mathf.Min(shortSide*.018f,startDistance*.10f));
            panThreshold=Mathf.Max(12f,shortSide*.045f);
            Active=true; Current=Mode.Pending;
        }

        public Mode Update(Vector2 a, Vector2 b, out int turn)
        {
            turn=0;
            if(!Active || Current!=Mode.Pending) return Current;
            Vector2 da=a-startA, db=b-startB, mid=(da+db)*.5f;
            float separationChange=Mathf.Abs(Vector2.Distance(a,b)-startDistance);
            if(separationChange>=pinchThreshold && separationChange>=mid.magnitude*.35f)
                return Current=Mode.Pinch;
            bool coherent=da.x*db.x>0f && Mathf.Min(Mathf.Abs(da.x),Mathf.Abs(db.x))>=Mathf.Abs(mid.x)*.55f;
            bool horizontal=Mathf.Abs(mid.x)>=Mathf.Abs(mid.y)*1.5f;
            if(coherent && horizontal && Mathf.Abs(mid.x)>=swipeThreshold && separationChange<Mathf.Abs(mid.x)*.35f)
            {
                turn=mid.x>0f?1:-1;
                return Current=Mode.Rotated;
            }
            if(Mathf.Abs(mid.y)>=panThreshold && Mathf.Abs(mid.y)>Mathf.Abs(mid.x)*.8f)
                return Current=Mode.Pan;
            return Current;
        }
        public void Reset() { Active=false; Current=Mode.Pending; }
    }
}

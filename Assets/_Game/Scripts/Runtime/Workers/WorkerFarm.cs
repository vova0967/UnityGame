using UnityEngine;

namespace CityBuilder
{
    public sealed partial class WorkerService
    {
        bool InOwnField(Worker w)=>w.Role==WorkerRole.Farmer&&FarmField.Contains(grid,w.Home,w.Cell);
        Vector3 WorkerPosition(Worker w,Vector2Int cell)
        {
            // Match the raised field surface of both current farm prefabs.
            var p=Position(cell);
            if(w.Role==WorkerRole.Farmer&&FarmField.Contains(grid,w.Home,cell))p+=Vector3.up*(w.Home.Level>=2?.14f:.12f)*grid.cellSize;
            return p;
        }
        void ResetFieldTask(Worker w)
        {w.FieldTarget=null;w.FieldPause=0;w.AtFarm=false;}
        bool FarmPathValid(Worker w)
        {
            return w.Path!=null&&w.Step<w.Path.Count&&FarmField.CanStep(grid,w.Home,w.Cell,w.Path[w.Step]);
        }
        bool StepFarmPath(Worker w,float dt,float speedMultiplier=1f)
        {
            if(w.Path==null){w.RouteBlocked=true;return false;}
            w.RouteBlocked=false;
            if(w.Step>=w.Path.Count)return true;
            var next=w.Path[w.Step];var p=WorkerPosition(w,next);
            w.Visual.transform.position=Vector3.MoveTowards(w.Visual.transform.position,p,grid.unitSpeed*grid.cellSize*dt*speedMultiplier);
            if((w.Visual.transform.position-p).sqrMagnitude<.000001f){w.Cell=next;w.Step++;}
            return w.Step>=w.Path.Count;
        }
        // Leave the private field before starting any shared-world route (raid, treatment or rest).
        bool ExitFarm(Worker w,float dt,float speedMultiplier=1f)
        {
            ResetFieldTask(w);
            if(!InOwnField(w))return true;
            if(!FarmPathValid(w)||!FarmField.IsEntrance(grid,w.Home,w.Path[w.Path.Count-1]))
            {
                w.Visual.transform.position=WorkerPosition(w,w.Cell);w.Path=FarmField.FindExit(grid,w.Home,w.Cell);w.Step=0;
            }
            if(!StepFarmPath(w,dt,speedMultiplier))return false;
            w.Path=null;w.Step=0;return !InOwnField(w);
        }
        void TickFarmer(Worker w,float dt)
        {
            // Sick farmers wait for the healer on the public entrance strip, not inside a blocked footprint.
            if(w.Resident!=null&&w.Resident.Sick)
            {
                ResetFieldTask(w);
                if(InOwnField(w)){ExitFarm(w,dt);return;}
                if(w.Path!=null){w.Path=null;w.Step=0;w.Visual.transform.position=Position(w.Cell);}
                return;
            }
            // Keep the resident's assignment. Exit by the private field route before sheltering.
            if(!w.Wanted||!w.Enabled||!grid.Economy.FieldsOpen){ResetFieldTask(w);GoHome(w,dt);return;}
            if(!LeaveHome(w))return;
            w.Returning=false;w.Visual.SetActive(true);
            if(!InOwnField(w)&&!FarmField.IsEntrance(grid,w.Home,w.Cell))
            {
                ResetFieldTask(w);
                if(WalkTo(w,w.Home.Anchor,w.Home.Footprint,dt,out _)){w.Path=null;w.Step=0;}
                return;
            }
            w.AtFarm=InOwnField(w);
            if(w.FieldPause>0){w.FieldPause=Mathf.Max(0,w.FieldPause-dt);return;}
            if(!w.FieldTarget.HasValue||!FarmField.Contains(grid,w.Home,w.FieldTarget.Value))
            {
                w.FieldTarget=null;
                int cells=w.Home.Definition.footprint.x*w.Home.Definition.footprint.y-1;
                for(int i=0;i<cells;i++)
                {
                    int index=w.Slot*2+w.FieldVisit;w.FieldVisit=(w.FieldVisit+1)%cells;
                    if(FarmField.TryWorkCell(grid,w.Home,index,out var target)&&target!=w.Cell){w.FieldTarget=target;break;}
                }
                w.Path=null;w.Step=0;
            }
            if(!w.FieldTarget.HasValue)return;
            var goal=w.FieldTarget.Value;
            if(!FarmPathValid(w)||w.Path[w.Path.Count-1]!=goal)
            {
                w.Visual.transform.position=WorkerPosition(w,w.Cell);w.Path=FarmField.Find(grid,w.Home,w.Cell,goal);w.Step=0;
            }
            if(StepFarmPath(w,dt))
            {
                w.FieldTarget=null;w.Path=null;w.Step=0;w.FieldPause=.65f+Mathf.Max(0,w.Slot)*.12f;
            }
            w.AtFarm=InOwnField(w);
        }
    }
}

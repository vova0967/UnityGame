using UnityEngine;
namespace CityBuilder
{
    public sealed partial class WorkerService
    {
        bool shelterActive;
        public int ShelteredCount {get;private set;}
        public void BeginShelter()
        {
            if(shelterActive)return;shelterActive=true;ShelteredCount=0;
            // Cancel escorts, not patient admission or existing treatment progress.
            foreach(var w in workers){if(w.Role==WorkerRole.Scout)w.ScoutGoal=null;DropEscort(w);grid.Guards?.CancelMedical(w);ResetFieldTask(w);w.Path=null;w.Step=0;w.Returning=false;w.Sheltered=false;w.ReturningToDwelling=false;w.Retry=0;}
            foreach(var r in grid.Economy.People)
            {
                var w=Actor(r);
                if(w==null){w=new Worker{Home=r.Dwelling,Resident=r,Temporary=true,Assigned=true,Slot=-1};r.PatientActor=w;workers.Add(w);}
                if(!Spawn(w))continue;
                if(r.InTreatment&&r.Clinic&&!w.ReturningToClinic){var exit=route.Exit(r.Clinic.Anchor,r.Clinic.Footprint);if(exit.HasValue)w.Cell=exit.Value;}
                else if(w.InsideHome&&!LeaveHome(w))continue;
                w.ReturningToClinic=false;w.InsideHome=false;w.Visual.transform.position=WorkerPosition(w,w.Cell);w.Visual.SetActive(true);w.Path=null;
            }
        }
        void TickShelter(float dt)
        {
            BeginShelter();var hall=grid.TownHall;if(!hall)return;ShelteredCount=0;
            foreach(var w in workers)
            {
                if(!w.Assigned||w.Resident==null)continue;
                if(w.Sheltered){ShelteredCount++;continue;}
                if(!w.Spawned){if(!Spawn(w))continue;}
                if(w.Retry>0){w.Retry-=dt;continue;}
                if(w.InsideHome&&!LeaveHome(w)){w.Retry=1;continue;}
                if(WalkTo(w,hall.Anchor,hall.Footprint,dt,out bool blocked,1.5f))
                {w.Sheltered=true;w.Visual.SetActive(false);w.Path=null;w.Step=0;Marker(w,false);ShelteredCount++;}
                else if(blocked)w.Retry=1f;
                Marker(w,w.Resident.Sick&&!w.Sheltered);
            }
        }
        void FinishShelter()
        {
            if(!shelterActive)return;shelterActive=false;ShelteredCount=0;
            var hall=grid.TownHall;
            for(int i=workers.Count-1;i>=0;i--)
            {
                var w=workers[i];if(w.Resident==null)continue;
                if(w.Sheltered&&hall&&w.Visual)
                {var exit=route.Exit(hall.Anchor,hall.Footprint);if(exit.HasValue)w.Cell=exit.Value;w.Visual.transform.position=Position(w.Cell);w.Visual.SetActive(true);}
                if(w.Sheltered)w.InsideHome=false;w.Sheltered=false;w.Path=null;w.Step=0;w.Retry=0;w.HomeRetry=0;w.Returning=false;
                if(w.Resident.InTreatment){w.ReturningToClinic=true;continue;}
                if(w.Temporary&&!w.Resident.Sick){w.ReturningToDwelling=true;w.Home=w.Resident.Dwelling;}
            }
        }
        void ReturnIdleResidents(float dt)
        {
            for(int i=workers.Count-1;i>=0;i--)
            {
                var w=workers[i];if(!w.ReturningToDwelling)continue;
                if(w.Resident==null||w.Resident.Sick){w.ReturningToDwelling=false;continue;}
                w.Home=w.Resident.Dwelling;
                if(!w.Home){Release(w);workers.RemoveAt(i);continue;}
                if(!Spawn(w))continue;
                if(w.Retry>0){w.Retry-=dt;continue;}
                if(WalkTo(w,w.Home.Anchor,w.Home.Footprint,dt,out bool blocked)){Release(w);workers.RemoveAt(i);}
                else if(blocked)w.Retry=1;
            }
        }
        bool ReturnToClinic(Worker w,float dt)
        {
            if(w==null||!w.ReturningToClinic)return true;
            var r=w.Resident;if(r==null||!r.InTreatment||!r.Clinic){w.ReturningToClinic=false;return true;}
            if(!Spawn(w))return false;
            if(w.Retry>0){w.Retry-=dt;return false;}
            if(!WalkTo(w,r.Clinic.Anchor,r.Clinic.Footprint,dt,out bool blocked)){if(blocked)w.Retry=1;return false;}
            w.ReturningToClinic=false;w.Path=null;w.Visual.SetActive(false);return true;
        }
    }
}

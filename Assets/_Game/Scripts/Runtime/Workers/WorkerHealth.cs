using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public sealed partial class WorkerService
    {
        Material illnessMaterial;
        public bool HasPatients(PlacedBuilding clinic){foreach(var r in grid.Economy.People)if(r.Clinic==clinic)return true;return (grid.Guards?.ClinicLoad(clinic)??0)>0;}
        public bool ClinicOperating(PlacedBuilding clinic)
        {if(grid.RaidActive)return false;foreach(var w in workers)if(w.Home==clinic&&w.Role==WorkerRole.Healer&&w.Assigned&&w.Wanted&&w.Enabled&&w.Resident!=null&&!w.Resident.Sick&&!Suspended(w.Resident))return true;return false;}
        public int ClinicLoad(PlacedBuilding clinic){int n=0;foreach(var r in grid.Economy.People)if(r.Clinic==clinic)n++;return n+(grid.Guards?.ClinicLoad(clinic)??0);}
        public int ClinicTreating(PlacedBuilding clinic){int n=0;foreach(var r in grid.Economy.People)if(r.Clinic==clinic&&r.InTreatment)n++;return n+(grid.Guards?.ClinicTreating(clinic)??0);}
        public void DisposeHealth(){if(illnessMaterial)Object.Destroy(illnessMaterial);}
        public static bool CanFallIll(WorkerRole role)=>role!=WorkerRole.Healer;
        static bool IllnessProtected(Resident r)=>!CanFallIll(r.Job?.Role??WorkerRole.None);
        public void RollIllness()
        {
            int temperature=grid.Economy.Temperature;
            bool heatRequired=grid.Economy.HeatRequired;
            float baseChance=grid.illnessChancePerMinute*grid.Economy.Research.IllnessMultiplier*grid.Economy.SeasonalEvent.IllnessMultiplier;
            foreach(var r in grid.Economy.People)
            {
                // One roll per healthy resident; heating and clothing modify the existing risk.
                if(r.Sick||IllnessProtected(r)||random.NextDouble()>=Mathf.Clamp01(baseChance*WinterSurvival.IllnessMultiplier(temperature,r.HeatedLastMinute,r.HasClothing,heatRequired)))continue;
                r.Sick=true;r.SickSeconds=0;
            }
        }
        void RecoverProtectedHealer(Resident r)
        {
            // Migrate old saves and recover a healer already affected by the previous rules.
            if(r.Escort!=null)DropEscort(r.Escort);
            Recover(r);
            var w=r.Job;
            if(w==null)return;
            w.Path=null;w.Step=0;w.Retry=0;w.HomeRetry=0;w.Returning=false;
        }
        void RestoreHealerHealth()
        {
            foreach(var r in grid.Economy.People)
                if(r.Sick&&IllnessProtected(r))RecoverProtectedHealer(r);
        }
        Worker Actor(Resident r)=>r.Job??r.PatientActor;
        void EnsureActor(Resident r)
        {
            var w=Actor(r);
            if(w==null){w=new Worker{Home=r.Dwelling,Resident=r,Temporary=true,Assigned=true,Slot=-1};r.PatientActor=w;workers.Add(w);}
            if(w.InsideHome&&!LeaveHome(w))return;
            Spawn(w);if(w.Visual)w.Visual.SetActive(true);
        }
        void Marker(Worker w,bool show)
        {
            if(w==null||!w.Visual)return;
            if(show&&!w.SickMarker)
            {
                var go=new GameObject("Sick_Red_Ring");go.transform.SetParent(root,false);w.SickMarker=go;
                var line=go.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=24;line.startWidth=line.endWidth=.045f*grid.cellSize;
                if(!illnessMaterial){var shader=Shader.Find("Universal Render Pipeline/Unlit");if(!shader)shader=Shader.Find("Unlit/Color");if(shader){illnessMaterial=new Material(shader);illnessMaterial.color=Color.red;}}
                line.sharedMaterial=illnessMaterial?illnessMaterial:grid.fallbackBuildingMaterial;line.startColor=line.endColor=Color.red;
                for(int i=0;i<24;i++){float a=i*Mathf.PI*2/24;line.SetPosition(i,new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*.20f*grid.cellSize);}
            }
            if(w.SickMarker)
            {
                w.SickMarker.SetActive(show&&w.Visual.activeInHierarchy);
                w.SickMarker.transform.position=w.Visual.transform.position+Vector3.up*.65f*grid.cellSize;
                var camera=Camera.main;if(camera)w.SickMarker.transform.rotation=camera.transform.rotation;
            }
        }
        void DropEscort(Worker doctor)
        {
            var r=doctor.Patient;if(r==null)return;
            if(r.Escort==doctor){r.Escort=null;if(!r.InTreatment)r.Clinic=null;}
            doctor.Patient=null;doctor.BuildPickedUp=false;doctor.Path=null;doctor.Step=0;
        }
        bool Suspended(Resident r)=>r!=null&&(r.InTreatment||r.Escort!=null&&r.Escort.Patient==r&&r.Escort.BuildPickedUp);
        // Called after the destroyed building's grid cells have been cleared.
        // Preserve the actual position of patients already fleeing to the town hall.
        void EvacuateClinicPatients(PlacedBuilding clinic)
        {
            foreach(var r in grid.Economy.People)
            {
                if(r.Clinic!=clinic)continue;
                bool admitted=r.InTreatment;
                if(r.Escort!=null)DropEscort(r.Escort);
                r.Clinic=null;r.Escort=null;r.InTreatment=false;r.TreatmentSeconds=0;
                var w=Actor(r);
                if(w==null){EnsureActor(r);w=Actor(r);}
                if(w==null)continue;
                bool returning=w.ReturningToClinic;
                w.ReturningToClinic=false;w.ReturningToDwelling=false;
                if(w.Sheltered)continue; // FinishShelter will release the resident at the hall.
                bool outside=w.Visual&&w.Visual.activeSelf&&!w.InsideHome;
                if(!w.Spawned)Spawn(w);
                if(!w.Visual)continue;
                if(admitted&&!outside&&!returning)
                {
                    var exit=route.Exit(clinic.Anchor,clinic.Footprint);
                    if(exit.HasValue)w.Cell=exit.Value;
                    else if(grid.Walkable(clinic.Anchor))w.Cell=clinic.Anchor;
                }
                w.InsideHome=false;w.Path=null;w.Step=0;w.Retry=0;w.HomeRetry=0;w.Returning=false;w.RouteBlocked=false;w.FailedRevision=-1;w.RouteRetryAt=0;
                w.Visual.transform.position=Position(w.Cell);w.Visual.SetActive(true);Marker(w,r.Sick);
            }
        }
        void TickHealth(float dt)
        {
            var people=grid.Economy.People;
            for(int i=people.Count-1;i>=0;i--)
            {
                var r=people[i];if(!r.Sick)continue;
                if(IllnessProtected(r)){RecoverProtectedHealer(r);continue;}
                if(!r.InTreatment)EnsureActor(r);var w=Actor(r);
                if(r.InTreatment)
                {
                    if(!ReturnToClinic(w,dt))continue;
                    if(ClinicOperating(r.Clinic))r.TreatmentSeconds+=dt*r.Clinic.Definition.WorkSpeedAt(r.Clinic.Level)*grid.Economy.Research.CivilRecoverySpeed;
                    if(r.TreatmentSeconds>=grid.treatmentSeconds){Recover(r);continue;}
                    if(w!=null&&w.Visual)w.Visual.SetActive(false);Marker(w,false);continue;
                }
                r.SickSeconds+=dt;
                if(r.SickSeconds>=grid.untreatedLimitSeconds)
                {
                    r.SickSeconds=0; // survival grants another five-minute window
                    if(random.NextDouble()<grid.untreatedDeathChance){Die(r);continue;}
                }
                Marker(w,true);
            }
        }
        void Recover(Resident r)
        {
            var actor=Actor(r);var clinic=r.Clinic;
            r.Sick=false;r.SickSeconds=0;r.InTreatment=false;r.TreatmentSeconds=0;r.Clinic=null;r.Escort=null;
            if(actor!=null)
            {
                Marker(actor,false);actor.ReturningToClinic=false;
                if(actor.Temporary){Release(actor);workers.Remove(actor);}
                else if(actor.Visual){var exit=clinic?route.Exit(clinic.Anchor,clinic.Footprint):null;if(exit.HasValue)actor.Cell=exit.Value;actor.Visual.transform.position=Position(actor.Cell);actor.Visual.SetActive(true);actor.InsideHome=false;actor.Path=null;actor.Step=0;actor.Retry=0;}
            }
            LastEvent="Житель выздоровел";grid.Stock.Notify();
        }
        void Die(Resident r)=>RemovePerson(r,"Житель умер от болезни",true);
        public void Depart(Resident r)=>RemovePerson(r,"Житель покинул поселение",false);
        void RemovePerson(Resident r,string reason,bool died)
        {
            if(r.Escort!=null){var doctor=r.Escort;DropEscort(doctor);doctor.BuildPickedUp=false;}
            var actor=Actor(r);
            if(actor!=null)
            {
                // Recover material cargo rather than duplicating/loss on worker replacement.
                if(actor.Cargo>0){if(!grid.Nature.ReturnCargo(actor.CargoOrigin,actor.Cargo,actor.Cell)&&!string.IsNullOrEmpty(actor.CargoResource))grid.Stock.CreditRefund(new Dictionary<string,int>{{actor.CargoResource,actor.Cargo}});actor.Cargo=0;actor.CargoResource=null;}
                bool temporary=actor.Temporary;Release(actor);if(temporary)workers.Remove(actor);
            }
            grid.Economy.RemoveResident(r,died);LastEvent=reason;
        }
        bool WalkExact(Worker w,Vector2Int target,float dt)
        {
            if(w.Path==null||w.Step>=w.Path.Count&&w.Cell!=target||w.Path.Count>0&&w.Path[w.Path.Count-1]!=target||w.Step<w.Path.Count&&!grid.CanStep(w.Cell,w.Path[w.Step],w.Role==WorkerRole.Scout))
            {w.Visual.transform.position=Position(w.Cell);w.Path=FindWorkerRoute(w,target,Vector2Int.one,true);w.Step=0;w.RouteBlocked=w.Path==null;if(w.RouteBlocked)return false;}
            w.RouteBlocked=false;
            if(w.Step>=w.Path.Count)return w.Cell==target;
            var next=w.Path[w.Step];var p=Position(next);w.Visual.transform.position=Vector3.MoveTowards(w.Visual.transform.position,p,grid.unitSpeed*RoadNetwork.Speed(grid,next)*grid.cellSize*dt);
            if((w.Visual.transform.position-p).sqrMagnitude<.000001f){w.Cell=next;w.Step++;}return false;
        }
        void TickDoctor(Worker doctor,float dt)
        {
            if(doctor.Resident.Sick||!doctor.Wanted||!doctor.Enabled){grid.Guards?.CancelMedical(doctor);DropEscort(doctor);doctor.BuildPickedUp=false;if(!doctor.Resident.Sick)GoHome(doctor,dt);return;}
            if(doctor.GuardPatient!=null){TickGuardPatient(doctor,dt);return;}
            if(doctor.Patient==null)
            {
                doctor.BuildPickedUp=false;
                if(!doctor.Wanted||!doctor.Enabled||ClinicLoad(doctor.Home)>=doctor.Home.Definition.treatmentSlots){GoHome(doctor,dt);return;}
                // Poll patients at 1 Hz, but advance an existing return walk every frame.
                // A doctor inside the clinic must not emerge merely to poll an empty queue.
                doctor.Retry-=dt;if(doctor.Retry>0){GoHome(doctor,dt);return;}doctor.Retry=1;
                if(doctor.InsideHome)
                {
                    var exit=route.Exit(doctor.Home.Anchor,doctor.Home.Footprint);
                    if(!exit.HasValue){doctor.RouteBlocked=true;return;}
                    doctor.Cell=exit.Value;
                }
                foreach(var r in grid.Economy.People)
                {
                    var a=Actor(r);if(!r.Sick||r==doctor.Resident||r.Clinic!=null||a==null||!a.Spawned||a.InsideHome||!grid.IsUnlocked(a.Cell))continue;
                    var path=route.FindCell(doctor.Cell,a.Cell);if(path==null||route.Find(a.Cell,doctor.Home.Anchor,doctor.Home.Footprint)==null)continue;
                    if(!LeaveHome(doctor))return;
                    doctor.Patient=r;r.Escort=doctor;r.Clinic=doctor.Home;doctor.Path=path;doctor.Step=0;doctor.Returning=false;doctor.HomeRetry=0;doctor.RouteBlocked=false;break;
                }
                if(doctor.Patient==null)
                {
                    doctor.GuardPatient=grid.Guards?.ReservePatient(doctor,route);
                    if(doctor.GuardPatient!=null)
                    {
                        if(!LeaveHome(doctor)){grid.Guards.CancelMedical(doctor);return;}
                        doctor.Path=null;doctor.Step=0;doctor.Returning=false;doctor.HomeRetry=0;doctor.RouteBlocked=false;TickGuardPatient(doctor,dt);
                    }
                    else GoHome(doctor,dt);
                    return;
                }
            }
            var patient=doctor.Patient;var actor=Actor(patient);
            if(patient.Dead||!patient.Sick||actor==null||!actor.Spawned){DropEscort(doctor);doctor.BuildPickedUp=false;return;}
            if(!doctor.BuildPickedUp)
            {
                if(!WalkExact(doctor,actor.Cell,dt)){if(doctor.Path==null)DropEscort(doctor);return;}
                Cancel(actor);if(actor.Role==WorkerRole.Healer){DropEscort(actor);actor.BuildPickedUp=false;}
                actor.InsideHome=false;actor.Visual.SetActive(true);doctor.BuildPickedUp=true;doctor.Path=null;doctor.Step=0;
            }
            bool arrived=WalkTo(doctor,doctor.Home.Anchor,doctor.Home.Footprint,dt,out bool blocked);
            actor.Cell=doctor.Cell;actor.Visual.transform.position=doctor.Visual.transform.position+Vector3.right*.22f*grid.cellSize;Marker(actor,true);
            if(blocked){DropEscort(doctor);doctor.BuildPickedUp=false;return;}
            if(arrived)
            {
                patient.InTreatment=true;patient.TreatmentSeconds=0;patient.Escort=null;actor.Visual.SetActive(false);Marker(actor,false);
                doctor.Patient=null;doctor.BuildPickedUp=false;doctor.Path=null;doctor.Step=0;doctor.Retry=0;LastEvent="Житель начал лечение";
            }
        }
        void TickGuardPatient(Worker doctor,float dt)
        {
            var s=doctor.GuardPatient;
            if(s==null)return;
            if(grid.RaidActive||!s.Body||s.Clinic!=doctor.Home){grid.Guards.CancelMedical(doctor);return;}
            if(!s.Escorted)
            {
                if(!WalkExact(doctor,s.Cell,dt)){if(doctor.Path==null)grid.Guards.CancelMedical(doctor);return;}
                s.Escorted=true;doctor.Path=null;doctor.Step=0;
            }
            bool arrived=WalkTo(doctor,doctor.Home.Anchor,doctor.Home.Footprint,dt,out bool blocked);
            s.Cell=doctor.Cell;s.Body.transform.position=doctor.Visual.transform.position+Vector3.right*.22f*grid.cellSize;
            if(blocked){grid.Guards.CancelMedical(doctor);return;}
            if(arrived){grid.Guards.Admit(s);doctor.GuardPatient=null;doctor.Path=null;doctor.Step=0;doctor.Retry=0;LastEvent="Раненый воин начал лечение";}
        }
    }
}

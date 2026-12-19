using UnityEngine;
using System.Collections.Generic;
namespace CityBuilder
{
    public sealed partial class WorkerService
    {
        internal void CollectScoutVision(List<Vector2Int> centers)
        {
            foreach(var w in workers)
                if(w.Role==WorkerRole.Scout&&w.Visual&&w.Visual.activeSelf&&!w.InsideHome&&w.Resident!=null&&!w.Resident.Dead)
                    centers.Add(w.Cell);
        }
        internal Worker BanditCivilian(Vector2Int cell,float range)
        {Worker best=null;float d=range*range;foreach(var w in workers)if(w.Resident!=null&&w.Visual&&w.Visual.activeSelf&&!w.InsideHome&&!w.Sheltered&&!w.Resident.Dead){float n=(w.Cell-cell).sqrMagnitude;if(n<=d){d=n;best=w;}}return best;}
        internal void BanditHit(Worker w,float damage){if(w==null||w.Resident==null||w.Resident.Dead)return;var r=w.Resident;r.BanditHealth-=damage;if(r.BanditHealth<=0)RemovePerson(r,"Житель убит разбойниками",true);}
        public bool ScoutReady(PlacedBuilding home)
        {
            var w=ForBuilding(home);
            return !grid.RaidActive&&!grid.IsPaused&&!grid.Economy.GameOver&&w!=null&&w.Role==WorkerRole.Scout&&w.Assigned&&w.Wanted&&w.Enabled&&w.Resident!=null&&!w.Resident.Sick&&!Suspended(w.Resident);
        }
        public bool SendScout(PlacedBuilding home,Vector2Int goal,out string message)
        {
            if(!ScoutReady(home)){message="Нужен здоровый назначенный разведчик. Разведка доступна в мирное время.";return false;}
            var w=ForBuilding(home);
            if(!grid.Inside(goal)||grid.IsUnlocked(goal)){message="Выберите клетку за пределами владений.";return false;}
            if(!Spawn(w)){message="Вход в палатку перекрыт.";return false;}
            var start=w.InsideHome&&!ValidHomeEntrance(w)?route.Exit(home.Anchor,home.Footprint):(Vector2Int?)w.Cell;
            if(!start.HasValue){message="Вход в палатку перекрыт.";return false;}
            // Camps are obstacles for scouts. Choose a nearby cell if the tap falls on one.
            if(!grid.Walkable(goal,true))
            {
                Vector2Int? nearest=null;int best=int.MaxValue;
                for(int x=-3;x<=3;x++)for(int y=-3;y<=3;y++)
                {var c=goal+new Vector2Int(x,y);int dist=x*x+y*y;if(dist<best&&grid.Walkable(c,true)&&!grid.IsUnlocked(c)){best=dist;nearest=c;}}
                if(!nearest.HasValue){message="Нет доступной клетки рядом.";return false;}goal=nearest.Value;
            }
            var path=route.FindCell(start.Value,goal,true,grid.Bandits?.ScoutSafety(start.Value));
            if(path==null){message="Нет маршрута. Проверьте проходы и ворота.";return false;}
            if(!LeaveHome(w)){message="Вход в палатку перекрыт.";return false;}
            w.Visual.transform.position=Position(w.Cell);w.Visual.SetActive(true);w.ScoutGoal=goal;w.Path=path;w.Step=0;w.Returning=false;w.RouteBlocked=false;w.HomeRetry=0;w.FailedRevision=-1;w.LastReveal=null;
            message=$"Разведчик отправлен: {goal.x}, {goal.y}.";return true;
        }
        public void RecallScout(PlacedBuilding home)
        {
            var w=ForBuilding(home);if(w==null||w.Role!=WorkerRole.Scout)return;
            w.ScoutGoal=null;w.Path=null;w.Step=0;w.Returning=false;w.HomeRetry=0;w.FailedRevision=-1;
            if(w.Visual&&!w.InsideHome)w.Visual.transform.position=Position(w.Cell);
        }
        string ScoutStatus(Worker w)
        {
            if(!w.Enabled||!w.Wanted)return "Возвращается / не назначен";
            if(w.ScoutGoal.HasValue)return w.RouteBlocked?"Маршрут заблокирован":$"Разведывает · цель {w.ScoutGoal.Value.x}, {w.ScoutGoal.Value.y}";
            return w.InsideHome?"Ожидает приказа":"Возвращается в палатку";
        }
        void TickScout(Worker w,float dt)
        {
            if(w.Home)dt*=w.Home.Definition.WorkSpeedAt(w.Home.Level);
            if(!w.Wanted||!w.Enabled||w.Resident.Sick)
            {
                if(w.ScoutGoal.HasValue)RecallScout(w.Home);
                // A sick scout returns to owned land; do not hide him from the healer.
                if(w.Resident.Sick){if(!grid.IsUnlocked(w.Cell)){w.InsideHome=false;w.Visual.SetActive(true);WalkTo(w,w.Home.Anchor,w.Home.Footprint,dt,out _);}return;}
                GoHome(w,dt);return;
            }
            if(!w.ScoutGoal.HasValue){if(w.Path!=null&&w.Step<w.Path.Count&&grid.Bandits!=null){var safe=grid.Bandits.ScoutSafety(w.Cell);if(safe!=null&&!safe(w.Cell,w.Path[w.Step])){w.Path=null;w.Step=0;w.FailedRevision=-1;}}if(!w.InsideHome&&!grid.IsUnlocked(w.Cell)&&w.LastReveal!=w.Cell){grid.RevealScout(w.Cell);w.LastReveal=w.Cell;}GoHome(w,dt);return;}
            if(w.InsideHome&&!LeaveHome(w))return;
            if(grid.Bandits!=null&&grid.Bandits.ThreatNear(w.Cell,WorldGrid.ScoutSight)){RecallScout(w.Home);return;}
            if(w.LastReveal!=w.Cell){grid.RevealScout(w.Cell);w.LastReveal=w.Cell;}
            if(WalkExact(w,w.ScoutGoal.Value,dt))
            {grid.RevealScout(w.Cell);RecallScout(w.Home);return;}
            if(w.LastReveal!=w.Cell){grid.RevealScout(w.Cell);w.LastReveal=w.Cell;}
        }
    }
}

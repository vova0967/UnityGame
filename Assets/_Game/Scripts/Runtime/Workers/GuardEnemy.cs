using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public sealed class GuardEnemy : MonoBehaviour
    {
        WorldGrid grid;RaidService raid;Vector2Int cell;List<Vector2Int> path;int step;float retry,attack,swing;Transform weapon;
        PlacedBuilding groupPathTarget;float groupRetry;
        internal int RaidGroup {get;private set;}
        internal GuardService.Soldier RaidFocus=>raid!=null?raid.GroupFocus(this):null;
        internal void AssignRaidGroup(int group,int wave){RaidGroup=group;MaxHealth*=RaidDoctrine.LateHealth(wave);Health=MaxHealth;AttackDamage*=RaidDoctrine.LateDamage(wave);}
        PlacedBuilding siegeTarget;float siegeScan,siegeMotion;Transform siegePart;
        PlacedBuilding banditTarget;bool banditRetreat;Renderer[] banditRenderers;
        internal bool IsCampPatrol {get;private set;}
        internal bool IsBandit {get;private set;}
        internal bool IsVisible=>!IsBandit||grid.IsExplored(CurrentCell)||grid.Bandits!=null&&grid.Bandits.RaidActive&&!IsCampPatrol;
        public EnemyKind Kind {get;private set;}=EnemyKind.Clubman;
        public float MaxHealth {get;private set;}=50;
        public float Health {get;private set;}=50;
        public float AttackDamage {get;private set;}=10;
        public bool IsAlive=>Health>0&&isActiveAndEnabled;
        internal Vector2Int CurrentCell=>raid==null&&grid?grid.Cell(transform.position):cell;
        internal Vector2Int? MoveReservation {get;private set;}
        public string DisplayName=>EnemyCombat.Get(Kind).Name;
        internal bool Occupies(Vector2Int p)=>CurrentCell==p||grid.Cell(transform.position)==p||MoveReservation==p;
        public void Initialize(WorldGrid world,float health=50){if(grid)grid.Guards?.UnregisterEnemy(this);grid=world;Health=MaxHealth=Mathf.Max(1,health);cell=grid.Cell(transform.position);grid.Guards?.RegisterEnemy(this);}
        internal void EnableRaid(RaidService service,Vector2Int start,EnemyKind kind,int wave)
        {raid=service;cell=start;Kind=kind;Health=MaxHealth=EnemyCombat.Health(kind,wave);AttackDamage=EnemyCombat.Damage(kind,wave);if(!SunvaleMotion.Attach(gameObject,"Enemy_"+kind,false,grid.DetailShadows)) CreateEquipment();
            else if(kind==EnemyKind.Ram)foreach(var t in GetComponentsInChildren<Transform>())if(t.name=="RamMask")siegePart=t;}
        internal void EnableBandit(RaidService service,Vector2Int start,EnemyKind kind,bool patrol,float health=-1)
        {EnableRaid(service,start,kind,1);IsBandit=true;IsCampPatrol=patrol;banditRenderers=GetComponentsInChildren<Renderer>();if(health>0)Health=Mathf.Min(MaxHealth,health);}
        internal void RefreshBanditVisibility(){if(!IsBandit)return;bool visible=IsVisible;foreach(var r in banditRenderers)if(r.enabled!=visible)r.enabled=visible;}
        internal void Despawn(){if(!this)return;grid.Guards.UnregisterEnemy(this);gameObject.SetActive(false);Destroy(gameObject);}
        internal void TickBandit(float dt,Vector2Int? goal,PlacedBuilding target,bool retreat,bool patrol)
        {
            if(!IsAlive||TriggerPit())return;if(banditTarget!=target||banditRetreat!=retreat){banditTarget=target;banditRetreat=retreat;path=null;retry=0;step=0;}attack-=dt;retry-=dt;swing=Mathf.Max(0,swing-dt);
            if(weapon)weapon.localRotation=Quaternion.Euler(0,0,swing>0?Mathf.Sin(swing/.24f*Mathf.PI)*65f:0);
            if(MoveReservation.HasValue){Walk(dt);return;}
            if(!retreat)
            {
                var soldier=grid.Guards.EnemyTarget(this);
                if(soldier!=null){Face(soldier.Body.transform.position);if(attack<=0){attack=EnemyCombat.Get(Kind).Interval;SunvaleMotion.Act(gameObject,EnemyCombat.Get(Kind).Ranged);if(EnemyCombat.Get(Kind).Ranged)raid.FireEnemy(this,soldier,null,default);else{swing=.24f;grid.Guards.DamageSoldier(soldier,AttackDamage,Kind);}}return;}
                var civilian=grid.Workers?.BanditCivilian(cell,EnemyCombat.Get(Kind).Range);
                if(civilian!=null&&WarriorCombat.LineClear(grid,cell,civilian.Cell)){Face(civilian.Visual.transform.position);if(attack<=0){attack=EnemyCombat.Get(Kind).Interval;SunvaleMotion.Act(gameObject,EnemyCombat.Get(Kind).Ranged);swing=.24f;grid.Workers.BanditHit(civilian,AttackDamage);}return;}
                if(!patrol&&target)
                {
                    if(EnemyCombat.BuildingTarget(grid,Kind,cell,target,out _)){Hit(target);return;}
                    PlacedBuilding obstacle=null;float best=float.PositiveInfinity;
                    foreach(var b in grid.PlacedBuildings)if(b&&b!=grid.TownHall&&!b.Definition.isRoad&&EnemyCombat.BuildingTarget(grid,Kind,cell,b,out _)){float d=(b.Anchor-cell).sqrMagnitude;if(d<best){best=d;obstacle=b;}}
                    if(obstacle){Hit(obstacle);return;}
                }
            }
            if(retry<=0&&(path==null||step>=path.Count||goal.HasValue&&path[path.Count-1]!=goal.Value))
            {retry=.8f+Random.value*.4f;path=target&&!retreat?raid.PathToHall(cell,target,this,true):goal.HasValue?grid.Bandits.Route(this,goal.Value,retreat):null;step=0;}
            if(path==null||step>=path.Count)return;var next=path[step];
            var barrier=raid.Barrier(cell,next);if(!retreat&&!patrol&&barrier){Hit(barrier);return;}
            if(!CanBanditStep(cell,next)||!grid.Guards.CanReserveStep(cell,next,null,this)){path=null;retry=.25f;return;}MoveReservation=next;Walk(dt);
        }
        bool CanBanditStep(Vector2Int from,Vector2Int to)=>grid.CanStep(from,to,true)&&!grid.IsGate(to);
        public void Damage(float amount){if(!IsAlive)return;Health=Mathf.Max(0,Health-Mathf.Max(0,amount));if(Health<=0){if(raid!=null)grid.Loot?.RecordDeath(Kind,grid.Cell(transform.position),IsBandit);MoveReservation=null;grid.Guards?.UnregisterEnemy(this);gameObject.SetActive(false);Destroy(gameObject);}}
        bool TriggerPit()
        {
            if(!IsAlive||!grid)return false;var b=grid.BuildingAt(grid.Cell(transform.position));
            if(!b||!b.TrapArmed)return false;
            grid.DamageBuilding(b,b.MaxHealth*.5f);Damage(Health);return true;
        }
        void Update(){if(raid==null)TriggerPit();}
        internal bool CanAttackSoldier(GuardService.Soldier s)
        {
            if(SiegeRules.IsSiege(Kind))return false;
            var p=EnemyCombat.Get(Kind);var other=grid.Cell(s.Body.transform.position);var own=grid.Cell(transform.position);
            if(WarriorCombat.HorizontalDistance(transform.position,s.Body.transform.position)>p.Range*grid.cellSize+.0001f)return false;
            if(s.Mounted)return p.Ranged&&WarriorCombat.LineClear(grid,own,other,s.Post);
            return p.Ranged?WarriorCombat.LineClear(grid,own,other):own==other||grid.CanStep(own,other)||(raid!=null&&raid.CanEnter(own,other))||IsBandit&&grid.CanStep(own,other,true);
        }
        void Face(Vector3 target){var d=target-transform.position;d.y=0;if(d.sqrMagnitude>.0001f)transform.rotation=Quaternion.LookRotation(d);}
        Vector3 Position(Vector2Int p)=>grid.Center(p,Vector2Int.one)+Vector3.up*grid.cellSize*EnemyCombat.Get(Kind).Size;
        void Walk(float dt)
        {
            if(!MoveReservation.HasValue)return;var next=MoveReservation.Value;
            if(!(IsBandit?CanBanditStep(cell,next):raid.CanEnter(cell,next))){MoveReservation=null;path=null;retry=0;transform.position=Position(cell);return;}
            var target=Position(next);Face(target);
            transform.position=Vector3.MoveTowards(transform.position,target,grid.unitSpeed*EnemyCombat.Get(Kind).Speed*RoadNetwork.Speed(grid,next)*grid.cellSize*dt);
            if(TriggerPit())return;
            if((target-transform.position).sqrMagnitude<.000001f){cell=next;MoveReservation=null;siegeScan=0;if(path!=null)step++;}
        }
        internal void TickRaid(float dt)
        {
            if(!IsAlive||raid==null||TriggerPit())return;var hall=grid.TownHall;if(!hall)return;
            attack-=dt;retry-=dt;groupRetry-=dt;swing=Mathf.Max(0,swing-dt);
            if(siegePart){siegeMotion=Mathf.Max(0,siegeMotion-dt);float t=Mathf.Sin(Mathf.Clamp01(siegeMotion/.5f)*Mathf.PI);if(Kind==EnemyKind.Ram)siegePart.localPosition=Vector3.forward*t*(siegePart.name=="RamMask"?-.19f:.35f);else siegePart.localRotation=Quaternion.Euler(-28+70*t,0,0);}
            if(weapon)weapon.localRotation=Quaternion.Euler(0,0,swing>0?Mathf.Sin(swing/.24f*Mathf.PI)*65f:0);
            if(MoveReservation.HasValue){Walk(dt);return;}
            // Threats in range take priority over siege targets; switch immediately after a kill.
            var soldier=SiegeRules.IsSiege(Kind)?null:grid.Guards.EnemyTarget(this);
            if(soldier!=null)
            {
                raid.ReportFocus(this,soldier);Face(soldier.Body.transform.position);
                if(attack<=0){attack=EnemyCombat.Get(Kind).Interval;SunvaleMotion.Act(gameObject,EnemyCombat.Get(Kind).Ranged);if(EnemyCombat.Get(Kind).Ranged)raid.FireEnemy(this,soldier,null,default);else{swing=.24f;grid.Guards.DamageSoldier(soldier,AttackDamage,Kind);}}
                return;
            }
            if(SiegeRules.IsSiege(Kind))
            {
                siegeScan-=dt;
                if(siegeScan<=0||siegeTarget&&!siegeTarget.gameObject.activeSelf){siegeScan=.35f; siegeTarget=raid.FindSiegeTarget(this,cell);}
                if(siegeTarget&&EnemyCombat.BuildingTarget(grid,Kind,cell,siegeTarget,out _)){raid.ReportBreach(this,siegeTarget);Hit(siegeTarget);return;}
            }
            var nearby=raid.AdjacentDefense(cell);if(nearby){raid.ReportBreach(this,nearby);Hit(nearby);return;}
            if(EnemyCombat.BuildingTarget(grid,Kind,cell,hall,out _)){Hit(hall);return;}
            var objective=groupRetry<=0?raid.GroupObjective(this):null;
            if(objective&&EnemyCombat.BuildingTarget(grid,Kind,cell,objective,out _)){raid.ReportBreach(this,objective);Hit(objective);return;}
            if(groupPathTarget!=objective){groupPathTarget=objective;path=null;step=0;retry=0;}
            if(path==null||step>=path.Count)
            {
                if(retry>0)return;retry=.75f;path=raid.PathToHall(cell,objective?objective:hall,this);step=0;
                if(objective&&(path==null||path.Count==0)){groupRetry=3;groupPathTarget=null;path=raid.PathToHall(cell,hall,this);}
                if(path==null||path.Count==0)return;
            }
            var next=path[step];var barrier=raid.Barrier(cell,next);if(barrier){raid.ReportBreach(this,barrier);Hit(barrier);return;}
            if(!raid.CanEnter(cell,next)||!grid.Guards.CanReserveStep(cell,next,null,this)){path=null;step=0;retry=Mathf.Max(retry,.25f);return;}
            MoveReservation=next;Walk(dt);
        }
        void Hit(PlacedBuilding b)
        {
            if(!EnemyCombat.BuildingTarget(grid,Kind,cell,b,out var target)){path=null;retry=.4f;return;}
            Face(grid.Center(target,Vector2Int.one));if(attack>0)return;attack=EnemyCombat.Get(Kind).Interval;SunvaleMotion.Act(gameObject,EnemyCombat.Get(Kind).Ranged);if(siegePart)siegeMotion=.5f;
            if(EnemyCombat.Get(Kind).Ranged)raid.FireEnemy(this,null,b,target);else{swing=.24f;grid.DamageBuilding(b,SiegeRules.BuildingDamage(AttackDamage,Kind,b.Definition.defenseKind));}
            if(!b||!b.gameObject.activeSelf){path=null;retry=0;siegeTarget=null;siegeScan=0;}
        }
        void Part(Transform root,string name,Vector3 position,Vector3 size,Color color,float angle=0)
        {
            var go=RuntimePrimitive.Create(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root,false);go.transform.localPosition=position;go.transform.localScale=size;go.transform.localRotation=Quaternion.Euler(0,0,angle);
            var r=go.GetComponent<Renderer>();r.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);r.SetPropertyBlock(block);
        }
        void CreateSiegeModel()
        {
            var r=GetComponent<Renderer>();if(r)r.enabled=false;
            var wood=new Color(.40f,.25f,.12f);var dark=new Color(.22f,.13f,.08f);var metal=new Color(.42f,.44f,.47f);
            Part(transform,"Chassis",new Vector3(0,-.55f,0),new Vector3(1.15f,.23f,1.65f),wood);
            foreach(float x in new[]{-.68f,.68f})foreach(float z in new[]{-.55f,.55f})
            {
                var wheel=RuntimePrimitive.Create(PrimitiveType.Cylinder);wheel.name="Wheel";wheel.transform.SetParent(transform,false);
                wheel.transform.localPosition=new Vector3(x,-.62f,z);wheel.transform.localScale=new Vector3(.65f,.11f,.65f);wheel.transform.localRotation=Quaternion.Euler(0,0,90);
                var rr=wheel.GetComponent<Renderer>();rr.sharedMaterial=grid.fallbackBuildingMaterial;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",dark);block.SetColor("_Color",dark);rr.SetPropertyBlock(block);
            }
            foreach(float x in new[]{-.45f,.45f})Part(transform,"Support",new Vector3(x,-.12f,0),new Vector3(.16f,.85f,.20f),wood);
            if(Kind==EnemyKind.Ram)
            {
                Part(transform,"Canopy",new Vector3(0,.39f,0),new Vector3(1.18f,.18f,1.65f),dark);
                var beam=new GameObject("RamBeam");beam.transform.SetParent(transform,false);siegePart=beam.transform;
                Part(beam.transform,"Beam",new Vector3(0,-.15f,.12f),new Vector3(.30f,.30f,1.8f),wood);
                Part(beam.transform,"IronHead",new Vector3(0,-.15f,1.03f),new Vector3(.35f,.35f,.22f),metal);
            }
            else
            {
                Part(transform,"Axle",new Vector3(0,.25f,0),new Vector3(1.14f,.16f,.16f),metal);
                var arm=new GameObject("ThrowingArm");arm.transform.SetParent(transform,false);siegePart=arm.transform;arm.transform.localPosition=new Vector3(0,.25f,0);arm.transform.localRotation=Quaternion.Euler(-28,0,0);
                Part(arm.transform,"Arm",new Vector3(0,0,-.18f),new Vector3(.15f,.15f,1.55f),wood);
                Part(arm.transform,"Spoon",new Vector3(0,0,-.92f),new Vector3(.44f,.14f,.42f),dark);
            }
        }
        void CreateEquipment()
        {
            if(SiegeRules.IsSiege(Kind)){CreateSiegeModel();return;}
            var handle=new GameObject("Weapon");weapon=handle.transform;weapon.SetParent(transform,false);weapon.localPosition=new Vector3(.65f,.1f,.35f);
            var wood=new Color(.49f,.28f,.13f);var metal=new Color(.66f,.70f,.74f);
            if(Kind==EnemyKind.Archer)
            {
                Part(weapon,"BowGrip",Vector3.zero,new Vector3(.12f,.58f,.14f),wood);
                Part(weapon,"BowUpper",new Vector3(.15f,.46f,0),new Vector3(.10f,.48f,.12f),wood,-34);
                Part(weapon,"BowLower",new Vector3(.15f,-.46f,0),new Vector3(.10f,.48f,.12f),wood,34);
                Part(weapon,"String",new Vector3(.28f,0,0),new Vector3(.025f,1.14f,.025f),Color.white);
            }
            else if(Kind==EnemyKind.Crossbowman)
            {
                Part(weapon,"CrossbowStock",new Vector3(0,0,.24f),new Vector3(.18f,.18f,.95f),wood);
                Part(weapon,"CrossbowLimb",new Vector3(0,.05f,.52f),new Vector3(1.05f,.10f,.16f),wood);
                Part(weapon,"CrossbowString",new Vector3(0,.06f,.38f),new Vector3(.98f,.025f,.025f),Color.white);
            }
            else if(Kind==EnemyKind.Spearman)
            {
                Part(weapon,"SpearShaft",new Vector3(0,.22f,0),new Vector3(.10f,1.45f,.10f),wood);
                Part(weapon,"SpearHead",new Vector3(0,1.05f,0),new Vector3(.20f,.34f,.09f),metal);
            }
            else if(Kind==EnemyKind.Clubman||Kind==EnemyKind.Brute)
            {
                Part(weapon,"ClubHandle",Vector3.zero,new Vector3(.17f,.65f,.17f),wood);
                Part(weapon,"ClubHead",new Vector3(0,.49f,0),new Vector3(.37f,.62f,.34f),wood);
                if(Kind==EnemyKind.Brute)Part(weapon,"IronBand",new Vector3(0,.50f,0),new Vector3(.40f,.15f,.37f),metal);
            }
            else
            {
                Part(weapon,"SwordHilt",Vector3.zero,new Vector3(.12f,.36f,.12f),wood);
                Part(weapon,"SwordGuard",new Vector3(0,.18f,0),new Vector3(.46f,.10f,.14f),metal);
                Part(weapon,"SwordBlade",new Vector3(0,.64f,0),new Vector3(.18f,.86f,.08f),metal);
                if(Kind==EnemyKind.Knight){Part(transform,"Shield",new Vector3(-.58f,0,.4f),new Vector3(.56f,.76f,.15f),metal);Part(transform,"Helmet",new Vector3(0,.70f,0),new Vector3(.74f,.43f,.74f),metal);}
            }
        }
        void OnEnable(){if(grid)grid.Guards?.RegisterEnemy(this);}
        void OnDisable(){MoveReservation=null;if(grid)grid.Guards?.UnregisterEnemy(this);}
    }
}

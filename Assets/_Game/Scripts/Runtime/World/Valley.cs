using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CityBuilder
{
    [Serializable] public sealed class ValeState
    {
        public int version=1, victory, reserve=3, wood=32, food=20, serial, waves;
        public float harvest, raid=105, truce, defence, muster;
        public bool war;
        public string active;
        public Vector2Int capital;
        public List<ValeLand> land=new List<ValeLand>();
        public List<ValeUnit> units=new List<ValeUnit>();
        public List<ValeClaim> claims=new List<ValeClaim>();
    }
    [Serializable] public sealed class ValeLand
    {
        public Vector2Int cell; public string id; public float build;
        [NonSerialized] public GameObject view, border;
    }
    [Serializable] public sealed class ValeUnit
    {
        public Vector2Int cell; public EnemyKind kind; public float hp=-1; public bool defender;
        [NonSerialized] public GuardEnemy actor;
    }
    [Serializable] public sealed class ValeClaim
    {
        public Vector2Int cell; public float held; public long group;
        [NonSerialized] public bool contested;
        [NonSerialized] public GameObject edge;
    }
    internal sealed class Valley
    {
        const int P=WorldGrid.PlotSize;
        internal const float Hold=240f;
        readonly WorldGrid grid;
        readonly BuildingCatalog catalog;
        internal readonly ValeState state;
        readonly Dictionary<Vector2Int,ValeLand> plots=new Dictionary<Vector2Int,ValeLand>();
        readonly HashSet<Vector2Int> present=new HashSet<Vector2Int>();
        readonly List<Vector2Int> frontier=new List<Vector2Int>();
        readonly Vector2Int[] axes={Vector2Int.left,Vector2Int.down,Vector2Int.right,Vector2Int.up};
        static readonly string[] plan={"house","farm","lumberjack","barracks","house","watchtower","well","farm"};
        int owned;
        internal bool Owns(Vector2Int p)=>plots.ContainsKey(TerritoryService.AlignedAnchor(p));
        internal Vector2Int Center=>state.capital+Vector2Int.one;
        internal int PlayerLand=>owned;
        internal const int Total=WorldGrid.Size*WorldGrid.Size/(P*P);
        internal bool Fighting=>state.war&&state.units.Count>0;
        internal Valley(WorldGrid world,BuildingCatalog defs,ValeState data)
        {
            grid=world;catalog=defs;
            for(int i=0;i<WorldGrid.Size;i+=P)for(int j=0;j<WorldGrid.Size;j+=P)if(grid.IsUnlocked(new Vector2Int(i,j)))owned++;
            if(data!=null&&data.version==1&&(data.land?.Count>0||data.victory>0)){
                state=data;grid.Relics.Activate(data.active);
                foreach(var tile in state.land)Show(tile);
                foreach(var u in state.units)Spawn(u);
                foreach(var c in state.claims)c.edge=Border(c.cell,true);
            }
            else {
                state=new ValeState();
                var wanted=new Vector2Int((grid.WorldSeed&1)==0?120:24,(grid.WorldSeed&2)==0?120:24);
                float best=float.MaxValue;
                for(int i=P;i<WorldGrid.Size-P;i+=P)for(int j=P;j<WorldGrid.Size-P;j+=P){
                    var a=new Vector2Int(i,j);float d=(a-wanted).sqrMagnitude;
                    if(d<best&&(a-Vector2Int.one*72).sqrMagnitude>=2500&&Free(a)){state.capital=a;best=d;}
                }
                if(best<float.MaxValue){Add(state.capital,"town_hall",0);Expand(true);Expand(true);}
            }
        }
        internal ValeState Save()
        {
            state.active=grid.Relics.Active;
            for(int i=state.units.Count-1;i>=0;i--){
                var u=state.units[i];if(!u.actor||!u.actor.IsAlive){state.units.RemoveAt(i);continue;}
                u.cell=u.actor.CurrentCell;u.hp=u.actor.Health;
            }
            return state;
        }
        internal void Bought(){owned++;}
        internal static bool Valid(ValeState d,HashSet<int> land)
        {
            if(d==null||d.version==0)return true;
            bool Inside(Vector2Int p)=>p.x>=0&&p.x<WorldGrid.Size&&p.y>=0&&p.y<WorldGrid.Size;
            bool Suitable(Vector2Int p)=>Inside(p)&&p.x%P==0&&p.y%P==0&&!land.Contains(p.x*WorldGrid.Size+p.y);
            bool Range(float v,float max)=>v>=0&&v<=max;
            if(d.version!=1||d.victory<0||d.victory>3||d.land==null||d.units==null||d.claims==null||d.land.Count>36||d.units.Count>20||d.claims.Count>Total||d.reserve<0||d.reserve>100||d.wood<0||d.food<0||!Range(d.truce,180)||!Range(d.raid,180))return false;
            var seen=new HashSet<Vector2Int>();
            foreach(var l in d.land)if(l==null||!Suitable(l.cell)||!seen.Add(l.cell)||!Range(l.build,24)||l.id!="town_hall"&&Array.IndexOf(plan,l.id)<0)return false;
            if(d.land.Count>0&&!d.land.Exists(l=>l.cell==d.capital&&l.id=="town_hall"))return false;
            if(!d.war&&d.units.Count>0)return false;
            foreach(var u in d.units)if(u==null||!Inside(u.cell)||!Range(u.hp,100000)||u.kind!=EnemyKind.Archer&&u.kind!=EnemyKind.Spearman&&u.kind!=EnemyKind.Swordsman)return false;
            seen.Clear();
            foreach(var c in d.claims)if(c==null||!Suitable(c.cell)||!seen.Add(c.cell)||!Range(c.held,Hold)||c.group<=0)return false;
            return true;
        }
        internal static int VictoryReason(int playerPlots,int found,int available,bool conquered)
            =>playerPlots>=Total?1:available>0&&found>=available?2:conquered?3:0;
        bool Free(Vector2Int a)
        {
            if(!grid.FootprintInside(a,TerritoryService.PlotFootprint)||grid.IsUnlocked(a)||Owns(a))return false;
            foreach(var c in state.claims)if(c.cell==a)return false;
            for(int i=0;i<P;i++)for(int j=0;j<P;j++){
                var n=grid.Nature?.At(a+new Vector2Int(i,j));
                if(n!=null&&(n.Reserved||n.Definition.kind!=NatureKind.Tree&&n.Definition.kind!=NatureKind.Bush&&n.Definition.kind!=NatureKind.Stone))return false;
            }
            return true;
        }
        void Add(Vector2Int a,string id,float seconds)
        {
            for(int i=0;i<P;i++)for(int j=0;j<P;j++){
                var n=grid.Nature?.At(a+new Vector2Int(i,j));if(n!=null)grid.Nature.Remove(n);
            }
            var land=new ValeLand{cell=a,id=id,build=seconds};state.land.Add(land);Show(land);
        }
        GameObject Border(Vector2Int a,bool blue)
        {
            var obj=new GameObject(blue?"Occupation":"Vale");obj.transform.SetParent(grid.transform,false);
            var line=obj.AddComponent<LineRenderer>();line.loop=true;line.positionCount=4;
            line.widthMultiplier=.055f*grid.cellSize;line.sharedMaterial=grid.fallbackBuildingMaterial;
            var tint=new MaterialPropertyBlock();var color=blue?new Color(.14f,.8f,1):new Color(.94f,.31f,.13f);
            tint.SetColor("_BaseColor",color);tint.SetColor("_Color",color);line.SetPropertyBlock(tint);
            var pos=grid.Center(a,TerritoryService.PlotFootprint)+Vector3.up*.075f*grid.cellSize;
            for(int i=0;i<4;i++)line.SetPosition(i,pos+new Vector3(i<2?-1:1,0,i==0||i==3?-1:1)*1.46f*grid.cellSize);
            return obj;
        }
        void Show(ValeLand l)
        {
            plots[l.cell]=l;grid.RevealDistrict(l.cell+Vector2Int.one);l.border=Border(l.cell,false);
            var def=grid.townHall;if(catalog)foreach(var d in catalog.Definitions)if(d&&d.id==l.id){def=d;break;}
            l.view=BuildingModelFactory.Create(def,grid.Center(l.cell,TerritoryService.PlotFootprint),grid.cellSize,grid.transform,grid.fallbackBuildingMaterial,false);
            if(l.view)l.view.transform.localScale=Vector3.one*(l.build>0?.2f:.81f);
        }
        bool Expand(bool initial)
        {
            frontier.Clear();
            foreach(var l in state.land)foreach(var dir in axes){
                var p=l.cell+dir*P;if(Free(p)&&!frontier.Contains(p))frontier.Add(p);
            }
            if(frontier.Count==0)return false;
            var pick=frontier[0];foreach(var p in frontier)if((p-state.capital).sqrMagnitude<(pick-state.capital).sqrMagnitude)pick=p;
            Add(pick,plan[state.serial++%plan.Length],initial?0:24);return true;
        }
        internal void Peace()
        {
            foreach(var u in state.units)if(u.actor)u.actor.Despawn();
            state.units.Clear();state.war=false;state.truce=180;state.raid=105;
            foreach(var c in state.claims)if(c.edge)Object.Destroy(c.edge);state.claims.Clear();
        }
        internal void Declare()
        {
            if(state.truce>0||!grid.StartupComplete||state.land.Count==0||state.war)return;
            state.war=true;state.raid=105;state.defence=0;state.muster=0;
        }
        bool Spawn(ValeUnit u)
        {
            if(!grid.Walkable(u.cell,true))return false;
            var body=RuntimePrimitive.Create(PrimitiveType.Capsule);
            body.name="Vale_"+u.kind;body.transform.SetParent(grid.transform,false);
            var size=EnemyCombat.Get(u.kind).Size*grid.cellSize;
            body.transform.localScale=Vector3.one*size;body.transform.position=grid.Center(u.cell,Vector2Int.one)+Vector3.up*size;
            body.GetComponent<Renderer>().sharedMaterial=grid.fallbackBuildingMaterial;
            u.actor=body.AddComponent<GuardEnemy>();u.actor.Initialize(grid);u.actor.EnableBandit(grid.Raids,u.cell,u.kind,false,u.hp);
            return true;
        }
        void Wave(int count,bool defend)
        {
            int before=state.units.Count;
            for(int r=2;r<=5&&count>0&&state.reserve>0&&state.units.Count<20;r++)
            for(int i=-r;i<=r&&count>0&&state.reserve>0&&state.units.Count<20;i++){
                var p=Center+new Vector2Int(i,Center.y>75?-r:r);
                if(!grid.Walkable(p,true)||!grid.Guards.CombatCellFree(p))continue;
                var u=new ValeUnit{cell=p,defender=defend,kind=(state.reserve%3==0?EnemyKind.Archer:state.reserve%2==0?EnemyKind.Spearman:EnemyKind.Swordsman)};
                if(Spawn(u)){state.units.Add(u);count--;state.reserve--;}
            }
            if(state.units.Count>before){TownShell.Toast(defend?"Из заставы вышло подкрепление":"Войско соседа идёт к ратуше");SunvaleAudio.Play("alarm");}
        }
        internal static float Progress(float seconds,float dt,bool occupied,bool contested)=>!occupied?0:contested?seconds:Mathf.Min(Hold,seconds+dt);
        void Occupation(float dt)
        {
            present.Clear();
            foreach(var s in grid.Guards.Soldiers){
                if(!GuardService.IsFieldActive(s)||!s.Body||s.Wounded||s.FormationGroup<=0)continue;
                var p=TerritoryService.AlignedAnchor(s.OrderCenter);
                if(grid.IsUnlocked(p)||p!=TerritoryService.AlignedAnchor(s.Cell)||p!=TerritoryService.AlignedAnchor(grid.Cell(s.Body.transform.position))||!state.war&&Owns(p))continue;
                if(!present.Add(p))continue;
                ValeClaim old=null;foreach(var claim in state.claims)if(claim.cell==p){old=claim;break;}
                if(old!=null){old.group=s.FormationGroup;continue;}
                state.claims.Add(new ValeClaim{cell=p,group=s.FormationGroup,edge=Border(p,true)});
            }
            for(int i=state.claims.Count-1;i>=0;i--){
                var c=state.claims[i];var p=c.cell;
                if(!present.Contains(p)||grid.IsUnlocked(p)){
                    Object.Destroy(c.edge);state.claims.RemoveAt(i);continue;
                }
                c.contested=false;
                foreach(var u in state.units)if(u.actor&&u.actor.IsAlive&&TerritoryService.AlignedAnchor(u.actor.CurrentCell)==p){c.contested=true;break;}
                c.held=Progress(c.held,dt,true,c.contested);
                if(c.held<Hold)continue;
                Object.Destroy(c.edge);state.claims.RemoveAt(i);
                if(plots.TryGetValue(p,out var l)){
                    Object.Destroy(l.view);Object.Destroy(l.border);state.land.Remove(l);plots.Remove(p);
                }
                grid.UnlockPlot(p);owned++;TownShell.Toast("Участок присоединён");SunvaleAudio.Play("rise");
                if(p==state.capital&&state.war&&l!=null){Win(VictoryReason(owned,0,0,true));return;}
            }
        }
        void Win(int reason)
        {
            state.victory=reason;Peace();
            if(reason==3){
                foreach(var l in state.land){Object.Destroy(l.view);Object.Destroy(l.border);}
                state.land.Clear();plots.Clear();
            }
            TownShell.Victory(reason);
        }
        internal void Tick(float dt)
        {
            if(state.victory!=0)return;
            int result=VictoryReason(owned,grid.Relics.Items.Count,grid.natureCatalog?grid.natureCatalog.relics.Length:0,false);
            if(result!=0&&!grid.RaidActive){Win(result);return;}
            if(!grid.StartupComplete||grid.RaidActive)return;
            state.truce=Mathf.Max(0,state.truce-dt);
            int farms=0,houses=0,wood=0,barracks=0;
            foreach(var l in state.land){
                if(l.build>0){l.build=Mathf.Max(0,l.build-dt);if(l.view)l.view.transform.localScale=Vector3.one*Mathf.Lerp(.81f,.2f,l.build/24);continue;}
                switch(l.id){case "farm":farms++;break;case "house":houses++;break;case "lumberjack":wood++;break;case "barracks":barracks++;break;}
            }
            if((state.harvest+=dt)>=30){
                state.harvest-=30;state.wood=Mathf.Min(180,state.wood+9+wood*3);state.food=Mathf.Min(120,state.food+4+farms*3);
                if(state.wood>=42&&state.food>=8&&plots.Count<36&&Expand(false)){state.wood-=42;state.food-=8;}
            }
            Occupation(dt);
            if(!state.war)return;
            state.raid-=dt;state.defence-=dt;state.muster-=dt;
            if(state.muster<=0&&state.reserve<3+houses*2&&state.food>=3){state.muster=Mathf.Max(10,24-3*barracks);state.reserve++;state.food-=3;}
            Vector2Int? threat=null;
            foreach(var c in state.claims)if(Owns(c.cell)|| (Center-c.cell).sqrMagnitude<225){threat=c.cell+Vector2Int.one;if(c.cell==state.capital)break;}
            if(threat.HasValue&&state.defence<=0){Wave(3,true);state.defence=50;}
            if(state.raid<=0){Wave(Mathf.Min(8,3+state.waves++),false);state.raid=180;}
            for(int i=state.units.Count-1;i>=0;i--){
                var u=state.units[i];var e=u.actor;
                if(!e||!e.IsAlive){state.units.RemoveAt(i);continue;}
                if(u.defender&&!threat.HasValue)u.defender=false;
                Vector2Int? goal=threat;
                if(u.defender&&threat.HasValue){
                    var target=threat.Value;
                    int dist=int.MaxValue;
                    for(int j=0;j<9;j++){
                        var p=target+new Vector2Int(j%3-1,j/3-1);int sq=(p-e.CurrentCell).sqrMagnitude;
                        if(sq>=dist||!grid.Walkable(p,true)||!grid.Guards.CombatCellFree(p,null,e))continue;
                        dist=sq;goal=p;
                    }
                }
                e.TickBandit(dt,u.defender?goal:null,u.defender?null:grid.TownHall,false,u.defender);
                e.RefreshBanditVisibility();if(grid.Economy.GameOver)return;
            }
        }
    }
}

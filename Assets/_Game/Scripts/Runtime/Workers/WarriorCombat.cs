using UnityEngine;
namespace CityBuilder
{
    public static class WarriorCombat
    {
        public static bool Ranged(WarriorKind kind)=>kind==WarriorKind.Archer||kind==WarriorKind.Crossbowman;
        public static float BaseDamage(WarriorKind kind)=>kind==WarriorKind.Crossbowman?16f:kind==WarriorKind.Knight?12f:8f;
        public static float Interval(WarriorKind kind)=>kind==WarriorKind.Crossbowman?2f:1f;
        public static float Range(WarriorKind kind)=>kind==WarriorKind.Archer?6f:kind==WarriorKind.Crossbowman?5f:1.45f;
        public static float EffectiveRange(WarriorKind kind,bool mounted)=>Range(kind)+(mounted&&Ranged(kind)?2f:0f);
        public static float HorizontalDistance(Vector3 a,Vector3 b){var d=a-b;d.y=0;return d.magnitude;}
        public static bool InRange(WarriorKind kind,float cells)=>cells<=Range(kind)+.0001f;
        static bool Clear(WorldGrid grid,Vector2Int p,bool elevated=false)
        {
            if(!grid.Inside(p))return false;
            var b=grid.BuildingAt(p);
            return !b||elevated&&b.IsComplete&&b.Definition.defenseKind==DefenseKind.Wall&&b.Level>=3||!WorldGrid.BlocksWalking(b.Definition)||(b.Definition.defenseKind==DefenseKind.Gate&&b.IsComplete&&!grid.RaidActive);
        }
        // Supercover traversal: exact corner crossings test both side cells.
        public static bool LineClear(WorldGrid grid,Vector2Int from,Vector2Int to,PlacedBuilding targetBuilding=null,bool elevated=false)
        {
            if(!grid.Inside(from)||!grid.Inside(to))return false;
            int nx=Mathf.Abs(to.x-from.x),ny=Mathf.Abs(to.y-from.y),sx=System.Math.Sign(to.x-from.x),sy=System.Math.Sign(to.y-from.y);
            int ix=0,iy=0;var p=from;
            while(ix<nx||iy<ny)
            {
                int decision=(1+2*ix)*ny-(1+2*iy)*nx;
                if(decision==0){if(!Clear(grid,p+new Vector2Int(sx,0),elevated)||!Clear(grid,p+new Vector2Int(0,sy),elevated))return false;p+=new Vector2Int(sx,sy);ix++;iy++;}
                else if(decision<0){p.x+=sx;ix++;}
                else{p.y+=sy;iy++;}
                if(!Clear(grid,p,elevated)&&!(p==to&&targetBuilding&&grid.BuildingAt(p)==targetBuilding))return false;
            }
            return true;
        }
        public static bool LegalAttack(WorldGrid grid,WarriorKind kind,Vector2Int from,Vector2Int to)
        {
            if(Ranged(kind))return LineClear(grid,from,to);
            return from==to||grid.CanStep(from,to)||(!grid.IsUnlocked(to)&&grid.Raids!=null&&grid.Raids.CanEnter(to,from));
        }
        public static bool CanAttackCell(WorldGrid grid,WarriorKind kind,Vector2Int from,Vector2Int to)=>InRange(kind,Vector2Int.Distance(from,to))&&LegalAttack(grid,kind,from,to);
    }
}

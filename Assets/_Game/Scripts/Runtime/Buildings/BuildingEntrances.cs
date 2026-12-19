using UnityEngine;
namespace CityBuilder
{
    public static class BuildingEntrances
    {
        public static Vector2Int Direction(PlacedBuilding b,bool back=false)
        {
            var v=Quaternion.Euler(0,90f*(b.QuarterTurns+b.Definition.entranceQuarterTurns),0)*Vector3.back;
            return new Vector2Int(Mathf.RoundToInt(v.x),Mathf.RoundToInt(v.z))*(back?-1:1);
        }
        public static Vector2Int Cell(PlacedBuilding b,bool back=false)
        {
            var localDirection=Quaternion.Euler(0,90f*b.Definition.entranceQuarterTurns,0)*(back?Vector3.forward:Vector3.back);
            var d=new Vector2Int(Mathf.RoundToInt(localDirection.x),Mathf.RoundToInt(localDirection.z));var s=b.Definition.footprint;
            var p=new Vector2Int(d.x<0?-1:d.x>0?s.x:(s.x-1)/2,d.y<0?-1:d.y>0?s.y:(s.y-1)/2);
            switch((b.QuarterTurns%4+4)%4)
            {
                case 1:p=new Vector2Int(p.y,s.x-1-p.x);break;
                case 2:p=new Vector2Int(s.x-1-p.x,s.y-1-p.y);break;
                case 3:p=new Vector2Int(s.y-1-p.y,p.x);break;
            }
            return b.Anchor+p;
        }
        // Open-air decorations, roads and fortifications are serviced from their perimeter,
        // not from a fixed doorway. Keep routing, entrance markers and road links consistent.
        public static bool RequiresEntrance(BuildingDefinition d)=>d&&d.category!=BuildingCategory.Decoration&&!d.isWolfPit&&!d.isRoad&&d.defenseKind==DefenseKind.None;
        public static RectInt Row(BuildingDefinition def,Vector2Int anchor,int turns,bool back=false)
        {
            var size=def.RotatedFootprint(turns);
            int q=((def.NormalizeRotation(turns)+def.entranceQuarterTurns+(back?2:0))%4+4)%4;
            var d=q==0?Vector2Int.down:q==1?Vector2Int.left:q==2?Vector2Int.up:Vector2Int.right;
            if(d.x!=0)return new RectInt(anchor+new Vector2Int(d.x<0?-1:size.x,0),new Vector2Int(1,size.y));
            return new RectInt(anchor+new Vector2Int(0,d.y<0?-1:size.y),new Vector2Int(size.x,1));
        }
        public static RectInt Row(PlacedBuilding b,bool back=false)=>Row(b.Definition,b.Anchor,b.QuarterTurns,back);
        public static bool HasEntrance(PlacedBuilding b,Vector2Int cell)=>b&&RequiresEntrance(b.Definition)&&(Row(b).Contains(cell)||b.Definition.rearEntrance&&Row(b,true).Contains(cell));
        public static void RefreshMarker(PlacedBuilding b,WorldGrid grid)
        {
            if(!b||!b.IsComplete||!RequiresEntrance(b.Definition))return;
            var old=b.transform.Find("Entrance_Markers");if(old){old.gameObject.SetActive(false);Object.Destroy(old.gameObject);}
            // The entrance is logical. No permanent mesh or collider on a walkable cell.
        }
    }
}

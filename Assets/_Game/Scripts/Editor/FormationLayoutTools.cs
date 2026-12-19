using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class FormationLayoutTools
    {
        [MenuItem("Tools/City Builder/Army/Test field formations")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var center=new Vector2Int(75,75);
            var kinds=new[]{WarriorKind.Archer,WarriorKind.Knight,WarriorKind.Spearman,WarriorKind.Crossbowman,WarriorKind.Swordsman};
            foreach(var mode in new[]{FieldFormation.Line,FieldFormation.Column,FieldFormation.Guard})foreach(var forward in new[]{Vector2Int.up,Vector2Int.right,Vector2Int.down,Vector2Int.left})
            {
                var ideal=FormationLayout.Ideal(kinds,mode,center,forward);
                int Depth(Vector2Int p)=>p.x*forward.x+p.y*forward.y;
                Check(new HashSet<Vector2Int>(ideal).Count==kinds.Length,"unique ideal slots");
                Check(Depth(ideal[0])<Depth(ideal[1])&&Depth(ideal[3])<Depth(ideal[4]),"ranged behind melee");
                if(mode==FieldFormation.Guard)Check(Depth(ideal[1])>Depth(ideal[4])&&Depth(ideal[2])>Depth(ideal[4]),"shield and spear rank before swords");
                var candidates=new List<Vector2Int>(ideal);candidates.RemoveAt(0);candidates.Add(center-forward*5);
                Check(FormationLayout.Assign(ideal,candidates,forward,mode,out var assigned),"blocked slot fallback");
                Check(new HashSet<Vector2Int>(assigned).Count==kinds.Length&&assigned[1]==ideal[1],"exact slots preserved");
                candidates.RemoveAt(0);Check(!FormationLayout.Assign(ideal,candidates,forward,mode,out _),"insufficient positions rejected");
            }
            var free=FormationLayout.Ideal(kinds,FieldFormation.Free,center,Vector2Int.up);
            Check(free[0]==center&&free[4]==center,"legacy free layout");
            Check(FormationLayout.Forward(center,center+Vector2Int.left)==Vector2Int.left,"orientation");
            Debug.Log($"Field formations: {pass} passed, {fail} failed.");
        }
    }
}

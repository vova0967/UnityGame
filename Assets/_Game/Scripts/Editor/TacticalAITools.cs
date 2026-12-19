using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class TacticalAITools
    {
        [MenuItem("Tools/City Builder/Army/Test tactical AI")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string name){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+name);}}
            float Score(CombatClass a,CombatClass b,float hp=100,float d=2,bool ready=true,bool protect=false,bool focus=false,bool blocked=false,bool armored=false)
                =>TacticalAI.TargetScore(a,b,armored,hp,100,d,ready,protect,focus,blocked);
            Check(Score(CombatClass.Spearman,CombatClass.Knight)>Score(CombatClass.Spearman,CombatClass.Swordsman),"spear chooses knight");
            Check(Score(CombatClass.Crossbowman,CombatClass.Knight)>Score(CombatClass.Crossbowman,CombatClass.Archer),"crossbow chooses armored target");
            Check(Score(CombatClass.Knight,CombatClass.Archer)>Score(CombatClass.Knight,CombatClass.Knight),"knight chooses archer");
            Check(Score(CombatClass.Swordsman,CombatClass.Swordsman,protect:true)>Score(CombatClass.Swordsman,CombatClass.Swordsman),"protect ranged ally");
            Check(Score(CombatClass.Archer,CombatClass.Clubman,hp:10)>Score(CombatClass.Archer,CombatClass.Clubman),"finish wounded target");
            Check(Score(CombatClass.Knight,CombatClass.Spearman,ready:true)>Score(CombatClass.Knight,CombatClass.Archer,ready:false,protect:true),"legal shot over chase");
            Check(Score(CombatClass.Archer,CombatClass.Clubman,ready:false,blocked:true)<Score(CombatClass.Archer,CombatClass.Clubman,ready:false),"unreachable penalty");
            Check(Score(CombatClass.Archer,CombatClass.Clubman,focus:true)>Score(CombatClass.Archer,CombatClass.Clubman),"stable focus");
            Check(Score(CombatClass.Knight,CombatClass.Knight,armored:true)<Score(CombatClass.Knight,CombatClass.Knight),"armor reduces priority");
            foreach(float hp in new[]{0f,1f,24.9f,25f,25.1f,50f,100f})Check(TacticalAI.Critical(hp,100)==(hp<=25),"retreat threshold "+hp);
            Check(TacticalAI.Critical(31.25f,125),"armored retreat threshold");
            Check(!TacticalAI.Critical(0,0),"invalid max HP");
            foreach(int radius in new[]{3,9})for(int x=-12;x<=12;x++)for(int y=-12;y<=12;y++)
            {
                var from=new Vector2Int(x,y);
                foreach(var dir in GridRoute.Directions)
                {
                    var to=from+dir;bool allowed=TacticalAI.WithinLeash(Vector2Int.zero,from,to,radius);
                    Check(allowed==(to.sqrMagnitude<=radius*radius||from.sqrMagnitude>radius*radius&&to.sqrMagnitude<from.sqrMagnitude),"defense leash");
                }
            }
            Debug.Log($"Tactical AI: {pass} passed, {fail} failed.");
        }
    }
}

using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SiegeStageTools
    {
        [MenuItem("Tools/City Builder/Army/Test siege warfare")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            bool Near(float a,float b)=>Mathf.Abs(a-b)<.001f;
            Check(EnemyCombat.KindCount==9&&EnemyCombat.InfantryKindCount==7&&(int)EnemyKind.Brute==6,"stable old IDs");
            for(int wave=1;wave<=24;wave++)for(int total=1;total<=80;total++)
            {
                int r=0,c=0;for(int slot=0;slot<total;slot++)if(SiegeRules.TrySlot(wave,total,slot,out var k)){if(k==EnemyKind.Ram)r++;else if(k==EnemyKind.Catapult)c++;}
                Check(r==SiegeRules.RamCount(wave,total)&&c==SiegeRules.CatapultCount(wave,total)&&r+c<=total/3&&(wave>=4||r==0)&&(wave>=6||c==0),"quota "+wave+"/"+total);
            }
            Check(Near(SiegeRules.BuildingDamage(32,EnemyKind.Ram,DefenseKind.Gate),80),"ram vs gate");
            Check(Near(SiegeRules.BuildingDamage(32,EnemyKind.Ram,DefenseKind.None),25.6f),"ram vs ordinary building");
            Check(Near(SiegeRules.BuildingDamage(40,EnemyKind.Catapult,DefenseKind.Wall),60),"catapult primary");
            Check(Near(SiegeRules.BuildingDamage(40*SiegeRules.SplashFraction,EnemyKind.Catapult,DefenseKind.Wall),21),"catapult splash");
            Check(Near(SiegeRules.BuildingDamage(10,EnemyKind.Clubman,DefenseKind.Wall),10),"legacy damage");
            Check(Near(CombatRules.TowerDamage(100,CombatDamageType.Bolt,EnemyKind.Ram),115),"ballista vs ram");
            Check(EnemyCombat.Get(EnemyKind.Catapult).Ranged&&!EnemyCombat.Get(EnemyKind.Ram).Ranged,"range");
            Debug.Log($"Siege warfare: {pass} passed, {fail} failed.");
        }
    }
}

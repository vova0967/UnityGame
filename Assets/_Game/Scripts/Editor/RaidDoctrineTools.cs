using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class RaidDoctrineTools
    {
        [MenuItem("Tools/City Builder/Army/Test raid doctrines")]
        public static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            for(int wave=1;wave<=80;wave++)
            {
                var type=RaidDoctrine.TypeFor(wave);int sum=0;
                for(int k=0;k<EnemyCombat.InfantryKindCount;k++)sum+=RaidDoctrine.Weight((EnemyKind)k,wave,type);
                for(int ticket=0;ticket<sum;ticket++)
                {
                    var kind=RaidDoctrine.Choose(wave,type,n=>ticket);
                    Check(EnemyCombat.Get(kind).FirstWave<=wave&&!SiegeRules.IsSiege(kind),"eligible infantry "+wave);
                }
                for(int total=1;total<=80;total++)
                {
                    int siege=0;for(int slot=0;slot<total;slot++){var k=RaidDoctrine.ChooseSlot(wave,type,total,slot,n=>n-1);if(SiegeRules.IsSiege(k))siege++;Check(EnemyCombat.Get(k).FirstWave<=wave,"slot unlock");}
                    Check(siege==SiegeRules.RamCount(wave,total)+SiegeRules.CatapultCount(wave,total),"siege quota");
                    var first=RaidDoctrine.ChooseSlot(wave,type,total,0,n=>n-1);
                    if(type==RaidType.Ranged)Check(EnemyCombat.Get(first).Ranged,"signature ranged");
                    if(type==RaidType.Heavy)Check(first==EnemyKind.Knight||first==EnemyKind.Brute,"signature heavy");
                }
                for(int sides=0;sides<=4;sides++)Check(RaidDoctrine.SideCount(type,sides)<=sides,"available fronts");
                Check(RaidDoctrine.LateHealth(wave)>=1&&RaidDoctrine.LateHealth(wave)<=1.5f&&RaidDoctrine.LateDamage(wave)>=1&&RaidDoctrine.LateDamage(wave)<=1.25f,"bounded scaling");
            }
            Check(RaidDoctrine.Weight(EnemyKind.Archer,8,RaidType.Ranged)>RaidDoctrine.Weight(EnemyKind.Archer,8,RaidType.Assault),"ranged weights");
            Check(RaidDoctrine.Weight(EnemyKind.Knight,8,RaidType.Heavy)>RaidDoctrine.Weight(EnemyKind.Knight,8,RaidType.Assault),"heavy weights");
            Check(RaidDoctrine.SideCount(RaidType.Encirclement,4)==3,"encirclement fronts");
            Debug.Log($"Raid doctrines: {pass} passed, {fail} failed.");
        }
    }
}

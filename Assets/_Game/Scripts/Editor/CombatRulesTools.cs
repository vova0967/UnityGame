using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class CombatRulesTools
    {
        [MenuItem("Tools/City Builder/Army/Test combat classes and armor")]
        public static void Run()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            void Near(float actual,float expected,string label)=>Check(Mathf.Abs(actual-expected)<.001f,label+" actual="+actual+" expected="+expected);
            var warriors=(WarriorKind[])Enum.GetValues(typeof(WarriorKind));
            var enemies=(EnemyKind[])Enum.GetValues(typeof(EnemyKind));
            var types=(CombatDamageType[])Enum.GetValues(typeof(CombatDamageType));
            int[] armor={10,0,5,25,5,0,15,20,10};
            int[] pen={0,20,0,60,30};
            foreach(CombatClass cls in Enum.GetValues(typeof(CombatClass)))
            {
                Check(CombatRules.Armor(cls)==armor[(int)cls],"base armor "+cls);
                Check(CombatRules.Armor(cls,true)==armor[(int)cls]+10,"equipped armor "+cls);
            }
            foreach(var type in types)
            {
                Check(CombatRules.Penetration(type)==pen[(int)type],"penetration "+type);
                foreach(int value in new[]{0,5,10,15,20,25,35,60})
                    Near(CombatRules.Resolve(100,type,value),100-value*(1-pen[(int)type]/100f),"armor math "+type+" "+value);
            }
            Near(CombatRules.AgainstEnemy(8,WarriorKind.Spearman,EnemyKind.Knight),9.6f,"spear vs knight");
            Near(CombatRules.AgainstEnemy(8,WarriorKind.Swordsman,EnemyKind.Spearman),9.5f,"sword vs spear");
            Near(CombatRules.AgainstEnemy(8,WarriorKind.Archer,EnemyKind.Clubman),9.6f,"archer vs clubman");
            Near(CombatRules.AgainstEnemy(8,WarriorKind.Archer,EnemyKind.Spearman),9.12f,"archer vs spear");
            Near(CombatRules.AgainstEnemy(12,WarriorKind.Knight,EnemyKind.Archer),15f,"knight vs archer");
            Near(CombatRules.AgainstEnemy(16,WarriorKind.Crossbowman,EnemyKind.Knight),14.4f,"bolt vs knight");
            Near(CombatRules.AgainstWarrior(14,EnemyKind.Spearman,WarriorKind.Knight,true),15.12f,"enemy spear vs equipped knight");
            Near(CombatRules.AgainstWarrior(17,EnemyKind.Crossbowman,WarriorKind.Knight,true),14.62f,"enemy bolt vs equipped knight");
            Near(CombatRules.TowerDamage(120,CombatDamageType.Bolt,EnemyKind.Knight),108,"ballista armor");
            Near(CombatRules.TowerDamage(45,CombatDamageType.Blunt,EnemyKind.Knight),37.125f,"catapult armor");
            Near(CombatRules.Resolve(0,CombatDamageType.Arrow,25),0,"zero damage");
            Near(CombatRules.Resolve(-1,CombatDamageType.Arrow,25),0,"negative damage");
            Near(CombatRules.Resolve(float.NaN,CombatDamageType.Arrow,25),0,"invalid damage");
            foreach(var w in warriors)foreach(var e in enemies)
            {
                float outgoing=CombatRules.AgainstEnemy(WarriorCombat.BaseDamage(w),w,e);
                float raw=EnemyCombat.Damage(e,1);
                float incoming=CombatRules.AgainstWarrior(raw,e,w,false),equipped=CombatRules.AgainstWarrior(raw,e,w,true);
                Check(outgoing>0&&outgoing<=WarriorCombat.BaseDamage(w)*1.5f+.001f,"outgoing "+w+"/"+e);
                Check(incoming>0&&incoming<=raw*1.5f+.001f&&equipped>0&&equipped<incoming,"incoming and armor "+w+"/"+e);
            }
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var roster=new BarracksRoster(5);var stock=new ResourceStock();
            typeof(BarracksRoster).GetMethod("Recruit",flags).Invoke(roster,new object[]{WarriorKind.Knight,2});
            var unit=roster.Units[0];stock.Credit(ResourceStock.Weapons,1);stock.Credit(ResourceStock.Armor,1);
            Check(unit.ArmorPercent==25&&unit.MaxHealth==100,"legacy baseline preserved");
            Check(roster.Equip(unit,stock,false)&&roster.Equip(unit,stock,true),"equip");
            Check(unit.ArmorPercent==35&&unit.MaxHealth==125,"armor and HP bonuses");
            Near(unit.Damage,14.4f,"weapon retained");
            Check(roster.Merge(unit,roster.Units[1],stock,roll:maximum=>0)&&unit.ArmorPercent==35,"merge equipment and armor");
            var save=new SaveBuilding();typeof(BarracksRoster).GetMethod("Capture",flags).Invoke(roster,new object[]{save});
            var loaded=new BarracksRoster(5);typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(loaded,new object[]{save});
            Check(loaded.Count==1&&loaded.Units[0].ArmorPercent==35&&loaded.Units[0].HasWeapon&&loaded.Units[0].Level==2,"save roundtrip");
            Debug.Log($"Combat classes and armor: {pass} passed, {fail} failed.");
        }
    }
}

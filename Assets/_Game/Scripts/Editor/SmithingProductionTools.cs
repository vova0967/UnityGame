using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class SmithingProductionTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test smithing and equipment L1-L5")]
        public static void Run()
        {
            int pass=0,fail=0;void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            var catalog=AssetDatabase.LoadAssetAtPath<BuildingCatalog>("Assets/_Game/Data/Buildings/BuildingCatalog.asset");
            if(!catalog){Debug.LogError("Missing catalog");return;}
            foreach(var role in new[]{WorkerRole.Blacksmith,WorkerRole.Weaponsmith,WorkerRole.Armorsmith})
            {
                BuildingDefinition d=null;foreach(var entry in catalog.Definitions)if(entry&&entry.workerRole==role)d=entry;
                Check(BuildingCatalog.IsValid(d)&&d.MaxLevel==5&&d.workerSlots==2,"definition "+role);
                if(!d)continue;
                for(int level=1;level<=5;level++)
                {
                    var stock=new ResourceStock();int count=level*2;
                    foreach(var pair in SmithingProduction.Recipe(role))stock.Credit(pair.Key,pair.Value*count);
                    Check(SmithingProduction.ProduceForStaff(stock,d,level,0)==0,"idle "+role);
                    Check(SmithingProduction.ProduceForStaff(stock,d,level,2)==count&&stock.Get(SmithingProduction.Output(role))==count,"production "+role+" L"+level);
                    Check(SmithingProduction.ProduceForStaff(stock,d,level,2)==0,"no duplicate output");
                    if(level>1)Check(d.UpgradeFor(level).Costs().ContainsKey(ResourceStock.Tools),"tool upgrade cost");
                }
                var shortStock=new ResourceStock();string first=null;int amount=0;
                foreach(var pair in SmithingProduction.Recipe(role)){first=pair.Key;amount=pair.Value;break;}
                shortStock.Credit(first,amount);
                Check(SmithingProduction.ProduceForStaff(shortStock,d,1,1)==0&&shortStock.Get(first)==amount,"missing second ingredient is atomic");
                var full=new ResourceStock();int capacity=0;foreach(var pair in SmithingProduction.Recipe(role)){full.Credit(pair.Key,pair.Value);capacity+=pair.Value;}
                typeof(ResourceStock).GetProperty(nameof(ResourceStock.Capacity)).SetValue(full,capacity);
                Check(SmithingProduction.ProduceForStaff(full,d,1,1)==1&&full.Get(SmithingProduction.Output(role))==1,"recipe releases warehouse space");
            }
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var army=new BarracksRoster(5);var stockGear=new ResourceStock();
            typeof(BarracksRoster).GetMethod("Recruit",flags).Invoke(army,new object[]{WarriorKind.Archer,2});
            var a=army.Units[0];var b=army.Units[1];stockGear.Credit(ResourceStock.Weapons,2);stockGear.Credit(ResourceStock.Armor,1);
            Check(army.Equip(a,stockGear,false)&&!army.Equip(a,stockGear,false)&&Mathf.Approximately(a.Damage,9.6f),"weapon consumes one item and affects damage");
            Check(army.Equip(b,stockGear,false)&&army.Equip(b,stockGear,true)&&Mathf.Approximately(b.MaxHealth,125),"armor increases maximum HP");
            Check(army.Merge(a,b,stockGear,roll:maximum=>0)&&a.HasWeapon&&a.HasArmor&&a.Level==2&&stockGear.Get(ResourceStock.Weapons)==1&&Mathf.Approximately(a.MaxHealth,156.25f),"merge retains equipment and refunds duplicate");
            var save=new SaveBuilding();typeof(BarracksRoster).GetMethod("Capture",flags).Invoke(army,new object[]{save});
            var restored=new BarracksRoster(5);typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(restored,new object[]{save});
            Check(restored.Count==1&&restored.Units[0].HasWeapon&&restored.Units[0].HasArmor&&Mathf.Approximately(restored.Units[0].Damage,12),"equipment save roundtrip");
            var legacy=new SaveBuilding();legacy.roster.Add(new SaveWarrior{kind=(int)WarriorKind.Archer,level=1,health=65});
            typeof(BarracksRoster).GetMethod("Restore",flags).Invoke(restored,new object[]{legacy});
            Check(!restored.Units[0].HasWeapon&&!restored.Units[0].HasArmor&&Mathf.Approximately(restored.Units[0].Health,65),"legacy save defaults");
            var offers=MerchantService.GenerateOffers(123,1);Check(offers.Count==ResourceStock.MaterialIds.Length&&offers.Exists(x=>x.Resource==ResourceStock.Tools)&&offers.Exists(x=>x.Resource==ResourceStock.Weapons)&&offers.Exists(x=>x.Resource==ResourceStock.Armor),"new trade resources");
            Debug.Log($"Smithing and equipment: {pass} passed, {fail} failed.");
        }
    }
}

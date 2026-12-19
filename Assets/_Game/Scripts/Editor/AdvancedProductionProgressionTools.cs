using UnityEngine;
using UnityEditor;
using System.Reflection;
namespace CityBuilder.EditorTools
{
    public static class AdvancedProductionProgressionTools
    {
        [MenuItem("Tools/City Builder/Buildings/Test advanced production L1-L5")]
        static void Test()
        {
            int pass=0,fail=0;
            void Check(bool ok,string label){if(ok)pass++;else{fail++;Debug.LogError("FAIL: "+label);}}
            BuildingDefinition Load(string name)=>AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Game/Data/Buildings/BD_"+name+".asset");
            foreach(var name in new[]{"GriffinMine","GriffinPress","IronMine","IronSmelter","SheepFarm","Spinnery","Weavery"})
            {
                var d=Load(name);
                Check(d&&BuildingCatalog.IsValid(d)&&d.MaxLevel==5,name+" definition");
                if(!d||d.MaxLevel!=5)return;
                for(int l=2;l<=5;l++)Check(d.UpgradeFor(l).requiredTownHallLevel==l&&d.UpgradeFor(l).model,name+" level "+l);
            }
            var gm=Load("GriffinMine");var gp=Load("GriffinPress");var im=Load("IronMine");var sm=Load("IronSmelter");
            var sheep=Load("SheepFarm");var spin=Load("Spinnery");var weave=Load("Weavery");
            for(int l=1;l<=5;l++)
            {
                int level=l;var stock=new ResourceStock();
                var mine=new GriffinProduction(gm,()=>level);mine.Tick(stock,2,60);
                Check(stock.Get(ResourceStock.GriffinPowder)==2*(10+5*(l-1)),"powder output L"+l);
                var press=new GriffinProduction(gp,()=>level);stock.Credit(ResourceStock.GriffinPowder,1000);
                for(int i=0;i<30&&press.MissingPowder>0;i++)press.DeliverPowder(press.PickupPowder(stock));
                float duration=gp.griffinPressSeconds/gp.WorkSpeedAt(l);
                Check(press.Capacity==l+2&&press.BufferedPowder==100&&!press.WorkPress(duration-.1f)&&press.WorkPress(.2f)&&press.Ready==1,"press recipe L"+l);
                var iron=new IronProduction(true,im,()=>level);iron.SetReserve(23);
                float time=IronProduction.MineSeconds/im.WorkSpeedAt(l);
                iron.Dig(time-.1f);Check(iron.Buffer==0,"no early ore L"+l);iron.Dig(.2f);
                Check(iron.Buffer==20&&iron.Reserve==3&&iron.BufferCapacity==40+10*(l-1)&&iron.TakeOre()==im.WorkerCarryLimitAt(l),"iron haul L"+l);
                var furnace=new IronProduction(false,sm,()=>level);furnace.AcceptOre(10);
                float melt=IronProduction.SmeltSeconds/sm.WorkSpeedAt(l);
                Check(!furnace.Smelt(melt-.1f)&&furnace.Smelt(.2f)&&furnace.Buffer==0,"smelt L"+l);
                var textile=new ResourceStock();
                Check(TextileProduction.ProduceForStaff(textile,sheep,l,2)==2&&textile.Get(ResourceStock.Meat)==2*(l+2)&&textile.AvailableFood==2*(l+2)&&textile.Get(ResourceStock.Wool)==2*(l+1),"sheep L"+l);
                var materials=new ResourceStock();materials.Credit(ResourceStock.Wool,10*l+9);
                Check(TextileProduction.ProduceForStaff(materials,spin,l,1)==l&&materials.Get(ResourceStock.Wool)==9&&materials.Get(ResourceStock.Fabric)==l,"spin L"+l);
                materials.Credit(ResourceStock.Fabric,5*l-l+4);
                Check(TextileProduction.ProduceForStaff(materials,weave,l,1)==l&&materials.Get(ResourceStock.Fabric)==4&&materials.Get(ResourceStock.Clothing)==l,"weave L"+l);
                Check(TextileProduction.ProduceForStaff(materials,weave,l,2)==0,"no free clothes L"+l);
            }
            // Runtime level callback and normalized progress: no reset or instant double output on upgrade.
            int current=1;var changing=new IronProduction(true,im,()=>current);changing.SetReserve(100);changing.Dig(30);current=5;
            changing.Dig(14);Check(changing.Buffer==0,"upgrade keeps existing work");changing.Dig(1);Check(changing.Buffer==20,"upgrade applies new speed");
            changing.Dig(30);changing.Dig(30);Check(changing.Buffer==60,"expanded ore buffer");
            var state=new SaveBuilding();const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(IronProduction).GetMethod("Capture",flags).Invoke(changing,new object[]{state});
            var restored=new IronProduction(true,im,()=>current);typeof(IronProduction).GetMethod("Restore",flags).Invoke(restored,new object[]{state});
            Check(restored.Buffer==60&&restored.Reserve==40,"expanded ore buffer save round-trip");
            Debug.Log($"Advanced production: {pass} passed, {fail} failed.");
        }
    }
}

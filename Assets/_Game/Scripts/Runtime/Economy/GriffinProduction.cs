using UnityEngine;
namespace CityBuilder
{
    // Per-building state: moving a building preserves its progress and finished output.
    public sealed class GriffinProduction
    {
        readonly BuildingDefinition definition;
        readonly System.Func<int> getLevel;
        int Level=>getLevel?.Invoke()??definition.BaseLevel;
        float Speed=>definition.WorkSpeedAt(Level);
        public int CarryCapacity=>definition.WorkerCarryLimitAt(Level);
        double mineWork;
        public int Ready {get;private set;}
        public int BufferedPowder {get;private set;}
        public const int CarryLimit=5;
        public int MissingPowder=>Capacity>0&&Ready<Capacity?Mathf.Max(0,PowderCost-BufferedPowder):0;
        public float PressProgress {get;private set;}
        public int Capacity=>Mathf.Max(0,definition.GriffinCapacityAt(Level));
        public int PowderCost=>Mathf.Max(1,definition.powderPerGriffin);
        public float Duration=>Mathf.Max(.1f,definition.griffinPressSeconds);
        public GriffinProduction(BuildingDefinition definition,System.Func<int> getLevel=null){this.definition=definition;this.getLevel=getLevel;}
        public void Tick(ResourceStock stock,int staff,float dt)
        {
            if(stock==null||dt<=0)return;
            if(definition.powderPerWorkerCycle>0&&staff>0)
            {
                // No unlimited backlog when the common warehouse is full.
                mineWork+=dt*staff*definition.PowderPerWorkerAt(Level)/SettlementEconomy.CycleSeconds;
                int amount=(int)System.Math.Min(stock.Free,System.Math.Floor(mineWork+1e-6));
                if(amount>0&&stock.Credit(ResourceStock.GriffinPowder,amount))mineWork-=amount;
                if(stock.Free==0)mineWork=System.Math.Min(1,mineWork);
            }
        }
        // Pickup occurs at a reachable depot, never at the press or on dispatch.
        public int PickupPowder(ResourceStock stock)
        {
            if(stock==null)return 0;
            int amount=Mathf.Min(CarryCapacity,Mathf.Min(MissingPowder,stock.Get(ResourceStock.GriffinPowder)));
            return amount>0&&stock.Debit(ResourceStock.GriffinPowder,amount)?amount:0;
        }
        public int DeliverPowder(int amount)
        {
            int accepted=Mathf.Min(Mathf.Max(0,amount),MissingPowder);
            BufferedPowder+=accepted;return accepted;
        }
        // Only the assigned worker at the entrance calls this method.
        public bool WorkPress(float dt)
        {
            if(dt<=0||Capacity<=0||Ready>=Capacity||BufferedPowder<PowderCost)return false;
            PressProgress=Mathf.Min(Duration,PressProgress+dt*Speed);
            if(PressProgress<Duration)return false;
            BufferedPowder-=PowderCost;Ready++;PressProgress=0;return true;
        }
        public bool Collect(ResourceStock stock)
        {
            if(stock==null||Ready<=0)return false;
            int amount=Ready;
            // Validate before changing either inventory. Currency does not use storage.
            if((long)stock.Get(ResourceStock.Griffin)+amount>int.MaxValue)return false;
            Ready=0;
            if(stock.Credit(ResourceStock.Griffin,amount))return true;
            Ready=amount;return false;
        }
        internal void Capture(SaveBuilding d){d.ready=Ready;d.powder=BufferedPowder;d.press=PressProgress;d.mine=mineWork;}
        internal void Restore(SaveBuilding d){Ready=Mathf.Clamp(d.ready,0,Capacity);BufferedPowder=Mathf.Clamp(d.powder,0,PowderCost);PressProgress=Mathf.Clamp(d.press,0,Duration);mineWork=System.Math.Max(0,d.mine);}
        public string Status(ResourceStock stock)
        {
            if(Capacity>0)return $"Грифоны в прессе: {Ready}/{Capacity}\nПорошок в прессе: {BufferedPowder}/{PowderCost}\nВ хранилище: {stock.Get(ResourceStock.GriffinPowder)}\n"+(Ready>=Capacity?"Пресс заполнен":BufferedPowder<PowderCost?"Ожидает доставку порошка":$"Осталось прессовать: {Mathf.CeilToInt((Duration-PressProgress)/Speed)} сек.");
            return stock.Free<=0?"Склад заполнен": "Добыча: "+definition.PowderPerWorkerAt(Level)+" порошка / мин. на рабочего";
        }
    }
}

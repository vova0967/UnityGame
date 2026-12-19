using UnityEngine;
namespace CityBuilder
{
    public sealed class IronProduction
    {
        public const int MineBatch=20, MineBuffer=40, OreCost=10, CarryLimit=5;
        public const float MineSeconds=60, SmeltSeconds=20;
        readonly bool mine;
        readonly BuildingDefinition definition;
        readonly System.Func<int> getLevel;
        int Level=>getLevel?.Invoke()??1;
        float Speed=>definition?definition.WorkSpeedAt(Level):1f;
        public static int BufferAt(BuildingDefinition d,int level)=>MineBuffer+(d?d.OutputCapacityBonus(level):0);
        public int BufferCapacity=>mine?BufferAt(definition,Level):OreCost;
        public int CarryCapacity=>definition?definition.WorkerCarryLimitAt(Level):CarryLimit;
        public int Reserve {get;private set;}
        public int Buffer {get;private set;}
        public float Work {get;private set;}
        public IronProduction(bool isMine,BuildingDefinition definition=null,System.Func<int> getLevel=null){mine=isMine;this.definition=definition;this.getLevel=getLevel;}
        public void SetReserve(int amount){if(mine)Reserve=Mathf.Max(0,amount);}
        public int Missing=>mine?0:OreCost-Buffer;
        public void Dig(float dt)
        {
            if(!mine||Reserve<=0||Buffer>=BufferCapacity||dt<=0)return;
            int amount=Mathf.Min(MineBatch,Reserve);
            if(BufferCapacity-Buffer<amount)return;
            Work=Mathf.Min(MineSeconds,Work+dt*Speed);if(Work<MineSeconds)return;
            Reserve-=amount;Buffer+=amount;Work=0;
        }
        public int TakeOre(){if(!mine)return 0;int n=Mathf.Min(Buffer,CarryCapacity);Buffer-=n;return n;}
        public int AcceptOre(int amount){if(mine)return 0;int n=Mathf.Min(Missing,Mathf.Max(0,amount));Buffer+=n;return n;}
        public bool Smelt(float dt)
        {if(mine||Buffer<OreCost||dt<=0)return false;Work=Mathf.Min(SmeltSeconds,Work+dt*Speed);if(Work<SmeltSeconds)return false;Buffer-=OreCost;Work=0;return true;}
        internal void Capture(SaveBuilding b){b.oreReserve=Reserve;b.oreBuffer=Buffer;b.ironWork=Work;}
        internal void Restore(SaveBuilding b){Reserve=b.oreReserve;Buffer=b.oreBuffer;Work=b.ironWork;}
        public string Status=>mine?$"Запас руды: {Reserve}\nРуда в шахте: {Buffer}/{BufferCapacity}\nДобыча: 20 за {MineSeconds/Speed:0.#} сек. · осталось {Mathf.CeilToInt((MineSeconds-Work)/Speed)} сек.\nГруз: до {CarryCapacity} ед.":$"Руда в плавильне: {Buffer}/{OreCost}\n1 слиток из 10 руды · осталось {Mathf.CeilToInt((SmeltSeconds-Work)/Speed)} сек.";
    }
}

using System;
namespace CityBuilder
{
    // Compatibility facade: all gold, including chest rewards, uses the same stock.
    public sealed class GoldWallet
    {
        readonly ResourceStock stock;
        public int Balance => stock.Get(ResourceStock.Gold);
        public event Action Changed;
        public GoldWallet(int initial):this(new ResourceStock(),initial) {}
        public GoldWallet(ResourceStock stock,int initial)
        { this.stock=stock; stock.Credit(ResourceStock.Gold,Math.Max(0,initial)); stock.Changed+=()=>Changed?.Invoke(); }
        public bool CanAfford(int amount) => stock.CanAfford(ResourceStock.Gold,amount);
        internal bool TryDebit(int amount) => stock.Debit(ResourceStock.Gold,amount,false);
        internal void NotifyChanged() => stock.Notify();
    }
}

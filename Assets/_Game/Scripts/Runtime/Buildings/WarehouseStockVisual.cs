using System;
using UnityEngine;

namespace CityBuilder
{
    // Purely visual projection of the existing LOCAL depot ledger. Never moves stock.
    [DisallowMultipleComponent]
    public sealed class WarehouseStockVisual : MonoBehaviour
    {
        public const int SlotCount = 12, CargoKinds = 4;
        [Serializable] public sealed class CargoStyle { public Mesh mesh; public Material[] materials; }
        [SerializeField] MeshFilter[] slots;
        [SerializeField] MeshRenderer[] renderers;
        [SerializeField] CargoStyle[] styles;
        readonly int[] applied = new int[SlotCount];
        readonly int[] counts = new int[CargoKinds];
        readonly decimal[] amounts = new decimal[CargoKinds];
        readonly decimal[] remainders = new decimal[CargoKinds];
        PlacedBuilding building;
        WorldGrid world;
        float nextRefresh;

        public void Configure(MeshFilter[] filters, MeshRenderer[] views, CargoStyle[] cargo)
        {
            slots = filters; renderers = views; styles = cargo;
        }
        public bool Configured => slots != null && slots.Length == SlotCount && renderers != null && renderers.Length == SlotCount && styles != null && styles.Length == CargoKinds;
        void OnEnable()
        {
            nextRefresh = 0;
            building = null; world = null;
            for (int i=0;i<applied.Length;i++) applied[i] = -2;
        }
        void LateUpdate()
        {
            if (!Configured || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .5f;
            if (!building) building = GetComponentInParent<PlacedBuilding>();
            if (!world) world = GetComponentInParent<WorldGrid>();
            var depot = building && building.IsComplete && world && world.Ready && world.Stock != null ? world.Stock.AtDepot(building) : null;
            if (depot == null) { Apply(0); return; }
            decimal used = Math.Max(0m, depot.ExactUsed);
            amounts[0] = depot.GetExact(ResourceStock.Food) + depot.GetExact(ResourceStock.Grain) + depot.GetExact(ResourceStock.Flour) + depot.GetExact(ResourceStock.Bread) + depot.GetExact(ResourceStock.Meat) + depot.GetExact(ResourceStock.Water);
            amounts[1] = depot.GetExact(ResourceStock.Wood) + depot.GetExact(ResourceStock.Planks);
            amounts[2] = depot.GetExact(ResourceStock.Stone) + depot.GetExact(ResourceStock.StoneBlocks) + depot.GetExact(ResourceStock.IronOre);
            amounts[3] = Math.Max(0m, used - amounts[0] - amounts[1] - amounts[2]);
            int visible = Calculate(used, depot.Capacity, amounts, counts, remainders);
            Apply(visible);
        }
        // Largest remainder gives the actual local cargo composition to the closest slot.
        // Positive stock below one slot still shows one; zero and zero capacity show none.
        public static int Calculate(decimal used, int capacity, decimal[] composition, int[] result, decimal[] scratch)
        {
            Array.Clear(result,0,CargoKinds);
            if (used <= 0m || capacity <= 0) return 0;
            int visible = (int)Math.Ceiling(Math.Min((decimal)capacity,used)*SlotCount/capacity);
            decimal total = 0m;
            for (int k=0;k<CargoKinds;k++) total += Math.Max(0m,composition[k]);
            if (total <= 0m) { result[3]=visible; return visible; }
            int assigned = 0;
            for (int k=0;k<CargoKinds;k++)
            {
                decimal q = Math.Max(0m,composition[k])*visible/total;
                result[k] = (int)Math.Floor(q); scratch[k] = q-result[k]; assigned += result[k];
            }
            while (assigned < visible)
            {
                int best = 0;
                for (int k=1;k<CargoKinds;k++) if(scratch[k]>scratch[best]) best=k;
                result[best]++; scratch[best]=-1m; assigned++;
            }
            return visible;
        }
        void Apply(int visible)
        {
            int kind=0, end=counts[0];
            for (int i=0;i<SlotCount;i++)
            {
                int next=-1;
                if (i<visible)
                {
                    while(i>=end && kind<CargoKinds-1) end+=counts[++kind];
                    next=kind;
                }
                if (applied[i]==next) continue;
                applied[i]=next;
                if (!slots[i] || !renderers[i]) continue;
                if (next<0) { renderers[i].enabled=false; continue; }
                var style=styles[next];
                if (style==null || !style.mesh) { renderers[i].enabled=false; continue; }
                slots[i].sharedMesh=style.mesh;
                renderers[i].sharedMaterials=style.materials;
                renderers[i].enabled=true;
            }
        }
    }
}

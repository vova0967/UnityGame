using UnityEngine;
namespace CityBuilder
{
    // Logical data exists even when the node has no GameObject.
    public sealed class NatureNode
    {
        public NatureDefinition Definition {get;}
        public Vector2Int Anchor {get;}
        public int Remaining {get;internal set;}
        public int InitialStock {get;internal set;}
        public float SizeFactor {get;internal set;}=1;
        public Vector2Int Footprint => Definition.footprint;
        public bool IsPile {get;private set;}
        public bool Priority {get;internal set;}
        public string DisplayName => IsPile ? (Definition.kind==NatureKind.Tree?"Брёвна":"Куча камней") : Definition.displayName;
        // Conversion preserves the entire remaining stock and the same footprint/index.
        public bool TryBreak()
        {
            if(IsPile||GrowthRemaining>0||Remaining<=0||!WorkerService.IsHarvestable(this))return false;
            IsPile=true;return true;
        }
        // Only the pile can supply cargo. All calls run on the Unity main thread.
        public int TakeFromPile(int limit)
        {
            if(!IsPile||limit<=0)return 0;
            int amount=Mathf.Min(limit,Remaining);Remaining-=amount;return amount;
        }
        public bool Reserved {get;internal set;}
        public float GrowthRemaining {get;internal set;}
        public GameObject Visual {get;internal set;}
        internal int Visibility=-1;
        public NatureNode(NatureDefinition d,Vector2Int p) { Definition=d; Anchor=p; Remaining=InitialStock=d.stock; }
    }
}

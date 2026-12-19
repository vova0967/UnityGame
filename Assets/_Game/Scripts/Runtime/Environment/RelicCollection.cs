using System.Collections.Generic;
namespace CityBuilder
{
    public sealed class RelicCollection
    {
        readonly List<RelicDefinition> items=new List<RelicDefinition>();
        readonly HashSet<string> ids=new HashSet<string>();
        public IReadOnlyList<RelicDefinition> Items=>items;
        public bool Discover(RelicDefinition d)
        { if(!d || string.IsNullOrWhiteSpace(d.id) || !ids.Add(d.id)) return false; items.Add(d); return true; }
        public string Active {get;private set;}
        public bool Activate(string id){if(!string.IsNullOrEmpty(id)&&!ids.Contains(id))return false;Active=id;return true;}
        public float Speed(RelicBonusKind kind)
        { float multiplier=1; foreach(var d in items) if(d.id==Active&&d.bonusKind==kind) multiplier+=UnityEngine.Mathf.Max(0,d.speedBonus); return multiplier; }
    }
}

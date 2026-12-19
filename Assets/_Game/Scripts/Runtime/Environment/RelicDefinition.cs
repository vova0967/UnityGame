using UnityEngine;
namespace CityBuilder
{
    public enum RelicBonusKind { Woodcutting, Stonecutting, Forestry }
    [CreateAssetMenu(menuName="City Builder/Relic")]
    public sealed class RelicDefinition : ScriptableObject
    {
        public string id, displayName;
        public RelicBonusKind bonusKind;
        [Range(0,2)] public float speedBonus=.25f;
    }
}

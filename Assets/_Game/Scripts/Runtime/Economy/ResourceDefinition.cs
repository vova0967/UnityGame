using UnityEngine;
namespace CityBuilder
{
    [CreateAssetMenu(menuName="City Builder/Resource")]
    public sealed class ResourceDefinition : ScriptableObject
    {
        public string id, displayName;
        public Sprite icon;
    }
}

using UnityEngine;
namespace CityBuilder
{
    [CreateAssetMenu(menuName="City Builder/Nature Catalog")]
    public sealed class NatureCatalog : ScriptableObject
    {
        public int seed=1481;
        [Range(0,.5f)] public float density=.12f;
        public NatureDefinition[] definitions=System.Array.Empty<NatureDefinition>();
        public RelicDefinition[] relics=System.Array.Empty<RelicDefinition>();
        public ResourceDefinition[] resources=System.Array.Empty<ResourceDefinition>();
        public Material workerMaterial;
        public Material woodPileMaterial, stonePileMaterial;
    }
}

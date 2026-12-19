using UnityEngine;
namespace CityBuilder
{
    [System.Serializable]
    public struct ResourceReward
    {
        public ResourceDefinition resource;
        [Min(0)] public int min, max;
    }
    public enum NatureKind { Tree, Stone, Bush, Chest, Ruin, IronDeposit, BanditCamp }
    [CreateAssetMenu(menuName="City Builder/Nature Object")]
    public sealed class NatureDefinition : ScriptableObject
    {
        public string id, displayName;
        public NatureKind kind;
        public GameObject prefab;
        public GameObject pilePrefab; // Optional harvested-state model, fitted to the same footprint.
        public Vector2Int footprint=Vector2Int.one;
        [Min(0)] public int stock=40;
        [Min(0)] public int minimumStock; // zero = fixed stock, otherwise randomized by size
        [Min(0)] public int weight=10;
        [Min(.1f)] public float workSeconds=8;
        public ResourceReward[] rewards=System.Array.Empty<ResourceReward>();
        [Range(.1f,1)] public float visualFill=.92f;
        public bool Valid => !string.IsNullOrWhiteSpace(id) && prefab && footprint.x>0 && footprint.y>0 && footprint.x<=WorldGrid.Size && footprint.y<=WorldGrid.Size && weight>=0 && (kind!=NatureKind.Tree && kind!=NatureKind.Stone && kind!=NatureKind.IronDeposit || stock>0);
    }
}

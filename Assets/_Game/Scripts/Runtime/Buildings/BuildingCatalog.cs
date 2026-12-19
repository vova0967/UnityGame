using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    [CreateAssetMenu(menuName = "City Builder/Building Catalog")]
    public sealed class BuildingCatalog : ScriptableObject
    {
        [SerializeField] BuildingDefinition[] definitions = System.Array.Empty<BuildingDefinition>();
        public IReadOnlyList<BuildingDefinition> Definitions => definitions;
        public static bool IsValid(BuildingDefinition d) => d && d.prefab && !string.IsNullOrWhiteSpace(d.id) && d.footprint.x > 0 && d.footprint.y > 0 && d.footprint.x <= WorldGrid.Size && d.footprint.y <= WorldGrid.Size && (d.defenseKind == DefenseKind.None || (d.footprint == Vector2Int.one && !d.fitModel)) && (!d.isIronMine || d.footprint==Vector2Int.one && d.workerRole==WorkerRole.IronMiner && d.workerSlots==2) && (!d.isIronSmelter || d.workerRole==WorkerRole.IronSmelter && d.workerSlots==1) && (!d.isWolfPit || d.footprint==Vector2Int.one && d.defenseKind==DefenseKind.None && d.workerSlots==0) && d.requiredTownHallLevel>=0 && d.TryGetCosts(out _) && d.ValidUpgrades() && d.ValidInstanceLimits();
    }
}

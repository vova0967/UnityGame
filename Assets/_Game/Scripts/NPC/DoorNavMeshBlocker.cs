using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Неподвижный NavMesh blocker дверного проёма.
///
/// Закрытая дверь блокирует обычный проход через Carving.
/// Когда дверь открыта/движется или NPC начал переход через Door Link,
/// blocker отключается.
///
/// Объект с этим компонентом НЕ должен вращаться вместе со створкой.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshObstacle))]
public sealed class DoorNavMeshBlocker :
    MonoBehaviour
{
    [Header("Дверь")]
    [SerializeField]
    private DoorController door;

    [Header("Obstacle")]
    [SerializeField]
    private NavMeshObstacle obstacle;

    [SerializeField]
    private bool forceCarving =
        true;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool forcedPassable;

    [SerializeField]
    private bool blocking;

    public bool IsBlocking =>
        blocking;

    public bool ForcedPassable =>
        forcedPassable;

    private void Awake()
    {
        ResolveReferences();
        ConfigureObstacle();
        RefreshBlockState(
            true);
    }

    private void OnEnable()
    {
        ResolveReferences();
        ConfigureObstacle();
        RefreshBlockState(
            true);
    }

    private void Update()
    {
        RefreshBlockState(
            false);
    }

    public void SetForcedPassable(
        bool passable)
    {
        forcedPassable =
            passable;

        RefreshBlockState(
            true);
    }

    private void ResolveReferences()
    {
        if (obstacle == null)
        {
            obstacle =
                GetComponent<
                    NavMeshObstacle>();
        }

        if (door == null)
        {
            door =
                GetComponentInParent<
                    DoorController>();
        }
    }

    private void ConfigureObstacle()
    {
        if (obstacle == null)
        {
            return;
        }

        if (forceCarving)
        {
            obstacle.carving =
                true;
        }
    }

    private void RefreshBlockState(
        bool force)
    {
        if (obstacle == null ||
            door == null)
        {
            blocking =
                false;

            return;
        }

        bool shouldBlock =
            !forcedPassable &&
            door.IsClosed &&
            !door.IsMoving;

        if (force ||
            obstacle.enabled !=
            shouldBlock)
        {
            obstacle.enabled =
                shouldBlock;
        }

        blocking =
            obstacle.enabled;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ResolveReferences();
        ConfigureObstacle();
    }
#endif
}

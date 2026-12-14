using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Зона свободной прогулки NPC.
///
/// Обычно ставится на тот же GameObject, что и NPCActivityPoint,
/// используемый расписанием с Activity = Wander.
///
/// NPC сначала обычным NPCBrainController приходит к ActivityPoint,
/// затем NPCWanderController начинает выбирать случайные достижимые
/// точки внутри этой зоны.
/// </summary>
[DisallowMultipleComponent]
public sealed class NPCWanderArea :
    MonoBehaviour
{
    [Header("Зона")]
    [Tooltip(
        "Если назначено, центр прогулки берётся отсюда. " +
        "Иначе используется Transform этого объекта."
    )]
    [SerializeField]
    private Transform center;

    [SerializeField, Min(0.5f)]
    private float radius =
        8f;

    [Tooltip(
        "Минимальное расстояние между текущей позицией NPC " +
        "и новой случайной точкой."
    )]
    [SerializeField, Min(0f)]
    private float minimumMoveDistance =
        1.5f;

    [Header("Поиск NavMesh")]
    [Tooltip(
        "Радиус, в котором случайная точка проецируется на NavMesh."
    )]
    [SerializeField, Min(0.1f)]
    private float sampleRadius =
        1.5f;

    [SerializeField, Range(1, 64)]
    private int maximumAttempts =
        16;

    public Transform CenterTransform =>
        center != null
            ? center
            : transform;

    public Vector3 Center =>
        CenterTransform.position;

    public float Radius =>
        Mathf.Max(
            0.5f,
            radius);

    public float MinimumMoveDistance =>
        Mathf.Max(
            0f,
            minimumMoveDistance);

    public float SampleRadius =>
        Mathf.Max(
            0.1f,
            sampleRadius);

    public int MaximumAttempts =>
        Mathf.Clamp(
            maximumAttempts,
            1,
            64);

    /// <summary>
    /// Ищет случайную точку внутри зоны, которая:
    /// - находится на NavMesh;
    /// - достаточно далеко от NPC;
    /// - имеет полный путь от текущей позиции.
    /// </summary>
    public bool TryGetRandomDestination(
        NavMeshAgent agent,
        Vector3 fromPosition,
        out Vector3 destination)
    {
        destination =
            fromPosition;

        if (agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh)
        {
            return false;
        }

        float minimumDistance =
            MinimumMoveDistance;

        float minimumDistanceSqr =
            minimumDistance *
            minimumDistance;

        NavMeshPath path =
            new NavMeshPath();

        for (int attempt = 0;
             attempt < MaximumAttempts;
             attempt++)
        {
            Vector2 randomCircle =
                Random.insideUnitCircle *
                Radius;

            Vector3 rawPoint =
                Center +
                new Vector3(
                    randomCircle.x,
                    0f,
                    randomCircle.y);

            if (!NavMesh.SamplePosition(
                    rawPoint,
                    out NavMeshHit hit,
                    SampleRadius,
                    agent.areaMask))
            {
                continue;
            }

            Vector3 flatDelta =
                hit.position -
                fromPosition;

            flatDelta.y = 0f;

            if (flatDelta.sqrMagnitude <
                minimumDistanceSqr)
            {
                continue;
            }

            path.ClearCorners();

            bool pathFound =
                NavMesh.CalculatePath(
                    fromPosition,
                    hit.position,
                    agent.areaMask,
                    path);

            if (!pathFound ||
                path.status !=
                    NavMeshPathStatus.PathComplete ||
                path.corners == null ||
                path.corners.Length < 2)
            {
                continue;
            }

            destination =
                hit.position;

            return true;
        }

        return false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        radius =
            Mathf.Max(
                0.5f,
                radius);

        minimumMoveDistance =
            Mathf.Max(
                0f,
                minimumMoveDistance);

        sampleRadius =
            Mathf.Max(
                0.1f,
                sampleRadius);

        maximumAttempts =
            Mathf.Clamp(
                maximumAttempts,
                1,
                64);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 origin =
            center != null
                ? center.position
                : transform.position;

        Gizmos.DrawWireSphere(
            origin,
            Mathf.Max(
                0.5f,
                radius));

        Gizmos.DrawWireSphere(
            origin,
            Mathf.Max(
                0f,
                minimumMoveDistance));
    }
#endif
}

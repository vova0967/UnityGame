using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Универсальное свободное поведение NPC для Activity = Wander.
///
/// NPCBrainController остаётся главным:
/// - расписание назначает Wander;
/// - Brain приводит NPC к NPCActivityPoint;
/// - после состояния AtActivity этот компонент начинает локальную прогулку.
///
/// При смене расписания компонент немедленно прекращает выбирать новые
/// случайные точки и больше не вмешивается в маршрут Brain.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NPCWanderController :
    MonoBehaviour
{
    private enum WanderRuntimeState
    {
        Inactive = 0,
        Waiting = 1,
        Walking = 2,
        SearchingPoint = 3
    }

    [Header("Ссылки")]
    [SerializeField]
    private NPCBrainController brain;

    [SerializeField]
    private NavMeshAgent agent;

    [Tooltip(
        "Необязательная зона по умолчанию. " +
        "Если пусто, зона ищется на текущем NPCActivityPoint."
    )]
    [SerializeField]
    private NPCWanderArea defaultArea;

    [Tooltip(
        "Необязательно. Нужен только чтобы не вмешиваться " +
        "в ручной проход NPC через дверной NavMeshLink."
    )]
    [SerializeField]
    private NPCDoorInteractionController
        doorInteraction;

    [Header("Паузы между перемещениями")]
    [SerializeField, Min(0f)]
    private float minimumWaitSeconds =
        1.5f;

    [SerializeField, Min(0f)]
    private float maximumWaitSeconds =
        5f;

    [Header("Движение")]
    [Tooltip(
        "Когда до случайной точки осталось меньше этого расстояния, " +
        "считаем локальную прогулку завершённой."
    )]
    [SerializeField, Min(0.05f)]
    private float arrivalDistance =
        0.25f;

    [Tooltip(
        "Если подходящую случайную точку найти не удалось, " +
        "повторить поиск через указанное время."
    )]
    [SerializeField, Min(0.1f)]
    private float failedSearchRetrySeconds =
        1f;

    [Header("Runtime Debug")]
    [SerializeField]
    private WanderRuntimeState runtimeState =
        WanderRuntimeState.Inactive;

    [SerializeField]
    private NPCWanderArea currentArea;

    [SerializeField]
    private Vector3 currentWanderDestination;

    [SerializeField]
    private bool hasWanderDestination;

    [SerializeField]
    private float nextActionTime;

    [SerializeField]
    private string diagnostic;

    public bool IsWandering =>
        IsWanderActivityActive();

    public NPCWanderArea CurrentArea =>
        currentArea;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ResetRuntime();
    }

    private void OnDisable()
    {
        ResetRuntime();
    }

    private void Update()
    {
        ResolveReferences();

        if (!IsWanderActivityActive())
        {
            if (runtimeState !=
                WanderRuntimeState.Inactive)
            {
                /*
                 * Не вызываем ResetPath():
                 * при смене расписания Brain мог уже назначить новый маршрут.
                 */
                ResetRuntime();
            }

            return;
        }

        if (doorInteraction != null &&
            doorInteraction
                .IsProcessingDoorLink)
        {
            return;
        }

        if (!ResolveCurrentArea())
        {
            runtimeState =
                WanderRuntimeState.SearchingPoint;

            diagnostic =
                "Для текущей Wander-активности не найден NPCWanderArea.";

            return;
        }

        if (runtimeState ==
            WanderRuntimeState.Inactive)
        {
            BeginWaiting();
            return;
        }

        if (runtimeState ==
            WanderRuntimeState.Waiting)
        {
            TickWaiting();
            return;
        }

        if (runtimeState ==
            WanderRuntimeState.Walking)
        {
            TickWalking();
            return;
        }

        if (runtimeState ==
            WanderRuntimeState.SearchingPoint)
        {
            if (Time.time >=
                nextActionTime)
            {
                TryStartRandomWalk();
            }
        }
    }

    private bool IsWanderActivityActive()
    {
        return
            brain != null &&
            brain.CurrentActivity ==
                NPCActivityKind.Wander &&
            brain.State ==
                NPCBrainState.AtActivity;
    }

    private bool ResolveCurrentArea()
    {
        NPCWanderArea resolved =
            null;

        NPCActivityPoint point =
            brain != null
                ? brain.CurrentTargetPoint
                : null;

        if (point != null)
        {
            resolved =
                point.GetComponent<
                    NPCWanderArea>();

            if (resolved == null)
            {
                resolved =
                    point.GetComponentInParent<
                        NPCWanderArea>();
            }

            if (resolved == null)
            {
                resolved =
                    point.GetComponentInChildren<
                        NPCWanderArea>();
            }
        }

        if (resolved == null)
        {
            resolved =
                defaultArea;
        }

        currentArea =
            resolved;

        return
            currentArea != null;
    }

    private void BeginWaiting()
    {
        StopAgentForWanderPause();

        runtimeState =
            WanderRuntimeState.Waiting;

        hasWanderDestination =
            false;

        nextActionTime =
            Time.time +
            Random.Range(
                Mathf.Min(
                    minimumWaitSeconds,
                    maximumWaitSeconds),
                Mathf.Max(
                    minimumWaitSeconds,
                    maximumWaitSeconds));

        diagnostic =
            "Пауза перед следующей точкой прогулки.";
    }

    private void TickWaiting()
    {
        if (Time.time <
            nextActionTime)
        {
            return;
        }

        TryStartRandomWalk();
    }

    private void TryStartRandomWalk()
    {
        if (currentArea == null ||
            agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh)
        {
            ScheduleSearchRetry(
                "NavMeshAgent или WanderArea сейчас недоступны.");

            return;
        }

        if (!currentArea
            .TryGetRandomDestination(
                agent,
                transform.position,
                out Vector3 destination))
        {
            ScheduleSearchRetry(
                "Не удалось найти достижимую случайную точку внутри зоны.");

            return;
        }

        agent.isStopped =
            false;

        bool accepted =
            agent.SetDestination(
                destination);

        if (!accepted)
        {
            ScheduleSearchRetry(
                "NavMeshAgent отказался принять случайную точку.");

            return;
        }

        currentWanderDestination =
            destination;

        hasWanderDestination =
            true;

        runtimeState =
            WanderRuntimeState.Walking;

        diagnostic =
            "NPC идёт к случайной точке внутри WanderArea.";
    }

    private void TickWalking()
    {
        if (agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh)
        {
            ScheduleSearchRetry(
                "NavMeshAgent потерял NavMesh во время прогулки.");

            return;
        }

        if (agent.pathPending)
        {
            return;
        }

        if (agent.pathStatus ==
            NavMeshPathStatus.PathInvalid)
        {
            ScheduleSearchRetry(
                "Случайный маршрут стал недействительным.");

            return;
        }

        if (!HasReachedWanderDestination())
        {
            return;
        }

        BeginWaiting();
    }

    private bool HasReachedWanderDestination()
    {
        if (!hasWanderDestination)
        {
            return true;
        }

        Vector3 delta =
            currentWanderDestination -
            transform.position;

        delta.y = 0f;

        float allowedDistance =
            Mathf.Max(
                arrivalDistance,
                agent != null
                    ? agent.stoppingDistance
                    : 0f);

        if (delta.sqrMagnitude <=
            allowedDistance *
            allowedDistance)
        {
            return true;
        }

        if (agent == null ||
            agent.pathPending ||
            float.IsInfinity(
                agent.remainingDistance))
        {
            return false;
        }

        return
            agent.remainingDistance <=
                allowedDistance &&
            agent.velocity.sqrMagnitude <
                0.04f;
    }

    private void ScheduleSearchRetry(
        string message)
    {
        runtimeState =
            WanderRuntimeState.SearchingPoint;

        hasWanderDestination =
            false;

        nextActionTime =
            Time.time +
            Mathf.Max(
                0.1f,
                failedSearchRetrySeconds);

        diagnostic =
            message;
    }

    private void StopAgentForWanderPause()
    {
        if (agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh)
        {
            return;
        }

        agent.isStopped =
            true;

        agent.ResetPath();
    }

    private void ResetRuntime()
    {
        runtimeState =
            WanderRuntimeState.Inactive;

        currentArea =
            null;

        currentWanderDestination =
            Vector3.zero;

        hasWanderDestination =
            false;

        nextActionTime =
            0f;

        diagnostic =
            string.Empty;
    }

    private void ResolveReferences()
    {
        if (brain == null)
        {
            brain =
                GetComponent<
                    NPCBrainController>();
        }

        if (agent == null)
        {
            agent =
                GetComponent<
                    NavMeshAgent>();
        }

        if (doorInteraction == null)
        {
            doorInteraction =
                GetComponent<
                    NPCDoorInteractionController>();
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        minimumWaitSeconds =
            Mathf.Max(
                0f,
                minimumWaitSeconds);

        maximumWaitSeconds =
            Mathf.Max(
                minimumWaitSeconds,
                maximumWaitSeconds);

        arrivalDistance =
            Mathf.Max(
                0.05f,
                arrivalDistance);

        failedSearchRetrySeconds =
            Mathf.Max(
                0.1f,
                failedSearchRetrySeconds);

        ResolveReferences();
    }
#endif
}

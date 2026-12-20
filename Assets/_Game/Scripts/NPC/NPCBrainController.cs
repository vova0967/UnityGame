using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Универсальный мозг NPC.
///
/// Ответственность только за:
/// GameTimeSystem -> Schedule -> Activity -> ActivityPoint -> NavMeshAgent.
///
/// Здесь НЕТ логики магазина, диалогов, автомобилей или квестов.
/// Эти системы подключаются отдельными модулями к состояниям Brain.
///
/// Режим дня хранится только в NPCScheduleDefinition.
/// Расписание проверяется по событиям игрового времени и страховочно
/// при смене фактической игровой минуты.
/// В Update выполняется текущая навигация/поворот.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NPCBrainController :
    MonoBehaviour
{
    [Header("Идентификация")]
    [SerializeField]
    private string npcId =
        "npc";

    [Header("Основные ссылки")]
    [SerializeField]
    private GameTimeSystem timeSystem;

    [Tooltip(
        "Единственный источник режима дня этого NPC. " +
        "Все задания и время настраиваются в NPCScheduleDefinition asset."
    )]
    [SerializeField]
    private NPCScheduleDefinition schedule;

    [SerializeField]
    private NavMeshAgent agent;

    [Header("Навигация")]
    [Tooltip(
        "Если NPC при запуске оказался немного вне NavMesh, " +
        "автоматически поставить его на ближайшую доступную точку."
    )]
    [SerializeField]
    private bool autoPlaceOnNavMesh =
        true;

    [Tooltip(
        "Радиус поиска NavMesh вокруг стартовой позиции NPC."
    )]
    [SerializeField, Min(0.1f)]
    private float initialNavMeshSampleRadius =
        3f;

    [SerializeField, Min(0.1f)]
    private float navMeshSampleRadius =
        1.5f;

    [SerializeField, Min(0.01f)]
    private float extraArrivalTolerance =
        0.08f;

    [SerializeField, Min(1f)]
    private float arrivalRotationSpeed =
        360f;

    [Tooltip(
        "Как часто повторно искать ActivityPoint, если его ещё нет в сцене."
    )]
    [SerializeField, Min(0.1f)]
    private float missingPointRetryInterval =
        1f;

    [Header("Runtime Debug")]
    [SerializeField]
    private NPCBrainState state =
        NPCBrainState.Disabled;

    [SerializeField]
    private NPCActivityKind currentActivity =
        NPCActivityKind.Idle;

    [SerializeField]
    private string currentPointId;

    [SerializeField]
    private NPCActivityPoint currentTargetPoint;

    [SerializeField]
    private string currentScheduleEntryName;

    [Header("Runtime Time Debug")]
    [SerializeField]
    private int currentGameDay;

    [SerializeField]
    private int currentGameHour;

    [SerializeField]
    private int currentGameMinute;

    [SerializeField]
    private bool timeEventsSubscribed;

    [SerializeField]
    private string lastScheduleEvaluation;

    [SerializeField]
    private string scheduleSource;

    [SerializeField]
    private int scheduleEntryCount;

    [SerializeField]
    private bool activeScheduleEntryFound;

    [SerializeField]
    private string scheduleDiagnostic;

    [Header("Runtime Navigation Debug")]
    [SerializeField]
    private bool agentOnNavMesh;

    [SerializeField]
    private NavMeshPathStatus currentPathStatus =
        NavMeshPathStatus.PathInvalid;

    [SerializeField]
    private Vector3 currentNavigationDestination;

    [SerializeField]
    private string lastNavigationError;

    [Header("Runtime Reservation Debug")]
    [SerializeField]
    private bool currentPointUsesReservation;

    [SerializeField]
    private bool currentPointReservedByThisNPC;

    [SerializeField]
    private string reservationDiagnostic;

    private bool hasNavigationDestination;

    private NPCScheduleEntry currentEntry;
    private bool subscribed;
    private float nextPointRetryTime;

    private int lastEvaluatedDay = -1;
    private int lastEvaluatedHour = -1;
    private int lastEvaluatedMinute = -1;

    internal void Configure(string id, NPCScheduleDefinition routine)
    {
        npcId = id;
        schedule = routine;
    }

    public string NPCId =>
        npcId;

    public NPCScheduleDefinition Schedule =>
        schedule;

    public NPCBrainState State =>
        state;

    public NPCActivityKind CurrentActivity =>
        currentActivity;

    public string CurrentPointId =>
        currentPointId ?? string.Empty;

    public NPCActivityPoint
        CurrentTargetPoint =>
            currentTargetPoint;

    public string CurrentScheduleEntryName =>
        currentScheduleEntryName ??
        string.Empty;

    public int ScheduleEntryCount =>
        scheduleEntryCount;

    public string ScheduleSource =>
        scheduleSource ??
        string.Empty;

    public string ScheduleDiagnostic =>
        scheduleDiagnostic ??
        string.Empty;

    public bool CurrentPointUsesReservation =>
        currentPointUsesReservation;

    public bool CurrentPointReservedByThisNPC =>
        currentPointReservedByThisNPC;

    public string ReservationDiagnostic =>
        reservationDiagnostic ??
        string.Empty;

    public bool IsAtScheduledPoint =>
        state ==
        NPCBrainState.AtActivity &&
        currentTargetPoint != null;

    public event Action<
        NPCBrainController,
        NPCBrainState>
        StateChanged;

    public event Action<
        NPCBrainController,
        NPCActivityKind,
        NPCActivityKind>
        ActivityChanged;

    private NPCActivityPoint activePoint;
    private float nextUse;
    private bool raining;
    private Animator activityAnimator;
    private int previousAnimation;
    private NPCDoorInteractionController doors;

    internal bool CrossingDoor => doors && doors.IsProcessingDoorLink;
    internal bool HasActivityAnimation => previousAnimation != 0;

    internal void InterruptSchedule()
    {
        StopAgent();
        LeavePoint();
        ReleaseCurrentPointReservation();
        currentTargetPoint = null;
        hasNavigationDestination = false;
        SetState(NPCBrainState.Reacting);
    }

    internal void ResumeSchedule()
    {
        if (state != NPCBrainState.Reacting) return;
        SetState(NPCBrainState.NoSchedule);
        if (isActiveAndEnabled) EvaluateSchedule(true);
    }

    private void LeavePoint()
    {
        if (previousAnimation != 0 && activityAnimator && activityAnimator.isActiveAndEnabled)
            activityAnimator.CrossFadeInFixedTime(previousAnimation, 0.16f, 0);
        previousAnimation = 0;
        var old = activePoint;
        activePoint = null;
        if (old) old.onLeave?.Invoke(this);
    }

    private void TickPoint()
    {
        if (!currentTargetPoint) return;
        if (activePoint != currentTargetPoint)
        {
            activePoint = currentTargetPoint;
            string animation = activePoint.animatorState;
            if (currentEntry != null && currentPointId == currentEntry.TargetPointId &&
                !string.IsNullOrWhiteSpace(currentEntry.AnimatorState))
                animation = currentEntry.AnimatorState;
            if (activityAnimator && activityAnimator.isInitialized && !string.IsNullOrWhiteSpace(animation))
            {
                int hash = Animator.StringToHash(animation);
                if (activityAnimator.HasState(0, hash))
                {
                    previousAnimation = activityAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;
                    activityAnimator.CrossFadeInFixedTime(hash, 0.16f, 0);
                }
            }
            nextUse = Time.time;
            activePoint.onArrive?.Invoke(this);
        }
        if (activePoint && Time.time >= nextUse)
        {
            nextUse = activePoint.repeatUseSeconds > 0f
                ? Time.time + activePoint.repeatUseSeconds : float.PositiveInfinity;
            activePoint.onUse?.Invoke(this);
        }
    }

#if UNITY_EDITOR
    private NPCScheduleEntry previewEntry;
    private bool previewRain;

    // A preview uses the real navigation, reservations and arrival callbacks.
    // Leave the scene's clock, weather and serialized schedule untouched.
    internal void PreviewActivity(NPCScheduleEntry entry, bool rain)
    {
        previewEntry = entry;
        previewRain = rain;
        lastEvaluatedDay = -1;
        if (isActiveAndEnabled && Application.isPlaying) EvaluateSchedule(false);
    }
#endif

    internal bool IsWet()
    {
#if UNITY_EDITOR
        if (previewEntry != null) return previewRain;
#endif
        var weather = WeatherSystem.Instance;
        if (!weather) return false;
        WeatherType type = weather.CurrentWeather;
        return type == WeatherType.Rain || type == WeatherType.HeavyRain || type == WeatherType.Storm;
    }

    private void Awake()
    {
        doors = GetComponent<NPCDoorInteractionController>();
        activityAnimator = GetComponentInChildren<Animator>();
        ResolveReferences();
        EnsureAgentOnNavMesh();
        RefreshNavigationDebug();
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureAgentOnNavMesh();
        SubscribeTime();
        EvaluateSchedule(
            true);
        RefreshNavigationDebug();
    }

    private void Start()
    {
        ResolveReferences();
        EnsureAgentOnNavMesh();
        SubscribeTime();
        EvaluateSchedule(
            true);
        RefreshNavigationDebug();
    }

    private void Update()
    {
        if (state == NPCBrainState.Reacting || CrossingDoor) return;
        if (raining != IsWet()) EvaluateSchedule(false);

        /*
         * Страховочная проверка расписания.
         * Основной путь всё ещё работает через GameTimeSystem.TimeChanged,
         * но если подписка была пропущена при старте сцены или TimeSystem
         * появился позже, NPC всё равно заметит новую игровую минуту.
         */
        RefreshTimeSubscriptionAndSchedule();
        RefreshNavigationDebug();

        if (!ValidateCurrentTargetPoint())
        {
            return;
        }

        if (state ==
            NPCBrainState.WaitingForPoint)
        {
            if (Time.time >=
                nextPointRetryTime)
            {
                nextPointRetryTime =
                    Time.time +
                    missingPointRetryInterval;

                ResolveCurrentTargetAndMove();
            }

            return;
        }

        if (state ==
            NPCBrainState.Travelling)
        {
            TickTravelling();
            return;
        }

        if (state ==
            NPCBrainState.AtActivity)
        {
            TickArrivalRotation();
            TickPoint();
        }
    }

    private void OnDisable()
    {
        UnsubscribeTime();
        LeavePoint();
        ReleaseCurrentPointReservation();

        if (agent != null && agent.isActiveAndEnabled &&
            agent.isOnNavMesh)
        {
            agent.isStopped =
                true;
        }

        SetState(
            NPCBrainState.Disabled);
    }

    private void OnDestroy()
    {
        UnsubscribeTime();
        ReleaseCurrentPointReservation();
    }

    [ContextMenu("NPC/Evaluate Schedule Now")]
    public void EvaluateScheduleNow()
    {
        EvaluateSchedule(
            true);
    }

    private void EvaluateSchedule(
        bool force)
    {
        if (state == NPCBrainState.Reacting || CrossingDoor) return;
        raining = IsWet();
        ResolveReferences();

        if (timeSystem == null)
        {
            scheduleSource =
                "None";

            scheduleEntryCount =
                0;

            activeScheduleEntryFound =
                false;

            scheduleDiagnostic =
                "GameTimeSystem не найден.";

            ApplyNoSchedule();
            return;
        }

        currentGameDay =
            timeSystem.CurrentDay;

        currentGameHour =
            timeSystem.CurrentHour;

        currentGameMinute =
            timeSystem.CurrentMinute;

        lastEvaluatedDay =
            currentGameDay;

        lastEvaluatedHour =
            currentGameHour;

        lastEvaluatedMinute =
            currentGameMinute;

        if (schedule == null)
        {
            scheduleSource =
                "None";

            scheduleEntryCount =
                0;

            activeScheduleEntryFound =
                false;

            lastScheduleEvaluation =
                $"Day {currentGameDay} " +
                $"{currentGameHour:00}:{currentGameMinute:00} -> NoSchedule";

            scheduleDiagnostic =
                "NPCScheduleDefinition не назначен. " +
                "Назначьте Schedule asset в NPCBrainController.";

            ApplyNoSchedule();
            return;
        }

        scheduleSource =
            $"Asset: {schedule.name}";

        scheduleEntryCount =
            schedule.EntryCount;

        bool hasEntry =
            schedule.TryGetCurrentEntry(
                currentGameDay,
                currentGameHour,
                currentGameMinute,
                out NPCScheduleEntry nextEntry);

#if UNITY_EDITOR
        if (previewEntry != null)
        {
            nextEntry = previewEntry;
            hasEntry = true;
            scheduleSource = "Тест Петровича";
        }
#endif
        activeScheduleEntryFound =
            hasEntry &&
            nextEntry != null;

        if (!activeScheduleEntryFound)
        {
            lastScheduleEvaluation =
                $"Day {currentGameDay} " +
                $"{currentGameHour:00}:{currentGameMinute:00} -> NoSchedule";

            if (scheduleEntryCount <= 0)
            {
                scheduleDiagnostic =
                    $"NPCScheduleDefinition '{schedule.name}' пуст. " +
                    "Добавьте хотя бы одну запись Entries.";
            }
            else
            {
                scheduleDiagnostic =
                    $"В '{schedule.name}' есть записей: {scheduleEntryCount}, " +
                    $"но ни одна не активна в Day {currentGameDay} " +
                    $"{currentGameHour:00}:{currentGameMinute:00}. " +
                    "Проверьте Weekdays и Start/End.";
            }

            ApplyNoSchedule();
            return;
        }

        scheduleDiagnostic =
            $"Назначено: {nextEntry.EntryName} -> " +
            $"{nextEntry.Activity} -> '{nextEntry.TargetPointId}'.";

        lastScheduleEvaluation =
            $"Day {currentGameDay} " +
            $"{currentGameHour:00}:{currentGameMinute:00} -> " +
            $"{nextEntry.EntryName}";

        bool shelter = raining && !string.IsNullOrWhiteSpace(nextEntry.RainPointId);
        string targetId = shelter ? nextEntry.RainPointId : nextEntry.TargetPointId;
        NPCActivityKind activity = shelter ? NPCActivityKind.Leisure : nextEntry.Activity;
        if (shelter) scheduleDiagnostic = $"Укрытие от дождя: {targetId}";

        bool sameEntry =
            ReferenceEquals(
                currentEntry,
                nextEntry);

        bool sameConfiguration =
            sameEntry &&
            currentActivity == activity &&
            string.Equals(
                currentPointId,
                targetId,
                StringComparison.Ordinal);

        if (!force &&
            sameConfiguration)
        {
            return;
        }

        LeavePoint();
        StopAgent();
        hasNavigationDestination = false;
        if (state == NPCBrainState.AtActivity) SetState(NPCBrainState.Travelling);

        NPCActivityKind previousActivity =
            currentActivity;

        currentEntry =
            nextEntry;

        currentActivity = activity;
        currentPointId = targetId;

        currentScheduleEntryName =
            nextEntry.EntryName;

        ReleaseCurrentPointReservation();

        currentTargetPoint =
            null;

        if (previousActivity !=
            currentActivity)
        {
            ActivityChanged?.Invoke(
                this,
                previousActivity,
                currentActivity);
        }

        ResolveCurrentTargetAndMove();
    }

    private void ApplyNoSchedule()
    {
        ReleaseCurrentPointReservation();

        currentEntry = null;

        currentActivity =
            NPCActivityKind.Idle;

        currentPointId =
            string.Empty;

        currentScheduleEntryName =
            string.Empty;

        currentTargetPoint = null;
        hasNavigationDestination = false;
        lastNavigationError =
            string.Empty;

        StopAgent();

        SetState(
            NPCBrainState.NoSchedule);
    }

    private void ResolveCurrentTargetAndMove()
    {
        if (currentEntry == null)
        {
            ApplyNoSchedule();
            return;
        }

        if (string.IsNullOrWhiteSpace(
                currentPointId))
        {
            StopAgent();

            SetState(
                NPCBrainState.AtActivity);

            return;
        }

        if (!NPCActivityPoint
            .TryFindClosestAvailable(
                currentPointId,
                transform.position,
                this,
                out NPCActivityPoint point))
        {
            currentTargetPoint =
                null;

            hasNavigationDestination =
                false;

            currentPointUsesReservation =
                false;

            currentPointReservedByThisNPC =
                false;

            bool pointExists =
                NPCActivityPoint
                    .HasRegisteredPoint(
                        currentPointId);

            if (pointExists)
            {
                lastNavigationError =
                    $"Все Exclusive NPCActivityPoint с Point Id " +
                    $"'{currentPointId}' сейчас заняты.";

                reservationDiagnostic =
                    $"Ожидание свободного места '{currentPointId}'.";
            }
            else
            {
                lastNavigationError =
                    $"NPCActivityPoint с Point Id '{currentPointId}' не найден.";

                reservationDiagnostic =
                    $"Точка '{currentPointId}' отсутствует в активной сцене.";
            }

            StopAgent();

            SetState(
                NPCBrainState.WaitingForPoint);

            return;
        }

        if (!point.TryReserve(
                this))
        {
            currentTargetPoint =
                null;

            hasNavigationDestination =
                false;

            currentPointUsesReservation =
                point.IsExclusive;

            currentPointReservedByThisNPC =
                false;

            lastNavigationError =
                $"Точка '{point.PointId}' была занята другим NPC " +
                "во время попытки резервирования.";

            reservationDiagnostic =
                "Повторный поиск свободного места будет выполнен автоматически.";

            StopAgent();

            SetState(
                NPCBrainState.WaitingForPoint);

            return;
        }

        currentTargetPoint =
            point;

        RefreshReservationDebug();

        if (HasArrivedAt(
                currentTargetPoint))
        {
            lastNavigationError =
                string.Empty;

            StopAgent();

            SetState(
                NPCBrainState.AtActivity);

            return;
        }

        if (!TrySetDestination(
                currentTargetPoint.Position))
        {
            ReleaseCurrentPointReservation();

            currentTargetPoint =
                null;

            SetState(
                NPCBrainState.WaitingForPoint);

            return;
        }

        SetState(
            NPCBrainState.Travelling);
    }

    private bool ValidateCurrentTargetPoint()
    {
        if (currentTargetPoint == null)
        {
            if (state == NPCBrainState.AtActivity && !string.IsNullOrWhiteSpace(currentPointId))
            {
                hasNavigationDestination = false;
                StopAgent();
                SetState(NPCBrainState.WaitingForPoint);
                return false;
            }
            return true;
        }

        if (!currentTargetPoint.isActiveAndEnabled)
        {
            ReleaseCurrentPointReservation();

            currentTargetPoint =
                null;

            hasNavigationDestination =
                false;

            reservationDiagnostic =
                "Текущая ActivityPoint была отключена. Выполняется повторный поиск.";

            StopAgent();

            SetState(
                NPCBrainState.WaitingForPoint);

            nextPointRetryTime =
                Time.time;

            return false;
        }

        if (currentTargetPoint.IsExclusive &&
            !currentTargetPoint
                .IsReservedBy(
                    this))
        {
            currentTargetPoint =
                null;

            hasNavigationDestination =
                false;

            currentPointUsesReservation =
                true;

            currentPointReservedByThisNPC =
                false;

            reservationDiagnostic =
                "Резервирование текущего места потеряно. Выполняется повторный поиск.";

            StopAgent();

            SetState(
                NPCBrainState.WaitingForPoint);

            nextPointRetryTime =
                Time.time;

            return false;
        }

        RefreshReservationDebug();

        return true;
    }

    private void ReleaseCurrentPointReservation()
    {
        if (currentTargetPoint != null)
        {
            currentTargetPoint.Release(
                this);
        }

        currentPointUsesReservation =
            false;

        currentPointReservedByThisNPC =
            false;

        reservationDiagnostic =
            string.Empty;
    }

    private void RefreshReservationDebug()
    {
        if (currentTargetPoint == null)
        {
            currentPointUsesReservation =
                false;

            currentPointReservedByThisNPC =
                false;

            return;
        }

        currentPointUsesReservation =
            currentTargetPoint.IsExclusive;

        currentPointReservedByThisNPC =
            !currentTargetPoint.IsExclusive ||
            currentTargetPoint
                .IsReservedBy(
                    this);

        if (currentTargetPoint.IsExclusive)
        {
            reservationDiagnostic =
                currentPointReservedByThisNPC
                    ? $"Место '{currentTargetPoint.PointId}' зарезервировано этим NPC."
                    : $"Место '{currentTargetPoint.PointId}' не зарезервировано этим NPC.";
        }
        else
        {
            reservationDiagnostic =
                $"Точка '{currentTargetPoint.PointId}' имеет режим Shared.";
        }
    }

    private bool TrySetDestination(
        Vector3 worldDestination)
    {
        ResolveReferences();

        if (agent == null)
        {
            lastNavigationError =
                "NavMeshAgent не назначен.";

            hasNavigationDestination =
                false;

            return false;
        }

        if (!agent.isActiveAndEnabled)
        {
            lastNavigationError =
                "NavMeshAgent выключен.";

            hasNavigationDestination =
                false;

            return false;
        }

        if (!EnsureAgentOnNavMesh())
        {
            hasNavigationDestination =
                false;

            return false;
        }

        /*
         * ActivityPoint может находиться чуть в стороне от синей области
         * NavMesh (например, за кассой). Всегда используем ближайшую
         * реальную точку NavMesh как фактическую destination.
         */
        if (!NavMesh.SamplePosition(
                worldDestination,
                out NavMeshHit hit,
                navMeshSampleRadius,
                agent.areaMask))
        {
            lastNavigationError =
                $"Рядом с ActivityPoint '{currentPointId}' " +
                $"не найден NavMesh в радиусе {navMeshSampleRadius:F2} м.";

            hasNavigationDestination =
                false;

            return false;
        }

        currentNavigationDestination =
            hit.position;

        hasNavigationDestination =
            true;

        agent.isStopped =
            false;

        bool accepted =
            agent.SetDestination(
                currentNavigationDestination);

        if (!accepted)
        {
            lastNavigationError =
                $"NavMeshAgent отказался строить маршрут к '{currentPointId}'.";

            hasNavigationDestination =
                false;

            return false;
        }

        lastNavigationError =
            string.Empty;

        return true;
    }

    private bool EnsureAgentOnNavMesh()
    {
        ResolveReferences();

        if (agent == null)
        {
            lastNavigationError =
                "NavMeshAgent не найден.";

            return false;
        }

        if (!agent.isActiveAndEnabled)
        {
            lastNavigationError =
                "NavMeshAgent выключен.";

            return false;
        }

        if (agent.isOnNavMesh)
        {
            return true;
        }

        if (!autoPlaceOnNavMesh)
        {
            lastNavigationError =
                "NPC находится вне NavMesh, Auto Place On NavMesh выключен.";

            return false;
        }

        float radius =
            Mathf.Max(
                0.1f,
                initialNavMeshSampleRadius);

        if (!NavMesh.SamplePosition(
                transform.position,
                out NavMeshHit hit,
                radius,
                agent.areaMask))
        {
            lastNavigationError =
                $"Возле стартовой позиции NPC не найден NavMesh " +
                $"в радиусе {radius:F2} м.";

            return false;
        }

        /*
         * Warp умеет корректно зарегистрировать NavMeshAgent
         * на найденной навигационной поверхности.
         */
        if (!agent.Warp(
                hit.position))
        {
            lastNavigationError =
                "NavMesh найден, но NavMeshAgent.Warp завершился неудачно.";

            return false;
        }

        agentOnNavMesh =
            agent.isOnNavMesh;

        if (!agentOnNavMesh)
        {
            lastNavigationError =
                "После Warp NavMeshAgent всё ещё не зарегистрирован на NavMesh.";

            return false;
        }

        lastNavigationError =
            string.Empty;

        return true;
    }

    private void RetryRoute()
    {
        StopAgent();
        ReleaseCurrentPointReservation();
        currentTargetPoint = null;
        hasNavigationDestination = false;
        nextPointRetryTime = Time.time + missingPointRetryInterval;
        SetState(NPCBrainState.WaitingForPoint);
    }

    private void TickTravelling()
    {
        if (agent == null ||
            currentTargetPoint == null)
        {
            RetryRoute();

            return;
        }

        if (!agent.isActiveAndEnabled ||
            !EnsureAgentOnNavMesh())
        {
            RetryRoute();

            return;
        }

        if (agent.pathPending)
        {
            return;
        }

        if (agent.pathStatus ==
            NavMeshPathStatus.PathInvalid)
        {
            lastNavigationError =
                $"Маршрут к '{currentPointId}' недействителен.";

            RetryRoute();

            return;
        }

        // A partial path may end at a wall. Its remaining distance is not
        // the distance to the activity point.
        if (agent.pathStatus == NavMeshPathStatus.PathPartial &&
            !HasArrivedAt(currentTargetPoint) &&
            (!agent.hasPath || agent.remainingDistance < 0.15f))
        {
            RetryRoute();
            return;
        }

        if (!HasArrivedAt(
                currentTargetPoint))
        {
            return;
        }

        lastNavigationError =
            string.Empty;

        StopAgent();

        SetState(
            NPCBrainState.AtActivity);

        TickArrivalRotation();
    }

    private bool HasArrivedAt(
        NPCActivityPoint point)
    {
        if (point == null)
        {
            return false;
        }

        float radius =
            point.ArrivalRadius +
            Mathf.Max(
                0f,
                extraArrivalTolerance);

        /*
         * Если точка активности находится немного вне NavMesh,
         * сравниваем NPC с фактической sampled destination,
         * а не с недостижимой исходной координатой ActivityPoint.
         */
        Vector3 targetPosition =
            hasNavigationDestination
                ? currentNavigationDestination
                : point.Position;

        Vector3 delta =
            targetPosition -
            transform.position;

        delta.y = 0f;

        if (delta.sqrMagnitude <=
            radius * radius)
        {
            return true;
        }

        if (agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh ||
            agent.pathPending)
        {
            return false;
        }

        float allowedRemaining =
            Mathf.Max(
                radius,
                agent.stoppingDistance +
                extraArrivalTolerance);

        return
            agent.hasPath &&
            agent.pathStatus == NavMeshPathStatus.PathComplete &&
            !float.IsInfinity(
                agent.remainingDistance) &&
            agent.remainingDistance <=
                allowedRemaining;
    }


    private void TickArrivalRotation()
    {
        if (currentTargetPoint == null ||
            !currentTargetPoint
                .ApplyArrivalRotation)
        {
            return;
        }

        Vector3 forward =
            currentTargetPoint
                .Rotation *
            Vector3.forward;

        forward.y = 0f;

        if (forward.sqrMagnitude <
            0.000001f)
        {
            return;
        }

        Quaternion targetRotation =
            Quaternion.LookRotation(
                forward.normalized,
                Vector3.up);

        transform.rotation =
            Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                arrivalRotationSpeed *
                Time.deltaTime);
    }

    private void StopAgent()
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

    private void RefreshNavigationDebug()
    {
        agentOnNavMesh =
            agent != null &&
            agent.isActiveAndEnabled &&
            agent.isOnNavMesh;

        if (agentOnNavMesh)
        {
            currentPathStatus =
                agent.pathStatus;
        }
        else
        {
            currentPathStatus =
                NavMeshPathStatus.PathInvalid;
        }
    }

    private void RefreshTimeSubscriptionAndSchedule()
    {
        ResolveReferences();

        if (!subscribed)
        {
            SubscribeTime();
        }

        timeEventsSubscribed =
            subscribed;

        if (timeSystem == null)
        {
            return;
        }

        currentGameDay =
            timeSystem.CurrentDay;

        currentGameHour =
            timeSystem.CurrentHour;

        currentGameMinute =
            timeSystem.CurrentMinute;

        if (currentGameDay ==
                lastEvaluatedDay &&
            currentGameHour ==
                lastEvaluatedHour &&
            currentGameMinute ==
                lastEvaluatedMinute)
        {
            return;
        }

        EvaluateSchedule(
            false);
    }

    private void HandleTimeChanged(
        int day,
        int hour,
        int minute)
    {
        currentGameDay = day;
        currentGameHour = hour;
        currentGameMinute = minute;

        EvaluateSchedule(
            false);
    }

    private void HandleDayChanged(
        int day)
    {
        EvaluateSchedule(
            false);
    }

    private void ResolveReferences()
    {
        if (agent == null)
        {
            agent =
                GetComponent<
                    NavMeshAgent>();
        }

        if (timeSystem == null)
        {
            timeSystem =
                GameTimeSystem.Instance;
        }
    }

    private void SubscribeTime()
    {
        ResolveReferences();

        if (subscribed ||
            timeSystem == null)
        {
            return;
        }

        timeSystem.TimeChanged +=
            HandleTimeChanged;

        timeSystem.DayChanged +=
            HandleDayChanged;

        subscribed = true;
        timeEventsSubscribed = true;
    }

    private void UnsubscribeTime()
    {
        if (timeSystem != null &&
            subscribed)
        {
            timeSystem.TimeChanged -=
                HandleTimeChanged;

            timeSystem.DayChanged -=
                HandleDayChanged;
        }

        subscribed = false;
        timeEventsSubscribed = false;
    }

    private void SetState(
        NPCBrainState nextState)
    {
        if (state == nextState)
        {
            return;
        }

        if (nextState != NPCBrainState.AtActivity) LeavePoint();
        state =
            nextState;

        StateChanged?.Invoke(
            this,
            state);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        initialNavMeshSampleRadius =
            Mathf.Max(
                0.1f,
                initialNavMeshSampleRadius);

        navMeshSampleRadius =
            Mathf.Max(
                0.1f,
                navMeshSampleRadius);

        extraArrivalTolerance =
            Mathf.Max(
                0.01f,
                extraArrivalTolerance);

        arrivalRotationSpeed =
            Mathf.Max(
                1f,
                arrivalRotationSpeed);

        missingPointRetryInterval =
            Mathf.Max(
                0.1f,
                missingPointRetryInterval);
    }
#endif
}

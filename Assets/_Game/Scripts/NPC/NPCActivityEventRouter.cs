using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Необязательный универсальный маршрутизатор событий деятельности NPC.
///
/// Нужен для бытовых действий без специальных скриптов:
/// - включить/выключить предмет в руке;
/// - запустить звук;
/// - Animation Trigger через UnityEvent;
/// - включить эффект работы, еды, отдыха и т.п.
///
/// Само расписание и движение он не меняет.
/// </summary>
[DisallowMultipleComponent]
public sealed class NPCActivityEventRouter :
    MonoBehaviour
{
    [Header("Ссылка")]
    [SerializeField]
    private NPCBrainController brain;

    [Header("События прибытия")]
    [SerializeField]
    private UnityEvent onIdle;

    [SerializeField]
    private UnityEvent onSleep;

    [SerializeField]
    private UnityEvent onWork;

    [SerializeField]
    private UnityEvent onShopWork;

    [SerializeField]
    private UnityEvent onEat;

    [SerializeField]
    private UnityEvent onLeisure;

    [SerializeField]
    private UnityEvent onWander;

    [SerializeField]
    private UnityEvent onTravel;

    [SerializeField]
    private UnityEvent onCustom;

    [Header("Общее")]
    [SerializeField]
    private UnityEvent onActivityStarted;

    [SerializeField]
    private UnityEvent onActivityEnded;

    [Header("Runtime Debug")]
    [SerializeField]
    private NPCActivityKind activeActivity =
        NPCActivityKind.Idle;

    [SerializeField]
    private bool activityRunning;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        Subscribe();
        RefreshFromBrain();
    }

    private void OnDisable()
    {
        Unsubscribe();

        if (activityRunning)
        {
            activityRunning = false;
            onActivityEnded?.Invoke();
        }
    }

    private void Subscribe()
    {
        if (brain == null)
        {
            return;
        }

        brain.StateChanged -=
            HandleStateChanged;

        brain.ActivityChanged -=
            HandleActivityChanged;

        brain.StateChanged +=
            HandleStateChanged;

        brain.ActivityChanged +=
            HandleActivityChanged;
    }

    private void Unsubscribe()
    {
        if (brain == null)
        {
            return;
        }

        brain.StateChanged -=
            HandleStateChanged;

        brain.ActivityChanged -=
            HandleActivityChanged;
    }

    private void HandleStateChanged(
        NPCBrainController sender,
        NPCBrainState state)
    {
        RefreshFromBrain();
    }

    private void HandleActivityChanged(
        NPCBrainController sender,
        NPCActivityKind previous,
        NPCActivityKind current)
    {
        RefreshFromBrain();
    }

    private void RefreshFromBrain()
    {
        bool shouldRun =
            brain != null &&
            brain.State ==
                NPCBrainState.AtActivity;

        NPCActivityKind nextActivity =
            brain != null
                ? brain.CurrentActivity
                : NPCActivityKind.Idle;

        if (!shouldRun)
        {
            if (activityRunning)
            {
                activityRunning =
                    false;

                onActivityEnded?.Invoke();
            }

            return;
        }

        if (activityRunning &&
            activeActivity ==
                nextActivity)
        {
            return;
        }

        if (activityRunning)
        {
            onActivityEnded?.Invoke();
        }

        activeActivity =
            nextActivity;

        activityRunning =
            true;

        onActivityStarted?.Invoke();

        InvokeActivityEvent(
            activeActivity);
    }

    private void InvokeActivityEvent(
        NPCActivityKind activity)
    {
        switch (activity)
        {
            case NPCActivityKind.Sleep:
                onSleep?.Invoke();
                break;

            case NPCActivityKind.Work:
                onWork?.Invoke();
                break;

            case NPCActivityKind.ShopWork:
                onShopWork?.Invoke();
                break;

            case NPCActivityKind.Eat:
                onEat?.Invoke();
                break;

            case NPCActivityKind.Leisure:
                onLeisure?.Invoke();
                break;

            case NPCActivityKind.Wander:
                onWander?.Invoke();
                break;

            case NPCActivityKind.Travel:
                onTravel?.Invoke();
                break;

            case NPCActivityKind.Custom:
                onCustom?.Invoke();
                break;

            default:
                onIdle?.Invoke();
                break;
        }
    }

    private void ResolveReferences()
    {
        if (brain == null)
        {
            brain =
                GetComponent<
                    NPCBrainController>();
        }
    }
}

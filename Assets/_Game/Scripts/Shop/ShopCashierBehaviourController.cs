using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Поведение продавца, когда универсальный NPC находится на кассе.
///
/// Компонент НЕ задаёт расписание и НЕ двигает NavMeshAgent.
/// За режим дня полностью отвечает NPCBrainController.
///
/// Этот компонент:
/// - определяет, находится ли покупатель рядом;
/// - включает универсальный NPCHeadLookIK;
/// - передаёт состояния в Animator;
/// - реагирует на успешную покупку.
///
/// Корень NPC и CharacterVisual здесь НЕ вращаются.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShopCashierBehaviourController :
    MonoBehaviour
{
    [Header("Магазин")]
    [SerializeField]
    private ShopCashierStation station;

    [SerializeField]
    private ShopCheckout checkout;

    [Header("NPC")]
    [SerializeField]
    private Animator animator;

    [Tooltip(
        "Универсальный IK головы. " +
        "Должен находиться на том же объекте, что и Animator."
    )]
    [SerializeField]
    private NPCHeadLookIK headLookIK;

    [Header("Покупатель")]
    [Tooltip(
        "Можно назначить Transform камеры/головы игрока вручную. " +
        "Если пусто, будет использоваться Camera.main."
    )]
    [SerializeField]
    private Transform customerTarget;

    [SerializeField, Min(0.1f)]
    private float attentionDistance =
        3f;

    [Tooltip(
        "После ухода покупателя NPC ещё немного сохраняет взгляд, " +
        "а затем плавно возвращает голову в обычную позу."
    )]
    [SerializeField, Min(0f)]
    private float lookReleaseDelay =
        0.75f;

    [Header("Animator — параметры необязательны")]
    [SerializeField]
    private string servingParameter =
        "IsServing";

    [SerializeField]
    private string customerParameter =
        "HasCustomer";

    [SerializeField]
    private string customerApproachTrigger =
        "CustomerApproach";

    [SerializeField]
    private string purchaseTrigger =
        "Purchase";

    [Header("События")]
    [SerializeField]
    private UnityEvent onCustomerApproached;

    [SerializeField]
    private UnityEvent onCustomerLeft;

    [SerializeField]
    private UnityEvent onPurchaseCompleted;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool serving;

    [SerializeField]
    private bool customerNearby;

    [SerializeField]
    private float customerDistance;

    [SerializeField]
    private bool headLookActive;

    private bool subscribed;

    private float lastCustomerSeenTime =
        float.NegativeInfinity;

    private int servingHash;
    private int customerHash;
    private int customerApproachHash;
    private int purchaseHash;

    private bool hasServingParameter;
    private bool hasCustomerParameter;
    private bool hasCustomerApproachTrigger;
    private bool hasPurchaseTrigger;

    public bool IsServing =>
        serving;

    public bool HasCustomer =>
        customerNearby;

    public float CustomerDistance =>
        customerDistance;

    private void Awake()
    {
        ResolveReferences();
        CacheAnimatorParameters();
        ApplyHeadLook(
            false);
    }

    private void OnEnable()
    {
        ResolveReferences();
        CacheAnimatorParameters();
        Subscribe();
        RefreshImmediate();
    }

    private void OnDisable()
    {
        Unsubscribe();

        SetCustomerState(
            false);

        serving = false;

        ApplyAnimatorState();

        ApplyHeadLook(
            false);
    }

    private void Update()
    {
        ResolveReferences();
        ResolveCustomerTarget();

        bool nextServing =
            station != null &&
            station.IsCashierReady;

        if (serving !=
            nextServing)
        {
            serving =
                nextServing;

            if (!serving)
            {
                SetCustomerState(
                    false);

                ApplyHeadLook(
                    false);
            }

            ApplyAnimatorState();
        }

        if (!serving)
        {
            ApplyHeadLook(
                false);

            return;
        }

        bool seesCustomer =
            IsCustomerWithinAttention();

        if (seesCustomer)
        {
            lastCustomerSeenTime =
                Time.time;

            SetCustomerState(
                true);

            ApplyHeadLook(
                true);

            return;
        }

        if (customerNearby &&
            Time.time -
            lastCustomerSeenTime >=
            lookReleaseDelay)
        {
            SetCustomerState(
                false);

            ApplyHeadLook(
                false);
        }
    }

    private void ResolveReferences()
    {
        if (station == null)
        {
            station =
                GetComponentInParent<
                    ShopCashierStation>();
        }

        if (animator == null)
        {
            animator =
                GetComponentInChildren<
                    Animator>();
        }

        if (headLookIK == null)
        {
            headLookIK =
                GetComponentInChildren<
                    NPCHeadLookIK>();
        }
    }

    private void ResolveCustomerTarget()
    {
        if (customerTarget != null)
        {
            return;
        }

        Camera mainCamera =
            Camera.main;

        if (mainCamera != null)
        {
            customerTarget =
                mainCamera.transform;
        }
    }

    private void Subscribe()
    {
        if (subscribed)
        {
            return;
        }

        if (station != null)
        {
            station.CashierReadyChanged +=
                HandleCashierReadyChanged;
        }

        if (checkout != null)
        {
            checkout.PurchaseSucceeded +=
                HandlePurchaseSucceeded;
        }

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed)
        {
            return;
        }

        if (station != null)
        {
            station.CashierReadyChanged -=
                HandleCashierReadyChanged;
        }

        if (checkout != null)
        {
            checkout.PurchaseSucceeded -=
                HandlePurchaseSucceeded;
        }

        subscribed = false;
    }

    private void HandleCashierReadyChanged(
        bool ready)
    {
        serving =
            ready;

        if (!serving)
        {
            SetCustomerState(
                false);

            ApplyHeadLook(
                false);
        }

        ApplyAnimatorState();
    }

    private void HandlePurchaseSucceeded(
        int total,
        int newBalance)
    {
        if (!serving)
        {
            return;
        }

        if (animator != null &&
            hasPurchaseTrigger)
        {
            animator.SetTrigger(
                purchaseHash);
        }

        onPurchaseCompleted?.Invoke();
    }

    private bool IsCustomerWithinAttention()
    {
        if (customerTarget == null)
        {
            customerDistance =
                float.PositiveInfinity;

            return false;
        }

        Vector3 delta =
            customerTarget.position -
            transform.position;

        delta.y = 0f;

        customerDistance =
            delta.magnitude;

        return
            customerDistance <=
            Mathf.Max(
                0.1f,
                attentionDistance);
    }

    private void SetCustomerState(
        bool present)
    {
        if (customerNearby ==
            present)
        {
            return;
        }

        customerNearby =
            present;

        ApplyAnimatorState();

        if (customerNearby)
        {
            if (animator != null &&
                hasCustomerApproachTrigger)
            {
                animator.SetTrigger(
                    customerApproachHash);
            }

            onCustomerApproached?.Invoke();
        }
        else
        {
            onCustomerLeft?.Invoke();
        }
    }

    private void ApplyHeadLook(
        bool enabled)
    {
        bool shouldLook =
            enabled &&
            serving &&
            customerTarget != null &&
            headLookIK != null;

        headLookActive =
            shouldLook;

        if (headLookIK == null)
        {
            return;
        }

        if (shouldLook)
        {
            headLookIK.SetLook(
                customerTarget,
                true);
        }
        else
        {
            /*
             * Target оставляем известным, но вес IK плавно уходит к 0.
             * Благодаря этому голова не щёлкает обратно за один кадр.
             */
            headLookIK.SetLookEnabled(
                false);
        }
    }

    private void ApplyAnimatorState()
    {
        if (animator == null)
        {
            return;
        }

        if (hasServingParameter)
        {
            animator.SetBool(
                servingHash,
                serving);
        }

        if (hasCustomerParameter)
        {
            animator.SetBool(
                customerHash,
                customerNearby);
        }
    }

    private void RefreshImmediate()
    {
        serving =
            station != null &&
            station.IsCashierReady;

        bool nearby =
            serving &&
            IsCustomerWithinAttention();

        customerNearby =
            nearby;

        ApplyAnimatorState();

        ApplyHeadLook(
            nearby);
    }

    private void CacheAnimatorParameters()
    {
        servingHash =
            Animator.StringToHash(
                servingParameter ??
                string.Empty);

        customerHash =
            Animator.StringToHash(
                customerParameter ??
                string.Empty);

        customerApproachHash =
            Animator.StringToHash(
                customerApproachTrigger ??
                string.Empty);

        purchaseHash =
            Animator.StringToHash(
                purchaseTrigger ??
                string.Empty);

        hasServingParameter =
            HasAnimatorParameter(
                servingParameter,
                AnimatorControllerParameterType.Bool);

        hasCustomerParameter =
            HasAnimatorParameter(
                customerParameter,
                AnimatorControllerParameterType.Bool);

        hasCustomerApproachTrigger =
            HasAnimatorParameter(
                customerApproachTrigger,
                AnimatorControllerParameterType.Trigger);

        hasPurchaseTrigger =
            HasAnimatorParameter(
                purchaseTrigger,
                AnimatorControllerParameterType.Trigger);
    }

    private bool HasAnimatorParameter(
        string parameterName,
        AnimatorControllerParameterType type)
    {
        if (animator == null ||
            string.IsNullOrWhiteSpace(
                parameterName))
        {
            return false;
        }

        int expectedHash =
            Animator.StringToHash(
                parameterName);

        AnimatorControllerParameter[]
            parameters =
                animator.parameters;

        for (int i = 0;
             i < parameters.Length;
             i++)
        {
            AnimatorControllerParameter parameter =
                parameters[i];

            if (parameter.type == type &&
                parameter.nameHash ==
                expectedHash)
            {
                return true;
            }
        }

        return false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        attentionDistance =
            Mathf.Max(
                0.1f,
                attentionDistance);

        lookReleaseDelay =
            Mathf.Max(
                0f,
                lookReleaseDelay);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.DrawWireSphere(
            transform.position,
            Mathf.Max(
                0.1f,
                attentionDistance));
    }
#endif
}

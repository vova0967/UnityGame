using UnityEngine;

/// <summary>
/// Процедурные IK-анимации использования предметов, уже находящихся в руке.
/// Работает ПОВЕРХ обычного Holding PlayerHandIKController:
/// сначала базовый контроллер выставляет HoldTarget, затем этот компонент
/// (execution order 250) временно переопределяет target кисти.
///
/// Текущие действия:
/// - Drink: поднести к DrinkUseTarget -> наклонить -> выдержать -> вернуть;
/// - Food: поднести к FoodUseTarget -> небольшой bite-наклон -> вернуть.
///
/// Списание порции происходит один раз на пике action-in.
/// </summary>
[DefaultExecutionOrder(250)]
[DisallowMultipleComponent]
public sealed class PlayerHandItemUseIKController : MonoBehaviour
{
    private enum UsePhase
    {
        None = 0,
        MoveToUse = 1,
        ActionIn = 2,
        ActionHold = 3,
        ActionOut = 4,
        ReturnToHold = 5
    }

    [Header("Ссылки")]
    [SerializeField]
    private PlayerHandIKController handIKController;

    [Header("Точки использования (children MainCamera)")]
    [SerializeField]
    private Transform drinkUseTarget;

    [SerializeField]
    private Transform foodUseTarget;

    [Header("Drink — настройки по умолчанию")]
    [SerializeField]
    private HandIKUseMotionSettings defaultDrinkMotion =
        default;

    [Header("Food — настройки по умолчанию")]
    [SerializeField]
    private HandIKUseMotionSettings defaultFoodMotion =
        default;

    [Header("Runtime Debug")]
    [SerializeField]
    private UsePhase phase = UsePhase.None;

    private ConsumableState activeConsumable;
    private GameObject activeHeldObject;
    private HandIKUseType activeUseType;
    private HandIKUseMotionSettings activeMotion;
    private float phaseElapsed;
    private bool consumeAttempted;
    private bool consumeSucceeded;

    public bool IsUsingItem => phase != UsePhase.None;
    public Transform DrinkUseTarget => drinkUseTarget;
    public Transform FoodUseTarget => foodUseTarget;
    public HandIKUseType ActiveUseType => activeUseType;
    public bool LastConsumeSucceeded => consumeSucceeded;

    private void Awake()
    {
        EnsureDefaultSettings();
        ResolveReferences();
        EnsureRuntimeTargets();
    }

    private void OnEnable()
    {
        EnsureDefaultSettings();
        ResolveReferences();
        EnsureRuntimeTargets();
    }

    private void OnDisable()
    {
        CancelUseImmediate();
    }

    private void Update()
    {
        if (!IsUsingItem)
        {
            return;
        }

        if (handIKController == null ||
            !handIKController.IsConfigured ||
            !handIKController.IsHoldingPhase ||
            activeConsumable == null ||
            activeHeldObject == null)
        {
            CancelUseImmediate();
            return;
        }

        TickUse(Time.deltaTime);
    }

    public void Configure(
        PlayerHandIKController newHandIKController,
        Transform newDrinkUseTarget,
        Transform newFoodUseTarget)
    {
        handIKController = newHandIKController;
        drinkUseTarget = newDrinkUseTarget;
        foodUseTarget = newFoodUseTarget;

        EnsureDefaultSettings();
        ResolveReferences();
    }

    /// <summary>
    /// Запустить процедурное употребление. Возвращает false, если предмет
    /// нельзя использовать сейчас. Сам ConsumableState.TryConsume()
    /// будет вызван позже — на пике глотка/укуса.
    /// </summary>
    public bool TryUseConsumable(
        ConsumableState consumable,
        GameObject heldObject)
    {
        if (IsUsingItem ||
            consumable == null ||
            consumable.IsEmpty ||
            heldObject == null)
        {
            return false;
        }

        ResolveReferences();
        EnsureRuntimeTargets();

        if (handIKController == null ||
            !handIKController.IsConfigured ||
            !handIKController.IsHoldingPhase)
        {
            return false;
        }

        HandUsableItem handItem =
            heldObject.GetComponent<HandUsableItem>();

        if (handItem == null)
        {
            handItem =
                heldObject.GetComponentInChildren<HandUsableItem>(true);
        }

        if (handItem == null)
        {
            return false;
        }

        HandIKUseType useType =
            handItem.ResolveUseType(consumable);

        Transform useTarget =
            ResolveUseTarget(useType);

        if (useType == HandIKUseType.None ||
            useTarget == null)
        {
            return false;
        }

        activeConsumable = consumable;
        activeHeldObject = heldObject;
        activeUseType = useType;
        activeMotion = ResolveMotion(handItem, useType);

        phase = UsePhase.MoveToUse;
        phaseElapsed = 0f;
        consumeAttempted = false;
        consumeSucceeded = false;

        return true;
    }

    public void CancelUseImmediate()
    {
        phase = UsePhase.None;
        phaseElapsed = 0f;
        activeConsumable = null;
        activeHeldObject = null;
        activeUseType = HandIKUseType.None;
        consumeAttempted = false;
    }

    private void TickUse(float deltaTime)
    {
        float remaining = Mathf.Max(0f, deltaTime);
        // Each phase has one successor. Carry the unused part of a long frame
        // through the sequence, including a zero-length hold.
        for (int step = 0; step < 5 && IsUsingItem; step++)
        {
            UsePhase previous = phase;
            switch (phase)
            {
                case UsePhase.MoveToUse:
                    TickMoveToUse(Advance(ref remaining, activeMotion.moveToUseDuration));
                    break;
                case UsePhase.ActionIn:
                    TickActionIn(Advance(ref remaining, activeMotion.actionInDuration));
                    break;
                case UsePhase.ActionHold:
                    TickActionHold(Advance(ref remaining, activeMotion.actionHoldDuration));
                    break;
                case UsePhase.ActionOut:
                    TickActionOut(Advance(ref remaining, activeMotion.actionOutDuration));
                    break;
                case UsePhase.ReturnToHold:
                    TickReturnToHold(Advance(ref remaining, activeMotion.returnToHoldDuration));
                    break;
                default:
                    return;
            }
            if (previous == phase)
                break;
        }
    }

    private void TickMoveToUse(float t)
    {
        GetHoldSocketPose(
            out Vector3 fromPosition,
            out Quaternion fromRotation);

        GetBaseUseSocketPose(
            out Vector3 toPosition,
            out Quaternion toRotation);

        ApplyInterpolatedPose(
            fromPosition,
            fromRotation,
            toPosition,
            toRotation,
            t);

        if (t >= 1f)
        {
            BeginPhase(UsePhase.ActionIn);
        }
    }

    private void TickActionIn(float t)
    {
        GetBaseUseSocketPose(
            out Vector3 fromPosition,
            out Quaternion fromRotation);

        GetActionSocketPose(
            out Vector3 toPosition,
            out Quaternion toRotation);

        ApplyInterpolatedPose(
            fromPosition,
            fromRotation,
            toPosition,
            toRotation,
            t);

        if (t < 1f)
        {
            return;
        }

        TryConsumeAtActionPeak();
        if (phase == UsePhase.ActionIn)
            BeginPhase(UsePhase.ActionHold);
    }

    private void TickActionHold(float t)
    {
        GetActionSocketPose(
            out Vector3 position,
            out Quaternion rotation);

        handIKController.ApplyExternalSocketTargetPose(
            position,
            rotation);

        if (t >= 1f)
            BeginPhase(UsePhase.ActionOut);
    }

    private void TickActionOut(float t)
    {
        GetActionSocketPose(
            out Vector3 fromPosition,
            out Quaternion fromRotation);

        GetBaseUseSocketPose(
            out Vector3 toPosition,
            out Quaternion toRotation);

        ApplyInterpolatedPose(
            fromPosition,
            fromRotation,
            toPosition,
            toRotation,
            t);

        if (t >= 1f)
        {
            BeginPhase(UsePhase.ReturnToHold);
        }
    }

    private void TickReturnToHold(float t)
    {
        GetBaseUseSocketPose(
            out Vector3 fromPosition,
            out Quaternion fromRotation);

        GetHoldSocketPose(
            out Vector3 toPosition,
            out Quaternion toRotation);

        ApplyInterpolatedPose(
            fromPosition,
            fromRotation,
            toPosition,
            toRotation,
            t);

        if (t < 1f)
        {
            return;
        }

        // Точно возвращаемся в исходную hold-pose и отдаём управление
        // обычному PlayerHandIKController со следующего кадра.
        handIKController.ApplyExternalSocketTargetPose(
            toPosition,
            toRotation);

        FinishUse();
    }

    private void TryConsumeAtActionPeak()
    {
        if (consumeAttempted)
        {
            return;
        }

        consumeAttempted = true;

        if (activeConsumable != null)
        {
            consumeSucceeded =
                activeConsumable.TryConsume();
        }
    }

    private void FinishUse()
    {
        phase = UsePhase.None;
        phaseElapsed = 0f;
        activeConsumable = null;
        activeHeldObject = null;
        activeUseType = HandIKUseType.None;
        consumeAttempted = false;
    }

    private float Advance(ref float remaining, float duration)
    {
        float t = HandMotion.Step(ref phaseElapsed, ref remaining, Mathf.Max(0f, duration));
        return HandMotion.Ease(t);
    }

    private void BeginPhase(UsePhase newPhase)
    {
        phase = newPhase;
        phaseElapsed = 0f;
    }

    private void ApplyInterpolatedPose(
        Vector3 fromPosition,
        Quaternion fromRotation,
        Vector3 toPosition,
        Quaternion toRotation,
        float t)
    {
        // Keep the bite/sip itself on the authored axis, close to the mouth.
        bool transfer = phase == UsePhase.MoveToUse || phase == UsePhase.ReturnToHold;
        Vector3 position = transfer
            ? HandMotion.Arc(fromPosition, toPosition, t, transform.right * 0.027f + transform.forward * 0.026f)
            : Vector3.Lerp(fromPosition, toPosition, t);
        handIKController.ApplyExternalSocketTargetPose(
            position,
            Quaternion.Slerp(
                fromRotation,
                toRotation,
                t));
    }

    private void GetHoldSocketPose(
        out Vector3 position,
        out Quaternion rotation)
    {
        Transform hold =
            handIKController.HandHoldTarget;

        if (hold != null)
        {
            position = handIKController.HoldPosition;
            rotation = hold.rotation;
            return;
        }

        Transform socket =
            handIKController.HandItemSocket;

        position = socket != null
            ? socket.position
            : transform.position;

        rotation = socket != null
            ? socket.rotation
            : transform.rotation;
    }

    private void GetBaseUseSocketPose(
        out Vector3 position,
        out Quaternion rotation)
    {
        Transform useTarget =
            ResolveUseTarget(activeUseType);

        if (useTarget == null)
        {
            GetHoldSocketPose(
                out position,
                out rotation);
            return;
        }

        position =
            useTarget.TransformPoint(
                activeMotion.useLocalPositionOffset);

        rotation =
            useTarget.rotation *
            Quaternion.Euler(
                activeMotion.useLocalEulerOffset);
    }

    private void GetActionSocketPose(
        out Vector3 position,
        out Quaternion rotation)
    {
        GetBaseUseSocketPose(
            out Vector3 basePosition,
            out Quaternion baseRotation);

        position =
            basePosition +
            baseRotation *
            activeMotion.actionLocalPositionOffset;

        rotation =
            baseRotation *
            Quaternion.Euler(
                activeMotion.actionLocalEulerOffset);
    }

    private Transform ResolveUseTarget(
        HandIKUseType useType)
    {
        switch (useType)
        {
            case HandIKUseType.Drink:
                return drinkUseTarget;

            case HandIKUseType.Food:
                return foodUseTarget;

            default:
                return null;
        }
    }

    private HandIKUseMotionSettings ResolveMotion(
        HandUsableItem handItem,
        HandIKUseType useType)
    {
        if (handItem != null &&
            handItem.OverrideUseMotion)
        {
            return handItem.CustomUseMotion;
        }

        return useType == HandIKUseType.Drink
            ? defaultDrinkMotion.Sanitized()
            : defaultFoodMotion.Sanitized();
    }

    private void ResolveReferences()
    {
        if (handIKController == null)
        {
            handIKController =
                GetComponent<PlayerHandIKController>();
        }

        if (drinkUseTarget == null)
        {
            drinkUseTarget =
                transform.Find("DrinkUseTarget");
        }

        if (foodUseTarget == null)
        {
            foodUseTarget =
                transform.Find("FoodUseTarget");
        }
    }

    private void EnsureRuntimeTargets()
    {
        if (drinkUseTarget == null)
        {
            drinkUseTarget =
                CreateRuntimeUseTarget(
                    "DrinkUseTarget",
                    true);
        }

        if (foodUseTarget == null)
        {
            foodUseTarget =
                CreateRuntimeUseTarget(
                    "FoodUseTarget",
                    false);
        }
    }

    private Transform CreateRuntimeUseTarget(
        string targetName,
        bool drink)
    {
        GameObject go =
            new GameObject(targetName);

        Transform target = go.transform;
        target.SetParent(transform, false);

        Vector3 holdLocal =
            new Vector3(0.18f, -0.24f, 0.38f);

        Quaternion holdRotation =
            Quaternion.identity;

        if (handIKController != null &&
            handIKController.HandHoldTarget != null &&
            handIKController.HandHoldTarget.parent == transform)
        {
            holdLocal =
                handIKController.HandHoldTarget.localPosition;

            holdRotation =
                handIKController.HandHoldTarget.localRotation;
        }

        if (drink)
        {
            target.localPosition =
                new Vector3(
                    holdLocal.x * 0.25f,
                    holdLocal.y + 0.14f,
                    Mathf.Max(0.16f, holdLocal.z - 0.16f));
        }
        else
        {
            target.localPosition =
                new Vector3(
                    holdLocal.x * 0.30f,
                    holdLocal.y + 0.11f,
                    Mathf.Max(0.18f, holdLocal.z - 0.12f));
        }

        target.localRotation = holdRotation;
        return target;
    }

    private void EnsureDefaultSettings()
    {
        if (defaultDrinkMotion.moveToUseDuration <= 0f)
        {
            defaultDrinkMotion =
                HandIKUseMotionSettings.CreateDrinkDefault();
        }

        if (defaultFoodMotion.moveToUseDuration <= 0f)
        {
            defaultFoodMotion =
                HandIKUseMotionSettings.CreateFoodDefault();
        }

        defaultDrinkMotion =
            defaultDrinkMotion.Sanitized();

        defaultFoodMotion =
            defaultFoodMotion.Sanitized();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        EnsureDefaultSettings();
    }

    private void OnDrawGizmosSelected()
    {
        if (drinkUseTarget != null)
        {
            Gizmos.DrawWireSphere(
                drinkUseTarget.position,
                0.04f);
        }

        if (foodUseTarget != null)
        {
            Gizmos.DrawWireCube(
                foodUseTarget.position,
                Vector3.one * 0.06f);
        }
    }
#endif
}

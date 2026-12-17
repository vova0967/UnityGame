using System;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Управляет взаимодействием существующей руки ПОЛНОЙ модели персонажа.
///
/// В проекте используется:
/// - одна модель персонажа;
/// - один Skeleton;
/// - один Animator;
/// - отдельный Animator Layer + Avatar Mask для взаимодействия рукой.
///
/// Контроллер остаётся на камере, потому что HandTransferPoint связан с камерой,
/// но Animator и RightHand принадлежат основной модели персонажа.
/// </summary>
[DisallowMultipleComponent]
public sealed class FirstPersonHandController : MonoBehaviour
{
    public enum HandVisualState
    {
        Hidden = 0,
        Reaching = 1,
        Holding = 2,
        Releasing = 3
    }

    [Header("ОСНОВНАЯ модель персонажа")]
    [FormerlySerializedAs("handAnimator")]
    [SerializeField]
    private Animator characterAnimator;

    [Tooltip(
        "Настоящая кость правой кисти основной модели персонажа. " +
        "Для Humanoid определяется автоматически."
    )]
    [SerializeField]
    private Transform rightHandBone;

    [Tooltip(
        "Socket предмета. Должен быть дочерним настоящей RightHand."
    )]
    [SerializeField]
    private Transform handItemSocket;

    [Header("Точка передачи у камеры")]
    [Tooltip(
        "Фиксированная точка перед камерой, куда телекинез подаёт предмет перед захватом."
    )]
    [SerializeField]
    private Transform handTransferPoint;

    [SerializeField]
    private Vector3 defaultTransferLocalPosition =
        new Vector3(0.12f, -0.08f, 0.68f);

    [SerializeField]
    private Vector3 defaultTransferLocalEuler =
        Vector3.zero;

    [Header("Socket в кисти")]
    [SerializeField]
    private Vector3 defaultHandSocketLocalPosition =
        Vector3.zero;

    [SerializeField]
    private Vector3 defaultHandSocketLocalEuler =
        Vector3.zero;

    [Header("Animator Layer")]
    [SerializeField]
    private string interactionLayerName =
        "Hand Interaction";

    [Header("Animator Parameters")]
    [SerializeField]
    private string reachTriggerName =
        "Reach";

    [SerializeField]
    private string releaseTriggerName =
        "Release";

    [SerializeField]
    private string handPoseIntName =
        "HandPose";

    [Header("Синхронизация взаимодействия")]
    [Tooltip(
        "ON — рекомендуемый режим для текущей RigBuilder/TwoBoneIK системы. " +
        "Моменты Grab/Release определяет PlayerHandIKController по фактическому достижению IK-целей. " +
        "Animation Events в клипах тогда игнорируются."
    )]
    [SerializeField]
    private bool useIKDrivenInteractionEvents = true;

    [Header("Fallback, если IK-драйвер временно не используется")]
    [Tooltip(
        "Временный тестовый режим. Используйте только если IK-драйвер выключен " +
        "и Animation Events ещё не настроены."
    )]
    [SerializeField]
    private bool useFallbackAnimationEvents = false;

    [SerializeField, Min(0.01f)]
    private float fallbackGrabDelay =
        0.35f;

    [SerializeField, Min(0.01f)]
    private float fallbackReachFinishedDelay =
        0.65f;

    [SerializeField, Min(0.01f)]
    private float fallbackReleaseItemDelay =
        0.35f;

    [SerializeField, Min(0.01f)]
    private float fallbackReleaseFinishedDelay =
        0.65f;

    private HandVisualState state =
        HandVisualState.Hidden;

    private float stateTimer;
    private bool grabEventSent;
    private bool releaseItemEventSent;
    private bool stateFinishedEventSent;

    public Animator CharacterAnimator =>
        characterAnimator;

    // Совместимость с предыдущим v1.7.
    public Animator HandAnimator =>
        characterAnimator;

    public Transform RightHandBone =>
        rightHandBone;

    public Transform HandItemSocket =>
        handItemSocket;

    public Transform HandTransferPoint =>
        handTransferPoint;

    public HandVisualState State =>
        state;

    public bool UseIKDrivenInteractionEvents =>
        useIKDrivenInteractionEvents;

    public bool UseFallbackAnimationEvents =>
        useFallbackAnimationEvents;

    public int InteractionLayerIndex =>
        characterAnimator != null
            ? characterAnimator.GetLayerIndex(
                interactionLayerName)
            : -1;

    public bool IsHidden =>
        state == HandVisualState.Hidden;

    public bool IsReaching =>
        state == HandVisualState.Reaching;

    public bool IsHolding =>
        state == HandVisualState.Holding;

    public bool IsReleasing =>
        state == HandVisualState.Releasing;

    public event Action GrabItemRequested;
    public event Action ReachFinished;
    public event Action ReleaseItemRequested;
    public event Action ReleaseFinished;

    private void Awake()
    {
        TryAutoResolveCharacterRig();
        EnsureRig();
    }

    private void Update()
    {
        TickFallbacks(
            Time.deltaTime);
    }

    [ContextMenu("Player Hand/Try Auto Resolve Character Rig")]
    public void TryAutoResolveCharacterRig()
    {
        if (characterAnimator == null)
        {
            TestCharecterController player =
                GetComponentInParent<
                    TestCharecterController>();

            if (player == null)
            {
                player =
                    FindAnyObjectByType<
                        TestCharecterController>();
            }

            if (player != null)
            {
                characterAnimator =
                    player.animator;

                if (characterAnimator == null)
                {
                    characterAnimator =
                        player.GetComponentInChildren<
                            Animator>(true);
                }
            }
        }

        if (characterAnimator != null &&
            rightHandBone == null &&
            characterAnimator.isHuman)
        {
            rightHandBone =
                characterAnimator.GetBoneTransform(
                    HumanBodyBones.RightHand);
        }

        EnsureRig();
    }

    public void ConfigureCharacterRig(
        Animator animator,
        Transform rightHand)
    {
        characterAnimator =
            animator;

        if (rightHand != null)
        {
            rightHandBone =
                rightHand;
        }
        else if (characterAnimator != null &&
                 characterAnimator.isHuman)
        {
            rightHandBone =
                characterAnimator.GetBoneTransform(
                    HumanBodyBones.RightHand);
        }

        EnsureRig();
    }

    [ContextMenu("Player Hand/Ensure Rig")]
    public void EnsureRig()
    {
        EnsureTransferPoint();

        if (rightHandBone != null)
        {
            EnsureHandSocket();
        }
    }

    private void EnsureTransferPoint()
    {
        if (handTransferPoint == null)
        {
            Transform existing =
                transform.Find(
                    "HandTransferPoint");

            if (existing != null)
            {
                handTransferPoint =
                    existing;
            }
            else
            {
                GameObject go =
                    new GameObject(
                        "HandTransferPoint");

                handTransferPoint =
                    go.transform;

                handTransferPoint.SetParent(
                    transform,
                    false);

                handTransferPoint.localPosition =
                    defaultTransferLocalPosition;

                handTransferPoint.localRotation =
                    Quaternion.Euler(
                        defaultTransferLocalEuler);
            }
        }
        else if (handTransferPoint.parent !=
                 transform)
        {
            handTransferPoint.SetParent(
                transform,
                true);
        }
    }

    private void EnsureHandSocket()
    {
        if (rightHandBone == null)
        {
            return;
        }

        if (handItemSocket == null)
        {
            Transform existing =
                FindDeepChild(
                    rightHandBone,
                    "HandItemSocket");

            if (existing == null)
            {
                // Подхватываем socket, созданный старым v1.7 под камерой.
                existing =
                    FindDeepChild(
                        transform,
                        "HandItemSocket");
            }

            if (existing != null)
            {
                handItemSocket =
                    existing;
            }
            else
            {
                GameObject go =
                    new GameObject(
                        "HandItemSocket");

                handItemSocket =
                    go.transform;
            }
        }

        if (handItemSocket.parent !=
            rightHandBone)
        {
            handItemSocket.SetParent(
                rightHandBone,
                false);

            handItemSocket.localPosition =
                defaultHandSocketLocalPosition;

            handItemSocket.localRotation =
                Quaternion.Euler(
                    defaultHandSocketLocalEuler);
        }
    }

    [ContextMenu("Player Hand/Bind Socket To Character Right Hand")]
    public void BindSocketToRightHand()
    {
        TryAutoResolveCharacterRig();

        if (rightHandBone == null)
        {
            return;
        }

        EnsureHandSocket();
    }

    [ContextMenu("Player Hand/Apply Default Transfer Position")]
    public void ApplyDefaultTransferPosition()
    {
        EnsureTransferPoint();

        handTransferPoint.localPosition =
            defaultTransferLocalPosition;

        handTransferPoint.localRotation =
            Quaternion.Euler(
                defaultTransferLocalEuler);
    }

    public bool BeginReach(
        HandPoseType pose)
    {
        if (state !=
            HandVisualState.Hidden)
        {
            return false;
        }

        TryAutoResolveCharacterRig();

        state =
            HandVisualState.Reaching;

        ResetStateTimer();
        SetInteractionLayerWeight(1f);
        SetPoseParameter(pose);

        // Анимация теперь является визуальным слоем.
        // Даже если Trigger/Layer/Clip ещё не настроены, IK и игровая логика
        // всё равно должны продолжить переход в руку.
        if (CanPlayInteractionTrigger(
                reachTriggerName))
        {
            FireTrigger(
                reachTriggerName);
        }

        return true;
    }

    public bool BeginRelease()
    {
        if (state !=
            HandVisualState.Holding)
        {
            return false;
        }

        state =
            HandVisualState.Releasing;

        ResetStateTimer();
        SetInteractionLayerWeight(1f);

        // Release-анимация опциональна для механики.
        if (CanPlayInteractionTrigger(
                releaseTriggerName))
        {
            FireTrigger(
                releaseTriggerName);
        }

        return true;
    }

    public void AnimationEventGrabItem()
    {
        if (useIKDrivenInteractionEvents)
        {
            return;
        }

        SendGrabEvent();
    }

    public void AnimationEventReachFinished()
    {
        if (useIKDrivenInteractionEvents)
        {
            return;
        }

        SendReachFinishedEvent();
    }

    public void AnimationEventReleaseItem()
    {
        if (useIKDrivenInteractionEvents)
        {
            return;
        }

        SendReleaseItemEvent();
    }

    public void AnimationEventReleaseFinished()
    {
        if (useIKDrivenInteractionEvents)
        {
            return;
        }

        SendReleaseFinishedEvent();
    }

    /// <summary>
    /// Вызывается PlayerHandIKController, когда кисть ФАКТИЧЕСКИ пришла
    /// к HandTransferPoint.
    /// </summary>
    public void NotifyIKGrabReached()
    {
        SendGrabEvent();
    }

    /// <summary>
    /// Вызывается, когда IK закончил перевод руки в HandHoldTarget.
    /// После этого HeldObjectController получает настоящий режим Hand.
    /// </summary>
    public void NotifyIKHoldReached()
    {
        SendReachFinishedEvent();
    }

    /// <summary>
    /// Вызывается, когда IK вернул кисть в HandTransferPoint.
    /// </summary>
    public void NotifyIKReleaseReached()
    {
        SendReleaseItemEvent();
    }

    /// <summary>
    /// Вызывается после ухода влияния IK в конце Release.
    /// </summary>
    public void NotifyIKReleaseFinished()
    {
        SendReleaseFinishedEvent();
    }

    /// <summary>
    /// Вызывается, когда удерживаемый предмет исчез/был уничтожен извне
    /// (например, последняя порция еды уничтожила объект).
    ///
    /// Если рука уже находится в Holding, запускаем нормальный Release,
    /// чтобы Animator и IK штатно вышли из Hold. Если нормальный Release
    /// невозможен, выполняем жёсткий визуальный сброс.
    /// </summary>
    public void NotifyHeldObjectLost()
    {
        if (state ==
            HandVisualState.Holding)
        {
            if (BeginRelease())
            {
                return;
            }
        }

        if (state ==
            HandVisualState.Releasing)
        {
            return;
        }

        ForceHidden();
    }

    /// <summary>
    /// Полная модель персонажа никогда не выключается.
    /// Сбрасывается только состояние hand interaction.
    /// </summary>
    public void ForceHidden()
    {
        state =
            HandVisualState.Hidden;

        stateTimer = 0f;
        grabEventSent = false;
        releaseItemEventSent = false;
        stateFinishedEventSent = false;

        ResetTriggerIfExists(
            reachTriggerName);

        ResetTriggerIfExists(
            releaseTriggerName);

        // Zero weight hides the arm but cannot exit Hold. Return the masked layer
        // to Empty as well, so the next pickup can consume Reach immediately.
        SetInteractionLayerWeight(0f);
        if (Application.isPlaying && characterAnimator && characterAnimator.isInitialized)
        {
            int layer = InteractionLayerIndex;
            int empty = Animator.StringToHash(interactionLayerName + ".Empty");
            if (layer >= 0 && characterAnimator.HasState(layer, empty))
                characterAnimator.Play(empty, layer, 0f);
        }
    }

    private PlayerHandIKController ikDriver;

    private void TickFallbacks(
        float deltaTime)
    {
        if (state == HandVisualState.Hidden || state == HandVisualState.Holding)
            return;

        if (useIKDrivenInteractionEvents)
        {
            // Keep the transfer alive if no driver can send its completion events.
            if (ikDriver == null)
                TryGetComponent(out ikDriver);
            if (ikDriver != null && ikDriver.isActiveAndEnabled && ikDriver.IsConfigured)
                return;
        }
        else if (!useFallbackAnimationEvents)
        {
            return;
        }

        stateTimer +=
            Mathf.Max(
                0f,
                deltaTime);

        if (state ==
            HandVisualState.Reaching)
        {
            if (!grabEventSent &&
                stateTimer >=
                fallbackGrabDelay)
            {
                SendGrabEvent();
            }

            if (!stateFinishedEventSent &&
                stateTimer >=
                fallbackReachFinishedDelay)
            {
                SendReachFinishedEvent();
            }
        }
        else if (state ==
                 HandVisualState.Releasing)
        {
            if (!releaseItemEventSent &&
                stateTimer >=
                fallbackReleaseItemDelay)
            {
                SendReleaseItemEvent();
            }

            if (!stateFinishedEventSent &&
                stateTimer >=
                fallbackReleaseFinishedDelay)
            {
                SendReleaseFinishedEvent();
            }
        }
    }

    private void SendGrabEvent()
    {
        if (state !=
                HandVisualState.Reaching ||
            grabEventSent)
        {
            return;
        }

        grabEventSent = true;
        GrabItemRequested?.Invoke();
    }

    private void SendReachFinishedEvent()
    {
        if (state !=
                HandVisualState.Reaching ||
            stateFinishedEventSent)
        {
            return;
        }

        if (!grabEventSent)
        {
            SendGrabEvent();
        }

        stateFinishedEventSent =
            true;

        state =
            HandVisualState.Holding;

        ReachFinished?.Invoke();
    }

    private void SendReleaseItemEvent()
    {
        if (state !=
                HandVisualState.Releasing ||
            releaseItemEventSent)
        {
            return;
        }

        releaseItemEventSent =
            true;

        ReleaseItemRequested?.Invoke();
    }

    private void SendReleaseFinishedEvent()
    {
        if (state !=
                HandVisualState.Releasing ||
            stateFinishedEventSent)
        {
            return;
        }

        if (!releaseItemEventSent)
        {
            SendReleaseItemEvent();
        }

        stateFinishedEventSent =
            true;

        state =
            HandVisualState.Hidden;

        // Release завершён: Hand Interaction больше не должен продолжать
        // влиять на скелет. Это также страхует от зависания Animator в Hold.
        SetInteractionLayerWeight(0f);

        ReleaseFinished?.Invoke();
    }

    private void ResetStateTimer()
    {
        stateTimer = 0f;
        grabEventSent = false;
        releaseItemEventSent = false;
        stateFinishedEventSent = false;
    }

    private bool CanPlayInteractionTrigger(
        string triggerName)
    {
        if (characterAnimator == null)
        {
            return false;
        }

        int layerIndex =
            characterAnimator.GetLayerIndex(
                interactionLayerName);

        if (layerIndex < 0)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(
                triggerName))
        {
            return false;
        }

        int hash =
            Animator.StringToHash(
                triggerName);

        return HasParameter(
            hash,
            AnimatorControllerParameterType.Trigger);
    }

    private void SetInteractionLayerWeight(
        float weight)
    {
        if (characterAnimator == null)
        {
            return;
        }

        int index =
            characterAnimator.GetLayerIndex(
                interactionLayerName);

        if (index >= 0)
        {
            characterAnimator.SetLayerWeight(
                index,
                Mathf.Clamp01(weight));
        }
    }

    private void SetPoseParameter(
        HandPoseType pose)
    {
        if (characterAnimator == null ||
            string.IsNullOrWhiteSpace(
                handPoseIntName))
        {
            return;
        }

        int hash =
            Animator.StringToHash(
                handPoseIntName);

        if (HasParameter(
                hash,
                AnimatorControllerParameterType.Int))
        {
            characterAnimator.SetInteger(
                hash,
                (int)pose);
        }
    }

    private void FireTrigger(
        string parameterName)
    {
        if (characterAnimator == null ||
            string.IsNullOrWhiteSpace(
                parameterName))
        {
            return;
        }

        int hash =
            Animator.StringToHash(
                parameterName);

        if (HasParameter(
                hash,
                AnimatorControllerParameterType.Trigger))
        {
            characterAnimator.SetTrigger(
                hash);
        }
    }

    private void ResetTriggerIfExists(
        string parameterName)
    {
        if (characterAnimator == null ||
            string.IsNullOrWhiteSpace(
                parameterName))
        {
            return;
        }

        int hash =
            Animator.StringToHash(
                parameterName);

        if (HasParameter(
                hash,
                AnimatorControllerParameterType.Trigger))
        {
            characterAnimator.ResetTrigger(
                hash);
        }
    }

    private bool HasParameter(
        int hash,
        AnimatorControllerParameterType type)
    {
        if (characterAnimator == null)
        {
            return false;
        }

        AnimatorControllerParameter[] parameters =
            characterAnimator.parameters;

        for (int i = 0;
             i < parameters.Length;
             i++)
        {
            if (parameters[i].nameHash ==
                    hash &&
                parameters[i].type ==
                    type)
            {
                return true;
            }
        }

        return false;
    }

    private static Transform FindDeepChild(
        Transform root,
        string targetName)
    {
        if (root == null)
        {
            return null;
        }

        for (int i = 0;
             i < root.childCount;
             i++)
        {
            Transform child =
                root.GetChild(i);

            if (child.name ==
                targetName)
            {
                return child;
            }

            Transform result =
                FindDeepChild(
                    child,
                    targetName);

            if (result != null)
            {
                return result;
            }
        }

        return null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        fallbackGrabDelay =
            Mathf.Max(
                0.01f,
                fallbackGrabDelay);

        fallbackReachFinishedDelay =
            Mathf.Max(
                fallbackGrabDelay,
                fallbackReachFinishedDelay);

        fallbackReleaseItemDelay =
            Mathf.Max(
                0.01f,
                fallbackReleaseItemDelay);

        fallbackReleaseFinishedDelay =
            Mathf.Max(
                fallbackReleaseItemDelay,
                fallbackReleaseFinishedDelay);
    }

    private void OnDrawGizmosSelected()
    {
        if (handTransferPoint != null)
        {
            Gizmos.DrawWireSphere(
                handTransferPoint.position,
                0.035f);
        }

        if (handItemSocket != null)
        {
            Gizmos.DrawWireSphere(
                handItemSocket.position,
                0.025f);
        }

        if (handTransferPoint != null &&
            handItemSocket != null)
        {
            Gizmos.DrawLine(
                handTransferPoint.position,
                handItemSocket.position);
        }
    }
#endif
}

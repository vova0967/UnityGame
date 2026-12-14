using UnityEngine;
using UnityEngine.Animations.Rigging;

/// <summary>
/// IK-контроллер правой руки для уже существующего RigBuilder персонажа.
///
/// В проекте сначала вычисляется существующий CameraBodyRig/spineMove,
/// затем отдельный RightHandInteractionRig точно доводит правую кисть.
///
/// Важно:
/// TwoBoneIK Target управляет костью RightHand, но игровые предметы
/// привязываются к HandItemSocket. Поэтому контроллер вычисляет такой pose
/// кости кисти, при котором HandItemSocket совпадает с нужной точкой:
/// - HandTransferPoint во время захвата/отпускания;
/// - HandHoldTarget во время удержания.
/// </summary>
[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class PlayerHandIKController : MonoBehaviour
{
    private enum IKPhase
    {
        Idle = 0,
        ReachToTransfer = 1,
        WaitingForGrab = 2,
        MoveToHold = 3,
        Holding = 4,
        MoveToRelease = 5,
        WaitingForRelease = 6,
        FadeOut = 7
    }

    [Header("Основная система руки")]
    [SerializeField]
    private FirstPersonHandController handController;

    [Header("Animation Rigging")]
    [SerializeField]
    private Rig handInteractionRig;

    [SerializeField]
    private TwoBoneIKConstraint rightArmIK;

    [Header("Кости")]
    [SerializeField]
    private Transform rightUpperArm;

    [SerializeField]
    private Transform rightLowerArm;

    [SerializeField]
    private Transform rightHandBone;

    [SerializeField]
    private Transform handItemSocket;

    [Header("IK Targets")]
    [Tooltip("Фактический Target компонента TwoBoneIKConstraint.")]
    [SerializeField]
    private Transform rightHandIKTarget;

    [SerializeField]
    private Transform rightElbowHint;

    [Tooltip("Точка встречи руки и предмета. Остаётся дочерней камеры.")]
    [SerializeField]
    private Transform handTransferPoint;

    [Tooltip("Точка постоянного удержания предмета перед камерой.")]
    [SerializeField]
    private Transform handHoldTarget;

    [Header("Скорость IK")]
    [Tooltip(
        "За сколько секунд IK полностью доводит руку к HandTransferPoint " +
        "после старта Reach."
    )]
    [SerializeField, Min(0.01f)]
    private float reachToTransferDuration = 0.28f;

    [Tooltip(
        "После GrabItem рука вместе с предметом перемещается " +
        "от HandTransferPoint к HandHoldTarget."
    )]
    [SerializeField, Min(0.01f)]
    private float grabToHoldDuration = 0.25f;

    [Tooltip(
        "После старта Release рука перемещается " +
        "от HandHoldTarget обратно к HandTransferPoint."
    )]
    [SerializeField, Min(0.01f)]
    private float holdToReleaseDuration = 0.28f;

    [Tooltip(
        "После ReleaseItem влияние IK плавно уходит, " +
        "а Release-анимация возвращает руку в обычную позу."
    )]
    [SerializeField, Min(0.01f)]
    private float releaseFadeOutDuration = 0.20f;

    [Header("Rotation")]
    [SerializeField]
    private bool followTargetRotation = true;

    [Header("Runtime Debug")]
    [SerializeField]
    private IKPhase phase = IKPhase.Idle;

    private FirstPersonHandController.HandVisualState previousHandState;

    private Vector3 transitionStartPosition;
    private Quaternion transitionStartRotation;
    private float transitionElapsed;

    private bool subscribed;

    public Rig HandInteractionRig => handInteractionRig;
    public TwoBoneIKConstraint RightArmIK => rightArmIK;
    public Transform RightHandIKTarget => rightHandIKTarget;
    public Transform RightElbowHint => rightElbowHint;
    public Transform HandHoldTarget => handHoldTarget;
    public Transform HandTransferPoint => handTransferPoint;
    public Transform HandItemSocket => handItemSocket;
    public bool IsHoldingPhase => phase == IKPhase.Holding;

    public bool IsConfigured =>
        handController != null &&
        handInteractionRig != null &&
        rightArmIK != null &&
        rightUpperArm != null &&
        rightLowerArm != null &&
        rightHandBone != null &&
        handItemSocket != null &&
        rightHandIKTarget != null &&
        handTransferPoint != null &&
        handHoldTarget != null;

    private void OnEnable()
    {
        ResolveReferences();
        EnsureIKTargetOutsideCameraHierarchy();
        Subscribe();

        previousHandState =
            handController != null
                ? handController.State
                : FirstPersonHandController.HandVisualState.Hidden;

        if (handController == null ||
            handController.State ==
                FirstPersonHandController.HandVisualState.Hidden)
        {
            ResetIKImmediate();
        }
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void Update()
    {
        ResolveReferences();

        if (!IsConfigured)
        {
            return;
        }

        DetectHandStateChange();
        TickIK(Time.deltaTime);
    }

    public void Configure(
        FirstPersonHandController newHandController,
        Rig newRig,
        TwoBoneIKConstraint newRightArmIK,
        Transform upperArm,
        Transform lowerArm,
        Transform handBone,
        Transform socket,
        Transform ikTarget,
        Transform elbowHint,
        Transform transferPoint,
        Transform holdTarget)
    {
        Unsubscribe();

        handController = newHandController;
        handInteractionRig = newRig;
        rightArmIK = newRightArmIK;

        rightUpperArm = upperArm;
        rightLowerArm = lowerArm;
        rightHandBone = handBone;
        handItemSocket = socket;

        rightHandIKTarget = ikTarget;
        rightElbowHint = elbowHint;
        handTransferPoint = transferPoint;
        handHoldTarget = holdTarget;

        ResolveReferences();
        EnsureIKTargetOutsideCameraHierarchy();
        Subscribe();
        ResetIKImmediate();
    }

    [ContextMenu("Hand IK/Reset IK")]
    public void ResetIKImmediate()
    {
        phase = IKPhase.Idle;
        transitionElapsed = 0f;

        if (rightHandBone != null &&
            rightHandIKTarget != null)
        {
            rightHandIKTarget.SetPositionAndRotation(
                rightHandBone.position,
                rightHandBone.rotation);
        }

        if (rightArmIK != null)
        {
            rightArmIK.weight = 1f;
        }

        if (handInteractionRig != null)
        {
            handInteractionRig.weight = 0f;
        }
    }

    [ContextMenu("Hand IK/Snap Target To Transfer")]
    public void DebugSnapToTransfer()
    {
        if (!IsConfigured)
        {
            return;
        }

        SetIKTargetForSocketAnchor(
            handTransferPoint);

        handInteractionRig.weight = 1f;
    }

    [ContextMenu("Hand IK/Snap Target To Hold")]
    public void DebugSnapToHold()
    {
        if (!IsConfigured)
        {
            return;
        }

        SetIKTargetForSocketAnchor(
            handHoldTarget);

        handInteractionRig.weight = 1f;
    }

    private void ResolveReferences()
    {
        if (handController == null)
        {
            handController =
                GetComponent<
                    FirstPersonHandController>();
        }

        if (handController != null)
        {
            if (rightHandBone == null)
            {
                rightHandBone =
                    handController.RightHandBone;
            }

            if (handItemSocket == null)
            {
                handItemSocket =
                    handController.HandItemSocket;
            }

            if (handTransferPoint == null)
            {
                handTransferPoint =
                    handController.HandTransferPoint;
            }
        }
    }

    /// <summary>
    /// RightHandIKTarget не должен быть дочерним MainCamera.
    /// Камера в этом проекте меняет position в LateUpdate по HeadBone,
    /// то есть camera-child target смещался уже ПОСЛЕ вычисления RigBuilder
    /// и создавал однокадровое догоняние/дрожание руки.
    ///
    /// HandTransferPoint и HandHoldTarget остаются под камерой как
    /// пользовательские точки-настройки. Сам вычисляемый IK target
    /// переносится под RightHandInteractionRig с сохранением world pose.
    /// </summary>
    private void EnsureIKTargetOutsideCameraHierarchy()
    {
        if (rightHandIKTarget == null ||
            handInteractionRig == null)
        {
            return;
        }

        Transform rigTransform =
            handInteractionRig.transform;

        if (rightHandIKTarget.parent ==
            rigTransform)
        {
            return;
        }

        // Контроллер находится на MainCamera. Если target всё ещё
        // является дочерним камеры (или её дочернего объекта),
        // переносим его из LateUpdate-иерархии.
        if (rightHandIKTarget.IsChildOf(
                transform))
        {
            rightHandIKTarget.SetParent(
                rigTransform,
                true);
        }
    }

    private void Subscribe()
    {
        if (subscribed ||
            handController == null)
        {
            return;
        }

        handController.GrabItemRequested +=
            HandleGrabItem;

        handController.ReachFinished +=
            HandleReachFinished;

        handController.ReleaseItemRequested +=
            HandleReleaseItem;

        handController.ReleaseFinished +=
            HandleReleaseFinished;

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed ||
            handController == null)
        {
            subscribed = false;
            return;
        }

        handController.GrabItemRequested -=
            HandleGrabItem;

        handController.ReachFinished -=
            HandleReachFinished;

        handController.ReleaseItemRequested -=
            HandleReleaseItem;

        handController.ReleaseFinished -=
            HandleReleaseFinished;

        subscribed = false;
    }

    private void DetectHandStateChange()
    {
        FirstPersonHandController.HandVisualState current =
            handController.State;

        if (current == previousHandState)
        {
            return;
        }

        FirstPersonHandController.HandVisualState old =
            previousHandState;

        previousHandState = current;

        if (current ==
            FirstPersonHandController.HandVisualState.Reaching)
        {
            BeginReachIK();
        }
        else if (current ==
                 FirstPersonHandController.HandVisualState.Releasing)
        {
            BeginReleaseIK();
        }
        else if (current ==
                 FirstPersonHandController.HandVisualState.Holding &&
                 phase != IKPhase.MoveToHold)
        {
            EnterHolding();
        }
        else if (current ==
                 FirstPersonHandController.HandVisualState.Hidden &&
                 old !=
                 FirstPersonHandController.HandVisualState.Hidden)
        {
            ResetIKImmediate();
        }
    }

    private void BeginReachIK()
    {
        if (!IsConfigured)
        {
            return;
        }

        phase =
            IKPhase.ReachToTransfer;

        transitionElapsed = 0f;

        transitionStartPosition =
            rightHandBone.position;

        transitionStartRotation =
            rightHandBone.rotation;

        rightHandIKTarget.SetPositionAndRotation(
            transitionStartPosition,
            transitionStartRotation);

        rightArmIK.weight = 1f;
        handInteractionRig.weight = 0f;
    }

    private void HandleGrabItem()
    {
        if (!IsConfigured)
        {
            return;
        }

        // В кадре GrabItem кисть должна быть точно в точке передачи.
        SetIKTargetForSocketAnchor(
            handTransferPoint);

        handInteractionRig.weight = 1f;

        phase =
            IKPhase.MoveToHold;

        transitionElapsed = 0f;

        transitionStartPosition =
            rightHandIKTarget.position;

        transitionStartRotation =
            rightHandIKTarget.rotation;
    }

    private void HandleReachFinished()
    {
        if (!IsConfigured)
        {
            return;
        }

        EnterHolding();
    }

    private void EnterHolding()
    {
        phase =
            IKPhase.Holding;

        transitionElapsed = 0f;

        SetIKTargetForSocketAnchor(
            handHoldTarget);

        handInteractionRig.weight = 1f;
    }

    private void BeginReleaseIK()
    {
        if (!IsConfigured)
        {
            return;
        }

        phase =
            IKPhase.MoveToRelease;

        transitionElapsed = 0f;

        transitionStartPosition =
            rightHandIKTarget.position;

        transitionStartRotation =
            rightHandIKTarget.rotation;

        handInteractionRig.weight = 1f;
    }

    private void HandleReleaseItem()
    {
        if (!IsConfigured)
        {
            return;
        }

        // В кадре ReleaseItem кисть снова должна точно прийти в TransferPoint.
        SetIKTargetForSocketAnchor(
            handTransferPoint);

        phase =
            IKPhase.FadeOut;

        transitionElapsed = 0f;

        handInteractionRig.weight = 1f;
    }

    private void HandleReleaseFinished()
    {
        ResetIKImmediate();
    }

    private void TickIK(
        float deltaTime)
    {
        switch (phase)
        {
            case IKPhase.Idle:
                handInteractionRig.weight = 0f;
                break;

            case IKPhase.ReachToTransfer:
                TickReachToTransfer(
                    deltaTime);
                break;

            case IKPhase.WaitingForGrab:
                SetIKTargetForSocketAnchor(
                    handTransferPoint);

                handInteractionRig.weight = 1f;
                break;

            case IKPhase.MoveToHold:
                TickMoveToAnchor(
                    handHoldTarget,
                    grabToHoldDuration,
                    IKPhase.Holding,
                    deltaTime);
                break;

            case IKPhase.Holding:
                SetIKTargetForSocketAnchor(
                    handHoldTarget);

                handInteractionRig.weight = 1f;
                break;

            case IKPhase.MoveToRelease:
                TickMoveToAnchor(
                    handTransferPoint,
                    holdToReleaseDuration,
                    IKPhase.WaitingForRelease,
                    deltaTime);
                break;

            case IKPhase.WaitingForRelease:
                SetIKTargetForSocketAnchor(
                    handTransferPoint);

                handInteractionRig.weight = 1f;
                break;

            case IKPhase.FadeOut:
                TickFadeOut(
                    deltaTime);
                break;
        }
    }

    private void TickReachToTransfer(
        float deltaTime)
    {
        transitionElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float t =
            Mathf.Clamp01(
                transitionElapsed /
                Mathf.Max(
                    0.01f,
                    reachToTransferDuration));

        float smooth =
            Mathf.SmoothStep(
                0f,
                1f,
                t);

        CalculateDesiredHandBonePose(
            handTransferPoint,
            out Vector3 endPosition,
            out Quaternion endRotation);

        rightHandIKTarget.position =
            Vector3.Lerp(
                transitionStartPosition,
                endPosition,
                smooth);

        rightHandIKTarget.rotation =
            Quaternion.Slerp(
                transitionStartRotation,
                endRotation,
                smooth);

        handInteractionRig.weight =
            smooth;

        if (t >= 1f)
        {
            phase =
                IKPhase.WaitingForGrab;

            SetIKTargetForSocketAnchor(
                handTransferPoint);

            handInteractionRig.weight = 1f;

            // IK реально пришёл к точке передачи —
            // это и есть правильный момент захвата.
            if (handController != null &&
                handController.UseIKDrivenInteractionEvents)
            {
                handController.NotifyIKGrabReached();
            }
        }
    }

    private void TickMoveToAnchor(
        Transform socketAnchor,
        float duration,
        IKPhase completedPhase,
        float deltaTime)
    {
        transitionElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float t =
            Mathf.Clamp01(
                transitionElapsed /
                Mathf.Max(
                    0.01f,
                    duration));

        float smooth =
            Mathf.SmoothStep(
                0f,
                1f,
                t);

        CalculateDesiredHandBonePose(
            socketAnchor,
            out Vector3 endPosition,
            out Quaternion endRotation);

        rightHandIKTarget.position =
            Vector3.Lerp(
                transitionStartPosition,
                endPosition,
                smooth);

        rightHandIKTarget.rotation =
            Quaternion.Slerp(
                transitionStartRotation,
                endRotation,
                smooth);

        handInteractionRig.weight = 1f;

        if (t < 1f)
        {
            return;
        }

        phase = completedPhase;

        SetIKTargetForSocketAnchor(
            socketAnchor);

        if (completedPhase ==
            IKPhase.Holding)
        {
            handInteractionRig.weight = 1f;

            // Рука вместе с предметом реально пришла в HoldTarget.
            // С этого момента CameraRayManager должен считать предмет
            // находящимся в руке и разрешать E.
            if (handController != null &&
                handController.UseIKDrivenInteractionEvents)
            {
                handController.NotifyIKHoldReached();
            }
        }
        else if (completedPhase ==
                 IKPhase.WaitingForRelease)
        {
            // Рука реально вернулась к TransferPoint.
            if (handController != null &&
                handController.UseIKDrivenInteractionEvents)
            {
                handController.NotifyIKReleaseReached();
            }
        }
    }

    private void TickFadeOut(
        float deltaTime)
    {
        transitionElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float t =
            Mathf.Clamp01(
                transitionElapsed /
                Mathf.Max(
                    0.01f,
                    releaseFadeOutDuration));

        SetIKTargetForSocketAnchor(
            handTransferPoint);

        handInteractionRig.weight =
            1f -
            Mathf.SmoothStep(
                0f,
                1f,
                t);

        if (t >= 1f)
        {
            phase = IKPhase.Idle;
            handInteractionRig.weight = 0f;

            if (handController != null &&
                handController.UseIKDrivenInteractionEvents)
            {
                handController.NotifyIKReleaseFinished();
            }
        }
    }

    /// <summary>
    /// Внешний IK-use контроллер вызывает этот метод после обычного Holding tick.
    /// Параметры описывают желаемый WORLD pose именно HandItemSocket,
    /// а не кости RightHand. Offset сокета учитывается автоматически.
    /// </summary>
    public void ApplyExternalSocketTargetPose(
        Vector3 socketWorldPosition,
        Quaternion socketWorldRotation)
    {
        if (!IsConfigured ||
            !IsHoldingPhase)
        {
            return;
        }

        CalculateDesiredHandBonePose(
            socketWorldPosition,
            socketWorldRotation,
            out Vector3 targetPosition,
            out Quaternion targetRotation);

        rightHandIKTarget.position =
            targetPosition;

        if (followTargetRotation)
        {
            rightHandIKTarget.rotation =
                targetRotation;
        }

        handInteractionRig.weight = 1f;
    }

    private void SetIKTargetForSocketAnchor(
        Transform socketAnchor)
    {
        CalculateDesiredHandBonePose(
            socketAnchor,
            out Vector3 targetPosition,
            out Quaternion targetRotation);

        rightHandIKTarget.position =
            targetPosition;

        if (followTargetRotation)
        {
            rightHandIKTarget.rotation =
                targetRotation;
        }
    }

    /// <summary>
    /// TwoBoneIK двигает RightHand, но нам нужно совпадение HandItemSocket
    /// с socketAnchor. Здесь вычисляется pose RightHand, при котором
    /// локальный HandItemSocket оказывается точно в socketAnchor.
    /// </summary>
    private void CalculateDesiredHandBonePose(
        Transform socketAnchor,
        out Vector3 desiredHandPosition,
        out Quaternion desiredHandRotation)
    {
        if (socketAnchor == null)
        {
            desiredHandPosition =
                rightHandBone != null
                    ? rightHandBone.position
                    : transform.position;

            desiredHandRotation =
                rightHandBone != null
                    ? rightHandBone.rotation
                    : transform.rotation;

            return;
        }

        CalculateDesiredHandBonePose(
            socketAnchor.position,
            socketAnchor.rotation,
            out desiredHandPosition,
            out desiredHandRotation);
    }

    private void CalculateDesiredHandBonePose(
        Vector3 socketWorldPosition,
        Quaternion socketWorldRotation,
        out Vector3 desiredHandPosition,
        out Quaternion desiredHandRotation)
    {
        if (rightHandBone == null ||
            handItemSocket == null)
        {
            desiredHandPosition =
                rightHandBone != null
                    ? rightHandBone.position
                    : transform.position;

            desiredHandRotation =
                rightHandBone != null
                    ? rightHandBone.rotation
                    : transform.rotation;

            return;
        }

        Quaternion socketLocalRotation =
            handItemSocket.parent ==
                rightHandBone
                ? handItemSocket.localRotation
                : Quaternion.Inverse(
                    rightHandBone.rotation) *
                  handItemSocket.rotation;

        Vector3 socketLocalPosition =
            handItemSocket.parent ==
                rightHandBone
                ? handItemSocket.localPosition
                : rightHandBone.InverseTransformPoint(
                    handItemSocket.position);

        desiredHandRotation =
            socketWorldRotation *
            Quaternion.Inverse(
                socketLocalRotation);

        Vector3 scaledOffset =
            Vector3.Scale(
                socketLocalPosition,
                rightHandBone.lossyScale);

        desiredHandPosition =
            socketWorldPosition -
            desiredHandRotation *
            scaledOffset;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        reachToTransferDuration =
            Mathf.Max(
                0.01f,
                reachToTransferDuration);

        grabToHoldDuration =
            Mathf.Max(
                0.01f,
                grabToHoldDuration);

        holdToReleaseDuration =
            Mathf.Max(
                0.01f,
                holdToReleaseDuration);

        releaseFadeOutDuration =
            Mathf.Max(
                0.01f,
                releaseFadeOutDuration);
    }

    private void OnDrawGizmosSelected()
    {
        if (handTransferPoint != null)
        {
            Gizmos.DrawWireSphere(
                handTransferPoint.position,
                0.035f);
        }

        if (handHoldTarget != null)
        {
            Gizmos.DrawWireCube(
                handHoldTarget.position,
                Vector3.one * 0.055f);
        }

        if (rightHandIKTarget != null)
        {
            Gizmos.DrawWireSphere(
                rightHandIKTarget.position,
                0.025f);
        }

        if (rightElbowHint != null)
        {
            Gizmos.DrawWireSphere(
                rightElbowHint.position,
                0.03f);
        }

        if (rightHandIKTarget != null &&
            rightElbowHint != null)
        {
            Gizmos.DrawLine(
                rightHandIKTarget.position,
                rightElbowHint.position);
        }
    }
#endif
}

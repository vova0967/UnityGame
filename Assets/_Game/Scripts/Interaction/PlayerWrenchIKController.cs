using System;
using UnityEngine;

/// <summary>
/// Процедурный IK-цикл работы физическим гаечным ключом.
///
/// Базовый PlayerHandIKController сначала удерживает ключ в HandHoldTarget.
/// Этот компонент выполняется позже и временно переопределяет pose HandItemSocket:
/// 1) подводит рабочую точку ключа к WrenchTarget болта;
/// 2) делает рабочий поворот;
/// 3) возвращает ключ в исходный угол;
/// 4) возвращает руку в HandHoldTarget.
///
/// Само изменение CarBolt выполняется один раз на пике рабочего поворота.
/// </summary>
[DefaultExecutionOrder(260)]
[DisallowMultipleComponent]
public sealed class PlayerWrenchIKController : MonoBehaviour
{
    private enum WrenchUsePhase
    {
        None = 0,
        MoveToBolt = 1,
        TurnForward = 2,
        TurnBack = 3,
        ReturnToHold = 4
    }

    [Header("Ссылки")]
    [SerializeField]
    private PlayerHandIKController handIKController;

    [Header("Скорость")]
    [SerializeField, Min(0.01f)]
    private float moveToBoltDuration = 0.18f;

    [SerializeField, Min(0.01f)]
    private float turnForwardDuration = 0.14f;

    [SerializeField, Min(0.01f)]
    private float turnBackDuration = 0.11f;

    [SerializeField, Min(0.01f)]
    private float returnToHoldDuration = 0.20f;

    [Header("Поворот ключа")]
    [Tooltip("Угол одного рабочего движения ключа.")]
    [SerializeField, Range(5f, 90f)]
    private float wrenchTurnDegrees = 34f;

    [Header("Ориентация ключа у болта")]
    [Tooltip(
        "Направление рукоятки на экране во время работы. " +
        "X: вправо/влево, Y: вверх/вниз. " +
        "По умолчанию рукоятка уходит вниз-вправо, чтобы кисть не тянуло к лицу."
    )]
    [SerializeField]
    private Vector2 handleScreenDirection =
        new Vector2(0.65f, -0.75f);

    [Tooltip(
        "Небольшой отступ рабочей головки ключа от центра болта вдоль оси болта. " +
        "Помогает не проваливать ключ внутрь головки."
    )]
    [SerializeField, Range(0f, 0.05f)]
    private float wrenchSeatOffset = 0.008f;

    [Tooltip(
        "Разворачивать ось рабочей точки ключа в сторону камеры. " +
        "Для обычного плоского гаечного ключа рекомендуется оставить включённым."
    )]
    [SerializeField]
    private bool keepWorkPointFacingCamera = true;

    [Tooltip(
        "Дополнительный поворот ключа вокруг оси болта. " +
        "Используйте только для тонкой подстройки конкретной модели."
    )]
    [SerializeField, Range(-180f, 180f)]
    private float wrenchRollOffsetDegrees = 0f;

    [Header("Runtime Debug")]
    [SerializeField]
    private WrenchUsePhase phase = WrenchUsePhase.None;

    private WrenchTool activeWrench;
    private CarBolt activeBolt;
    private float direction;

    private float phaseElapsed;
    private bool actionApplied;
    private Action actionAtTurnPeak;

    private Vector3 startSocketPosition;
    private Quaternion startSocketRotation;

    private Vector3 workPointLocalPosition;
    private Quaternion workPointLocalRotation;

    private Vector3 handleDirectionLocal =
        Vector3.right;

    public bool IsUsingWrench =>
        phase != WrenchUsePhase.None;

    public CarBolt ActiveBolt => activeBolt;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        CancelUseImmediate();
    }

    private void Update()
    {
        if (!IsUsingWrench)
        {
            return;
        }

        ResolveReferences();

        if (handIKController == null ||
            !handIKController.IsConfigured ||
            !handIKController.IsHoldingPhase ||
            activeWrench == null ||
            activeBolt == null)
        {
            CancelUseImmediate();
            return;
        }

        TickUse(Time.deltaTime);
    }

    public void Configure(
        PlayerHandIKController controller)
    {
        handIKController = controller;
        ResolveReferences();
    }

    /// <summary>
    /// Запускает один рабочий цикл.
    /// direction > 0 — затяжка, direction < 0 — откручивание.
    /// </summary>
    public bool TryUseWrench(
        WrenchTool wrench,
        CarBolt bolt,
        float useDirection,
        Action onTurnPeak)
    {
        if (IsUsingWrench ||
            wrench == null ||
            bolt == null ||
            Mathf.Approximately(useDirection, 0f) ||
            !wrench.Fits(bolt))
        {
            return false;
        }

        ResolveReferences();

        if (handIKController == null ||
            !handIKController.IsConfigured ||
            !handIKController.IsHoldingPhase ||
            handIKController.HandItemSocket == null)
        {
            return false;
        }

        Transform socket =
            handIKController.HandItemSocket;

        Transform workPoint =
            wrench.WorkPoint;

        if (workPoint == null)
        {
            return false;
        }

        activeWrench = wrench;
        activeBolt = bolt;
        direction = Mathf.Sign(useDirection);
        actionAtTurnPeak = onTurnPeak;
        actionApplied = false;

        // Относительный pose рабочего конца ключа относительно HandItemSocket.
        // Он остаётся постоянным, пока ключ удерживается в руке.
        workPointLocalPosition =
            socket.InverseTransformPoint(
                workPoint.position);

        workPointLocalRotation =
            Quaternion.Inverse(
                socket.rotation) *
            workPoint.rotation;

        CaptureHandleDirection(
            wrench,
            workPoint);

        startSocketPosition =
            socket.position;

        startSocketRotation =
            socket.rotation;

        phase = WrenchUsePhase.MoveToBolt;
        phaseElapsed = 0f;

        return true;
    }

    public void CancelUseImmediate()
    {
        phase = WrenchUsePhase.None;
        phaseElapsed = 0f;

        activeWrench = null;
        activeBolt = null;

        direction = 0f;
        actionApplied = false;
        actionAtTurnPeak = null;
    }

    private void TickUse(
        float deltaTime)
    {
        switch (phase)
        {
            case WrenchUsePhase.MoveToBolt:
                TickMoveToBolt(deltaTime);
                break;

            case WrenchUsePhase.TurnForward:
                TickTurnForward(deltaTime);
                break;

            case WrenchUsePhase.TurnBack:
                TickTurnBack(deltaTime);
                break;

            case WrenchUsePhase.ReturnToHold:
                TickReturnToHold(deltaTime);
                break;
        }
    }

    private void TickMoveToBolt(
        float deltaTime)
    {
        float t =
            Advance(
                deltaTime,
                moveToBoltDuration);

        GetBoltSocketPose(
            0f,
            out Vector3 targetPosition,
            out Quaternion targetRotation);

        ApplySocketPose(
            Vector3.Lerp(
                startSocketPosition,
                targetPosition,
                t),
            Quaternion.Slerp(
                startSocketRotation,
                targetRotation,
                t));

        if (t >= 1f)
        {
            BeginPhase(
                WrenchUsePhase.TurnForward);
        }
    }

    private void TickTurnForward(
        float deltaTime)
    {
        float t =
            Advance(
                deltaTime,
                turnForwardDuration);

        float angle =
            Mathf.Lerp(
                0f,
                wrenchTurnDegrees * direction,
                t);

        GetBoltSocketPose(
            angle,
            out Vector3 position,
            out Quaternion rotation);

        ApplySocketPose(
            position,
            rotation);

        if (t < 1f)
        {
            return;
        }

        ApplyActionAtPeak();

        BeginPhase(
            WrenchUsePhase.TurnBack);
    }

    private void TickTurnBack(
        float deltaTime)
    {
        float t =
            Advance(
                deltaTime,
                turnBackDuration);

        float angle =
            Mathf.Lerp(
                wrenchTurnDegrees * direction,
                0f,
                t);

        GetBoltSocketPose(
            angle,
            out Vector3 position,
            out Quaternion rotation);

        ApplySocketPose(
            position,
            rotation);

        if (t < 1f)
        {
            return;
        }

        BeginPhase(
            WrenchUsePhase.ReturnToHold);
    }

    private void TickReturnToHold(
        float deltaTime)
    {
        float t =
            Advance(
                deltaTime,
                returnToHoldDuration);

        GetBoltSocketPose(
            0f,
            out Vector3 fromPosition,
            out Quaternion fromRotation);

        GetHoldSocketPose(
            out Vector3 toPosition,
            out Quaternion toRotation);

        ApplySocketPose(
            Vector3.Lerp(
                fromPosition,
                toPosition,
                t),
            Quaternion.Slerp(
                fromRotation,
                toRotation,
                t));

        if (t >= 1f)
        {
            ApplySocketPose(
                toPosition,
                toRotation);

            FinishUse();
        }
    }

    private void ApplyActionAtPeak()
    {
        if (actionApplied)
        {
            return;
        }

        actionApplied = true;

        Action action =
            actionAtTurnPeak;

        actionAtTurnPeak = null;

        action?.Invoke();
    }

    private void FinishUse()
    {
        phase = WrenchUsePhase.None;
        phaseElapsed = 0f;

        activeWrench = null;
        activeBolt = null;

        direction = 0f;
        actionApplied = false;
        actionAtTurnPeak = null;
    }

    private void GetHoldSocketPose(
        out Vector3 position,
        out Quaternion rotation)
    {
        Transform hold =
            handIKController != null
                ? handIKController.HandHoldTarget
                : null;

        if (hold != null)
        {
            position = hold.position;
            rotation = hold.rotation;
            return;
        }

        Transform socket =
            handIKController != null
                ? handIKController.HandItemSocket
                : null;

        position =
            socket != null
                ? socket.position
                : transform.position;

        rotation =
            socket != null
                ? socket.rotation
                : transform.rotation;
    }

    private void GetBoltSocketPose(
        float turnAngle,
        out Vector3 socketPosition,
        out Quaternion socketRotation)
    {
        Transform boltTarget =
            activeBolt != null
                ? activeBolt.WrenchTarget
                : null;

        if (boltTarget == null)
        {
            GetHoldSocketPose(
                out socketPosition,
                out socketRotation);

            return;
        }

        Vector3 boltAxisWorld =
            boltTarget.TransformDirection(
                activeBolt.WrenchTurnAxisLocal);

        if (boltAxisWorld.sqrMagnitude <
            0.000001f)
        {
            boltAxisWorld =
                boltTarget.forward;
        }

        boltAxisWorld.Normalize();

        if (keepWorkPointFacingCamera)
        {
            Vector3 boltToCamera =
                transform.position -
                boltTarget.position;

            if (boltToCamera.sqrMagnitude >
                    0.000001f &&
                Vector3.Dot(
                    boltAxisWorld,
                    boltToCamera) < 0f)
            {
                boltAxisWorld =
                    -boltAxisWorld;
            }
        }

        Quaternion baseWorkRotation =
            CalculateBaseWorkRotation(
                boltAxisWorld);

        Quaternion desiredWorkRotation =
            Quaternion.AngleAxis(
                turnAngle,
                boltAxisWorld) *
            baseWorkRotation;

        Vector3 desiredWorkPosition =
            boltTarget.position +
            boltAxisWorld *
            wrenchSeatOffset;

        socketRotation =
            desiredWorkRotation *
            Quaternion.Inverse(
                workPointLocalRotation);

        Transform socket =
            handIKController.HandItemSocket;

        Vector3 socketScale =
            socket != null
                ? socket.lossyScale
                : Vector3.one;

        Vector3 scaledLocalOffset =
            Vector3.Scale(
                workPointLocalPosition,
                socketScale);

        socketPosition =
            desiredWorkPosition -
            socketRotation *
            scaledLocalOffset;
    }

    private Quaternion CalculateBaseWorkRotation(
        Vector3 boltAxisWorld)
    {
        Quaternion axisAlignment =
            Quaternion.FromToRotation(
                Vector3.forward,
                boltAxisWorld);

        Vector3 currentHandleDirection =
            axisAlignment *
            handleDirectionLocal;

        currentHandleDirection =
            Vector3.ProjectOnPlane(
                currentHandleDirection,
                boltAxisWorld);

        Vector3 preferredHandleDirection =
            GetPreferredHandleDirection(
                boltAxisWorld);

        if (currentHandleDirection.sqrMagnitude <
            0.000001f)
        {
            currentHandleDirection =
                preferredHandleDirection;
        }
        else
        {
            currentHandleDirection.Normalize();
        }

        float aroundBoltAngle =
            Vector3.SignedAngle(
                currentHandleDirection,
                preferredHandleDirection,
                boltAxisWorld);

        return
            Quaternion.AngleAxis(
                aroundBoltAngle +
                wrenchRollOffsetDegrees,
                boltAxisWorld) *
            axisAlignment;
    }

    private Vector3 GetPreferredHandleDirection(
        Vector3 boltAxisWorld)
    {
        Vector2 screenDirection =
            handleScreenDirection;

        if (screenDirection.sqrMagnitude <
            0.0001f)
        {
            screenDirection =
                new Vector2(
                    0.65f,
                    -0.75f);
        }

        screenDirection.Normalize();

        Vector3 preferred =
            transform.right *
                screenDirection.x +
            transform.up *
                screenDirection.y;

        preferred =
            Vector3.ProjectOnPlane(
                preferred,
                boltAxisWorld);

        if (preferred.sqrMagnitude <
            0.000001f)
        {
            preferred =
                Vector3.ProjectOnPlane(
                    -transform.up,
                    boltAxisWorld);
        }

        if (preferred.sqrMagnitude <
            0.000001f)
        {
            preferred =
                Vector3.ProjectOnPlane(
                    transform.right,
                    boltAxisWorld);
        }

        if (preferred.sqrMagnitude <
            0.000001f)
        {
            preferred =
                Vector3.Cross(
                    boltAxisWorld,
                    Vector3.up);
        }

        if (preferred.sqrMagnitude <
            0.000001f)
        {
            preferred =
                Vector3.Cross(
                    boltAxisWorld,
                    Vector3.right);
        }

        return preferred.normalized;
    }

    private void CaptureHandleDirection(
        WrenchTool wrench,
        Transform workPoint)
    {
        handleDirectionLocal =
            Vector3.right;

        if (wrench == null ||
            workPoint == null)
        {
            return;
        }

        HandUsableItem handItem =
            wrench.GetComponent<
                HandUsableItem>();

        Transform grip =
            handItem != null
                ? handItem.GripPoint
                : null;

        if (grip == null)
        {
            return;
        }

        Vector3 workToGripWorld =
            grip.position -
            workPoint.position;

        if (workToGripWorld.sqrMagnitude <
            0.000001f)
        {
            return;
        }

        handleDirectionLocal =
            Quaternion.Inverse(
                workPoint.rotation) *
            workToGripWorld.normalized;

        if (handleDirectionLocal.sqrMagnitude <
            0.000001f)
        {
            handleDirectionLocal =
                Vector3.right;
        }
        else
        {
            handleDirectionLocal.Normalize();
        }
    }

    private void ApplySocketPose(
        Vector3 position,
        Quaternion rotation)
    {
        handIKController
            .ApplyExternalSocketTargetPose(
                position,
                rotation);
    }

    private float Advance(
        float deltaTime,
        float duration)
    {
        phaseElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float normalized =
            Mathf.Clamp01(
                phaseElapsed /
                Mathf.Max(
                    0.01f,
                    duration));

        return Mathf.SmoothStep(
            0f,
            1f,
            normalized);
    }

    private void BeginPhase(
        WrenchUsePhase newPhase)
    {
        phase = newPhase;
        phaseElapsed = 0f;
    }

    private void ResolveReferences()
    {
        if (handIKController == null)
        {
            handIKController =
                GetComponent<
                    PlayerHandIKController>();
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        moveToBoltDuration =
            Mathf.Max(
                0.01f,
                moveToBoltDuration);

        turnForwardDuration =
            Mathf.Max(
                0.01f,
                turnForwardDuration);

        turnBackDuration =
            Mathf.Max(
                0.01f,
                turnBackDuration);

        returnToHoldDuration =
            Mathf.Max(
                0.01f,
                returnToHoldDuration);

        wrenchTurnDegrees =
            Mathf.Clamp(
                wrenchTurnDegrees,
                5f,
                90f);

        wrenchSeatOffset =
            Mathf.Clamp(
                wrenchSeatOffset,
                0f,
                0.05f);

        wrenchRollOffsetDegrees =
            Mathf.Clamp(
                wrenchRollOffsetDegrees,
                -180f,
                180f);

        if (handleScreenDirection.sqrMagnitude <
            0.0001f)
        {
            handleScreenDirection =
                new Vector2(
                    0.65f,
                    -0.75f);
        }
    }
#endif
}

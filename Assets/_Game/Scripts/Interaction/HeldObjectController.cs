using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Физическое удержание предмета.
/// Telekinesis и Hand синхронизируются через FirstPersonHandController.
/// </summary>
public sealed class HeldObjectController
{
    private enum TransitionPhase
    {
        None = 0,
        ItemToTransferPoint = 1,
        WaitingForGrab = 2,
        WaitingForReachFinished = 3,
        WaitingForReleaseItem = 4,
        ItemToTelekinesis = 5,
        WaitingForReleaseFinished = 6
    }

    private readonly Transform cameraTransform;
    private readonly int holdingLayer;
    private readonly float minDistance;
    private readonly float maxDistance;
    private readonly Vector3 pivotLocalOffset;
    private readonly FirstPersonHandController handController;

    private readonly Dictionary<GameObject, int> savedLayers =
        new Dictionary<GameObject, int>();

    private Transform holdPivot;
    private GameObject heldObject;
    private Rigidbody heldRigidbody;
    private CarPart heldCarPart;
    private HandUsableItem handUsableItem;

    private bool wasKinematic;
    private bool wasUsingGravity;
    private float holdDistance;
    private bool isHolding;

    private HeldItemMode mode =
        HeldItemMode.Telekinesis;

    private TransitionPhase transitionPhase =
        TransitionPhase.None;

    private Vector3 savedTelekinesisLocalPosition;
    private Quaternion savedTelekinesisLocalRotation;

    private Vector3 transitionStartLocalPosition;
    private Quaternion transitionStartLocalRotation;
    private float transitionElapsed;
    private float transitionDuration;

    private Vector3 gripLocalPosition;
    private Quaternion gripLocalRotation;

    private bool releaseAnimationFinished;
    private bool itemReturnedToTelekinesis;

    public bool IsHolding =>
        isHolding &&
        heldObject != null;

    public GameObject HeldObject =>
        IsHolding
            ? heldObject
            : null;

    public Rigidbody HeldRigidbody =>
        IsHolding
            ? heldRigidbody
            : null;

    public HeldItemMode Mode => mode;

    public bool IsInHand =>
        IsHolding &&
        mode == HeldItemMode.Hand;

    public bool IsTelekinesis =>
        IsHolding &&
        mode == HeldItemMode.Telekinesis;

    public bool IsTransitioning =>
        mode == HeldItemMode.MovingToHand ||
        mode == HeldItemMode.MovingToTelekinesis;

    public bool CanToggleHandMode =>
        IsHolding &&
        !IsTransitioning &&
        handUsableItem != null &&
        handController != null &&
        handController.HandItemSocket != null &&
        handController.HandTransferPoint != null;

    public HeldObjectController(
        Transform cameraTransform,
        int holdingLayer,
        float minDistance,
        float maxDistance,
        Vector3 pivotLocalOffset,
        FirstPersonHandController handController)
    {
        this.cameraTransform =
            cameraTransform;

        this.holdingLayer =
            holdingLayer;

        this.minDistance =
            Mathf.Max(
                0.1f,
                minDistance);

        this.maxDistance =
            Mathf.Max(
                this.minDistance,
                maxDistance);

        this.pivotLocalOffset =
            pivotLocalOffset;

        this.handController =
            handController;

        CreatePivot();
        SubscribeHandEvents();
    }

    private void SubscribeHandEvents()
    {
        if (handController == null)
        {
            return;
        }

        handController.GrabItemRequested +=
            HandleHandGrabItem;

        handController.ReachFinished +=
            HandleHandReachFinished;

        handController.ReleaseItemRequested +=
            HandleHandReleaseItem;

        handController.ReleaseFinished +=
            HandleHandReleaseFinished;
    }

    private void CreatePivot()
    {
        GameObject pivotObject =
            new GameObject(
                "HeldObjectPivot");

        holdPivot =
            pivotObject.transform;

        holdPivot.SetParent(
            cameraTransform,
            false);

        holdPivot.gameObject.SetActive(
            false);
    }

    public bool PickUp(
        GameObject target,
        RaycastHit hit)
    {
        if (target == null ||
            IsHolding)
        {
            return false;
        }

        Rigidbody targetRigidbody =
            target.GetComponent<Rigidbody>();

        CarPart targetCarPart =
            target.GetComponent<CarPart>();

        if (targetRigidbody == null &&
            targetCarPart == null)
        {
            return false;
        }

        if (targetRigidbody && targetRigidbody.TryGetComponent(out NPCThrownObject thrown))
            thrown.Disarm();

        heldObject =
            target;

        heldRigidbody =
            targetRigidbody;

        heldCarPart =
            targetCarPart;

        handUsableItem =
            target.GetComponent<
                HandUsableItem>();

        if (handUsableItem == null)
        {
            handUsableItem =
                target.GetComponentInChildren<
                    HandUsableItem>(true);
        }

        isHolding = true;
        mode = HeldItemMode.Telekinesis;
        transitionPhase = TransitionPhase.None;

        holdDistance =
            Mathf.Clamp(
                hit.distance,
                minDistance,
                maxDistance);

        SaveAndApplyHoldingLayer(
            target);

        holdPivot.gameObject.SetActive(
            true);

        ApplyPivotPosition();

        holdPivot.localRotation =
            Quaternion.identity;

        heldObject.transform.SetParent(
            holdPivot,
            true);

        if (heldRigidbody != null)
        {
            wasKinematic =
                heldRigidbody.isKinematic;

            wasUsingGravity =
                heldRigidbody.useGravity;

            heldRigidbody.linearVelocity =
                Vector3.zero;

            heldRigidbody.angularVelocity =
                Vector3.zero;

            heldRigidbody.isKinematic =
                true;

            heldRigidbody.useGravity =
                false;
        }

        if (heldCarPart != null)
        {
            heldCarPart.isBeingHeld =
                true;
        }

        return true;
    }

    public void Tick(
        float deltaTime)
    {
        if (!IsHolding ||
            !IsTransitioning)
        {
            return;
        }

        if (transitionPhase ==
            TransitionPhase.ItemToTransferPoint)
        {
            TickItemToTransferPoint(
                deltaTime);
        }
        else if (transitionPhase ==
                 TransitionPhase.ItemToTelekinesis)
        {
            TickItemToTelekinesis(
                deltaTime);
        }
    }

    public bool ToggleHandMode()
    {
        if (!CanToggleHandMode)
        {
            return false;
        }

        if (mode ==
            HeldItemMode.Telekinesis)
        {
            return BeginMoveToHand();
        }

        if (mode ==
            HeldItemMode.Hand)
        {
            return BeginMoveToTelekinesis();
        }

        return false;
    }

    private bool BeginMoveToHand()
    {
        if (heldObject == null ||
            handUsableItem == null ||
            handController == null ||
            handController.HandItemSocket == null ||
            handController.HandTransferPoint == null)
        {
            return false;
        }

        Transform grip =
            handUsableItem.GripPoint;

        if (grip == null)
        {
            return false;
        }

        CacheGripPose(
            grip);

        savedTelekinesisLocalPosition =
            heldObject.transform.localPosition;

        savedTelekinesisLocalRotation =
            heldObject.transform.localRotation;

        heldObject.transform.SetParent(
            cameraTransform,
            true);

        BeginObjectTransition(
            handUsableItem.TransitionDuration);

        mode =
            HeldItemMode.MovingToHand;

        transitionPhase =
            TransitionPhase.ItemToTransferPoint;

        return true;
    }

    private void TickItemToTransferPoint(
        float deltaTime)
    {
        transitionElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float rawT =
            transitionDuration > 0f
                ? transitionElapsed /
                  transitionDuration
                : 1f;

        float t =
            Mathf.SmoothStep(
                0f,
                1f,
                Mathf.Clamp01(rawT));

        CalculateTargetPoseForAnchor(
            handController.HandTransferPoint,
            out Vector3 targetWorldPosition,
            out Quaternion targetWorldRotation);

        ApplyInterpolatedCameraLocalPose(
            targetWorldPosition,
            targetWorldRotation,
            t);

        if (rawT < 1f)
        {
            return;
        }

        AlignGripToAnchor(
            handController.HandTransferPoint);

        transitionPhase =
            TransitionPhase.WaitingForGrab;

        bool reachStarted =
            handController.BeginReach(
                handUsableItem.HandPose);

        if (!reachStarted)
        {
            // Если визуальная рука не смогла стартовать,
            // не оставляем механику зависшей.
            HandleHandGrabItem();
            HandleHandReachFinished();
        }
    }

    private bool BeginMoveToTelekinesis()
    {
        if (heldObject == null ||
            handController == null)
        {
            return false;
        }

        releaseAnimationFinished =
            false;

        itemReturnedToTelekinesis =
            false;

        mode =
            HeldItemMode.MovingToTelekinesis;

        transitionPhase =
            TransitionPhase.WaitingForReleaseItem;

        bool releaseStarted =
            handController.BeginRelease();

        if (!releaseStarted)
        {
            HandleHandReleaseItem();
            HandleHandReleaseFinished();
        }

        return true;
    }

    private void HandleHandGrabItem()
    {
        if (mode !=
            HeldItemMode.MovingToHand)
        {
            return;
        }

        if (transitionPhase !=
                TransitionPhase.WaitingForGrab &&
            transitionPhase !=
                TransitionPhase.WaitingForReachFinished)
        {
            return;
        }

        Transform socket =
            handController != null
                ? handController.HandItemSocket
                : null;

        if (socket == null ||
            heldObject == null)
        {
            return;
        }

        heldObject.transform.SetParent(
            socket,
            true);

        AlignGripToAnchor(
            socket);

        transitionPhase =
            TransitionPhase.WaitingForReachFinished;
    }

    private void HandleHandReachFinished()
    {
        if (mode !=
            HeldItemMode.MovingToHand)
        {
            return;
        }

        if (transitionPhase ==
            TransitionPhase.WaitingForGrab)
        {
            HandleHandGrabItem();
        }

        if (transitionPhase !=
            TransitionPhase.WaitingForReachFinished)
        {
            return;
        }

        mode =
            HeldItemMode.Hand;

        transitionPhase =
            TransitionPhase.None;
    }

    private void HandleHandReleaseItem()
    {
        if (mode !=
            HeldItemMode.MovingToTelekinesis ||
            heldObject == null)
        {
            return;
        }

        if (transitionPhase !=
            TransitionPhase.WaitingForReleaseItem)
        {
            return;
        }

        heldObject.transform.SetParent(
            cameraTransform,
            true);

        BeginObjectTransition(
            handUsableItem != null
                ? handUsableItem.TransitionDuration
                : 0.25f);

        transitionPhase =
            TransitionPhase.ItemToTelekinesis;
    }

    private void TickItemToTelekinesis(
        float deltaTime)
    {
        transitionElapsed +=
            Mathf.Max(
                0f,
                deltaTime);

        float rawT =
            transitionDuration > 0f
                ? transitionElapsed /
                  transitionDuration
                : 1f;

        float t =
            Mathf.SmoothStep(
                0f,
                1f,
                Mathf.Clamp01(rawT));

        Vector3 targetWorldPosition =
            holdPivot.TransformPoint(
                savedTelekinesisLocalPosition);

        Quaternion targetWorldRotation =
            holdPivot.rotation *
            savedTelekinesisLocalRotation;

        ApplyInterpolatedCameraLocalPose(
            targetWorldPosition,
            targetWorldRotation,
            t);

        if (rawT < 1f)
        {
            return;
        }

        heldObject.transform.SetParent(
            holdPivot,
            false);

        heldObject.transform.localPosition =
            savedTelekinesisLocalPosition;

        heldObject.transform.localRotation =
            savedTelekinesisLocalRotation;

        itemReturnedToTelekinesis =
            true;

        transitionPhase =
            TransitionPhase.WaitingForReleaseFinished;

        TryCompleteReturnToTelekinesis();
    }

    private void HandleHandReleaseFinished()
    {
        if (mode !=
            HeldItemMode.MovingToTelekinesis)
        {
            return;
        }

        if (transitionPhase ==
            TransitionPhase.WaitingForReleaseItem)
        {
            HandleHandReleaseItem();
        }

        releaseAnimationFinished =
            true;

        TryCompleteReturnToTelekinesis();
    }

    private void TryCompleteReturnToTelekinesis()
    {
        if (!itemReturnedToTelekinesis ||
            !releaseAnimationFinished)
        {
            return;
        }

        mode =
            HeldItemMode.Telekinesis;

        transitionPhase =
            TransitionPhase.None;

        transitionElapsed = 0f;
    }

    private void CacheGripPose(
        Transform grip)
    {
        gripLocalPosition =
            heldObject.transform.InverseTransformPoint(
                grip.position);

        gripLocalRotation =
            Quaternion.Inverse(
                heldObject.transform.rotation) *
            grip.rotation;
    }

    private void BeginObjectTransition(
        float duration)
    {
        transitionStartLocalPosition =
            cameraTransform.InverseTransformPoint(
                heldObject.transform.position);

        transitionStartLocalRotation =
            Quaternion.Inverse(
                cameraTransform.rotation) *
            heldObject.transform.rotation;

        transitionElapsed = 0f;

        transitionDuration =
            Mathf.Max(
                0.01f,
                duration);
    }

    private void CalculateTargetPoseForAnchor(
        Transform anchor,
        out Vector3 position,
        out Quaternion rotation)
    {
        rotation =
            anchor.rotation *
            Quaternion.Inverse(
                gripLocalRotation);

        position =
            anchor.position -
            rotation *
            gripLocalPosition;
    }

    private void ApplyInterpolatedCameraLocalPose(
        Vector3 targetWorldPosition,
        Quaternion targetWorldRotation,
        float t)
    {
        Vector3 targetLocalPosition =
            cameraTransform.InverseTransformPoint(
                targetWorldPosition);

        Quaternion targetLocalRotation =
            Quaternion.Inverse(
                cameraTransform.rotation) *
            targetWorldRotation;

        heldObject.transform.localPosition =
            Vector3.Lerp(
                transitionStartLocalPosition,
                targetLocalPosition,
                t);

        heldObject.transform.localRotation =
            Quaternion.Slerp(
                transitionStartLocalRotation,
                targetLocalRotation,
                t);
    }

    private void AlignGripToAnchor(
        Transform anchor)
    {
        if (heldObject == null ||
            handUsableItem == null ||
            anchor == null)
        {
            return;
        }

        Transform grip =
            handUsableItem.GripPoint;

        if (grip == null)
        {
            return;
        }

        Quaternion deltaRotation =
            anchor.rotation *
            Quaternion.Inverse(
                grip.rotation);

        heldObject.transform.rotation =
            deltaRotation *
            heldObject.transform.rotation;

        heldObject.transform.position +=
            anchor.position -
            grip.position;
    }

    public void AdjustDistance(
        float wheelDelta,
        float distancePerStep)
    {
        if (!IsTelekinesis ||
            Mathf.Approximately(
                wheelDelta,
                0f))
        {
            return;
        }

        holdDistance =
            Mathf.Clamp(
                holdDistance +
                wheelDelta *
                distancePerStep,
                minDistance,
                maxDistance);

        ApplyPivotPosition();
    }

    private void ApplyPivotPosition()
    {
        if (holdPivot == null)
        {
            return;
        }

        holdPivot.localPosition =
            new Vector3(
                pivotLocalOffset.x,
                pivotLocalOffset.y,
                holdDistance +
                pivotLocalOffset.z);
    }

    public void Rotate(
        float mouseX,
        float mouseY,
        float sensitivity)
    {
        if (!IsTelekinesis)
        {
            return;
        }

        if (!Mathf.Approximately(
                mouseX,
                0f))
        {
            holdPivot.Rotate(
                cameraTransform.up,
                mouseX * sensitivity,
                Space.World);
        }

        if (!Mathf.Approximately(
                mouseY,
                0f))
        {
            holdPivot.Rotate(
                cameraTransform.right,
                -mouseY * sensitivity,
                Space.World);
        }
    }

    public void RotateRoll(
        float wheelDelta,
        float degreesPerStep)
    {
        if (!IsTelekinesis ||
            Mathf.Approximately(
                wheelDelta,
                0f))
        {
            return;
        }

        holdPivot.Rotate(
            cameraTransform.forward,
            wheelDelta *
            degreesPerStep,
            Space.World);
    }

    public Rigidbody Drop()
    {
        if (!isHolding)
        {
            return null;
        }

        if (handController != null)
        {
            handController.ForceHidden();
        }

        Rigidbody droppedRigidbody =
            heldRigidbody;

        CarPart droppedCarPart =
            heldCarPart;

        GameObject droppedObject =
            heldObject;

        if (droppedCarPart != null)
        {
            droppedCarPart.isBeingHeld =
                false;
        }

        bool attachedToCar =
            droppedCarPart != null &&
            droppedCarPart.IsAttached;

        if (droppedObject != null &&
            !attachedToCar)
        {
            droppedObject.transform.SetParent(
                null,
                true);

            if (droppedCarPart != null)
            {
                droppedCarPart.RestoreDetachedPhysics();
            }
            else if (droppedRigidbody != null)
            {
                droppedRigidbody.isKinematic =
                    wasKinematic;

                droppedRigidbody.useGravity =
                    wasUsingGravity;
            }
        }

        RestoreLayers();
        ClearState();

        return droppedRigidbody;
    }

    public void Throw(
        float force)
    {
        Rigidbody body =
            Drop();

        if (body != null &&
            !body.isKinematic)
        {
            NPCThrownObject.Arm(body, cameraTransform);
            body.linearVelocity =
                cameraTransform.forward *
                force;
        }
    }

    public void RestoreLayers()
    {
        if (savedLayers.Count == 0)
        {
            return;
        }

        foreach (
            KeyValuePair<GameObject, int> pair
            in savedLayers)
        {
            if (pair.Key != null)
            {
                pair.Key.layer =
                    pair.Value;
            }
        }
    }

    public bool ValidateHeldObject()
    {
        if (!isHolding)
        {
            return true;
        }

        if (heldObject != null)
        {
            return true;
        }

        RestoreLayers();

        if (handController != null)
        {
            // Предмет мог исчезнуть на пике еды/питья. Раньше здесь был
            // ForceHidden(), который менял enum, но не проигрывал Release.
            // Теперь Holding штатно переходит в Releasing, а затем Hidden.
            handController.NotifyHeldObjectLost();
        }

        ClearState();
        return false;
    }

    private void SaveAndApplyHoldingLayer(
        GameObject target)
    {
        savedLayers.Clear();

        Transform[] transforms =
            target.GetComponentsInChildren<
                Transform>(true);

        for (int i = 0;
             i < transforms.Length;
             i++)
        {
            GameObject child =
                transforms[i].gameObject;

            if (!savedLayers.ContainsKey(
                    child))
            {
                savedLayers.Add(
                    child,
                    child.layer);
            }

            child.layer =
                holdingLayer;
        }
    }

    private void ClearState()
    {
        savedLayers.Clear();

        heldObject = null;
        heldRigidbody = null;
        heldCarPart = null;
        handUsableItem = null;

        isHolding = false;

        mode =
            HeldItemMode.Telekinesis;

        transitionPhase =
            TransitionPhase.None;

        transitionElapsed = 0f;
        releaseAnimationFinished = false;
        itemReturnedToTelekinesis = false;

        if (holdPivot != null)
        {
            holdPivot.localPosition =
                Vector3.zero;

            holdPivot.localRotation =
                Quaternion.identity;

            holdPivot.gameObject.SetActive(
                false);
        }
    }
}

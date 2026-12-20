using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Add to the first-person player camera. Interacts with a draisine by looking
/// at one of its colliders and pressing E. Does not modify CameraRayManager.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-250)]
public sealed class RailwayDraisineBoardingInteractor : MonoBehaviour
{
    [Header("Player")]
    [SerializeField] private Camera playerCamera;
    [Tooltip("The root that normally moves with TestCharecterController, NOT the camera itself.")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private CharacterController characterController;
    [SerializeField] private Rigidbody playerRigidbody;

    [Header("Interaction")]
    [SerializeField, Min(0.5f)] private float interactionDistance = 2.8f;
    [SerializeField] private LayerMask interactionMask = ~0;
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [Tooltip("A dedicated TMP label; do not share it with CameraRayManager or the switch lever.")]
    [SerializeField] private TMP_Text promptText;

    [Header("Controls paused while seated")]
    [Tooltip("Extra behaviours to disable while driving; movement, carrying, interaction scripts, etc.")]
    [SerializeField] private MonoBehaviour[] disableWhileSeated;
    [SerializeField] private Renderer[] hideWhileSeated;
    [SerializeField] private bool automaticallyPauseKnownPlayerScripts = true;

    [Header("Driver camera look")]
    [SerializeField, Min(0.01f)] private float mouseSensitivity = 2.3f;
    [SerializeField, Range(0f, 180f)] private float maxHorizontalLook = 100f;
    [SerializeField, Range(0f, 89f)] private float maxVerticalLook = 65f;

    private RailwayDraisineVehicle seatedVehicle;
    private Transform seatAnchor;
    private Transform viewAnchor;
    private Transform exitAnchor;
    private Vector3 savedCameraLocalPosition;
    private Quaternion savedCameraLocalRotation;
    private bool savedCharacterControllerEnabled;
    private bool savedRigidbodyKinematic;
    private bool savedRigidbodyGravity;
    private float cameraYaw;
    private float cameraPitch;
    private bool seated;
    private BuhankaController van;
    private PazPassengers passengerBus;

    internal CharacterController Walker => characterController;
    internal bool Riding(PazPassengers bus) => seated && passengerBus == bus;
    internal Quaternion PassengerLook => Quaternion.Euler(cameraPitch, cameraYaw, 0f);

    private readonly List<MonoBehaviour> suspendedBehaviours = new List<MonoBehaviour>();
    private readonly List<bool> suspendedStates = new List<bool>();
    private readonly List<bool> hiddenRendererStates = new List<bool>();
    private Coroutine restoreCoroutine;
    private PlayerNeedsActivityController activity;
    private Vector3 lastSafeExitPosition;
    private Quaternion lastSafeExitRotation;

    public RailwayDraisineVehicle SeatedVehicle => seatedVehicle;
    public bool IsSeated => seated;

    private void Reset()
    {
        playerCamera = GetComponent<Camera>();
        if (playerRoot == null)
            playerRoot = transform.root;
        if (playerRoot != null)
            characterController = playerRoot.GetComponent<CharacterController>();
    }

    private void Awake()
    {
        if (playerCamera == null)
            playerCamera = GetComponent<Camera>();
        if (playerRoot == null && playerCamera != null)
            playerRoot = playerCamera.transform.root;
        if (characterController == null && playerRoot != null)
            characterController = playerRoot.GetComponent<CharacterController>();
        if (playerRigidbody == null && playerRoot != null)
            playerRigidbody = playerRoot.GetComponent<Rigidbody>();
    }

    private void Update()
    {
        if (seated)
        {
            if (passengerBus)
            {
                if (Time.deltaTime > 0) UpdateDriverLook();
                return;
            }
            if (van)
            {
                if (!Input.GetKey(KeyCode.LeftShift)) UpdateDriverLook();
                return;
            }
            if (seatedVehicle == null)
            {
                ForceExit();
                return;
            }

            if (Input.GetKeyDown(interactKey))
                TryExit();

            if (seated)
            {
                UpdateDriverLook();
                SetPrompt(seatedVehicle.IsStopped
                    ? "E — выйти | R — двигатель | W/S — скорость | X — реверс | L — свет | Space — тормоз"
                    : "Остановка для выхода | R — двигатель | W/S — скорость | X — реверс | L — свет | Space — тормоз");
            }
            return;
        }

        RailwayDraisineVehicle target = FindTarget();
        if (target == null)
        {
            SetPrompt(string.Empty);
            return;
        }

        SetPrompt(target.HasDriver ? "Место машиниста занято"
            : target.IsStopped ? "E — сесть в дрезину" : "Дождитесь остановки дрезины");

        if (Input.GetKeyDown(interactKey))
            TryBoard(target);
    }

    private RailwayDraisineVehicle FindTarget()
    {
        if (playerCamera == null)
            return null;
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, interactionDistance,
                interactionMask, QueryTriggerInteraction.Ignore))
            return null;
        return hit.collider.GetComponentInParent<RailwayDraisineVehicle>();
    }

    public bool TryBoard(RailwayDraisineVehicle vehicle)
    {
        if (!vehicle || !vehicle.isActiveAndEnabled ||
            !CanBoard(vehicle.DriverSeat, vehicle.CameraSeat, vehicle.ExitPoint))
            return false;
        if (playerRoot == vehicle.transform || vehicle.transform.IsChildOf(playerRoot))
            return false;
        if (!vehicle.TryRegisterDriver(this))
            return false;

        seatedVehicle = vehicle;
        Seat(vehicle.DriverSeat, vehicle.CameraSeat, vehicle.ExitPoint);
        SetPrompt("E — выйти | W/S — скорость | R — двигатель");
        return true;
    }

    private bool CanBoard(Transform seat, Transform eyes, Transform exit)
    {
        return !seated && isActiveAndEnabled && playerRoot && playerCamera &&
               seat && seat.gameObject.activeInHierarchy && eyes && eyes.gameObject.activeInHierarchy &&
               exit && !seat.IsChildOf(playerRoot) && !eyes.IsChildOf(playerRoot);
    }

    internal bool BoardVan(BuhankaController driver, Transform seat, Transform eyes, Transform exit)
    {
        if (!driver || !driver.isActiveAndEnabled || !CanBoard(seat, eyes, exit)) return false;
        van = driver;
        Seat(seat, eyes, exit);
        SetPrompt(string.Empty);
        return true;
    }

    internal bool BoardBus(PazPassengers bus, Transform anchor, Transform eyes, Transform exit)
    {
        if (!bus || !CanBoard(anchor, eyes, exit) || !characterController || !characterController.enabled)
            return false;
        passengerBus = bus;
        Seat(anchor, eyes, exit);
        SetPrompt(string.Empty);
        return true;
    }

    internal void LeaveBus(PazPassengers bus, Vector3 feet, Quaternion rotation)
    {
        if (Riding(bus)) LeaveAtGround(feet, rotation);
    }

    internal bool VanExitClear(Vector3 ground)
    {
        float radius = characterController ? characterController.radius : .32f;
        float height = characterController ? characterController.height : 1.9f;
        // Allow skin contact on a slope without including the ground in the query.
        float inset = Mathf.Min(.06f, radius * .2f);
        return !Physics.CheckCapsule(ground + Vector3.up * (radius + .07f),
            ground + Vector3.up * (height - radius + .05f), radius - inset,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    internal void LeaveVan(Vector3 feet, Quaternion rotation)
    {
        if (van) LeaveAtGround(feet, rotation);
    }

    private void LeaveAtGround(Vector3 feet, Quaternion rotation)
    {
        lastSafeExitPosition = feet + Vector3.up * (characterController
            ? characterController.height * .5f - characterController.center.y + .05f : .1f);
        lastSafeExitRotation = rotation;
        ExitInternal(false);
    }

    private void Seat(Transform seat, Transform eyes, Transform exit)
    {
        if (restoreCoroutine != null)
        {
            StopCoroutine(restoreCoroutine);
            restoreCoroutine = null;
            RestoreSuspendedBehaviours();
        }

        Transform cameraTransform = playerCamera.transform;
        seatAnchor = seat;
        viewAnchor = eyes;
        exitAnchor = exit;
        savedCameraLocalPosition = cameraTransform.localPosition;
        savedCameraLocalRotation = cameraTransform.localRotation;

        if (characterController != null)
        {
            savedCharacterControllerEnabled = characterController.enabled;
            characterController.enabled = false;
        }
        if (playerRigidbody != null)
        {
            savedRigidbodyKinematic = playerRigidbody.isKinematic;
            savedRigidbodyGravity = playerRigidbody.useGravity;
            playerRigidbody.isKinematic = true;
            playerRigidbody.useGravity = false;
        }

        activity = playerRoot.GetComponent<PlayerNeedsActivityController>();
        if (activity != null) activity.SetDrivingState(true);
        SuspendPlayerBehaviours();
        HidePlayerRenderers(true);

        cameraYaw = 0f;
        cameraPitch = 0f;
        seated = true;
        FollowSeat();
    }

    private void LateUpdate()
    {
        if (!seated) return;
        if (!playerRoot || !playerCamera || !seatAnchor || !viewAnchor || !exitAnchor ||
            !seatAnchor.gameObject.activeInHierarchy || !viewAnchor.gameObject.activeInHierarchy ||
            (!van && !passengerBus && !seatedVehicle))
        {
            ForceExit();
            return;
        }
        FollowSeat();
    }

    // Keep both original hierarchies intact. Deactivating Eyes or unloading a vehicle
    // must never deactivate the player or require reparenting inside OnDisable.
    private void FollowSeat()
    {
        lastSafeExitPosition = exitAnchor.position;
        lastSafeExitRotation = exitAnchor.rotation;
        playerRoot.SetPositionAndRotation(seatAnchor.position, seatAnchor.rotation);
        Quaternion look = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        playerCamera.transform.SetPositionAndRotation(viewAnchor.position, viewAnchor.rotation * look);
    }

    public bool TryExit()
    {
        if (van || passengerBus || !seated || (seatedVehicle != null && !seatedVehicle.IsStopped))
            return false;
        ExitInternal(false);
        return true;
    }

    /// <summary>Emergency recovery if the vehicle or this component is disabled/destroyed.</summary>
    public void ForceExit()
    {
        if (!seated) return;
        if (exitAnchor)
        {
            lastSafeExitPosition = exitAnchor.position;
            lastSafeExitRotation = exitAnchor.rotation;
        }
        ExitInternal(true);
    }

    private void ExitInternal(bool immediateRestore)
    {
        RailwayDraisineVehicle previous = seatedVehicle;
        Transform cameraTransform = playerCamera != null ? playerCamera.transform : null;
        Vector3 exitPosition = previous != null && previous.ExitPoint != null
            ? previous.ExitPoint.position : lastSafeExitPosition;
        Quaternion exitRotation = previous != null && previous.ExitPoint != null
            ? previous.ExitPoint.rotation : lastSafeExitRotation;

        seated = false;
        seatAnchor = viewAnchor = exitAnchor = null;
        if (van) van.Park();
        van = null;
        passengerBus = null;
        seatedVehicle = null;
        if (activity != null) activity.SetDrivingState(false);
        activity = null;
        if (previous != null)
            previous.ReleaseDriver(this);

        if (playerRoot != null)
            playerRoot.SetPositionAndRotation(exitPosition, exitRotation);
        if (cameraTransform != null)
        {
            cameraTransform.localPosition = savedCameraLocalPosition;
            cameraTransform.localRotation = savedCameraLocalRotation;
        }

        if (playerRigidbody != null)
        {
            playerRigidbody.isKinematic = savedRigidbodyKinematic;
            playerRigidbody.useGravity = savedRigidbodyGravity;
        }
        if (characterController != null)
            characterController.enabled = savedCharacterControllerEnabled;

        HidePlayerRenderers(false);
        SetPrompt(string.Empty);
        if (immediateRestore || !isActiveAndEnabled)
            RestoreSuspendedBehaviours();
        else
            restoreCoroutine = StartCoroutine(RestoreControlsNextFrame());
    }

    private IEnumerator RestoreControlsNextFrame()
    {
        // E was used to exit. Restore other E-interaction components AFTER that input frame.
        yield return null;
        RestoreSuspendedBehaviours();
        restoreCoroutine = null;
    }

    private void SuspendPlayerBehaviours()
    {
        suspendedBehaviours.Clear();
        suspendedStates.Clear();
        if (automaticallyPauseKnownPlayerScripts && playerRoot != null)
        {
            MonoBehaviour[] behaviours = playerRoot.GetComponentsInChildren<MonoBehaviour>(true);
            foreach (MonoBehaviour behaviour in behaviours)
            {
                if (behaviour == null || behaviour == this)
                    continue;
                string name = behaviour.GetType().Name;
                if (name == "TestCharecterController" || name == "cameralLoock" ||
                    name == "CameraRayManager" || name == "RailwaySwitchLeverInteractor" ||
                    name == "FirstPersonHandController")
                    Suspend(behaviour);
            }
        }
        if (disableWhileSeated != null)
            foreach (MonoBehaviour behaviour in disableWhileSeated)
                Suspend(behaviour);
    }

    private void Suspend(MonoBehaviour behaviour)
    {
        if (behaviour == null || behaviour == this || suspendedBehaviours.Contains(behaviour))
            return;
        suspendedBehaviours.Add(behaviour);
        suspendedStates.Add(behaviour.enabled);
        behaviour.enabled = false;
    }

    private void RestoreSuspendedBehaviours()
    {
        for (int i = 0; i < suspendedBehaviours.Count; i++)
        {
            MonoBehaviour behaviour = suspendedBehaviours[i];
            if (behaviour != null)
                behaviour.enabled = suspendedStates[i];
        }
        suspendedBehaviours.Clear();
        suspendedStates.Clear();
    }

    private Renderer[] seatedRenderers;

    private void HidePlayerRenderers(bool hide)
    {
        if (hide)
        {
            hiddenRendererStates.Clear();
            seatedRenderers = hideWhileSeated;
            if ((van || passengerBus) && (seatedRenderers == null || seatedRenderers.Length == 0))
                seatedRenderers = playerRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (seatedRenderers == null)
                return;
            foreach (Renderer renderer in seatedRenderers)
            {
                hiddenRendererStates.Add(renderer != null && renderer.enabled);
                if (renderer != null)
                    renderer.enabled = false;
            }
            return;
        }
        if (seatedRenderers == null)
            return;
        for (int i = 0; i < seatedRenderers.Length && i < hiddenRendererStates.Count; i++)
            if (seatedRenderers[i] != null)
                seatedRenderers[i].enabled = hiddenRendererStates[i];
        hiddenRendererStates.Clear();
        seatedRenderers = null;
    }

    private void UpdateDriverLook()
    {
        if (playerCamera == null)
            return;
        float yaw = cameraYaw + Input.GetAxis("Mouse X") * mouseSensitivity;
        cameraYaw = passengerBus ? Mathf.DeltaAngle(0f, yaw)
            : Mathf.Clamp(yaw, -maxHorizontalLook, maxHorizontalLook);
        cameraPitch = Mathf.Clamp(cameraPitch - Input.GetAxis("Mouse Y") * mouseSensitivity,
            -maxVerticalLook, maxVerticalLook);
    }

    private void SetPrompt(string text)
    {
        if (promptText != null && promptText.text != text)
            promptText.text = text;
    }

    private void OnDisable()
    {
        if (seated)
            ForceExit();
        if (restoreCoroutine != null)
        {
            StopCoroutine(restoreCoroutine);
            restoreCoroutine = null;
            RestoreSuspendedBehaviours();
        }
        SetPrompt(string.Empty);
    }

    private void OnDestroy()
    {
        ForceExit();
    }
}

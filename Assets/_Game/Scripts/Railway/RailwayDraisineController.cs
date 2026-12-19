using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Moves a draisine along the centreline of RailwaySpline, including forward-facing
/// turnouts and reverse travel from a branch back onto its parent line.
/// This is a track-constrained controller, not a wheel/derailment physics simulation.
/// </summary>
[DisallowMultipleComponent]
public sealed class RailwayDraisineController : MonoBehaviour
{
    [Header("Starting position")]
    [SerializeField] private RailwaySpline startSpline;
    [SerializeField, Min(0f)] private float startDistance;
    [Tooltip("Height of the vehicle pivot above the spline centreline, in metres.")]
    [SerializeField] private float heightAboveTrack = 0.25f;

    [Header("Motion")]
    [SerializeField, Min(0.1f)] private float maxForwardSpeed = 8f;
    [SerializeField, Min(0.1f)] private float maxReverseSpeed = 3f;
    [SerializeField, Min(0.1f)] private float acceleration = 2f;
    [SerializeField, Min(0.1f)] private float braking = 7f;
    [SerializeField, Min(0f)] private float coastingDeceleration = 0.8f;

    [Header("Test controls")]
    [Tooltip("Enable W / S / Space keyboard controls. Disable when another driving/input system takes over.")]
    [SerializeField] private bool useKeyboardInput = true;

    [Header("Turnouts")]
    [Tooltip("Automatically finds RailwayTurnout components in the loaded scene at Start. You can also fill the list manually.")]
    [SerializeField] private bool autoFindTurnouts = true;
    [SerializeField] private List<RailwayTurnout> turnouts = new List<RailwayTurnout>();
    [Tooltip("Distance from the switch point within which manual switching is blocked. Include half the vehicle length.")]
    [SerializeField, Min(0.1f)] private float turnoutLockDistance = 4f;

    [Header("Physics")]
    [Tooltip("Optional kinematic Rigidbody on this object. If missing, the Transform is moved directly.")]
    [SerializeField] private Rigidbody vehicleBody;

    private RailwaySpline currentSpline;
    private float distanceOnSpline;
    private float signedSpeed;
    private float driveInput;
    private bool brakeInput;
    private bool initialized;
    private readonly HashSet<RailwayTurnout> occupiedTurnouts = new HashSet<RailwayTurnout>();

    private const float DistanceEpsilon = 0.0001f;
    private const int MaxConnectionsPerStep = 32;

    public RailwaySpline CurrentSpline => currentSpline;
    public float DistanceOnSpline => distanceOnSpline;
    public float SignedSpeedMetersPerSecond => signedSpeed;
    public float SpeedKilometresPerHour => Mathf.Abs(signedSpeed) * 3.6f;
    public bool IsReady => initialized;

    private void Reset()
    {
        vehicleBody = GetComponent<Rigidbody>();
    }

    private void OnValidate()
    {
        startDistance = Mathf.Max(0f, startDistance);
        maxForwardSpeed = Mathf.Max(0.1f, maxForwardSpeed);
        maxReverseSpeed = Mathf.Max(0.1f, maxReverseSpeed);
        acceleration = Mathf.Max(0.1f, acceleration);
        braking = Mathf.Max(0.1f, braking);
        coastingDeceleration = Mathf.Max(0f, coastingDeceleration);
        turnoutLockDistance = Mathf.Max(0.1f, turnoutLockDistance);
    }

    private void Awake()
    {
        if (vehicleBody == null)
            vehicleBody = GetComponent<Rigidbody>();

        if (vehicleBody != null)
        {
            if (!vehicleBody.isKinematic)
            {
                Debug.LogWarning("RailwayDraisineController: Rigidbody must be kinematic for spline movement; setting isKinematic=true.", this);
                vehicleBody.isKinematic = true;
            }
            vehicleBody.useGravity = false;
            vehicleBody.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    private void Start()
    {
        RefreshTurnouts();
        InitializeOnTrack();
    }

    private void Update()
    {
        if (!useKeyboardInput)
            return;

        bool forward = ReadForwardKey();
        bool reverse = ReadReverseKey();
        driveInput = forward == reverse ? 0f : forward ? 1f : -1f;
        brakeInput = ReadBrakeKey();
    }

    // A turntable reverses the vehicle, not the spline or the turnout network.
    public bool FacingStart { get; private set; }

    public bool SetFacingStart(bool towardsStart)
    {
        if (!initialized || Mathf.Abs(signedSpeed) > .001f) return false;
        FacingStart = towardsStart;
        ApplyPose(true);
        return true;
    }

    private void FixedUpdate()
    {
        if (!initialized || currentSpline == null)
            return;

        float dt = Time.fixedDeltaTime;
        if (brakeInput)
            signedSpeed = Mathf.MoveTowards(signedSpeed, 0f, braking * dt);
        else if (Mathf.Abs(driveInput) > 0.01f)
        {
            // Analog input 0..1 sets desired speed, not a full-speed on/off switch.
            float target = driveInput > 0f
                ? maxForwardSpeed * Mathf.Clamp01(driveInput)
                : maxReverseSpeed * Mathf.Clamp(driveInput, -1f, 0f);
            signedSpeed = Mathf.MoveTowards(signedSpeed, target, acceleration * dt);
        }
        else
            signedSpeed = Mathf.MoveTowards(signedSpeed, 0f, coastingDeceleration * dt);

        if (Mathf.Abs(signedSpeed) < 0.0005f)
            signedSpeed = 0f;

        if (signedSpeed != 0f)
            MoveAlongNetwork((FacingStart ? -signedSpeed : signedSpeed) * dt);

        ApplyPose();
        UpdateTurnoutLocks();
    }

    /// <summary>Analog requested speed: -1..0 reverse, 0 idle, 0..1 forward.</summary>
    public void SetDriveInput(float value)
    {
        driveInput = Mathf.Clamp(value, -1f, 1f);
    }

    public void SetBrakeInput(bool value)
    {
        brakeInput = value;
    }

    public void SetKeyboardControlEnabled(bool value)
    {
        useKeyboardInput = value;
        driveInput = 0f;
        brakeInput = false;
    }

    public void SetStartSpline(RailwaySpline spline, float distance = 0f)
    {
        startSpline = spline;
        startDistance = Mathf.Max(0f, distance);
    }

    [ContextMenu("Refresh Railway Turnouts")]
    public void RefreshTurnouts()
    {
        if (turnouts == null)
            turnouts = new List<RailwayTurnout>();

        turnouts.RemoveAll(t => t == null);
        if (!autoFindTurnouts)
            return;

        RailwayTurnout[] found = FindObjectsByType<RailwayTurnout>(FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
            if (found[i] != null && !turnouts.Contains(found[i]))
                turnouts.Add(found[i]);
    }

    [ContextMenu("Snap Draisine To Starting Track")]
    public void InitializeOnTrack()
    {
        ReleaseTurnoutLocks();
        currentSpline = startSpline;
        FacingStart = false;
        signedSpeed = 0f;
        driveInput = 0f;
        brakeInput = false;
        initialized = currentSpline != null && currentSpline.TotalLength > DistanceEpsilon;

        if (!initialized)
        {
            Debug.LogWarning("RailwayDraisineController: assign Start Spline with at least two control points.", this);
            return;
        }

        distanceOnSpline = Mathf.Clamp(startDistance, 0f, currentSpline.TotalLength);
        ApplyPose(true);
        UpdateTurnoutLocks();
    }

    /// <summary>For scripted positioning. Does not alter the serialized start position.</summary>
    public bool PlaceOnTrack(RailwaySpline spline, float distance)
    {
        if (spline == null || spline.TotalLength <= DistanceEpsilon)
            return false;

        ReleaseTurnoutLocks();
        currentSpline = spline;
        distanceOnSpline = Mathf.Clamp(distance, 0f, spline.TotalLength);
        signedSpeed = 0f;
        initialized = true;
        ApplyPose(true);
        UpdateTurnoutLocks();
        return true;
    }

    private void MoveAlongNetwork(float delta)
    {
        // A large step can cross more than one switch. Iterate through connection events,
        // consuming only the travelled portion before each connection.
        float remaining = delta;
        for (int iteration = 0; iteration < MaxConnectionsPerStep && Mathf.Abs(remaining) > DistanceEpsilon; iteration++)
        {
            float length = currentSpline.TotalLength;
            if (length <= DistanceEpsilon)
            {
                signedSpeed = 0f;
                return;
            }

            if (currentSpline.IsClosedLoop)
            {
                // Reverse travel on a closed loop has no branching event: wrap directly.
                if (remaining < 0f)
                {
                    distanceOnSpline = Mathf.Repeat(distanceOnSpline + remaining, length);
                    return;
                }

                // Forward travel can still encounter a branch at a switch.
                distanceOnSpline = Mathf.Repeat(distanceOnSpline, length);
            }

            if (remaining > 0f)
            {
                RailwayTurnout nextTurnout = FindNextBranchTurnout(distanceOnSpline, remaining);
                if (nextTurnout != null)
                {
                    float toJunction = Mathf.Max(0f, nextTurnout.JunctionDistance - distanceOnSpline);
                    remaining -= toJunction;
                    currentSpline = nextTurnout.BranchLine;
                    distanceOnSpline = 0f;
                    continue;
                }

                float available = length - distanceOnSpline;
                if (remaining <= available + DistanceEpsilon)
                {
                    distanceOnSpline = Mathf.Min(length, distanceOnSpline + remaining);
                    return;
                }

                if (currentSpline.IsClosedLoop)
                {
                    remaining -= available;
                    distanceOnSpline = 0f;
                    continue;
                }

                distanceOnSpline = length;
                signedSpeed = 0f;
                return;
            }

            // Moving towards the start of the spline. A procedural branch begins
            // at its parent turnout, so its negative end joins the main line.
            float toStart = distanceOnSpline;
            if (-remaining <= toStart + DistanceEpsilon)
            {
                distanceOnSpline = Mathf.Max(0f, distanceOnSpline + remaining);
                return;
            }

            RailwayTurnout parentTurnout = FindParentTurnout(currentSpline);
            if (parentTurnout != null && parentTurnout.MainLine != null)
            {
                remaining += toStart;
                currentSpline = parentTurnout.MainLine;
                distanceOnSpline = Mathf.Clamp(parentTurnout.JunctionDistance, 0f, currentSpline.TotalLength);
                continue;
            }

            if (currentSpline.IsClosedLoop)
            {
                remaining += toStart;
                distanceOnSpline = length;
                continue;
            }

            distanceOnSpline = 0f;
            signedSpeed = 0f;
            return;
        }

        if (Mathf.Abs(remaining) > DistanceEpsilon)
        {
            signedSpeed = 0f;
            Debug.LogWarning("RailwayDraisineController: too many railway connections in one physics step; stopping.", this);
        }
    }

    private RailwayTurnout FindNextBranchTurnout(float currentDistance, float step)
    {
        RailwayTurnout closest = null;
        float best = float.PositiveInfinity;
        float end = Mathf.Min(currentSpline.TotalLength, currentDistance + step);

        for (int i = 0; i < turnouts.Count; i++)
        {
            RailwayTurnout turnout = turnouts[i];
            if (turnout == null || !turnout.isActiveAndEnabled || turnout.MainLine != currentSpline ||
                turnout.BranchLine == null || turnout.SelectedRoute != RailwayTurnout.Route.Branch)
                continue;

            float junction = turnout.JunctionDistance;
            if (junction < currentDistance - DistanceEpsilon || junction > end + DistanceEpsilon)
                continue;

            // Ignore a switch placed beyond the actual main spline length.
            if (junction > currentSpline.TotalLength)
                continue;

            if (junction < best)
            {
                best = junction;
                closest = turnout;
            }
        }
        return closest;
    }

    private RailwayTurnout FindParentTurnout(RailwaySpline branch)
    {
        for (int i = 0; i < turnouts.Count; i++)
        {
            RailwayTurnout turnout = turnouts[i];
            if (turnout != null && turnout.isActiveAndEnabled && turnout.BranchLine == branch)
                return turnout;
        }
        return null;
    }

    private void ApplyPose(bool immediate = false)
    {
        if (currentSpline == null || !currentSpline.TryGetFrameAtDistance(
                distanceOnSpline, out Vector3 centre, out Vector3 tangent, out _, out Vector3 up))
            return;

        Vector3 targetPosition = centre + up * heightAboveTrack;
        Quaternion targetRotation = Quaternion.LookRotation(FacingStart ? -tangent : tangent, up);
        if (vehicleBody != null)
        {
            if (immediate || !Application.isPlaying)
            {
                vehicleBody.position = targetPosition;
                vehicleBody.rotation = targetRotation;
            }
            else
            {
                vehicleBody.MovePosition(targetPosition);
                vehicleBody.MoveRotation(targetRotation);
            }
        }
        else
        {
            transform.SetPositionAndRotation(targetPosition, targetRotation);
        }
    }

    private void UpdateTurnoutLocks()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < turnouts.Count; i++)
        {
            RailwayTurnout turnout = turnouts[i];
            if (turnout == null)
                continue;

            bool nearMain = turnout.MainLine == currentSpline &&
                            Mathf.Abs(distanceOnSpline - turnout.JunctionDistance) <= turnoutLockDistance;
            bool nearBranch = turnout.BranchLine == currentSpline &&
                              distanceOnSpline <= turnoutLockDistance;
            bool shouldLock = initialized && turnout.isActiveAndEnabled && (nearMain || nearBranch);
            if (shouldLock)
            {
                // Re-register each tick so toggling the turnout GameObject cannot leave a stale lock.
                turnout.RegisterDraisineOccupancy(this, true);
                occupiedTurnouts.Add(turnout);
            }
            else if (occupiedTurnouts.Remove(turnout))
            {
                turnout.RegisterDraisineOccupancy(this, false);
            }
        }
    }

    private void ReleaseTurnoutLocks()
    {
        foreach (RailwayTurnout turnout in occupiedTurnouts)
            if (turnout != null)
                turnout.RegisterDraisineOccupancy(this, false);
        occupiedTurnouts.Clear();
    }

    private void OnDisable()
    {
        ReleaseTurnoutLocks();
        signedSpeed = 0f;
    }

    private void OnDestroy()
    {
        ReleaseTurnoutLocks();
    }

    private void OnDrawGizmosSelected()
    {
        RailwaySpline spline = Application.isPlaying ? currentSpline : startSpline;
        float distance = Application.isPlaying ? distanceOnSpline : startDistance;
        if (spline == null || !spline.TryGetFrameAtDistance(distance, out Vector3 point, out _, out _, out Vector3 up))
            return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(point + up * heightAboveTrack, 0.3f);
    }

    private static bool ReadForwardKey()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.W);
#elif ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.wKey.isPressed;
#else
        return false;
#endif
    }

    private static bool ReadReverseKey()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.S);
#elif ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.sKey.isPressed;
#else
        return false;
#endif
    }

    private static bool ReadBrakeKey()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.Space);
#elif ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
        return false;
#endif
    }
}

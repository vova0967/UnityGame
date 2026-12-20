using System;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public class TestCharecterController : MonoBehaviour
{
    [Header("Движение")]
    public CharacterController controller;
    public float normalMoveSpeed = 5f;
    public float runSpeed = 10f;
    public float crouchSpeed = 2.5f;
    public float jumpHeight = 3f;
    public float gravity = -20f;

    [Header("Отклик движения, м/с²")]
    [Min(1f)] public float acceleration = 30f;
    [Min(1f)] public float brakingRate = 43f;
    [Min(0f)] public float airControl = 8f;

    [Header("Приседание")]
    public float crouchHeight = 1f;
    public float standingHeight = 2f;
    [HideInInspector] public float crouchCenterY = 0.5f;
    public float standingCenterY;

    [Header("Анимация")]
    public Animator animator;
    public float maxRotationSpeed = 300f;
    public float dampTime = 0.1f;

    [Serializable]
    public struct SurfaceSounds
    {
        public PhysicsMaterial physicMaterial;
        public AudioClip[] clips;
    }

    [Header("Аудио и поверхности")]
    public AudioSource audioSource;
    public TerrainChecker terrainChecker;
    public SurfaceSounds[] regularSurfaces;

    [Header("Звуки Terrain")]
    public AudioClip[] grassClips;
    public AudioClip[] sandClips;
    public AudioClip[] stoneClips;

    private readonly int speedHash = Animator.StringToHash("Speed");
    private readonly int speedYHash = Animator.StringToHash("SpeedY");
    private readonly int isInAirHash = Animator.StringToHash("IsInAir");
    private readonly int crouchHash = Animator.StringToHash("prised");
    private readonly int rootHash = Animator.StringToHash("Root");
    private readonly int jumpHash = Animator.StringToHash("Jump");

    private static readonly int movedState = Animator.StringToHash("moved");
    private static readonly int crouchState = Animator.StringToHash("priced");
    private static readonly int jumpState = Animator.StringToHash("Base Layer.Jump");
    private static readonly int fallState = Animator.StringToHash("Base Layer.Jump_Loop");

    private readonly Collider[] overhead = new Collider[16];
    private Vector3 planarVelocity;
    private float verticalSpeed;
    private bool isGrounded;
    private bool isCrouching;
    private float lastYRotation;
    private cameralLoock cachedMouseLook;
    private float jumpRequest, groundGrace, airborneTime, stance;
    private float nextStep;
    private int strideState, lastHalfCycle;
    private bool wasActive;

    public bool IsGrounded => isGrounded;
    public bool IsCrouching => isCrouching;
    public bool IsMoving { get; private set; }
    public bool IsRunning { get; private set; }
    public float HorizontalSpeed { get; private set; }
    internal float StridePhase { get; private set; }
    internal bool InLocomotion => strideState != 0;
    internal float EyeDrop => standingHeight - controller.height;

    public event Action Jumped;

    private void Start()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        if (controller == null)
        {
            enabled = false;
            return;
        }

        standingHeight = controller.height;
        standingCenterY = controller.center.y;
        crouchHeight = Mathf.Clamp(crouchHeight, 2f * controller.radius, standingHeight);
        crouchCenterY = standingCenterY - (standingHeight - crouchHeight) * 0.5f;
        cachedMouseLook = GetComponentInChildren<cameralLoock>(true);
    }

    private void Update()
    {
        if (!controller || !controller.enabled)
        {
            if (wasActive) StopMotion();
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (!wasActive)
        {
            isGrounded = controller.isGrounded;
            lastYRotation = transform.eulerAngles.y;
            wasActive = true;
        }

        bool groundedBeforeMove = isGrounded;
        groundGrace = isGrounded ? 0.085f : Mathf.Max(0f, groundGrace - dt);
        jumpRequest = Input.GetButtonDown("Jump") ? 0.12f : Mathf.Max(0f, jumpRequest - dt);
        if (Input.GetKeyDown(KeyCode.C))
            isCrouching = !isCrouching;

        bool jump = jumpRequest > 0f && groundGrace > 0f && gravity < 0f && jumpHeight > 0f;
        if (jump) isCrouching = false;
        UpdateStance(dt);
        if (isCrouching) jump = false;

        Vector3 input = Vector3.ClampMagnitude(
            new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical")), 1f);
        bool hasInput = input.sqrMagnitude > 0.001f;
        bool sprint = !isCrouching && hasInput && Input.GetKey(KeyCode.LeftShift);
        float speed = isCrouching ? crouchSpeed : (sprint ? runSpeed : normalMoveSpeed);
        Vector3 target = transform.TransformDirection(input) * speed;

        // Brake faster on reversal. Releasing input in mid-air preserves take-off momentum.
        bool braking = !hasInput || Vector3.Dot(planarVelocity, target) < 0f ||
                       planarVelocity.sqrMagnitude > target.sqrMagnitude;
        float rate = isGrounded ? (braking ? brakingRate : acceleration) : (hasInput ? airControl : 0f);
        Vector3 displacement = IntegratePlanar(ref planarVelocity, target, rate, dt);

        if (jump)
        {
            verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            groundGrace = jumpRequest = 0f;
        }
        else if (isGrounded)
        {
            verticalSpeed = -2f;
        }

        float verticalStep = (verticalSpeed + 0.5f * gravity * dt) * dt;
        verticalSpeed += gravity * dt;
        CollisionFlags hits = controller.Move(displacement + Vector3.up * verticalStep);
        if ((hits & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
            verticalSpeed = 0f;
        isGrounded = (hits & CollisionFlags.Below) != 0 && verticalSpeed <= 0f;

        float impact = isGrounded && !groundedBeforeMove && airborneTime > 0.09f
            ? Mathf.InverseLerp(3.2f, 10.5f, -verticalSpeed) : 0f;
        airborneTime = isGrounded ? 0f : airborneTime + dt;
        if (isGrounded) verticalSpeed = 0f;

        Vector3 actual = controller.velocity;
        actual.y = 0f;
        if ((hits & CollisionFlags.Sides) != 0 && actual.sqrMagnitude < planarVelocity.sqrMagnitude)
            planarVelocity = actual;

        HorizontalSpeed = actual.magnitude;
        IsMoving = isGrounded && HorizontalSpeed > 0.05f;
        IsRunning = IsMoving && sprint && HorizontalSpeed > normalMoveSpeed;
        float yaw = transform.eulerAngles.y;
        float turnRate = Mathf.DeltaAngle(lastYRotation, yaw) / dt;
        lastYRotation = yaw;
        Vector3 local = transform.InverseTransformDirection(actual);
        bool tookOff = jump && !isGrounded;
        UpdateAnimations(local, turnRate, tookOff, dt);
        if (tookOff) Jumped?.Invoke();
        if (impact > 0f) PlayFootfall();

        // Finalise the view before the interaction ray, hand targets and Animator evaluate.
        if (cachedMouseLook && cachedMouseLook.isActiveAndEnabled)
            cachedMouseLook.ApplyMotion(this, local, turnRate, impact, dt);
    }

    // Integrate the ramp and any remaining time at target speed separately.
    // This also keeps short stops consistent at different render rates.
    internal static Vector3 IntegratePlanar(ref Vector3 velocity, Vector3 target, float rate, float dt)
    {
        if (rate <= 0f) return velocity * dt;
        Vector3 before = velocity;
        float ramp = Mathf.Min(dt, (target - before).magnitude / rate);
        velocity = Vector3.MoveTowards(before, target, rate * dt);
        return velocity * dt + (before - velocity) * (0.5f * ramp);
    }

    private void UpdateStance(float dt)
    {
        if (!isCrouching && stance > 0f && !CanStand())
            isCrouching = true;

        float next = Mathf.MoveTowards(stance, isCrouching ? 1f : 0f, dt / 0.19f);
        if (next == stance) return;
        stance = next;
        float height = Mathf.SmoothStep(standingHeight, crouchHeight, stance);
        Vector3 center = controller.center;
        center.y = standingCenterY + (height - standingHeight) * 0.5f;
        // Shrink before lowering the centre, raise it before growing. Keep the sole fixed.
        if (height < controller.height) controller.height = height;
        controller.center = center;
        if (height > controller.height) controller.height = height;
    }

    private bool CanStand()
    {
        Vector3 scale = transform.lossyScale;
        float radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        Vector3 top = transform.TransformPoint(controller.center + Vector3.up * (controller.height * 0.5f))
                      - transform.up * radius;
        Vector3 raised = top + transform.up * (EyeDrop * Mathf.Abs(scale.y));
        // Do not mistake a wall already touching the controller skin for a roof.
        float inset = Mathf.Min(radius * 0.2f, controller.skinWidth);
        int count = Physics.OverlapCapsuleNonAlloc(top, raised + transform.up * inset, radius - inset, overhead,
            Physics.AllLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; ++i)
        {
            Collider other = overhead[i];
            if (!other.transform.IsChildOf(transform) &&
                !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer) &&
                !Physics.GetIgnoreCollision(controller, other))
                return false;
        }
        return count < overhead.Length;
    }

    private void UpdateAnimations(Vector3 local, float turnRate, bool jump, float dt)
    {
        if (!animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController)
        {
            strideState = 0;
            return;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool inAir = !isGrounded && (jump || airborneTime > 0.085f || verticalSpeed > 0f);
        // The authored Jump_Loop repeats until contact. Let the Animator play
        // take-off and landing at their own speed instead of scrubbing the clips.
        animator.SetBool(isInAirHash, inAir);
        animator.SetBool(crouchHash, isCrouching);

        // A buffered jump can arrive during landing or while leaving the crouch tree.
        // Do not queue a trigger that would fire much later when returning to moved.
        if (jump && inAir)
        {
            if (state.shortNameHash == movedState && !animator.IsInTransition(0))
                animator.SetTrigger(jumpHash);
            else if (animator.HasState(0, jumpState))
                animator.CrossFadeInFixedTime(jumpState, 0.055f, 0);
        }
        else if (inAir && (state.shortNameHash == movedState || state.shortNameHash == crouchState) &&
                 !animator.IsInTransition(0) && animator.HasState(0, fallState))
        {
            animator.CrossFadeInFixedTime(fallState, 0.08f, 0);
        }

        Vector2 blend = LocomotionBlend(local, isCrouching, normalMoveSpeed, runSpeed, crouchSpeed);
        float response = dampTime * 0.45f;
        animator.SetFloat(speedHash, blend.y, response, dt);
        animator.SetFloat(speedYHash, blend.x, response, dt);
        float turn = Mathf.Clamp(turnRate / Mathf.Max(maxRotationSpeed, 1f), -1f, 1f);
        float planted = isGrounded ? 1f - Mathf.InverseLerp(0.05f, 0.8f, HorizontalSpeed) : 0f;
        animator.SetFloat(rootHash, turn * planted * 0.4f, dampTime, dt);

        // Blended clips all emit ExecuteStep, sometimes for opposite feet. Use one
        // clock for the active tree, including crouch clips which have no events.
        int tree = state.shortNameHash;
        if (tree != movedState && tree != crouchState)
        {
            strideState = 0;
            return;
        }

        StridePhase = Mathf.Repeat(state.normalizedTime, 1f);
        int halfCycle = Mathf.FloorToInt(state.normalizedTime * 2f);
        if (strideState == tree && halfCycle != lastHalfCycle && IsMoving && !jump)
            PlayFootfall();
        lastHalfCycle = halfCycle;
        strideState = tree;
    }

    // Player_Base uses square Cartesian grids. A full diagonal must reach
    // both coordinates without multiplying the player's actual move speed.
    internal static Vector2 LocomotionBlend(Vector3 local, bool crouching, float walk, float run, float crouch)
    {
        float largest = Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.z));
        if (largest < 0.001f) return Vector2.zero;

        float speed = Mathf.Sqrt(local.x * local.x + local.z * local.z);
        float extent = crouching
            ? Mathf.InverseLerp(0f, crouch, speed)
            : 2f * Mathf.InverseLerp(0f, walk, speed) +
              3f * Mathf.InverseLerp(walk, Mathf.Max(walk, run), speed);
        return new Vector2(local.x, local.z) * (extent / largest);
    }

    // Keep the FBX event receiver for other controllers and clips.
    public void ExecuteStep()
    {
        if (!InLocomotion && IsMoving && isActiveAndEnabled)
            PlayFootfall();
    }

    private void PlayFootfall()
    {
        if (!audioSource || Time.time < nextStep) return;
        nextStep = Time.time + 0.19f;
        Vector3 origin = transform.position + Vector3.up * 0.5f;

        if (!Physics.Raycast(
                origin,
                Vector3.down,
                out RaycastHit hit,
                2f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
        {
            return;
        }

        if (hit.collider is TerrainCollider terrainCollider)
        {
            if (terrainChecker != null)
            {
                int index = terrainChecker.GetActiveTerrainTextureIdx(hit.point, terrainCollider);
                PlayRandomClip(GetTerrainClips(index));
            }

            return;
        }

        PhysicsMaterial hitMaterial = hit.collider.sharedMaterial;

        if (hitMaterial != null && regularSurfaces != null)
        {
            for (int i = 0; i < regularSurfaces.Length; i++)
            {
                if (regularSurfaces[i].physicMaterial == hitMaterial)
                {
                    PlayRandomClip(regularSurfaces[i].clips);
                    return;
                }
            }
        }

        PlayRandomClip(grassClips);
    }

    private void PlayRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0 || audioSource == null)
        {
            return;
        }

        AudioClip clip = clips[UnityEngine.Random.Range(0, clips.Length)];
        if (clip == null) return;
        audioSource.pitch = UnityEngine.Random.Range(0.9f, 1.1f);
        audioSource.volume = isCrouching ? 0.4f : 0.8f;
        audioSource.PlayOneShot(clip);
    }

    private AudioClip[] GetTerrainClips(int index)
    {
        switch (index)
        {
            case 1:
                return sandClips;
            case 2:
                return stoneClips;
            default:
                return grassClips;
        }
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.rigidbody && hit.rigidbody.TryGetComponent<VehicleImpact>(out var vehicle))
            vehicle.HitWalker(this, hit.normal);
    }

    private void OnDisable()
    {
        if (wasActive) StopMotion();
    }

    private void StopMotion()
    {
        wasActive = IsMoving = IsRunning = isGrounded = false;
        HorizontalSpeed = verticalSpeed = jumpRequest = groundGrace = airborneTime = 0f;
        planarVelocity = Vector3.zero;
        strideState = 0;
        if (cachedMouseLook) cachedMouseLook.ResetMotion();
        if (!animator || !animator.isInitialized || !animator.runtimeAnimatorController) return;
        animator.ResetTrigger(jumpHash);
        animator.SetBool(isInAirHash, false);
        animator.SetFloat(speedHash, 0f);
        animator.SetFloat(speedYHash, 0f);
        animator.SetFloat(rootHash, 0f);
    }

    public void FreezeController(bool freeze)
    {
        enabled = !freeze;

        if (cachedMouseLook == null)
        {
            cachedMouseLook = GetComponentInChildren<cameralLoock>();
        }

        if (cachedMouseLook != null)
        {
            cachedMouseLook.isLocked = freeze;
        }

        Cursor.lockState = freeze ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = freeze;
    }
}

// C# prefers TerrainChecker's instance overload, which samples the actual tile hit.
// Older project copies only expose the position-based lookup.
internal static class LegacyTerrainFootsteps
{
    internal static int GetActiveTerrainTextureIdx(
        this TerrainChecker checker, Vector3 worldPosition, TerrainCollider surface)
    {
        return checker.GetActiveTerrainTextureIdx(worldPosition);
    }
}

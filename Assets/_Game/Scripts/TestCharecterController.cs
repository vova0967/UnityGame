using System;
using UnityEngine;

public class TestCharecterController : MonoBehaviour
{
    [Header("Движение")]
    public CharacterController controller;
    public float normalMoveSpeed = 5f;
    public float runSpeed = 10f;
    public float crouchSpeed = 2.5f;
    public float jumpHeight = 3f;
    public float gravity = -20f;

    [Header("Приседание")]
    public float crouchHeight = 1f;
    public float standingHeight = 2f;
    public float crouchCenterY = 0.5f;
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

    private Vector3 playerVelocity;
    private bool isGrounded;
    private bool isCrouching;
    private float lastYRotation;
    private cameralLoock cachedMouseLook;

    public bool IsGrounded => isGrounded;
    public bool IsCrouching => isCrouching;
    public bool IsMoving { get; private set; }
    public bool IsRunning { get; private set; }
    public float HorizontalSpeed { get; private set; }

    public event Action Jumped;

    private void Start()
    {
        if (controller == null)
        {
            controller = GetComponent<CharacterController>();
        }

        if (controller == null)
        {
            enabled = false;
            return;
        }

        standingHeight = controller.height;
        standingCenterY = controller.center.y;
        lastYRotation = transform.eulerAngles.y;

        cachedMouseLook = GetComponentInChildren<cameralLoock>();
        if (cachedMouseLook == null)
        {
            cachedMouseLook = FindAnyObjectByType<cameralLoock>();
        }
    }

    private void Update()
    {
        isGrounded = controller.isGrounded;

        if (isGrounded && playerVelocity.y < 0f)
        {
            playerVelocity.y = -2f;
        }

        if (Input.GetKeyDown(KeyCode.C))
        {
            ToggleCrouch();
        }

        float x = Input.GetAxis("Horizontal");
        float z = Input.GetAxis("Vertical");

        Vector3 move = transform.right * x + transform.forward * z;
        move = Vector3.ClampMagnitude(move, 1f);

        bool hasMoveInput = move.sqrMagnitude > 0.001f;
        bool wantsToRun = !isCrouching && hasMoveInput && Input.GetKey(KeyCode.LeftShift);

        float currentMoveSpeed = isCrouching
            ? crouchSpeed
            : (wantsToRun ? runSpeed : normalMoveSpeed);

        if (Input.GetButtonDown("Jump") && isGrounded && gravity < 0f && jumpHeight > 0f)
        {
            if (isCrouching)
            {
                ToggleCrouch();
            }

            playerVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            Jumped?.Invoke();

            if (animator != null)
            {
                animator.SetTrigger(jumpHash);
            }
        }

        // Integrate constant acceleration over the frame, including the jump frame.
        float dt = Time.deltaTime;
        float verticalStep = (playerVelocity.y + 0.5f * gravity * dt) * dt;
        playerVelocity.y += gravity * dt;

        CollisionFlags collisions = controller.Move(
            move * (currentMoveSpeed * dt) + Vector3.up * verticalStep);
        if ((collisions & CollisionFlags.Above) != 0 && playerVelocity.y > 0f)
            playerVelocity.y = 0f;
        isGrounded = controller.isGrounded;

        Vector3 horizontalVelocity = controller.velocity;
        horizontalVelocity.y = 0f;
        HorizontalSpeed = horizontalVelocity.magnitude;
        IsMoving = isGrounded && HorizontalSpeed > 0.05f;
        IsRunning = IsMoving && wantsToRun;

        UpdateAnimations();
    }

    private void ToggleCrouch()
    {
        isCrouching = !isCrouching;

        controller.height = isCrouching ? crouchHeight : standingHeight;
        controller.center = new Vector3(
            controller.center.x,
            isCrouching ? crouchCenterY : standingCenterY,
            controller.center.z);

        if (animator != null)
        {
            animator.SetBool(crouchHash, isCrouching);
        }
    }

    private void UpdateAnimations()
    {
        if (animator == null)
        {
            return;
        }

        Vector3 localVelocity =
            transform.InverseTransformDirection(controller.velocity);

        animator.SetFloat(speedHash, localVelocity.z, dampTime, Time.deltaTime);
        animator.SetFloat(speedYHash, localVelocity.x, dampTime, Time.deltaTime);
        animator.SetBool(isInAirHash, !isGrounded);

        float currentYRotation = transform.eulerAngles.y;
        float angleDelta = Mathf.DeltaAngle(lastYRotation, currentYRotation);

        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        float rootValue = Mathf.Clamp(
            (angleDelta / deltaTime) / Mathf.Max(maxRotationSpeed, 0.01f),
            -1f,
            1f);

        animator.SetFloat(rootHash, rootValue, dampTime, Time.deltaTime);
        lastYRotation = currentYRotation;
    }

    /// <summary>
    /// Вызывается Animation Event на анимации шага.
    /// </summary>
    public void ExecuteStep()
    {
        if (!isGrounded || HorizontalSpeed < 0.1f)
        {
            return;
        }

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

    public void FreezeController(bool freeze)
    {
        if (freeze)
        {
            IsMoving = false;
            IsRunning = false;
            HorizontalSpeed = 0f;
        }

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

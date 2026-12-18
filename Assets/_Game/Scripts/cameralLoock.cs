using UnityEngine;

[DefaultExecutionOrder(-120)]
public class cameralLoock : MonoBehaviour
{
    [Header("Ссылки")]
    public Transform HeadBone;
    public Transform playerBody;

    [Header("Обзор")]
    public float mouseSensitivity = 100f;

    [HideInInspector] public bool followHeadRotation;
    [HideInInspector] public bool isLocked;

    [Header("Движение камеры")]
    [Tooltip("Дополнительный наклон, движение рук и расширение угла обзора. Положение камеры задаёт CamRoot.")]
    [Range(0f, 1.5f)] public float motionStrength = 1f;
    [Tooltip("Дополнительный угол обзора при беге, в градусах.")]
    [Range(0f, 8f)] public float sprintFov = 3.5f;

    private Camera viewCamera;
    internal Vector3 HandSway { get; private set; }
    private bool motionActive;
    private float gait, sprint, lean, breath, precision;
    private float landingTime, landingStrength, baseFov, lastFovOffset;
    private float xRotation;
    private CameraRayManager cameraRayManager;

    // Visual-only offset requested by PlayerAlcoholCameraEffect.
    // It is applied once in LateUpdate and removed at the start of
    // the next Update, so it never accumulates.
    private Quaternion alcoholVisualRotationOffset =
        Quaternion.identity;

    private bool alcoholVisualOffsetApplied;
    private Quaternion appliedAlcoholRotation;
    internal event System.Action BeforeCameraUpdate;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        cameraRayManager = GetComponent<CameraRayManager>();
        viewCamera = GetComponent<Camera>();
        SyncRotationAfterFix();
    }

    private void Update()
    {
        // Remove the outermost visual layer before restoring the camera base pose.
        BeforeCameraUpdate?.Invoke();
        RemoveAppliedAlcoholVisualOffset();

        if (followHeadRotation || isLocked)
        {
            ResetMotion();
            return;
        }
        if (Time.deltaTime <= 0f) return;

        // Когда игрок удерживает предмет и зажимает ПКМ, движение мыши
        // должно вращать предмет, а не одновременно поворачивать камеру.
        if (cameraRayManager != null &&
            cameraRayManager.IsHoldingObject &&
            Input.GetMouseButton(1))
        {
            return;
        }

        // Mouse axes already report displacement per frame. Preserve the previous
        // sensitivity at 60 FPS without scaling a second time by frame duration.
        const float referenceFrame = 1f / 60f;
        float mouseX =
            Input.GetAxis("Mouse X") * mouseSensitivity * referenceFrame;

        float mouseY =
            Input.GetAxis("Mouse Y") * mouseSensitivity * referenceFrame;

        xRotation = Mathf.Clamp(xRotation - mouseY, -70f, 78f);
        transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        if (playerBody != null)
        {
            playerBody.Rotate(Vector3.up * mouseX);
        }
    }

    private void LateUpdate()
    {
        // CamRoot already includes the eye offset, stride and crouch from Animator.
        // Follow the finished pose, keeping mouse aim independent during gameplay.
        if (HeadBone)
        {
            transform.position = HeadBone.position;
            if (followHeadRotation)
                transform.rotation = HeadBone.rotation;
        }

        if (!followHeadRotation && !isLocked && Time.deltaTime > 0f)
            ApplyAlcoholVisualOffset();
    }

    private static float Response(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

    internal void ApplyMotion(TestCharecterController motor, Vector3 velocity, float turnRate,
        float impact, float dt)
    {
        if (isLocked || followHeadRotation || !playerBody) return;

        float speed = motor.HorizontalSpeed;
        float gaitTarget = motor.IsCrouching ? Mathf.Min(0.38f, speed * 0.5f) : Mathf.Clamp01(speed / 3f);
        if (!motor.IsMoving || !motor.InLocomotion) gaitTarget = 0f;
        float sprintTarget = motor.IsRunning ? Mathf.InverseLerp(3f, 6f, speed) : 0f;
        float response = Response(13f, dt);
        gait = Mathf.Lerp(gait, gaitTarget, response);
        sprint = Mathf.Lerp(sprint, sprintTarget, Response(8f, dt));
        bool aiming = cameraRayManager && (cameraRayManager.HasBusyHands ||
                      (cameraRayManager.selectedItem && speed < 1f));
        precision = Mathf.Lerp(precision, aiming ? 1f : 0f, Response(18f, dt));

        // Lean around the optical axis only. Never change where the crosshair points.
        float leanTarget = -0.78f * Mathf.Clamp(velocity.x / 4f, -1f, 1f)
                           -0.52f * Mathf.Clamp(turnRate / 230f, -1f, 1f);
        lean = Mathf.Lerp(lean, leanTarget, Response(10f, dt));
        float strength = motionStrength * (1f - 0.85f * precision);
        float cycle = motor.StridePhase * (2f * Mathf.PI);
        float sway = Mathf.Sin(cycle);
        float lift = -Mathf.Cos(2f * cycle - 0.45f);
        float roll = lean + sway * gait * (0.28f + sprint * 0.18f);
        transform.localRotation = Quaternion.Euler(xRotation, 0f, strength * roll);

        // A damped impulse on contact. Its size depends on fall speed, not frame count.
        if (impact > 0f)
        {
            landingTime = 0f;
            landingStrength = impact;
        }
        float landing = landingStrength * Mathf.Sin(landingTime * 28f) * Mathf.Exp(-13f * landingTime);
        landingTime = Mathf.Min(1f, landingTime + dt);
        breath = Mathf.Repeat(breath + dt * 1.57f, 2f * Mathf.PI);
        float idle = motor.IsGrounded ? (1f - gait) * Mathf.Sin(breath) : 0f;
        // Apply extra positional motion only to the carried item.
        // Transfer, use and tool contact points remain fixed in their own spaces.
        HandSway = transform.rotation * new Vector3(
            0.009f * lean - 0.006f * sway * gait,
            0.004f * lift * gait - 0.018f * landing + 0.0015f * idle,
            -0.006f * sprint) * motionStrength;

        ApplyFov(sprintFov * sprint * (1f - precision) * Mathf.Min(1f, motionStrength));
        motionActive = true;
    }

    private void ApplyFov(float add)
    {
        if (!viewCamera) return;
        if (add < 0.01f) add = 0f;
        if (add == 0f && lastFovOffset == 0f) return;
        // A cutscene or an options menu can set a new base FOV.
        if (lastFovOffset == 0f || Mathf.Abs(viewCamera.fieldOfView - (baseFov + lastFovOffset)) > 0.01f)
            baseFov = viewCamera.fieldOfView;
        viewCamera.fieldOfView = baseFov + add;
        lastFovOffset = add;
    }

    internal void ResetMotion()
    {
        ApplyFov(0f);
        if (!motionActive) return;
        BeforeCameraUpdate?.Invoke();
        RemoveAppliedAlcoholVisualOffset();
        transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        HandSway = Vector3.zero;
        motionActive = false;
        gait = sprint = lean = precision = landingStrength = 0f;
    }

    public void SetAlcoholVisualRotationOffset(
        Quaternion offset)
    {
        alcoholVisualRotationOffset =
            offset;
    }

    public void ClearAlcoholVisualRotationOffset()
    {
        BeforeCameraUpdate?.Invoke();
        RemoveAppliedAlcoholVisualOffset();
        alcoholVisualRotationOffset = Quaternion.identity;
    }

    private void ApplyAlcoholVisualOffset()
    {
        if (alcoholVisualOffsetApplied)
        {
            RemoveAppliedAlcoholVisualOffset();
        }

        if (alcoholVisualRotationOffset ==
            Quaternion.identity)
        {
            return;
        }

        transform.localRotation =
            transform.localRotation *
            alcoholVisualRotationOffset;

        appliedAlcoholRotation = alcoholVisualRotationOffset;
        alcoholVisualOffsetApplied = true;
    }

    private void RemoveAppliedAlcoholVisualOffset()
    {
        if (!alcoholVisualOffsetApplied)
        {
            return;
        }

        transform.localRotation =
            transform.localRotation *
            Quaternion.Inverse(appliedAlcoholRotation);

        alcoholVisualOffsetApplied = false;
    }

    private void OnDisable()
    {
        ClearAlcoholVisualRotationOffset();
        ResetMotion();
    }

    public void SyncRotationAfterFix()
    {
        float angle = transform.localEulerAngles.x;

        if (angle > 180f)
        {
            angle -= 360f;
        }

        xRotation = Mathf.Clamp(angle, -70f, 78f);
    }

    public void ForceSyncRotationOnExit()
    {
        SyncRotationAfterFix();
        transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
    }
}

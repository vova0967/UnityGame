using UnityEngine;

public class cameralLoock : MonoBehaviour
{
    [Header("Ссылки")]
    public Transform HeadBone;
    public Transform playerBody;

    [Header("Обзор")]
    public float mouseSensitivity = 100f;

    [HideInInspector] public bool followHeadRotation;
    [HideInInspector] public bool isLocked;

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
#if UNITY_EDITOR
    public static event System.Action<cameralLoock> LookUpdateStarted;
#endif

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        cameraRayManager = GetComponent<CameraRayManager>();
        SyncRotationAfterFix();
    }

    private void Update()
    {
#if UNITY_EDITOR
        LookUpdateStarted?.Invoke(this);
#endif
        // Remove the outermost visual layer before restoring the camera base pose.
        BeforeCameraUpdate?.Invoke();
        RemoveAppliedAlcoholVisualOffset();

        if (followHeadRotation || isLocked || Time.deltaTime <= 0f)
        {
            return;
        }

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
        // Позицию камеры обновляем после Animator, чтобы убрать кадровое дрожание головы.
        if (HeadBone != null)
        {
            transform.position = HeadBone.position;

            if (followHeadRotation)
            {
                transform.rotation = HeadBone.rotation;
            }
        }

        ApplyAlcoholVisualOffset();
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

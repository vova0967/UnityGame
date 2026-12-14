using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Дверь без Animator.
/// Створка плавно поворачивается вокруг локальной оси DoorPivot.
/// Pivot должен находиться на петлях двери.
/// </summary>
[DisallowMultipleComponent]
public sealed class DoorController : MonoBehaviour
{
    [Header("Створка")]
    [Tooltip(
        "Transform, который реально вращается. " +
        "Его pivot должен находиться на петлях двери. " +
        "Если не назначен — используется Transform этого объекта."
    )]
    [SerializeField]
    private Transform doorPivot;

    [Header("Открывание")]
    [Tooltip(
        "Локальная ось вращения двери. " +
        "Для обычной вертикальной двери обычно (0, 1, 0)."
    )]
    [SerializeField]
    private Vector3 localRotationAxis =
        Vector3.up;

    [Tooltip(
        "Угол открытой двери относительно закрытого положения. " +
        "Знак определяет направление: например 95 или -95."
    )]
    [SerializeField, Range(-179f, 179f)]
    private float openAngleDegrees =
        95f;

    [Tooltip(
        "Примерное время полного открытия/закрытия."
    )]
    [SerializeField, Min(0.05f)]
    private float movementDuration =
        0.55f;

    [Tooltip(
        "Плавность разгона/торможения. " +
        "Меньше значение — движение жёстче."
    )]
    [SerializeField, Min(0.01f)]
    private float smoothTime =
        0.10f;

    [Header("Начальное состояние")]
    [SerializeField]
    private bool startsOpen;

    [Header("Звук")]
    [SerializeField]
    private AudioSource audioSource;

    [SerializeField]
    private AudioClip openSound;

    [SerializeField]
    private AudioClip closeSound;

    [Header("События")]
    [SerializeField]
    private UnityEvent onOpenStarted;

    [SerializeField]
    private UnityEvent onCloseStarted;

    [SerializeField]
    private UnityEvent onOpened;

    [SerializeField]
    private UnityEvent onClosed;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool targetOpen;

    [SerializeField]
    private float currentAngle;

    private Quaternion closedLocalRotation;
    private float angleVelocity;
    private bool initialized;
    public bool TargetOpen =>
        targetOpen;

    public bool IsOpen =>
        Mathf.Abs(
            Mathf.DeltaAngle(
                currentAngle,
                openAngleDegrees)) <=
        0.5f;

    public bool IsClosed =>
        Mathf.Abs(currentAngle) <=
        0.5f;

    public bool IsMoving =>
        Mathf.Abs(
            Mathf.DeltaAngle(
                currentAngle,
                GetTargetAngle())) >
        0.15f;

    public float MovementDuration =>
        Mathf.Max(
            0.05f,
            movementDuration);

    public Transform DoorPivot =>
        ResolvePivot();

    private void Awake()
    {
        InitializeIfNeeded();
    }

    private void OnEnable()
    {
        InitializeIfNeeded();
        ApplyRotationImmediate();
    }

    private void Update()
    {
        InitializeIfNeeded();
        TickDoor(
            Time.deltaTime);
    }

    public bool TryToggle(
        Transform interactor)
    {
        InitializeIfNeeded();

        SetOpen(
            !targetOpen);

        return true;
    }

    public void Open()
    {
        InitializeIfNeeded();
        SetOpen(true);
    }

    public void Close()
    {
        InitializeIfNeeded();
        SetOpen(false);
    }

    public void SetOpen(
        bool open)
    {
        InitializeIfNeeded();

        if (targetOpen == open &&
            !IsMoving)
        {
            return;
        }

        targetOpen = open;

        if (audioSource != null)
        {
            AudioClip clip =
                targetOpen
                    ? openSound
                    : closeSound;

            if (clip != null)
            {
                audioSource.PlayOneShot(
                    clip);
            }
        }

        if (targetOpen)
        {
            onOpenStarted?.Invoke();
        }
        else
        {
            onCloseStarted?.Invoke();
        }
    }

    private void TickDoor(
        float deltaTime)
    {
        float targetAngle =
            GetTargetAngle();

        float absoluteTravel =
            Mathf.Max(
                1f,
                Mathf.Abs(
                    openAngleDegrees));

        float maximumSpeed =
            absoluteTravel /
            Mathf.Max(
                0.05f,
                movementDuration);

        bool movingBefore =
            IsMoving;

        currentAngle =
            Mathf.SmoothDampAngle(
                currentAngle,
                targetAngle,
                ref angleVelocity,
                Mathf.Max(
                    0.01f,
                    smoothTime),
                maximumSpeed,
                Mathf.Max(
                    0f,
                    deltaTime));

        if (Mathf.Abs(
                Mathf.DeltaAngle(
                    currentAngle,
                    targetAngle)) <
            0.08f)
        {
            currentAngle =
                targetAngle;

            angleVelocity = 0f;
        }

        ApplyRotationImmediate();

        bool movingAfter =
            IsMoving;

        if (movingBefore &&
            !movingAfter)
        {
            if (targetOpen)
            {
                onOpened?.Invoke();
            }
            else
            {
                onClosed?.Invoke();
            }
        }

    }

    private void InitializeIfNeeded()
    {
        if (initialized)
        {
            return;
        }

        Transform pivot =
            ResolvePivot();

        if (pivot == null)
        {
            return;
        }

        closedLocalRotation =
            pivot.localRotation;

        targetOpen =
            startsOpen;

        currentAngle =
            startsOpen
                ? openAngleDegrees
                : 0f;

        angleVelocity = 0f;
        initialized = true;
    }

    private Transform ResolvePivot()
    {
        if (doorPivot == null)
        {
            doorPivot =
                transform;
        }

        return doorPivot;
    }

    private float GetTargetAngle()
    {
        return
            targetOpen
                ? openAngleDegrees
                : 0f;
    }

    private void ApplyRotationImmediate()
    {
        Transform pivot =
            ResolvePivot();

        if (pivot == null)
        {
            return;
        }

        Vector3 axis =
            localRotationAxis;

        if (axis.sqrMagnitude <
            0.000001f)
        {
            axis =
                Vector3.up;
        }

        axis.Normalize();

        pivot.localRotation =
            closedLocalRotation *
            Quaternion.AngleAxis(
                currentAngle,
                axis);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        movementDuration =
            Mathf.Max(
                0.05f,
                movementDuration);

        smoothTime =
            Mathf.Max(
                0.01f,
                smoothTime);

        if (localRotationAxis.sqrMagnitude <
            0.000001f)
        {
            localRotationAxis =
                Vector3.up;
        }
    }
#endif
}

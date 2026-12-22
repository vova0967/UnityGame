using System;
using UnityEngine;

public class CarBolt : MonoBehaviour
{
    public enum LocalDirection { X, Y, Z }

    [Header("Гаечный ключ")]
    [Tooltip("Размер гаечного ключа в миллиметрах, который подходит к этому болту.")]
    [SerializeField, Min(1)]
    private int requiredWrenchSizeMm = 13;

    [Tooltip(
        "Точка, к которой IK подводит рабочий конец ключа. " +
        "Расположите её в центре головки болта и поверните под нужную ориентацию ключа. " +
        "Если не задана, используется Transform самого болта."
    )]
    [SerializeField]
    private Transform wrenchTarget;

    [Tooltip("Локальная ось Wrench Target, вокруг которой ключ делает рабочий поворот.")]
    [SerializeField]
    private LocalDirection wrenchTurnAxis = LocalDirection.Z;

    [Header("Настройки смещения болта")]
    public LocalDirection pushDirection = LocalDirection.Z;
    public float pushDistance = 0.03f;
    public float tightenSpeed = 10f;

    [Header("Состояние")]
    [Range(0f, 100f)] public float progress;

    public event Action<CarBolt> ProgressChanged;

    // Optional precision selection for recessed and overlapping fasteners.
    // The wrench still needs the correct size, distance and a separate turn for every step.
    private static readonly System.Collections.Generic.List<CarBolt> visible =
        new System.Collections.Generic.List<CarBolt>();
    private void OnEnable() => visible.Add(this);
    private void OnDisable() => visible.Remove(this);

    internal static CarBolt SelectNearby(Ray ray, float reach, WrenchTool tool, CarBolt previous)
    {
        int start=previous ? visible.IndexOf(previous) : -1;
        for (int n=1;n<=visible.Count;n++)
        {
            var bolt=visible[(start+n)%visible.Count];
            if (bolt && bolt.InReach(ray,reach,tool)) return bolt;
        }
        return null;
    }

    internal bool InReach(Ray ray, float reach, WrenchTool tool)
    {
        if (!isActiveAndEnabled || !AcceptsWrench(tool)) return false;
        Vector3 delta = transform.position - ray.origin;
        return Vector3.Dot(delta,ray.direction)>0 && delta.sqrMagnitude<=reach*reach &&
               Vector3.Cross(delta,ray.direction).sqrMagnitude<.13f*.13f;
    }

    internal void UseAxis(LocalDirection axis) => wrenchTurnAxis = axis;
    internal void SetSize(int mm) => requiredWrenchSizeMm = mm;
    internal void SetProgress(float percent)
    {
        EnsureInitialized();
        progress = Mathf.Clamp(percent, 0f, 100f);
        UpdatePosition();
        ProgressChanged?.Invoke(this);
    }

    private Quaternion seatedRotation;
    private Vector3 screwedPosition;
    private Vector3 unscrewedPosition;
    private bool initialized;
    private Vector3? authoredAxis;

    internal float TravelMm => transform.parent.TransformVector(unscrewedPosition - screwedPosition).magnitude * 1000f;

    internal void ApplySeat(Transform part, MarussiaAssemblyLayout.Fastener seat)
    {
        if (transform == part || !transform.parent) return;
        EnsureInitialized();
        var head = WrenchTarget;
        var parent = transform.parent;
        var relative = Quaternion.Inverse(transform.rotation) * head.rotation;
        transform.rotation = part.rotation * seat.rotation * Quaternion.Inverse(relative);
        transform.position += part.position + part.rotation * seat.position - head.position;
        seatedRotation = transform.localRotation;
        screwedPosition = transform.localPosition;
        var outward = head.rotation * WrenchTurnAxisLocal;
        authoredAxis = parent.InverseTransformDirection(outward);
        unscrewedPosition = screwedPosition + parent.InverseTransformVector(outward * (seat.travelMm * .001f));
        UpdatePosition();
    }

    public int RequiredWrenchSizeMm =>
        Mathf.Max(
            1,
            requiredWrenchSizeMm);

    public Transform WrenchTarget =>
        wrenchTarget != null
            ? wrenchTarget
            : transform;

    public Vector3 WrenchTurnAxisLocal
    {
        get
        {
            switch (wrenchTurnAxis)
            {
                case LocalDirection.X:
                    return Vector3.right;

                case LocalDirection.Y:
                    return Vector3.up;

                default:
                    return Vector3.forward;
            }
        }
    }

    public bool AcceptsWrench(
        WrenchTool wrench)
    {
        return wrench != null &&
               wrench.WrenchSizeMm ==
               RequiredWrenchSizeMm;
    }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        seatedRotation = transform.localRotation;
        screwedPosition = transform.localPosition;

        Vector3 directionVector = Vector3.forward;
        if (pushDirection == LocalDirection.X) directionVector = Vector3.right;
        else if (pushDirection == LocalDirection.Y) directionVector = Vector3.up;

        unscrewedPosition = screwedPosition + directionVector * pushDistance;
        initialized = true;

        UpdatePosition();
    }

    internal void BindHead(Transform target)
    {
        wrenchTarget = target;
        wrenchTurnAxis = LocalDirection.Y;
    }

    // Signed travel in metres, independent of the imported model scale.
    internal void SetSeat(Vector3 seat, LocalDirection axis, float travel)
    {
        EnsureInitialized();
        pushDirection = axis;
        screwedPosition = seat;
        Vector3 direction = axis == LocalDirection.X ? Vector3.right :
            axis == LocalDirection.Y ? Vector3.up : Vector3.forward;
        unscrewedPosition = seat + direction * (travel / transform.parent.lossyScale.x);
        UpdatePosition();
    }

    public void Screw(float direction)
    {
        EnsureInitialized();

        if (Mathf.Approximately(direction, 0f))
        {
            return;
        }

        float oldProgress = progress;
        progress = Mathf.Clamp(progress + direction * tightenSpeed, 0f, 100f);

        if (Mathf.Approximately(progress, oldProgress))
        {
            return;
        }

        UpdatePosition();
        ProgressChanged?.Invoke(this);
    }

    /// <summary>
    /// Безопасный рабочий API для физического гаечного ключа.
    /// Болт изменяется только если размер ключа совпадает.
    /// </summary>
    public bool TryScrew(
        WrenchTool wrench,
        float direction,
        out float progressDelta)
    {
        progressDelta = 0f;

        if (!AcceptsWrench(wrench) ||
            Mathf.Approximately(
                direction,
                0f))
        {
            return false;
        }

        float before =
            progress;

        Screw(
            direction);

        progressDelta =
            Mathf.Abs(
                progress -
                before);

        return progressDelta >
               0.0001f;
    }

    private void UpdatePosition()
    {
        // Turn around the same parent-space axis as the axial travel.
        Vector3 axis = pushDirection == LocalDirection.X ? Vector3.right :
            pushDirection == LocalDirection.Y ? Vector3.up : Vector3.forward;
        axis = authoredAxis ?? axis;
        transform.localRotation = Quaternion.AngleAxis((progress - 100f) * 7.2f, axis) * seatedRotation;
        transform.localPosition = Vector3.Lerp(
            unscrewedPosition,
            screwedPosition,
            progress * 0.01f);
    }

    public bool IsTightened()
    {
        return progress >= 99.999f;
    }

    public void ResetBolt()
    {
        EnsureInitialized();

        bool changed = !Mathf.Approximately(progress, 0f);
        progress = 0f;
        UpdatePosition();

        if (changed)
        {
            ProgressChanged?.Invoke(this);
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        requiredWrenchSizeMm =
            Mathf.Max(
                1,
                requiredWrenchSizeMm);

        pushDistance =
            Mathf.Max(
                0f,
                pushDistance);

        tightenSpeed =
            Mathf.Max(
                0f,
                tightenSpeed);

        progress =
            Mathf.Clamp(
                progress,
                0f,
                100f);
    }
#endif
}

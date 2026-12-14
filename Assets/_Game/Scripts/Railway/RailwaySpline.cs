using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Editable centreline for a narrow-gauge railway.
/// Control points are ordinary child Transforms named Point_001, Point_002, etc.
/// The curve uses Catmull-Rom interpolation and exposes distance-based sampling
/// so the draisine controller can use the same path in a later stage.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class RailwaySpline : MonoBehaviour
{
    [Header("Path")]
    [SerializeField] private List<Transform> controlPoints = new List<Transform>();
    [SerializeField] private bool closedLoop;
    [SerializeField, Min(2)] private int samplesPerSegment = 16;

    [Header("Railway")]
    [Tooltip("Чистый просвет между внутренними гранями рельсов. Указывается в миллиметрах в инспекторе. Генератор учитывает ширину профиля рельса.")]
    [SerializeField, Min(0.2f)] private float gaugeMeters = 0.75f;

    [Header("Scene View")]
    [SerializeField] private bool drawGizmos = true;
    [SerializeField] private Color pathColor = new Color(1f, 0.72f, 0.12f, 1f);
    [SerializeField, Min(0.02f)] private float pointGizmoRadius = 0.12f;

    private struct PathSample
    {
        public Vector3 Position;
        public Vector3 Tangent;
        public Vector3 Right;
        public Vector3 Up;
        public float Distance;
    }

    private readonly List<PathSample> samples = new List<PathSample>();
    private bool cacheDirty = true;
    private int cachedPointHash;
    private float totalLength;
    private int samplingBatchDepth;

    public IReadOnlyList<Transform> ControlPoints => controlPoints;
    public int ControlPointCount => controlPoints == null ? 0 : controlPoints.Count;
    public bool IsClosedLoop => closedLoop;
    public float GaugeMeters => gaugeMeters;
    public bool DrawCurveInScene => drawGizmos;

    /// <summary>A stable-enough geometry fingerprint for live editor rebuilding.</summary>
    public int GeometrySignature
    {
        get
        {
            unchecked { return ComputePointHash() * 31 + gaugeMeters.GetHashCode(); }
        }
    }

    public float TotalLength
    {
        get
        {
            EnsureCache();
            return totalLength;
        }
    }

    private void OnEnable()
    {
        cacheDirty = true;
        EnsureCache();
    }

    private void OnValidate()
    {
        samplesPerSegment = Mathf.Max(2, samplesPerSegment);
        gaugeMeters = Mathf.Max(0.2f, gaugeMeters);
        pointGizmoRadius = Mathf.Max(0.02f, pointGizmoRadius);
        cacheDirty = true;
    }

    /// <summary>Refreshes the serialized point list from direct children named Point_###.</summary>
    [ContextMenu("Refresh Control Points From Children")]
    public void RefreshControlPointsFromChildren()
    {
        CollectControlPointsFromChildren();
        cacheDirty = true;
        EnsureCache();
    }

    public void AddControlPoint(Transform point)
    {
        if (point == null)
            return;

        if (controlPoints == null)
            controlPoints = new List<Transform>();

        if (!controlPoints.Contains(point))
            controlPoints.Add(point);

        cacheDirty = true;
    }

    /// <summary>Inserts an editable point at a specific index (editor tools).</summary>
    public void InsertControlPoint(int index, Transform point)
    {
        if (point == null)
            return;

        if (controlPoints == null)
            controlPoints = new List<Transform>();

        controlPoints.Remove(point);
        controlPoints.Insert(Mathf.Clamp(index, 0, controlPoints.Count), point);
        cacheDirty = true;
    }

    public void RemoveControlPoint(Transform point)
    {
        if (point != null && controlPoints != null && controlPoints.Remove(point))
            cacheDirty = true;
    }

    /// <summary>Returns a point on an individual Catmull-Rom segment, for inserting controls.</summary>
    public bool TryGetSegmentPosition(int segmentIndex, float t, out Vector3 position)
    {
        position = transform.position;
        if (controlPoints == null || controlPoints.Count < 2)
            return false;

        int segments = closedLoop ? controlPoints.Count : controlPoints.Count - 1;
        if (segmentIndex < 0 || segmentIndex >= segments)
            return false;

        position = EvaluateSegmentPosition(segmentIndex, Mathf.Clamp01(t));
        return true;
    }

    public Transform GetControlPoint(int index)
    {
        if (controlPoints == null || index < 0 || index >= controlPoints.Count)
            return null;

        return controlPoints[index];
    }

    public void MarkPathDirty()
    {
        cacheDirty = true;
    }

    /// <summary>Sets the clear gap between the inner faces of the two rails, in metres.</summary>
    public void SetGaugeMeters(float value)
    {
        gaugeMeters = Mathf.Max(0.2f, value);
        cacheDirty = true;
    }

    /// <summary>Rebuilds the arc-length cache. Safe to call from an editor tool or at runtime.</summary>
    public void RebuildCache()
    {
        if (controlPoints == null)
            controlPoints = new List<Transform>();

        controlPoints.RemoveAll(point => point == null);

        if (controlPoints.Count < 2)
            RefreshPointsIfNeeded();

        samples.Clear();
        totalLength = 0f;

        if (controlPoints.Count < 2)
        {
            cachedPointHash = ComputePointHash();
            cacheDirty = false;
            return;
        }

        int segmentCount = closedLoop ? controlPoints.Count : controlPoints.Count - 1;
        for (int segment = 0; segment < segmentCount; segment++)
        {
            for (int sampleIndex = 0; sampleIndex < samplesPerSegment; sampleIndex++)
            {
                float t = sampleIndex / (float)samplesPerSegment;
                Vector3 position = EvaluateSegmentPosition(segment, t);
                Vector3 tangent = EvaluateSegmentTangent(segment, t);
                AddRawSample(position, tangent);
            }
        }

        int finalSegment = segmentCount - 1;
        float finalT = 1f;
        AddRawSample(EvaluateSegmentPosition(finalSegment, finalT), EvaluateSegmentTangent(finalSegment, finalT));

        for (int i = 0; i < samples.Count; i++)
        {
            PathSample sample = samples[i];
            if (i > 0)
                totalLength += Vector3.Distance(samples[i - 1].Position, sample.Position);

            sample.Distance = totalLength;
            BuildFrame(sample.Tangent, out sample.Right, out sample.Up);
            samples[i] = sample;
        }

        cachedPointHash = ComputePointHash();
        cacheDirty = false;
    }

    /// <summary>
    /// Gets the track frame at a distance along the centreline.
    /// For open paths distance is clamped; for closed loops it wraps in either direction.
    /// </summary>
    public bool TryGetFrameAtDistance(float distance, out Vector3 position, out Vector3 tangent, out Vector3 right, out Vector3 up)
    {
        EnsureCache();

        position = transform.position;
        tangent = transform.forward;
        right = transform.right;
        up = transform.up;

        if (samples.Count < 2 || totalLength <= 0.001f)
            return false;

        if (closedLoop)
            distance = Mathf.Repeat(distance, totalLength);
        else
            distance = Mathf.Clamp(distance, 0f, totalLength);

        int low = 0;
        int high = samples.Count - 1;
        while (low + 1 < high)
        {
            int middle = (low + high) / 2;
            if (samples[middle].Distance <= distance)
                low = middle;
            else
                high = middle;
        }

        PathSample a = samples[low];
        PathSample b = samples[high];
        float span = b.Distance - a.Distance;
        float t = span > 0.00001f ? Mathf.Clamp01((distance - a.Distance) / span) : 0f;

        position = Vector3.Lerp(a.Position, b.Position, t);
        tangent = Vector3.Lerp(a.Tangent, b.Tangent, t).normalized;
        if (tangent.sqrMagnitude < 0.0001f)
            tangent = a.Tangent.sqrMagnitude > 0.0001f ? a.Tangent : transform.forward;

        Vector3 blendedUp = Vector3.Lerp(a.Up, b.Up, t).normalized;
        right = Vector3.Cross(blendedUp, tangent);
        if (right.sqrMagnitude < 0.0001f)
            right = Vector3.Lerp(a.Right, b.Right, t);
        right.Normalize();
        up = Vector3.Cross(tangent, right).normalized;
        return true;
    }

    public bool TryGetPoseAtDistance(float distance, out Vector3 position, out Quaternion rotation)
    {
        if (TryGetFrameAtDistance(distance, out position, out Vector3 tangent, out _, out Vector3 up))
        {
            rotation = Quaternion.LookRotation(tangent, up);
            return true;
        }

        rotation = transform.rotation;
        return false;
    }

    /// <summary>
    /// Finds the closest point on the cached spline and returns its distance from the start.
    /// Useful for editor handles that should snap back onto the rail centreline.
    /// </summary>
    public bool TryGetClosestDistance(Vector3 worldPosition, out float distance)
    {
        EnsureCache();
        distance = 0f;

        if (samples.Count < 2)
            return false;

        float bestSqrDistance = float.PositiveInfinity;
        float bestDistance = 0f;

        for (int i = 1; i < samples.Count; i++)
        {
            PathSample a = samples[i - 1];
            PathSample b = samples[i];
            Vector3 segment = b.Position - a.Position;
            float segmentSqrLength = segment.sqrMagnitude;
            float t = segmentSqrLength > 0.000001f
                ? Mathf.Clamp01(Vector3.Dot(worldPosition - a.Position, segment) / segmentSqrLength)
                : 0f;

            Vector3 closest = a.Position + segment * t;
            float sqrDistance = (worldPosition - closest).sqrMagnitude;
            if (sqrDistance < bestSqrDistance)
            {
                bestSqrDistance = sqrDistance;
                bestDistance = Mathf.Lerp(a.Distance, b.Distance, t);
            }
        }

        distance = bestDistance;
        return !float.IsInfinity(bestSqrDistance);
    }

    /// <summary>
    /// Avoids recalculating the positions hash for every single vertex of a mesh.
    /// The generator must pair BeginSamplingBatch with EndSamplingBatch in a finally block.
    /// </summary>
    public void BeginSamplingBatch()
    {
        EnsureCache();
        samplingBatchDepth++;
    }

    public void EndSamplingBatch()
    {
        samplingBatchDepth = Mathf.Max(0, samplingBatchDepth - 1);
    }

    private void EnsureCache()
    {
        if (samplingBatchDepth > 0)
        {
            if (cacheDirty)
                RebuildCache();
            return;
        }

        int currentHash = ComputePointHash();
        if (cacheDirty || currentHash != cachedPointHash)
            RebuildCache();
    }

    private void RefreshPointsIfNeeded()
    {
        bool hasNamedChildren = false;
        for (int i = 0; i < transform.childCount; i++)
        {
            string childName = transform.GetChild(i).name;
            if (childName.StartsWith("Point_") || childName.StartsWith("RailPoint_"))
            {
                hasNamedChildren = true;
                break;
            }
        }

        if (hasNamedChildren)
            CollectControlPointsFromChildren();
    }

    private void CollectControlPointsFromChildren()
    {
        if (controlPoints == null)
            controlPoints = new List<Transform>();

        controlPoints.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null)
                continue;

            if (child.name.StartsWith("Point_") || child.name.StartsWith("RailPoint_"))
                controlPoints.Add(child);
        }
    }

    private int ComputePointHash()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + (closedLoop ? 1 : 0);
            hash = hash * 31 + samplesPerSegment;
            hash = hash * 31 + (controlPoints == null ? 0 : controlPoints.Count);

            if (controlPoints != null)
            {
                for (int i = 0; i < controlPoints.Count; i++)
                {
                    Transform point = controlPoints[i];
                    if (point == null)
                    {
                        hash = hash * 31;
                        continue;
                    }

                    hash = hash * 31 + point.position.GetHashCode();
                }
            }

            return hash;
        }
    }

    private void AddRawSample(Vector3 position, Vector3 tangent)
    {
        if (tangent.sqrMagnitude < 0.0001f)
            tangent = transform.forward;

        PathSample sample = new PathSample
        {
            Position = position,
            Tangent = tangent.normalized,
            Right = Vector3.right,
            Up = Vector3.up,
            Distance = 0f
        };
        samples.Add(sample);
    }

    private void BuildFrame(Vector3 forward, out Vector3 right, out Vector3 up)
    {
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        Vector3 referenceUp = Vector3.up;
        right = Vector3.Cross(referenceUp, forward);

        if (right.sqrMagnitude < 0.0001f)
            right = Vector3.Cross(Vector3.forward, forward);
        if (right.sqrMagnitude < 0.0001f)
            right = transform.right;

        right.Normalize();
        up = Vector3.Cross(forward, right).normalized;
    }

    private Vector3 EvaluateSegmentPosition(int segment, float t)
    {
        GetSegmentPoints(segment, out Vector3 p0, out Vector3 p1, out Vector3 p2, out Vector3 p3);
        float t2 = t * t;
        float t3 = t2 * t;

        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    private Vector3 EvaluateSegmentTangent(int segment, float t)
    {
        GetSegmentPoints(segment, out Vector3 p0, out Vector3 p1, out Vector3 p2, out Vector3 p3);
        float t2 = t * t;

        return 0.5f * (
            (-p0 + p2) +
            2f * (2f * p0 - 5f * p1 + 4f * p2 - p3) * t +
            3f * (-p0 + 3f * p1 - 3f * p2 + p3) * t2);
    }

    private void GetSegmentPoints(int segment, out Vector3 p0, out Vector3 p1, out Vector3 p2, out Vector3 p3)
    {
        int count = controlPoints.Count;
        p0 = GetPointPosition(segment - 1, count);
        p1 = GetPointPosition(segment, count);
        p2 = GetPointPosition(segment + 1, count);
        p3 = GetPointPosition(segment + 2, count);
    }

    private Vector3 GetPointPosition(int index, int count)
    {
        if (closedLoop)
        {
            index = ((index % count) + count) % count;
            return controlPoints[index].position;
        }

        index = Mathf.Clamp(index, 0, count - 1);
        return controlPoints[index].position;
    }

    // The curve stays visible even when the spline is not selected.
    // Rendering this guide does not create meshes or modify scene objects.
    private void OnDrawGizmos()
    {
        if (!drawGizmos)
            return;

        EnsureCache();
        if (samples.Count < 2)
            return;

        Color oldColor = Gizmos.color;
        Gizmos.color = pathColor;
        for (int i = 1; i < samples.Count; i++)
            Gizmos.DrawLine(samples[i - 1].Position, samples[i].Position);

        // Schematic parallel rail guides so bends and track width are easy to see.
        // Actual mesh width is controlled by RailwayTrackGenerator.
        RailwayTrackGenerator generator = GetComponent<RailwayTrackGenerator>();
        float halfDistance = (gaugeMeters + (generator != null ? generator.RailWidth : 0.07f)) * 0.5f;
        Color railGuideColor = new Color(pathColor.r, pathColor.g, pathColor.b, 0.5f);
        Gizmos.color = railGuideColor;
        for (int i = 1; i < samples.Count; i++)
        {
            PathSample a = samples[i - 1];
            PathSample b = samples[i];
            Gizmos.DrawLine(a.Position + a.Right * halfDistance, b.Position + b.Right * halfDistance);
            Gizmos.DrawLine(a.Position - a.Right * halfDistance, b.Position - b.Right * halfDistance);
        }

        Gizmos.color = oldColor;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || controlPoints == null)
            return;

        Color oldColor = Gizmos.color;
        Gizmos.color = pathColor;
        for (int i = 0; i < controlPoints.Count; i++)
        {
            Transform point = controlPoints[i];
            if (point != null)
                Gizmos.DrawWireSphere(point.position, pointGizmoRadius);
        }
        Gizmos.color = oldColor;
    }
}

using UnityEngine;

[DisallowMultipleComponent]
public sealed class WetnessExposureProbe : MonoBehaviour
{
    [Header("Exposure")]
    [Tooltip("Optional custom sky-check points. If empty, points are generated from child Renderer bounds.")]
    [SerializeField] private Transform[] samplePoints;
    [SerializeField] private LayerMask coverMask = ~0;
    [SerializeField, Min(1f)] private float coverCheckDistance = 40f;
    [SerializeField, Min(0f)] private float rayOriginOffset = 0.15f;
    [SerializeField, Min(0.05f)] private float checkIntervalSeconds = 0.45f;
    [SerializeField] private bool ignoreOwnHierarchy = true;

    [Header("Wetness Memory")]
    [SerializeField, Min(0.1f)] private float wettingCatchUpMinutes = 4f;
    [SerializeField, Min(1f)] private float shelteredDryingMinutes = 180f;

    [Header("Diagnostics")]
    [SerializeField] private bool drawDebugRays = false;

    private readonly Vector3[] samples = new Vector3[5];
    private readonly RaycastHit[] hitBuffer = new RaycastHit[24];
    private Renderer[] cachedRenderers;
    private float nextCheckTime;

    public float SkyExposure { get; private set; } = 1f;
    public float CurrentWetness { get; private set; }

    private void Awake()
    {
        CacheRenderers();
        RefreshExposure();
    }

    private void OnEnable()
    {
        CacheRenderers();
        nextCheckTime = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextCheckTime)
            return;

        nextCheckTime = Time.unscaledTime + Mathf.Max(0.05f, checkIntervalSeconds);
        RefreshExposure();
    }

    public void RefreshExposure()
    {
        if (samplePoints != null && samplePoints.Length > 0)
        {
            EvaluateCustomPoints();
            return;
        }

        EvaluateRendererBounds();
    }

    public void AdvanceWetness(float worldWetness, float gameMinutes)
    {
        if (gameMinutes <= 0f)
            return;

        float target =
            Mathf.Clamp01(worldWetness) *
            Mathf.Clamp01(SkyExposure);

        float duration =
            target > CurrentWetness
                ? wettingCatchUpMinutes
                : shelteredDryingMinutes;

        CurrentWetness = Mathf.MoveTowards(
            CurrentWetness,
            target,
            gameMinutes / Mathf.Max(0.1f, duration)
        );
    }

    public void SetWetnessImmediate(float worldWetness)
    {
        CurrentWetness =
            Mathf.Clamp01(worldWetness) *
            Mathf.Clamp01(SkyExposure);
    }

    private void EvaluateCustomPoints()
    {
        int valid = 0;
        int open = 0;

        for (int i = 0; i < samplePoints.Length; i++)
        {
            Transform point = samplePoints[i];

            if (point == null)
                continue;

            valid++;

            if (!IsCovered(point.position))
                open++;
        }

        SkyExposure =
            valid > 0
                ? (float)open / valid
                : 1f;
    }

    private void EvaluateRendererBounds()
    {
        if (cachedRenderers == null || cachedRenderers.Length == 0)
            CacheRenderers();

        if (!TryGetCombinedBounds(out Bounds bounds))
        {
            SkyExposure = 1f;
            return;
        }

        float y = bounds.max.y + rayOriginOffset;

        Vector3 center =
            new Vector3(
                bounds.center.x,
                y,
                bounds.center.z
            );

        float x = Mathf.Max(0.15f, bounds.extents.x * 0.72f);
        float z = Mathf.Max(0.15f, bounds.extents.z * 0.72f);

        samples[0] = center;
        samples[1] = center + new Vector3( x, 0f,  z);
        samples[2] = center + new Vector3(-x, 0f,  z);
        samples[3] = center + new Vector3( x, 0f, -z);
        samples[4] = center + new Vector3(-x, 0f, -z);

        int open = 0;

        for (int i = 0; i < samples.Length; i++)
        {
            if (!IsCovered(samples[i]))
                open++;
        }

        SkyExposure = (float)open / samples.Length;
    }

    private bool IsCovered(Vector3 origin)
    {
        int hitCount = Physics.RaycastNonAlloc(
            origin,
            Vector3.up,
            hitBuffer,
            coverCheckDistance,
            coverMask,
            QueryTriggerInteraction.Ignore
        );

        bool covered = false;

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = hitBuffer[i].collider;

            if (hitCollider == null)
                continue;

            if (ignoreOwnHierarchy &&
                (
                    hitCollider.transform == transform ||
                    hitCollider.transform.IsChildOf(transform)
                ))
            {
                continue;
            }

            covered = true;
            break;
        }

        if (drawDebugRays)
        {
            Debug.DrawRay(
                origin,
                Vector3.up * coverCheckDistance,
                covered ? Color.red : Color.green,
                checkIntervalSeconds
            );
        }

        return covered;
    }

    private bool TryGetCombinedBounds(out Bounds bounds)
    {
        bounds = default;

        if (cachedRenderers == null)
            return false;

        bool found = false;

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer renderer = cachedRenderers[i];

            if (renderer == null || !renderer.enabled)
                continue;

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }

    private void CacheRenderers()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
    }
}

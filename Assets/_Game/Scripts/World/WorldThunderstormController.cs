using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-50)]
public sealed class WorldThunderstormController : MonoBehaviour
{
    public enum StrikeKind
    {
        CloudFlash,
        DistantBolt,
        CloseStrike
    }

    [Header("References")]
    [SerializeField] private WeatherSystem weatherSystem;
    [Tooltip("Usually the player/camera transform. If empty, Camera.main is used at runtime.")]
    [SerializeField] private Transform followTarget;

    [Header("Storm Activity")]
    [Tooltip("Lightning starts only after the transition into Storm reaches this amount.")]
    [SerializeField, Range(0f, 1f)] private float activationThreshold = 0.65f;

    [Tooltip("Random real-time interval between lightning events while the storm is fully active.")]
    [SerializeField] private Vector2 strikeIntervalSeconds = new Vector2(8f, 24f);

    [Tooltip("Delay before the first possible lightning after Storm becomes active.")]
    [SerializeField] private Vector2 firstStrikeDelaySeconds = new Vector2(3f, 8f);

    [Header("Strike Mix")]
    [SerializeField, Range(0f, 1f)] private float cloudFlashWeight = 0.60f;
    [SerializeField, Range(0f, 1f)] private float distantBoltWeight = 0.30f;
    [SerializeField, Range(0f, 1f)] private float closeStrikeWeight = 0.10f;

    [Header("Lightning Flash")]
    [SerializeField] private Color flashColor = new Color(0.72f, 0.84f, 1f, 1f);
    [SerializeField, Min(0f)] private float cloudFlashLux = 18000f;
    [SerializeField, Min(0f)] private float distantBoltLux = 26000f;
    [SerializeField, Min(0f)] private float closeStrikeLux = 48000f;
    [SerializeField] private Vector2 flashOnSeconds = new Vector2(0.035f, 0.075f);
    [SerializeField] private Vector2 flashGapSeconds = new Vector2(0.045f, 0.14f);
    [SerializeField, Range(1, 4)] private int maxFlashPulses = 3;
    [SerializeField, Range(0f, 1f)] private float multiFlashChance = 0.42f;

    [Header("Visible Bolt")]
    [SerializeField] private bool createProceduralBolt = true;
    [SerializeField] private LayerMask strikeGroundMask = ~0;
    [SerializeField] private Vector2 distantStrikeDistance = new Vector2(180f, 450f);
    [SerializeField] private Vector2 closeStrikeDistance = new Vector2(35f, 120f);
    [SerializeField, Min(20f)] private float boltStartHeight = 360f;
    [SerializeField, Range(7, 32)] private int boltSegments = 16;
    [SerializeField, Min(0.01f)] private float boltWidth = 0.18f;
    [SerializeField, Min(0f)] private float boltJitter = 11f;
    [SerializeField, Min(0.01f)] private float boltVisibleSeconds = 0.11f;
    [SerializeField, Range(0, 4)] private int boltBranchCount = 2;
    [SerializeField, Range(0.1f, 0.8f)] private float boltBranchLength = 0.34f;
    [SerializeField, Min(1f)] private float boltEmission = 7f;

    [Header("Thunder Audio")]
    [SerializeField] private AudioClip[] thunderClips;
    [SerializeField, Range(0f, 1f)] private float thunderVolume = 0.90f;
    [SerializeField] private Vector2 thunderPitch = new Vector2(0.92f, 1.04f);
    [SerializeField, Min(1f)] private float speedOfSoundMetersPerSecond = 343f;
    [SerializeField, Range(0f, 1f)] private float thunderSpatialBlend = 0.35f;
    [SerializeField, Min(0.1f)] private float thunderMinDistance = 18f;
    [SerializeField, Min(10f)] private float thunderMaxDistance = 900f;

    private Light flashLight;
    private Material boltMaterial;
    private Coroutine activeFlashRoutine;
    private readonly List<GameObject> liveBoltObjects = new List<GameObject>();

    private float nextStrikeAt;
    private bool schedulerArmed;
    private float stormActivity01;
    private StrikeKind lastStrikeKind;
    private float lastStrikeDistance;

    public float StormActivity01 => stormActivity01;
    public bool IsStormActive => stormActivity01 >= activationThreshold;
    public StrikeKind LastStrikeKind => lastStrikeKind;
    public float LastStrikeDistance => lastStrikeDistance;
    public float SecondsUntilNextStrike => schedulerArmed
        ? Mathf.Max(0f, nextStrikeAt - Time.time)
        : -1f;

    private void Awake()
    {
        ResolveReferences();
        EnsureFlashLight();
        SetFlashIntensity(0f);
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureFlashLight();
        SetFlashIntensity(0f);
        schedulerArmed = false;
    }

    private void Update()
    {
        ResolveReferences();
        stormActivity01 = CalculateStormActivity();

        if (stormActivity01 < activationThreshold)
        {
            schedulerArmed = false;
            return;
        }

        if (!schedulerArmed)
        {
            ArmFirstStrike();
            return;
        }

        if (Time.time < nextStrikeAt)
            return;

        TriggerRandomStrike();
        ArmNextStrike();
    }

    public void TriggerRandomStrike()
    {
        TriggerStrike(PickStrikeKind());
    }

    public void TriggerCloudFlash()
    {
        TriggerStrike(StrikeKind.CloudFlash);
    }

    public void TriggerDistantBolt()
    {
        TriggerStrike(StrikeKind.DistantBolt);
    }

    public void TriggerCloseStrike()
    {
        TriggerStrike(StrikeKind.CloseStrike);
    }

    private void TriggerStrike(StrikeKind kind)
    {
        ResolveReferences();
        EnsureFlashLight();

        lastStrikeKind = kind;

        float distance = GetStrikeDistance(kind);
        Vector3 strikePoint = GetStrikePoint(distance);
        lastStrikeDistance = distance;

        int pulses = GetPulseCount(kind);
        float lux = GetFlashLux(kind) * Mathf.Lerp(0.65f, 1f, Mathf.Max(stormActivity01, 0.65f));

        if (activeFlashRoutine != null)
            StopCoroutine(activeFlashRoutine);

        activeFlashRoutine = StartCoroutine(
            PlayFlashSequence(lux, pulses, kind, strikePoint)
        );

        ScheduleThunder(kind, strikePoint, distance);
    }

    private IEnumerator PlayFlashSequence(
        float lux,
        int pulses,
        StrikeKind kind,
        Vector3 strikePoint)
    {
        bool boltShown = false;

        for (int i = 0; i < pulses; i++)
        {
            float pulseScale = i == 0
                ? 1f
                : Random.Range(0.45f, 0.82f);

            SetRandomFlashDirection(strikePoint);
            SetFlashIntensity(lux * pulseScale);

            if (!boltShown &&
                createProceduralBolt &&
                kind != StrikeKind.CloudFlash)
            {
                CreateBolt(strikePoint, kind == StrikeKind.CloseStrike);
                boltShown = true;
            }

            yield return new WaitForSeconds(
                RandomRangeOrdered(flashOnSeconds, 0.01f)
            );

            SetFlashIntensity(0f);

            if (i < pulses - 1)
            {
                yield return new WaitForSeconds(
                    RandomRangeOrdered(flashGapSeconds, 0.01f)
                );
            }
        }

        SetFlashIntensity(0f);
        activeFlashRoutine = null;
    }

    private StrikeKind PickStrikeKind()
    {
        float cloud = Mathf.Max(0f, cloudFlashWeight);
        float distant = Mathf.Max(0f, distantBoltWeight);
        float close = Mathf.Max(0f, closeStrikeWeight);
        float total = cloud + distant + close;

        if (total <= 0.0001f)
            return StrikeKind.CloudFlash;

        float roll = Random.Range(0f, total);

        if (roll < cloud)
            return StrikeKind.CloudFlash;

        roll -= cloud;

        if (roll < distant)
            return StrikeKind.DistantBolt;

        return StrikeKind.CloseStrike;
    }

    private int GetPulseCount(StrikeKind kind)
    {
        if (maxFlashPulses <= 1)
            return 1;

        float chance = multiFlashChance;

        if (kind == StrikeKind.CloseStrike)
            chance = Mathf.Clamp01(chance + 0.20f);

        if (Random.value > chance)
            return 1;

        return Random.Range(2, maxFlashPulses + 1);
    }

    private float GetFlashLux(StrikeKind kind)
    {
        switch (kind)
        {
            case StrikeKind.DistantBolt:
                return distantBoltLux;
            case StrikeKind.CloseStrike:
                return closeStrikeLux;
            default:
                return cloudFlashLux;
        }
    }

    private float GetStrikeDistance(StrikeKind kind)
    {
        switch (kind)
        {
            case StrikeKind.CloseStrike:
                return RandomRangeOrdered(closeStrikeDistance, 5f);

            case StrikeKind.DistantBolt:
                return RandomRangeOrdered(distantStrikeDistance, 20f);

            default:
                return Random.Range(250f, 700f);
        }
    }

    private Vector3 GetStrikePoint(float distance)
    {
        Vector3 center = GetFollowPosition();
        float angle = Random.Range(0f, Mathf.PI * 2f);

        Vector3 horizontal = new Vector3(
            Mathf.Cos(angle),
            0f,
            Mathf.Sin(angle)
        );

        Vector3 xz = center + horizontal * distance;
        Vector3 rayOrigin = xz + Vector3.up * 650f;

        if (Physics.Raycast(
            rayOrigin,
            Vector3.down,
            out RaycastHit hit,
            1400f,
            strikeGroundMask,
            QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return new Vector3(xz.x, center.y - 2f, xz.z);
    }

    private void CreateBolt(Vector3 strikePoint, bool closeStrike)
    {
        EnsureBoltMaterial();

        if (boltMaterial == null)
            return;

        Vector3 top = strikePoint + Vector3.up * boltStartHeight;
        top += new Vector3(
            Random.Range(-25f, 25f),
            Random.Range(10f, 45f),
            Random.Range(-25f, 25f)
        );

        GameObject root = new GameObject("Runtime Lightning Bolt");
        root.transform.SetParent(transform, true);
        liveBoltObjects.Add(root);

        LineRenderer main = CreateLineRenderer(
            root,
            "Main Bolt",
            closeStrike ? boltWidth * 1.35f : boltWidth
        );

        Vector3[] points = BuildBoltPoints(
            top,
            strikePoint,
            Mathf.Max(7, boltSegments),
            closeStrike ? boltJitter * 1.15f : boltJitter
        );

        ApplyPoints(main, points);

        int branches = Mathf.Max(0, boltBranchCount);

        for (int i = 0; i < branches; i++)
            CreateBranch(root, points, closeStrike);

        StartCoroutine(DestroyBoltAfter(root, boltVisibleSeconds));
    }

    private void CreateBranch(
        GameObject root,
        Vector3[] mainPoints,
        bool closeStrike)
    {
        if (mainPoints == null || mainPoints.Length < 6)
            return;

        int startIndex = Random.Range(
            2,
            Mathf.Max(3, mainPoints.Length - 3)
        );

        Vector3 branchStart = mainPoints[startIndex];
        Vector3 mainEnd = mainPoints[mainPoints.Length - 1];
        float remaining = Vector3.Distance(branchStart, mainEnd);
        float length = remaining * boltBranchLength * Random.Range(0.65f, 1.15f);

        Vector3 direction = (mainEnd - branchStart).normalized;
        Vector3 sideways = Random.onUnitSphere;
        sideways.y *= 0.25f;

        direction = (
            direction +
            sideways.normalized * Random.Range(0.22f, 0.55f)
        ).normalized;

        Vector3 branchEnd = branchStart + direction * length;
        int segments = Mathf.Clamp(boltSegments / 2, 5, 14);

        LineRenderer branch = CreateLineRenderer(
            root,
            "Branch",
            (closeStrike ? boltWidth : boltWidth * 0.8f) * 0.52f
        );

        ApplyPoints(
            branch,
            BuildBoltPoints(
                branchStart,
                branchEnd,
                segments,
                boltJitter * 0.55f
            )
        );
    }

    private Vector3[] BuildBoltPoints(
        Vector3 start,
        Vector3 end,
        int segments,
        float jitter)
    {
        segments = Mathf.Max(2, segments);
        Vector3[] points = new Vector3[segments];
        Vector3 direction = (end - start).normalized;

        Vector3 right = Vector3.Cross(direction, Vector3.up);
        if (right.sqrMagnitude < 0.001f)
            right = Vector3.right;
        right.Normalize();

        Vector3 forward = Vector3.Cross(direction, right).normalized;

        for (int i = 0; i < segments; i++)
        {
            float t = i / (float)(segments - 1);
            Vector3 point = Vector3.Lerp(start, end, t);

            if (i > 0 && i < segments - 1)
            {
                float taper = Mathf.Sin(t * Mathf.PI);
                point += right * Random.Range(-jitter, jitter) * taper;
                point += forward * Random.Range(-jitter, jitter) * taper;
            }

            points[i] = point;
        }

        return points;
    }

    private LineRenderer CreateLineRenderer(
        GameObject root,
        string objectName,
        float width)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(root.transform, false);

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCornerVertices = 2;
        line.numCapVertices = 1;
        line.widthMultiplier = Mathf.Max(0.01f, width);
        line.material = boltMaterial;
        line.startColor = flashColor * 1.35f;
        line.endColor = flashColor * 0.95f;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;

        return line;
    }

    private static void ApplyPoints(LineRenderer line, Vector3[] points)
    {
        if (line == null || points == null)
            return;

        line.positionCount = points.Length;
        line.SetPositions(points);
    }

    private IEnumerator DestroyBoltAfter(GameObject root, float seconds)
    {
        yield return new WaitForSeconds(Mathf.Max(0.01f, seconds));

        if (root != null)
        {
            liveBoltObjects.Remove(root);
            Destroy(root);
        }
    }

    private void ScheduleThunder(
        StrikeKind kind,
        Vector3 strikePoint,
        float distance)
    {
        if (thunderClips == null || thunderClips.Length == 0)
            return;

        AudioClip clip = PickThunderClip();

        if (clip == null)
            return;

        float delay = Mathf.Max(
            0.02f,
            distance / Mathf.Max(1f, speedOfSoundMetersPerSecond)
        );

        float volumeScale = 1f;

        switch (kind)
        {
            case StrikeKind.CloudFlash:
                volumeScale = 0.55f;
                break;
            case StrikeKind.DistantBolt:
                volumeScale = 0.72f;
                break;
            case StrikeKind.CloseStrike:
                volumeScale = 1f;
                break;
        }

        StartCoroutine(
            PlayThunderAfter(
                delay,
                clip,
                strikePoint,
                thunderVolume * volumeScale
            )
        );
    }

    private IEnumerator PlayThunderAfter(
        float delay,
        AudioClip clip,
        Vector3 strikePoint,
        float volume)
    {
        yield return new WaitForSeconds(delay);

        if (clip == null)
            yield break;

        GameObject go = new GameObject("Runtime Thunder Audio");
        go.transform.position = strikePoint;

        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = RandomRangeOrdered(thunderPitch, 0.1f);
        source.spatialBlend = thunderSpatialBlend;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = thunderMinDistance;
        source.maxDistance = Mathf.Max(thunderMinDistance + 1f, thunderMaxDistance);
        source.dopplerLevel = 0f;
        source.Play();

        Destroy(
            go,
            clip.length / Mathf.Max(0.01f, Mathf.Abs(source.pitch)) + 1f
        );
    }

    private AudioClip PickThunderClip()
    {
        if (thunderClips == null || thunderClips.Length == 0)
            return null;

        for (int attempt = 0; attempt < thunderClips.Length * 2; attempt++)
        {
            AudioClip clip = thunderClips[
                Random.Range(0, thunderClips.Length)
            ];

            if (clip != null)
                return clip;
        }

        return null;
    }

    private void EnsureFlashLight()
    {
        if (flashLight != null)
            return;

        Transform existing = transform.Find("Runtime Lightning Flash Light");
        GameObject go;

        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject("Runtime Lightning Flash Light");
            go.transform.SetParent(transform, false);
        }

        flashLight = go.GetComponent<Light>();

        if (flashLight == null)
            flashLight = go.AddComponent<Light>();

        flashLight.type = LightType.Directional;
        flashLight.lightUnit = LightUnit.Lux;
        flashLight.color = flashColor;
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;
        flashLight.cullingMask = ~0;

        SetFlashIntensity(0f);
    }

    private void SetFlashIntensity(float lux)
    {
        if (flashLight == null)
            return;

        lux = Mathf.Max(0f, lux);

        if (flashLight.type != LightType.Directional)
            flashLight.type = LightType.Directional;

        if (flashLight.lightUnit != LightUnit.Lux)
            flashLight.lightUnit = LightUnit.Lux;

        flashLight.color = flashColor;
        flashLight.intensity = lux;
        flashLight.enabled = lux > 0.01f;
    }

    private void SetRandomFlashDirection(Vector3 strikePoint)
    {
        if (flashLight == null)
            return;

        Vector3 center = GetFollowPosition();
        Vector3 direction = (strikePoint - center).normalized;

        if (direction.sqrMagnitude < 0.001f)
            direction = Vector3.down;

        direction.y = -Mathf.Abs(direction.y) - 0.35f;
        direction.Normalize();

        flashLight.transform.rotation = Quaternion.LookRotation(
            direction,
            Vector3.up
        );
    }

    private void EnsureBoltMaterial()
    {
        if (boltMaterial != null)
            return;

        Shader shader = Shader.Find("HDRP/Unlit");

        if (shader == null)
            shader = Shader.Find("Unlit/Color");

        if (shader == null)
            return;

        boltMaterial = new Material(shader)
        {
            name = "Runtime Lightning Bolt Material",
            hideFlags = HideFlags.DontSave
        };

        Color hdrColor = flashColor * Mathf.Max(1f, boltEmission);

        if (boltMaterial.HasProperty("_BaseColor"))
            boltMaterial.SetColor("_BaseColor", flashColor);

        if (boltMaterial.HasProperty("_Color"))
            boltMaterial.SetColor("_Color", flashColor);

        if (boltMaterial.HasProperty("_EmissiveColor"))
            boltMaterial.SetColor("_EmissiveColor", hdrColor);
    }

    private void ArmFirstStrike()
    {
        schedulerArmed = true;
        nextStrikeAt = Time.time + RandomRangeOrdered(firstStrikeDelaySeconds, 0.1f);
    }

    private void ArmNextStrike()
    {
        schedulerArmed = true;

        float baseInterval = RandomRangeOrdered(
            strikeIntervalSeconds,
            0.5f
        );

        float activityScale = Mathf.Lerp(
            1.35f,
            1f,
            Mathf.InverseLerp(
                activationThreshold,
                1f,
                stormActivity01
            )
        );

        nextStrikeAt = Time.time + baseInterval * activityScale;
    }

    private float CalculateStormActivity()
    {
        if (weatherSystem == null)
            return 0f;

        WeatherType current = weatherSystem.CurrentWeather;
        WeatherType target = weatherSystem.TargetWeather;

        if (current == WeatherType.Storm && target == WeatherType.Storm)
            return 1f;

        if (target == WeatherType.Storm)
            return weatherSystem.IsTransitioning
                ? weatherSystem.Transition01
                : 1f;

        if (current == WeatherType.Storm && target != WeatherType.Storm)
            return weatherSystem.IsTransitioning
                ? 1f - weatherSystem.Transition01
                : 0f;

        return 0f;
    }

    private Vector3 GetFollowPosition()
    {
        if (followTarget != null)
            return followTarget.position;

        Camera main = Camera.main;

        if (main != null)
            return main.transform.position;

        return transform.position;
    }

    private void ResolveReferences()
    {
        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (followTarget == null)
        {
            Camera main = Camera.main;

            if (main != null)
                followTarget = main.transform;
        }
    }

    private static float RandomRangeOrdered(Vector2 range, float minimum)
    {
        float min = Mathf.Max(minimum, Mathf.Min(range.x, range.y));
        float max = Mathf.Max(min, Mathf.Max(range.x, range.y));
        return Random.Range(min, max);
    }

    private void CleanupRuntimeObjects()
    {
        SetFlashIntensity(0f);

        for (int i = liveBoltObjects.Count - 1; i >= 0; i--)
        {
            if (liveBoltObjects[i] != null)
                Destroy(liveBoltObjects[i]);
        }

        liveBoltObjects.Clear();

        if (boltMaterial != null)
        {
            Destroy(boltMaterial);
            boltMaterial = null;
        }
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        activeFlashRoutine = null;
        schedulerArmed = false;
        CleanupRuntimeObjects();
    }

    private void OnDestroy()
    {
        CleanupRuntimeObjects();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        activationThreshold = Mathf.Clamp01(activationThreshold);
        maxFlashPulses = Mathf.Clamp(maxFlashPulses, 1, 4);
        multiFlashChance = Mathf.Clamp01(multiFlashChance);
        boltSegments = Mathf.Clamp(boltSegments, 7, 32);
        boltBranchCount = Mathf.Clamp(boltBranchCount, 0, 4);
        boltBranchLength = Mathf.Clamp(boltBranchLength, 0.1f, 0.8f);
        speedOfSoundMetersPerSecond = Mathf.Max(1f, speedOfSoundMetersPerSecond);
        thunderMinDistance = Mathf.Max(0.1f, thunderMinDistance);
        thunderMaxDistance = Mathf.Max(thunderMinDistance + 1f, thunderMaxDistance);

        if (flashLight != null)
            flashLight.color = flashColor;
    }
#endif
}

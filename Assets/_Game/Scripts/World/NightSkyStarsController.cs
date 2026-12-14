using UnityEngine;

[DefaultExecutionOrder(-70)]
public sealed class NightSkyStarsController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DayNightLightingController dayNight;
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private Shader starShader;

    [Header("Stars")]
    [SerializeField, Range(100, 3000)] private int starCount = 1200;
    [SerializeField, Min(50f)] private float radius = 450f;
    [SerializeField, Min(0.01f)] private float minimumStarSize = 0.18f;
    [SerializeField, Min(0.01f)] private float maximumStarSize = 0.62f;
    [SerializeField, Range(0.1f, 10f)] private float starIntensity = 2.3f;
    [SerializeField, Range(0f, 1f)] private float starOpacity = 0.90f;
    [SerializeField] private int randomSeed = 13847;

    [Header("Visibility")]
    [SerializeField, Range(0f, 1f)] private float startAppearingAtNightFactor = 0.20f;
    [SerializeField, Range(0f, 1f)] private float fullyVisibleAtNightFactor = 0.72f;

    private Camera targetCamera;
    private Transform rendererRoot;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Mesh starMesh;
    private Material starMaterial;

    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private void Awake()
    {
        ResolveReferences();
        EnsureRenderer();
        RebuildStars();
        UpdateVisibility(true);
    }

    private void LateUpdate()
    {
        ResolveReferences();

        if (rendererRoot != null && targetCamera != null)
            rendererRoot.position = targetCamera.transform.position;

        UpdateVisibility(false);
    }

    private void OnDestroy()
    {
        DestroyObjectSafe(starMesh);
        DestroyObjectSafe(starMaterial);
        starMesh = null;
        starMaterial = null;
    }

    public void ApplyRecommendedVisualDefaults()
    {
        starCount = 1200;
        radius = 450f;
        minimumStarSize = 0.18f;
        maximumStarSize = 0.62f;
        starIntensity = 2.3f;
        starOpacity = 0.90f;
        randomSeed = 13847;
        startAppearingAtNightFactor = 0.20f;
        fullyVisibleAtNightFactor = 0.72f;

        EnsureRenderer();
        RebuildStars();
        UpdateVisibility(true);
    }

    public void SetStarShader(Shader shader)
    {
        starShader = shader;
        RecreateMaterial();
    }

    private void ResolveReferences()
    {
        if (dayNight == null)
            dayNight = GetComponent<DayNightLightingController>();

        if (dayNight == null)
            dayNight = Object.FindFirstObjectByType<DayNightLightingController>();

        if (weatherSystem == null)
            weatherSystem = WeatherSystem.Instance;

        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    private void EnsureRenderer()
    {
        Transform child = transform.Find("Night Stars Renderer");

        if (child == null)
        {
            GameObject go = new GameObject("Night Stars Renderer");
            go.transform.SetParent(transform, false);
            child = go.transform;
        }

        rendererRoot = child;

        meshFilter = child.GetComponent<MeshFilter>();
        if (meshFilter == null)
            meshFilter = child.gameObject.AddComponent<MeshFilter>();

        meshRenderer = child.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            meshRenderer = child.gameObject.AddComponent<MeshRenderer>();

        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        RecreateMaterial();
    }

    private void RecreateMaterial()
    {
        if (starShader == null)
            starShader = Shader.Find("Game/World/NightStars");

        if (starShader == null)
            return;

        DestroyObjectSafe(starMaterial);
        starMaterial = null;

        starMaterial = new Material(starShader)
        {
            name = "Runtime Night Stars"
        };

        starMaterial.SetFloat(IntensityId, starIntensity);
        starMaterial.SetFloat(OpacityId, 0f);

        if (meshRenderer != null)
            meshRenderer.sharedMaterial = starMaterial;
    }

    private void RebuildStars()
    {
        EnsureRenderer();

        DestroyObjectSafe(starMesh);
        starMesh = null;

        ResolveReferences();

        float usedRadius = radius;

        if (targetCamera != null)
            usedRadius = Mathf.Min(radius, Mathf.Max(60f, targetCamera.farClipPlane * 0.72f));

        Random.State previousState = Random.state;
        Random.InitState(randomSeed);

        int count = Mathf.Max(1, starCount);
        Vector3[] vertices = new Vector3[count * 4];
        Color32[] colors = new Color32[count * 4];
        int[] triangles = new int[count * 6];

        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Random.onUnitSphere;

            if (direction.y < -0.10f)
                direction.y = Mathf.Abs(direction.y) * 0.12f;

            direction.Normalize();
            Vector3 center = direction * usedRadius;

            Vector3 tangent = Vector3.Cross(direction, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f)
                tangent = Vector3.Cross(direction, Vector3.right);

            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(direction, tangent).normalized;

            float size = Random.Range(minimumStarSize, maximumStarSize);
            if (Random.value < 0.08f)
                size *= Random.Range(1.35f, 1.9f);

            int v = i * 4;

            vertices[v + 0] = center - tangent * size - bitangent * size;
            vertices[v + 1] = center - tangent * size + bitangent * size;
            vertices[v + 2] = center + tangent * size + bitangent * size;
            vertices[v + 3] = center + tangent * size - bitangent * size;

            byte brightness = (byte)Random.Range(205, 256);
            byte blue = (byte)Mathf.Clamp(brightness + Random.Range(-3, 18), 0, 255);
            Color32 starColor = new Color32(brightness, brightness, blue, 255);

            colors[v + 0] = starColor;
            colors[v + 1] = starColor;
            colors[v + 2] = starColor;
            colors[v + 3] = starColor;

            int t = i * 6;
            triangles[t + 0] = v + 0;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v + 0;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        Random.state = previousState;

        starMesh = new Mesh
        {
            name = "Runtime Night Star Dome"
        };

        starMesh.indexFormat = count * 4 > 65535
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;

        starMesh.vertices = vertices;
        starMesh.colors32 = colors;
        starMesh.triangles = triangles;

        float boundsRadius = usedRadius + maximumStarSize * 4f;
        starMesh.bounds = new Bounds(Vector3.zero, Vector3.one * boundsRadius * 2f);

        meshFilter.sharedMesh = starMesh;
    }

    private static void DestroyObjectSafe(Object obj)
    {
        if (obj == null)
            return;

        if (Application.isPlaying)
            Destroy(obj);
        else
            DestroyImmediate(obj);
    }

    private void UpdateVisibility(bool immediate)
    {
        if (starMaterial == null || dayNight == null)
            return;

        float night = dayNight.NightFactor;
        float visible = Mathf.InverseLerp(
            startAppearingAtNightFactor,
            Mathf.Max(startAppearingAtNightFactor + 0.01f, fullyVisibleAtNightFactor),
            night
        );

        visible = Mathf.SmoothStep(0f, 1f, visible);

        float weatherVisibility = weatherSystem != null
            ? weatherSystem.CurrentStarVisibilityMultiplier
            : 1f;

        float opacity = visible * weatherVisibility * starOpacity;

        starMaterial.SetFloat(OpacityId, opacity);
        starMaterial.SetFloat(IntensityId, starIntensity);

        if (meshRenderer != null)
            meshRenderer.enabled = opacity > 0.002f;
    }
}

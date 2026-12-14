using UnityEngine;

[DefaultExecutionOrder(-75)]
public sealed class NightSkyDomeController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DayNightLightingController dayNight;
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private Shader skyShader;

    [Header("Deep Night")]
    [SerializeField] private Color nightZenith = new Color(0.002f, 0.006f, 0.018f, 1f);
    [SerializeField] private Color nightHorizon = new Color(0.012f, 0.022f, 0.040f, 1f);

    [Header("Twilight")]
    [SerializeField] private Color twilightZenith = new Color(0.010f, 0.020f, 0.045f, 1f);
    [SerializeField] private Color twilightHorizon = new Color(0.090f, 0.070f, 0.055f, 1f);

    [Header("Rendering")]
    [SerializeField, Min(100f)] private float requestedRadius = 700f;
    [SerializeField, Range(0.5f, 8f)] private float horizonPower = 1.6f;
    [SerializeField, Range(0f, 1f)] private float maximumOpacity = 1.00f;
    [SerializeField, Range(0f, 1f)] private float startAppearingAtNightFactor = 0.08f;
    [SerializeField, Range(0f, 1f)] private float fullyVisibleAtNightFactor = 0.68f;

    [Header("Mesh")]
    [SerializeField, Range(12, 64)] private int longitudeSegments = 40;
    [SerializeField, Range(8, 32)] private int latitudeSegments = 20;

    private Camera targetCamera;
    private Transform rendererRoot;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Mesh domeMesh;
    private Material domeMaterial;

    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int ZenithColorId = Shader.PropertyToID("_ZenithColor");
    private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
    private static readonly int HorizonPowerId = Shader.PropertyToID("_HorizonPower");

    private void Awake()
    {
        ResolveReferences();
        EnsureRenderer();
        BuildDomeMesh();
        UpdateSky();
    }

    private void LateUpdate()
    {
        ResolveReferences();

        if (rendererRoot != null && targetCamera != null)
        {
            rendererRoot.position = targetCamera.transform.position;

            float radius = GetRenderRadius();
            rendererRoot.localScale = Vector3.one * radius;
        }

        UpdateSky();
    }

    private void OnDestroy()
    {
        DestroyObjectSafe(domeMesh);
        DestroyObjectSafe(domeMaterial);
        domeMesh = null;
        domeMaterial = null;
    }

    public void SetSkyShader(Shader shader)
    {
        skyShader = shader;
        RecreateMaterial();
    }

    public void ApplyRecommendedVisualDefaults()
    {
        nightZenith = new Color(0.002f, 0.006f, 0.018f, 1f);
        nightHorizon = new Color(0.012f, 0.022f, 0.040f, 1f);
        twilightZenith = new Color(0.010f, 0.020f, 0.045f, 1f);
        twilightHorizon = new Color(0.090f, 0.070f, 0.055f, 1f);
        requestedRadius = 700f;
        horizonPower = 1.6f;
        maximumOpacity = 1.00f;
        startAppearingAtNightFactor = 0.08f;
        fullyVisibleAtNightFactor = 0.68f;
        longitudeSegments = 40;
        latitudeSegments = 20;

        EnsureRenderer();
        BuildDomeMesh();
        UpdateSky();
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
        Transform child = transform.Find("Night Sky Dome Renderer");

        if (child == null)
        {
            GameObject go = new GameObject("Night Sky Dome Renderer");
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
        if (skyShader == null)
            skyShader = Shader.Find("Game/World/NightSkyDome");

        if (skyShader == null)
            return;

        DestroyObjectSafe(domeMaterial);
        domeMaterial = null;

        domeMaterial = new Material(skyShader)
        {
            name = "Runtime Night Sky Dome"
        };

        if (meshRenderer != null)
            meshRenderer.sharedMaterial = domeMaterial;
    }

    private void BuildDomeMesh()
    {
        EnsureRenderer();

        DestroyObjectSafe(domeMesh);
        domeMesh = null;

        int lon = Mathf.Max(12, longitudeSegments);
        int lat = Mathf.Max(8, latitudeSegments);

        int vertexCount = (lat + 1) * (lon + 1);
        Vector3[] vertices = new Vector3[vertexCount];
        int[] triangles = new int[lat * lon * 6];

        int v = 0;
        for (int y = 0; y <= lat; y++)
        {
            float theta = Mathf.PI * y / lat;
            float sinTheta = Mathf.Sin(theta);
            float cosTheta = Mathf.Cos(theta);

            for (int x = 0; x <= lon; x++)
            {
                float phi = Mathf.PI * 2f * x / lon;

                float px = sinTheta * Mathf.Cos(phi);
                float pz = sinTheta * Mathf.Sin(phi);

                vertices[v++] = new Vector3(px, cosTheta, pz);
            }
        }

        int t = 0;
        for (int y = 0; y < lat; y++)
        {
            for (int x = 0; x < lon; x++)
            {
                int a = y * (lon + 1) + x;
                int b = a + lon + 1;
                int c = b + 1;
                int d = a + 1;

                // Inward-facing winding.
                triangles[t++] = a;
                triangles[t++] = c;
                triangles[t++] = b;

                triangles[t++] = a;
                triangles[t++] = d;
                triangles[t++] = c;
            }
        }

        domeMesh = new Mesh
        {
            name = "Runtime Night Sky Dome Mesh"
        };

        domeMesh.vertices = vertices;
        domeMesh.triangles = triangles;
        domeMesh.RecalculateBounds();

        meshFilter.sharedMesh = domeMesh;

        if (rendererRoot != null)
            rendererRoot.localScale = Vector3.one * GetRenderRadius();
    }

    private float GetRenderRadius()
    {
        if (targetCamera == null)
            return requestedRadius;

        return Mathf.Min(
            requestedRadius,
            Mathf.Max(120f, targetCamera.farClipPlane * 0.88f)
        );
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

    private void UpdateSky()
    {
        if (domeMaterial == null || dayNight == null)
            return;

        float night = dayNight.NightFactor;

        float visible = Mathf.InverseLerp(
            startAppearingAtNightFactor,
            Mathf.Max(startAppearingAtNightFactor + 0.01f, fullyVisibleAtNightFactor),
            night
        );

        visible = Mathf.SmoothStep(0f, 1f, visible);

        float deepNight = Mathf.SmoothStep(0.35f, 1f, night);

        Color zenith = Color.Lerp(twilightZenith, nightZenith, deepNight);
        Color horizon = Color.Lerp(twilightHorizon, nightHorizon, deepNight);

        float weatherBrightness = weatherSystem != null
            ? weatherSystem.CurrentNightSkyBrightnessMultiplier
            : 1f;

        zenith *= weatherBrightness;
        horizon *= weatherBrightness;

        domeMaterial.SetColor(ZenithColorId, zenith);
        domeMaterial.SetColor(HorizonColorId, horizon);
        domeMaterial.SetFloat(HorizonPowerId, horizonPower);
        domeMaterial.SetFloat(OpacityId, visible * maximumOpacity);

        if (meshRenderer != null)
            meshRenderer.enabled = visible > 0.001f;
    }
}

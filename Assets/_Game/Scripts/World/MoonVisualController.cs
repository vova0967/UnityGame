using UnityEngine;

[DefaultExecutionOrder(-65)]
public sealed class MoonVisualController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private DayNightLightingController dayNight;
    [SerializeField] private WeatherSystem weatherSystem;
    [SerializeField] private Shader moonShader;

    [Header("Moon Disc")]
    [SerializeField] private Color moonDiscColor = new Color(0.74f, 0.82f, 1f, 1f);
    [SerializeField, Range(0.2f, 2f)] private float apparentDiameterDegrees = 0.62f;
    [SerializeField, Range(0f, 4f)] private float visualIntensity = 1.25f;
    [SerializeField, Range(0f, 1f)] private float maximumOpacity = 0.88f;
    [SerializeField, Range(0f, 1f)] private float glowStrength = 0.22f;
    [SerializeField, Min(50f)] private float requestedRadius = 520f;

    private Camera targetCamera;
    private Transform rendererRoot;
    private MeshRenderer meshRenderer;
    private Material moonMaterial;

    private static readonly int ColorId = Shader.PropertyToID("_MoonColor");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int GlowId = Shader.PropertyToID("_GlowStrength");

    private void Awake()
    {
        ResolveReferences();
        EnsureRenderer();
        UpdateMoonVisual();
    }

    private void LateUpdate()
    {
        ResolveReferences();
        UpdateMoonVisual();
    }

    private void OnDestroy()
    {
        DestroyObjectSafe(moonMaterial);
        moonMaterial = null;
    }

    public void SetMoonShader(Shader shader)
    {
        moonShader = shader;
        RecreateMaterial();
    }

    public void ApplyRecommendedVisualDefaults()
    {
        moonDiscColor = new Color(0.74f, 0.82f, 1f, 1f);
        apparentDiameterDegrees = 0.62f;
        visualIntensity = 1.25f;
        maximumOpacity = 0.88f;
        glowStrength = 0.22f;
        requestedRadius = 520f;

        EnsureRenderer();
        UpdateMoonVisual();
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
        Transform child = transform.Find("Moon Visual Renderer");

        if (child == null)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Moon Visual Renderer";
            quad.transform.SetParent(transform, false);

            Collider collider = quad.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying)
                    Destroy(collider);
                else
                    DestroyImmediate(collider);
            }

            child = quad.transform;
        }

        rendererRoot = child;
        meshRenderer = child.GetComponent<MeshRenderer>();

        if (meshRenderer != null)
        {
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        RecreateMaterial();
    }

    private void RecreateMaterial()
    {
        if (moonShader == null)
            moonShader = Shader.Find("Game/World/MoonDisc");

        if (moonShader == null)
            return;

        DestroyObjectSafe(moonMaterial);
        moonMaterial = null;

        moonMaterial = new Material(moonShader)
        {
            name = "Runtime Moon Disc"
        };

        if (meshRenderer != null)
            meshRenderer.sharedMaterial = moonMaterial;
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

    private void UpdateMoonVisual()
    {
        if (dayNight == null || dayNight.MoonLight == null ||
            targetCamera == null || rendererRoot == null || moonMaterial == null)
        {
            if (meshRenderer != null)
                meshRenderer.enabled = false;

            return;
        }

        Vector3 direction = -dayNight.MoonLight.transform.forward.normalized;
        float altitude = Vector3.Dot(direction, Vector3.up);

        float nightVisibility = Mathf.SmoothStep(
            0f,
            1f,
            Mathf.InverseLerp(0.15f, 0.72f, dayNight.NightFactor)
        );

        float altitudeVisibility = Mathf.SmoothStep(
            0f,
            1f,
            Mathf.InverseLerp(-0.02f, 0.12f, altitude)
        );

        float weatherVisibility = weatherSystem != null
            ? weatherSystem.CurrentMoonIntensityMultiplier
            : 1f;

        float opacity =
            maximumOpacity *
            nightVisibility *
            altitudeVisibility *
            weatherVisibility;

        if (opacity <= 0.002f)
        {
            meshRenderer.enabled = false;
            return;
        }

        meshRenderer.enabled = true;

        float radius = Mathf.Min(
            requestedRadius,
            Mathf.Max(80f, targetCamera.farClipPlane * 0.78f)
        );

        Vector3 position = targetCamera.transform.position + direction * radius;

        rendererRoot.position = position;
        rendererRoot.rotation = Quaternion.LookRotation(
            targetCamera.transform.position - position,
            targetCamera.transform.up
        );

        float diameter = 2f * radius *
            Mathf.Tan(apparentDiameterDegrees * Mathf.Deg2Rad * 0.5f);

        rendererRoot.localScale = new Vector3(diameter, diameter, 1f);

        moonMaterial.SetColor(ColorId, moonDiscColor);
        moonMaterial.SetFloat(OpacityId, opacity);
        moonMaterial.SetFloat(IntensityId, visualIntensity);
        moonMaterial.SetFloat(GlowId, glowStrength);
    }
}

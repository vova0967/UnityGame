using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Generates a low-overhead visual railway from a RailwaySpline.
/// Rails, sleepers and ballast are combined into a small number of meshes;
/// sleepers are not spawned as individual GameObjects.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(RailwaySpline))]
public sealed class RailwayTrackGenerator : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RailwaySpline spline;

    [Header("Track geometry (metres)")]
    [SerializeField, Min(0.05f)] private float railTopOffset = 0.18f;
    [SerializeField, Min(0.02f)] private float railWidth = 0.07f;
    [SerializeField, Min(0.02f)] private float railHeight = 0.12f;
    [SerializeField, Min(0.1f)] private float meshSampleSpacing = 0.25f;

    [Header("Sleepers")]
    [SerializeField] private bool generateSleepers = true;
    [SerializeField, Min(0.1f)] private float sleeperSpacing = 0.65f;
    [Tooltip("Сдвигает начало генерации шпал вдоль пути. Используется для уменьшения наложения шпал в месте развилки.")]
    [SerializeField, Min(0f)] private float sleepersStartOffset;
    [SerializeField, Min(0.5f)] private float sleeperWidth = 1.5f;
    [SerializeField, Min(0.05f)] private float sleeperLength = 0.18f;
    [SerializeField, Min(0.03f)] private float sleeperThickness = 0.12f;

    [Header("Fit to rail gauge")]
    [Tooltip("Если включено, шпалы и балласт автоматически расширяются при увеличении ширины колеи. Заданные ниже ширины остаются минимальными.")]
    [SerializeField] private bool autoFitSleepersAndBallastToGauge = true;
    [SerializeField, Min(0f)] private float sleeperOverhang = 0.15f;
    [SerializeField, Min(0f)] private float ballastOverhang = 0.25f;

    [Header("Ballast bed")]
    [SerializeField] private bool generateBallast = true;
    [Tooltip("Сдвигает начало генерации балласта вдоль пути. Используется для уменьшения наложения основания в месте развилки.")]
    [SerializeField, Min(0f)] private float ballastStartOffset;
    [SerializeField, Min(0.5f)] private float ballastWidth = 1.65f;
    [SerializeField, Min(0.03f)] private float ballastThickness = 0.1f;
    [SerializeField] private float ballastCenterOffset = -0.05f;

    [Header("Materials")]
    [SerializeField] private Material railMaterial;
    [SerializeField] private Material sleeperMaterial;
    [SerializeField] private Material ballastMaterial;

    [Header("Optional collision")]
    [Tooltip("Adds a MeshCollider to the ballast bed only. Rail and sleeper colliders are intentionally not created by default.")]
    [SerializeField] private bool generateTrackBedCollider;

    [Header("Editor live preview")]
    [Tooltip("Автоматически обновлять рельсы, шпалы и балласт при изменении точек или параметров, не запуская игру.")]
    [SerializeField] private bool autoRebuildInEditor = true;

    [Header("Runtime")]
    [SerializeField] private bool rebuildOnStart = true;
    [SerializeField] private string generatedRootName = "_GeneratedRailway";

    public RailwaySpline Spline => spline != null ? spline : GetComponent<RailwaySpline>();
    public float RailWidth => railWidth;
    public bool AutoRebuildInEditor => autoRebuildInEditor;
    public bool HasGeneratedTrack => transform.Find(generatedRootName) != null;
    public void SetAutoRebuildInEditor(bool value) { autoRebuildInEditor = value; }

#if UNITY_EDITOR
    /// <summary>Includes all mesh-affecting settings and the live control point positions.</summary>
    public int EditorBuildSignature
    {
        get
        {
            unchecked
            {
                int hash = 17;
                RailwaySpline line = Spline;
                hash = hash * 31 + (line != null ? line.GeometrySignature : 0);
                hash = hash * 31 + railTopOffset.GetHashCode();
                hash = hash * 31 + railWidth.GetHashCode();
                hash = hash * 31 + railHeight.GetHashCode();
                hash = hash * 31 + meshSampleSpacing.GetHashCode();
                hash = hash * 31 + (generateSleepers ? 1 : 0);
                hash = hash * 31 + sleeperSpacing.GetHashCode();
                hash = hash * 31 + sleepersStartOffset.GetHashCode();
                hash = hash * 31 + sleeperWidth.GetHashCode();
                hash = hash * 31 + sleeperLength.GetHashCode();
                hash = hash * 31 + sleeperThickness.GetHashCode();
                hash = hash * 31 + (autoFitSleepersAndBallastToGauge ? 1 : 0);
                hash = hash * 31 + sleeperOverhang.GetHashCode();
                hash = hash * 31 + ballastOverhang.GetHashCode();
                hash = hash * 31 + (generateBallast ? 1 : 0);
                hash = hash * 31 + ballastStartOffset.GetHashCode();
                hash = hash * 31 + ballastWidth.GetHashCode();
                hash = hash * 31 + ballastThickness.GetHashCode();
                hash = hash * 31 + ballastCenterOffset.GetHashCode();
                hash = hash * 31 + (railMaterial != null ? railMaterial.GetHashCode() : 0);
                hash = hash * 31 + (sleeperMaterial != null ? sleeperMaterial.GetHashCode() : 0);
                hash = hash * 31 + (ballastMaterial != null ? ballastMaterial.GetHashCode() : 0);
                hash = hash * 31 + (generateTrackBedCollider ? 1 : 0);
                hash = hash * 31 + (generatedRootName != null ? generatedRootName.GetHashCode() : 0);
                return hash;
            }
        }
    }
#endif

    private void Reset()
    {
        spline = GetComponent<RailwaySpline>();
    }

    private void OnValidate()
    {
        if (spline == null)
            spline = GetComponent<RailwaySpline>();

        railTopOffset = Mathf.Max(0.05f, railTopOffset);
        railWidth = Mathf.Max(0.02f, railWidth);
        railHeight = Mathf.Max(0.02f, railHeight);
        meshSampleSpacing = Mathf.Max(0.1f, meshSampleSpacing);
        sleeperSpacing = Mathf.Max(0.1f, sleeperSpacing);
        sleepersStartOffset = Mathf.Max(0f, sleepersStartOffset);
        ballastStartOffset = Mathf.Max(0f, ballastStartOffset);
        sleeperWidth = Mathf.Max(0.5f, sleeperWidth);
        sleeperLength = Mathf.Max(0.05f, sleeperLength);
        sleeperThickness = Mathf.Max(0.03f, sleeperThickness);
        sleeperOverhang = Mathf.Max(0f, sleeperOverhang);
        ballastOverhang = Mathf.Max(0f, ballastOverhang);
        ballastWidth = Mathf.Max(0.5f, ballastWidth);
        ballastThickness = Mathf.Max(0.03f, ballastThickness);

        if (string.IsNullOrWhiteSpace(generatedRootName))
            generatedRootName = "_GeneratedRailway";
    }

    private void Start()
    {
        if (Application.isPlaying && rebuildOnStart)
            RebuildTrack();
    }

    /// <summary>Assigns default material assets only where the user has not assigned a material.</summary>
    public void AssignDefaultMaterialsIfMissing(Material rails, Material sleepers, Material ballast)
    {
        if (railMaterial == null) railMaterial = rails;
        if (sleeperMaterial == null) sleeperMaterial = sleepers;
        if (ballastMaterial == null) ballastMaterial = ballast;
    }

    /// <summary>Copies the visual track settings and materials from another generator.</summary>
    public void CopyVisualSettingsFrom(RailwayTrackGenerator source)
    {
        if (source == null || source == this)
            return;

        railTopOffset = source.railTopOffset;
        railWidth = source.railWidth;
        railHeight = source.railHeight;
        meshSampleSpacing = source.meshSampleSpacing;
        generateSleepers = source.generateSleepers;
        sleeperSpacing = source.sleeperSpacing;
        sleeperWidth = source.sleeperWidth;
        sleeperLength = source.sleeperLength;
        sleeperThickness = source.sleeperThickness;
        autoFitSleepersAndBallastToGauge = source.autoFitSleepersAndBallastToGauge;
        sleeperOverhang = source.sleeperOverhang;
        ballastOverhang = source.ballastOverhang;
        generateBallast = source.generateBallast;
        ballastWidth = source.ballastWidth;
        ballastThickness = source.ballastThickness;
        ballastCenterOffset = source.ballastCenterOffset;
        railMaterial = source.railMaterial;
        sleeperMaterial = source.sleeperMaterial;
        ballastMaterial = source.ballastMaterial;
        generateTrackBedCollider = source.generateTrackBedCollider;
        rebuildOnStart = source.rebuildOnStart;
        autoRebuildInEditor = source.autoRebuildInEditor;
        generatedRootName = source.generatedRootName;

        if (spline == null)
            spline = GetComponent<RailwaySpline>();
    }

    /// <summary>Sets the start offsets used to keep branch sleepers and ballast from overlapping the switch area.</summary>
    public void SetJunctionStartOffsets(float sleepersOffset, float ballastOffset)
    {
        sleepersStartOffset = Mathf.Max(0f, sleepersOffset);
        ballastStartOffset = Mathf.Max(0f, ballastOffset);
    }

    [ContextMenu("Rebuild Railway Track")]
    public void RebuildTrack()
    {
        if (spline == null)
            spline = GetComponent<RailwaySpline>();

        if (spline == null)
        {
            Debug.LogError("RailwayTrackGenerator requires a RailwaySpline component.", this);
            return;
        }

        spline.RebuildCache();
        float pathLength = spline.TotalLength;
        if (pathLength < 0.1f)
        {
            ClearGeneratedTrack();
            Debug.LogWarning("Railway track was not generated: add at least two control points to RailwaySpline.", this);
            return;
        }

        ClearGeneratedTrack();
        Transform root = new GameObject(generatedRootName).transform;
        root.SetParent(transform, false);
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;
        root.localScale = Vector3.one;

        // A read-only sampling batch makes large editor previews much faster.
        // The batch must always end, even if mesh construction fails.
        spline.BeginSamplingBatch();
        try
        {
            Mesh railMesh = BuildRailMesh(pathLength);
            if (railMesh != null)
                CreateMeshObject("Rails", root, railMesh, railMaterial, false);

            if (generateSleepers)
            {
                Mesh sleepersMesh = BuildSleepersMesh(pathLength);
                if (sleepersMesh != null)
                    CreateMeshObject("Sleepers", root, sleepersMesh, sleeperMaterial, false);
            }

            if (generateBallast)
            {
                Mesh ballastMesh = BuildBallastMesh(pathLength);
                if (ballastMesh != null)
                    CreateMeshObject("Ballast", root, ballastMesh, ballastMaterial, generateTrackBedCollider);
            }
        }
        finally
        {
            spline.EndSamplingBatch();
        }

        if (railMaterial == null || (generateSleepers && sleeperMaterial == null) || (generateBallast && ballastMaterial == null))
            Debug.LogWarning("Railway geometry was generated, but one or more materials are not assigned. Use the RailwayTrackGenerator inspector button to create default materials or assign your own.", this);
    }

    [ContextMenu("Clear Generated Railway Track")]
    public void ClearGeneratedTrack()
    {
        Transform root = transform.Find(generatedRootName);
        if (root == null)
            return;

        MeshFilter[] meshFilters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < meshFilters.Length; i++)
        {
            Mesh mesh = meshFilters[i].sharedMesh;
            if (mesh != null)
                DestroyGeneratedObject(mesh);
        }

        DestroyGeneratedObject(root.gameObject);
    }

    private Mesh BuildRailMesh(float pathLength)
    {
        int segmentCount = Mathf.Max(1, Mathf.CeilToInt(pathLength / meshSampleSpacing));
        int sampleCount = segmentCount + 1;
        var vertices = new List<Vector3>(sampleCount * 8);
        var triangles = new List<int>(segmentCount * 48);

        // GaugeMeters is the clear gap between the inner faces of the rails.
        // Rail centre-to-centre spacing therefore equals clear gap + rail width.
        float halfGauge = (spline.GaugeMeters + railWidth) * 0.5f;
        for (int railIndex = 0; railIndex < 2; railIndex++)
        {
            int railStart = vertices.Count;
            float sideOffset = railIndex == 0 ? -halfGauge : halfGauge;

            for (int i = 0; i < sampleCount; i++)
            {
                float distance = pathLength * i / segmentCount;
                if (!spline.TryGetFrameAtDistance(distance, out Vector3 centre, out _, out Vector3 right, out Vector3 up))
                    continue;

                Vector3 railTopCentre = centre + up * railTopOffset + right * sideOffset;
                Vector3 railCentre = railTopCentre - up * (railHeight * 0.5f);
                Vector3 halfRight = right * (railWidth * 0.5f);
                Vector3 halfUp = up * (railHeight * 0.5f);

                AddVertex(vertices, railCentre - halfRight - halfUp);
                AddVertex(vertices, railCentre + halfRight - halfUp);
                AddVertex(vertices, railCentre + halfRight + halfUp);
                AddVertex(vertices, railCentre - halfRight + halfUp);
            }

            AddExtrudedSectionTriangles(triangles, railStart, segmentCount);
            if (!spline.IsClosedLoop)
                AddEndCaps(triangles, railStart, sampleCount);
        }

        return CreateMesh("Railway_Rails_Mesh", vertices, triangles);
    }

    private Mesh BuildSleepersMesh(float pathLength)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        float lastDistance = spline.IsClosedLoop ? Mathf.Max(0f, pathLength - 0.001f) : pathLength;
        float firstDistance = Mathf.Clamp(sleepersStartOffset, 0f, lastDistance);
        float sleeperCentreOffset = railTopOffset - railHeight - sleeperThickness * 0.5f;

        float effectiveSleeperWidth = sleeperWidth;
        if (autoFitSleepersAndBallastToGauge)
        {
            float outerRailSpan = spline.GaugeMeters + railWidth * 2f;
            effectiveSleeperWidth = Mathf.Max(sleeperWidth, outerRailSpan + sleeperOverhang * 2f);
        }

        int safetyCount = Mathf.CeilToInt(Mathf.Max(0f, lastDistance - firstDistance) / sleeperSpacing) + 2;
        int sleeperCount = 0;
        for (float distance = firstDistance; distance <= lastDistance && sleeperCount < safetyCount; distance += sleeperSpacing)
        {
            if (!spline.TryGetFrameAtDistance(distance, out Vector3 centre, out Vector3 tangent, out Vector3 right, out Vector3 up))
                continue;

            Vector3 sleeperCentre = centre + up * sleeperCentreOffset;
            AppendBox(vertices, triangles, sleeperCentre, right, tangent, up, effectiveSleeperWidth, sleeperLength, sleeperThickness);
            sleeperCount++;
        }

        return vertices.Count > 0 ? CreateMesh("Railway_Sleepers_Mesh", vertices, triangles) : null;
    }

    private Mesh BuildBallastMesh(float pathLength)
    {
        float firstDistance = Mathf.Clamp(ballastStartOffset, 0f, Mathf.Max(0f, pathLength - 0.01f));
        float generatedLength = Mathf.Max(0.01f, pathLength - firstDistance);
        int segmentCount = Mathf.Max(1, Mathf.CeilToInt(generatedLength / meshSampleSpacing));
        int sampleCount = segmentCount + 1;
        var vertices = new List<Vector3>(sampleCount * 4);
        var triangles = new List<int>(segmentCount * 24);

        int start = vertices.Count;
        float effectiveBallastWidth = ballastWidth;
        if (autoFitSleepersAndBallastToGauge)
        {
            float outerRailSpan = spline.GaugeMeters + railWidth * 2f;
            effectiveBallastWidth = Mathf.Max(ballastWidth, outerRailSpan + ballastOverhang * 2f);
        }

        for (int i = 0; i < sampleCount; i++)
        {
            float distance = firstDistance + generatedLength * i / segmentCount;
            if (!spline.TryGetFrameAtDistance(distance, out Vector3 centre, out _, out Vector3 right, out Vector3 up))
                continue;

            Vector3 bedCentre = centre + up * ballastCenterOffset;
            Vector3 halfRight = right * (effectiveBallastWidth * 0.5f);
            Vector3 halfUp = up * (ballastThickness * 0.5f);
            AddVertex(vertices, bedCentre - halfRight - halfUp);
            AddVertex(vertices, bedCentre + halfRight - halfUp);
            AddVertex(vertices, bedCentre + halfRight + halfUp);
            AddVertex(vertices, bedCentre - halfRight + halfUp);
        }

        AddExtrudedSectionTriangles(triangles, start, segmentCount);
        if (!spline.IsClosedLoop)
            AddEndCaps(triangles, start, sampleCount);

        return CreateMesh("Railway_Ballast_Mesh", vertices, triangles);
    }

    private void AppendBox(List<Vector3> vertices, List<int> triangles, Vector3 centre, Vector3 right, Vector3 forward, Vector3 up, float width, float length, float height)
    {
        int start = vertices.Count;
        Vector3 r = right * (width * 0.5f);
        Vector3 f = forward * (length * 0.5f);
        Vector3 u = up * (height * 0.5f);

        AddVertex(vertices, centre - r - f - u); // 0: left, back, bottom
        AddVertex(vertices, centre + r - f - u); // 1: right, back, bottom
        AddVertex(vertices, centre + r + f - u); // 2: right, front, bottom
        AddVertex(vertices, centre - r + f - u); // 3: left, front, bottom
        AddVertex(vertices, centre - r - f + u); // 4: left, back, top
        AddVertex(vertices, centre + r - f + u); // 5: right, back, top
        AddVertex(vertices, centre + r + f + u); // 6: right, front, top
        AddVertex(vertices, centre - r + f + u); // 7: left, front, top

        // All faces use outward-facing winding so RecalculateNormals produces
        // normals pointing away from the sleeper volume.
        // Bottom and top.
        AddTriangle(triangles, start + 0, start + 1, start + 2);
        AddTriangle(triangles, start + 0, start + 2, start + 3);
        AddTriangle(triangles, start + 4, start + 6, start + 5);
        AddTriangle(triangles, start + 4, start + 7, start + 6);
        // Left and right sides.
        AddTriangle(triangles, start + 0, start + 7, start + 4);
        AddTriangle(triangles, start + 0, start + 3, start + 7);
        AddTriangle(triangles, start + 1, start + 6, start + 2);
        AddTriangle(triangles, start + 1, start + 5, start + 6);
        // Ends along the track direction.
        AddTriangle(triangles, start + 0, start + 5, start + 1);
        AddTriangle(triangles, start + 0, start + 4, start + 5);
        AddTriangle(triangles, start + 3, start + 6, start + 7);
        AddTriangle(triangles, start + 3, start + 2, start + 6);
    }

    private void AddExtrudedSectionTriangles(List<int> triangles, int startVertex, int segmentCount)
    {
        for (int segment = 0; segment < segmentCount; segment++)
        {
            int current = startVertex + segment * 4;
            int next = current + 4;
            for (int side = 0; side < 4; side++)
            {
                int nextSide = (side + 1) % 4;
                AddTriangle(triangles, current + side, current + nextSide, next + nextSide);
                AddTriangle(triangles, current + side, next + nextSide, next + side);
            }
        }
    }

    private void AddEndCaps(List<int> triangles, int startVertex, int sampleCount)
    {
        int last = startVertex + (sampleCount - 1) * 4;
        // Start cap faces backward.
        AddTriangle(triangles, startVertex + 0, startVertex + 2, startVertex + 1);
        AddTriangle(triangles, startVertex + 0, startVertex + 3, startVertex + 2);
        // End cap faces forward.
        AddTriangle(triangles, last + 0, last + 1, last + 2);
        AddTriangle(triangles, last + 0, last + 2, last + 3);
    }

    private Mesh CreateMesh(string meshName, List<Vector3> worldVertices, List<int> triangles)
    {
        var localVertices = new List<Vector3>(worldVertices.Count);
        for (int i = 0; i < worldVertices.Count; i++)
            localVertices.Add(transform.InverseTransformPoint(worldVertices[i]));

        var mesh = new Mesh { name = meshName };
        if (localVertices.Count > 65535)
            mesh.indexFormat = IndexFormat.UInt32;

        mesh.SetVertices(localVertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void CreateMeshObject(string objectName, Transform parent, Mesh mesh, Material material, bool addCollider)
    {
        var child = new GameObject(objectName);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;

        MeshFilter filter = child.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;

        if (addCollider)
        {
            MeshCollider meshCollider = child.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = mesh;
        }
    }

    private void AddVertex(List<Vector3> vertices, Vector3 worldPosition)
    {
        vertices.Add(worldPosition);
    }

    private void AddTriangle(List<int> triangles, int a, int b, int c)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private void DestroyGeneratedObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }
}

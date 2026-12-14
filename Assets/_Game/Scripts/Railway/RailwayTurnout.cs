using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A simple Y-turnout connected to an existing RailwaySpline.
/// The main spline remains the straight route; BranchLine is the diverging route.
/// The selected route is read by RailwayDraisineController at the junction.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class RailwayTurnout : MonoBehaviour
{
    public enum Route
    {
        Straight,
        Branch
    }

    public enum BranchSide
    {
        Left = -1,
        Right = 1
    }

    [Header("Track references")]
    [SerializeField] private RailwaySpline mainLine;
    [SerializeField] private RailwaySpline branchLine;

    [Header("Turnout placement")]
    [Tooltip("Расстояние от начала основной RailwaySpline до точки, где начинается ответвление.")]
    [SerializeField, Min(0f), InspectorName("Расстояние от начала пути (м)")] private float junctionDistance = 10f;
    [SerializeField] private BranchSide branchSide = BranchSide.Right;
    [SerializeField, Min(20f)] private float branchLength = 30f;
    [SerializeField, Range(5f, 40f)] private float branchAngleDegrees = 20f;

    [Header("Branch support near the switch")]
    [Tooltip("Шпалы ответвления начинают создаваться на этом расстоянии от начала ветки, чтобы уменьшить наложение в зоне стрелки.")]
    [SerializeField, Min(0f)] private float branchSleepersStartOffset = 5f;
    [Tooltip("Балласт ответвления начинает создаваться на этом расстоянии от начала ветки.")]
    [SerializeField, Min(0f)] private float branchBallastStartOffset = 3.5f;

    [Header("Route state")]
    [SerializeField] private Route selectedRoute = Route.Straight;

    // Registered by track-constrained vehicles; works even without a trigger sensor.
    private readonly HashSet<RailwayDraisineController> occupyingDraisines = new HashSet<RailwayDraisineController>();
    public bool IsOccupiedByDraisine => occupyingDraisines.Count > 0;

    public void RegisterDraisineOccupancy(RailwayDraisineController draisine, bool occupied)
    {
        if (draisine == null)
            return;

        if (occupied)
            occupyingDraisines.Add(draisine);
        else
            occupyingDraisines.Remove(draisine);
    }

    private void OnDisable()
    {
        occupyingDraisines.Clear();
    }

    private bool CanChangeRoute()
    {
        return !Application.isPlaying || !IsOccupiedByDraisine;
    }

    public RailwaySpline MainLine => mainLine != null ? mainLine : GetComponent<RailwaySpline>();
    public RailwaySpline BranchLine => branchLine;
    public float JunctionDistance => junctionDistance;
    public BranchSide SelectedBranchSide => branchSide;
    public float BranchLength => branchLength;
    public float BranchAngleDegrees => branchAngleDegrees;
    public float BranchSleepersStartOffset => branchSleepersStartOffset;
    public float BranchBallastStartOffset => branchBallastStartOffset;
    public Route SelectedRoute => selectedRoute;

    private void Reset()
    {
        mainLine = GetComponent<RailwaySpline>();
    }

    private void OnValidate()
    {
        if (mainLine == null)
            mainLine = GetComponent<RailwaySpline>();

        junctionDistance = Mathf.Max(0f, junctionDistance);
        branchLength = Mathf.Max(20f, branchLength);
        branchAngleDegrees = Mathf.Clamp(branchAngleDegrees, 5f, 40f);
        branchSleepersStartOffset = Mathf.Max(0f, branchSleepersStartOffset);
        branchBallastStartOffset = Mathf.Max(0f, branchBallastStartOffset);
    }

    public void SetJunctionDistance(float value)
    {
        junctionDistance = Mathf.Max(0f, value);
    }

    public void SetMainLine(RailwaySpline value)
    {
        mainLine = value;
    }

    public void SetBranchLine(RailwaySpline value)
    {
        branchLine = value;
    }

    public void SetRoute(Route route)
    {
        if (CanChangeRoute() && (route != Route.Branch || branchLine != null))
            selectedRoute = route;
    }

    public void ToggleRoute()
    {
        if (CanChangeRoute() && branchLine != null)
            selectedRoute = selectedRoute == Route.Straight ? Route.Branch : Route.Straight;
    }

    public void SelectStraightRoute()
    {
        if (CanChangeRoute())
            selectedRoute = Route.Straight;
    }

    public void SelectBranchRoute()
    {
        if (CanChangeRoute() && branchLine != null)
            selectedRoute = Route.Branch;
    }

    /// <summary>Returns the spline chosen in the turnout state.</summary>
    public RailwaySpline GetSelectedRouteSpline()
    {
        if (selectedRoute == Route.Branch && branchLine != null)
            return branchLine;

        return MainLine;
    }

    public bool TryGetJunctionFrame(out Vector3 position, out Vector3 tangent, out Vector3 right, out Vector3 up)
    {
        RailwaySpline spline = MainLine;
        if (spline == null)
        {
            position = transform.position;
            tangent = transform.forward;
            right = transform.right;
            up = transform.up;
            return false;
        }

        return spline.TryGetFrameAtDistance(junctionDistance, out position, out tangent, out right, out up);
    }

    private void OnDrawGizmosSelected()
    {
        if (!TryGetJunctionFrame(out Vector3 position, out Vector3 tangent, out Vector3 right, out Vector3 up))
            return;

        Gizmos.color = selectedRoute == Route.Branch ? new Color(0.2f, 1f, 0.3f, 1f) : new Color(1f, 0.75f, 0.1f, 1f);
        Gizmos.DrawSphere(position + up * 0.25f, 0.28f);
        Gizmos.DrawLine(position - right * 0.8f + up * 0.05f, position + right * 0.8f + up * 0.05f);
        Gizmos.DrawLine(position + up * 0.05f, position + tangent * 1.2f + up * 0.05f);

        if (branchLine != null && branchLine.ControlPointCount > 0)
        {
            Transform firstPoint = branchLine.GetControlPoint(0);
            if (firstPoint != null)
            {
                Gizmos.color = new Color(0.15f, 0.8f, 1f, 1f);
                Gizmos.DrawLine(position + up * 0.1f, firstPoint.position + up * 0.1f);
            }
        }
    }
}

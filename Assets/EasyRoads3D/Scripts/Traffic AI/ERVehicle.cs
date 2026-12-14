using UnityEngine;
using EasyRoads3Dv3;

public enum ERVehicleLocation
{
    road,
    crossing
}

/// <summary>
/// Simple waypoint-based AI for EasyRoads3D 3.2. Does not require v3.3 beta
/// methods GetLanePoints(), GetSpeedLimit(), GetLeftLaneCount() or GetLaneData().
/// Intersection paths are approximations, not the asset's native AI lane curves.
/// </summary>
public class ERVehicle : MonoBehaviour
{
    public ERRoad road;
    [HideInInspector] public int lane;
    [HideInInspector] public GameObject go;
    [HideInInspector] public int currentElement;
    public float speed;
    public float targetSpeed = 10f;
    public float accelerator = 1f;
    public float decelerator = 1f;
    public float profile = 5f;
    [HideInInspector] public Vector3[] points;
    [HideInInspector] public ERLaneDirection laneDirection;
    [HideInInspector] public ERVehicleLocation ERVehicleLocation;

    [HideInInspector] public bool forward = true;
    [HideInInspector] public float vehicleHeight = 1f;
    [HideInInspector] public float laneOffsetAsRoadWidth = 0.25f;
    [Min(0f)] public float turnSmoothness = 8f;

    private ERRoad nextRoad;
    private bool nextForward;
    private Vector3[] nextRoadPoints;
    private bool initialized;

    private void Start()
    {
        go = gameObject;
        if (points == null || points.Length < 2)
        {
            if (road != null)
                points = BuildLanePoints(road, forward,
                    ERTrafficManager.trafficDirection == ERTrafficDirection.RHT,
                    laneOffsetAsRoadWidth);
        }
        if (points == null || points.Length < 2)
        {
            Debug.LogWarning("EasyRoads3D Traffic: no valid waypoints on " + name, this);
            enabled = false;
            return;
        }
        if (currentElement < 1 || currentElement >= points.Length)
        {
            currentElement = 1;
            transform.position = points[0] + Vector3.up * vehicleHeight;
        }
        initialized = true;
    }

    private void Update()
    {
        if (!initialized || points == null || points.Length < 2)
            return;

        float dt = Time.deltaTime;
        float change = speed < targetSpeed ? accelerator : decelerator;
        speed = Mathf.Lerp(speed, targetSpeed, Mathf.Clamp01(dt * change));

        float remaining = Mathf.Max(0f, speed * dt);
        Vector3 groundPosition = transform.position - Vector3.up * vehicleHeight;
        Vector3 moveDirection = Vector3.zero;
        int guard = 0;

        while (remaining > 0f && guard++ < 64)
        {
            if (currentElement >= points.Length)
            {
                if (ERVehicleLocation == ERVehicleLocation.crossing)
                    FinishConnection();
                else if (!GetConnectionLane())
                    BeginTurnaround();

                if (points == null || points.Length < 2)
                    break;
                continue;
            }

            Vector3 destination = points[currentElement];
            float distance = Vector3.Distance(groundPosition, destination);
            if (distance <= 0.01f)
            {
                groundPosition = destination;
                currentElement++;
                continue;
            }

            float step = Mathf.Min(remaining, distance);
            Vector3 newPosition = Vector3.MoveTowards(groundPosition, destination, step);
            moveDirection = newPosition - groundPosition;
            groundPosition = newPosition;
            remaining -= step;

            if (Vector3.Distance(groundPosition, destination) <= 0.01f)
            {
                groundPosition = destination;
                currentElement++;
            }
        }

        transform.position = groundPosition + Vector3.up * vehicleHeight;
        moveDirection.y = 0f;
        if (moveDirection.sqrMagnitude > 0.000001f)
        {
            Quaternion look = Quaternion.LookRotation(moveDirection.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look,
                Mathf.Clamp01(turnSmoothness * dt));
        }
    }

    /// <summary>
    /// Returns a one-lane path offset from the sampled road centerline.
    /// Unlike the v3.3 beta, this cannot reconstruct multi-lane arrangements.
    /// </summary>
    public static Vector3[] BuildLanePoints(ERRoad road, bool travelForward,
        bool rightHandTraffic, float laneOffsetFactor)
    {
        if (road == null)
            return null;

        Vector3[] center = road.GetSplinePointsCenter();
        if (center == null || center.Length < 2)
            center = road.GetMarkerPositions();
        if (center == null || center.Length < 2)
            return null;

        float width = Mathf.Max(0.5f, road.GetWidth());
        float offset = width * Mathf.Clamp(laneOffsetFactor, 0.05f, 0.48f);
        Vector3[] path = new Vector3[center.Length];
        int count = center.Length;
        for (int i = 0; i < count; i++)
        {
            int originalIndex = travelForward ? i : count - i - 1;
            Vector3 current = center[originalIndex];
            int previousIndex = travelForward ? Mathf.Max(originalIndex - 1, 0) : Mathf.Min(originalIndex + 1, count - 1);
            int followingIndex = travelForward ? Mathf.Min(originalIndex + 1, count - 1) : Mathf.Max(originalIndex - 1, 0);
            Vector3 tangent = center[followingIndex] - center[previousIndex];
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 0.000001f)
                tangent = Vector3.forward;
            tangent.Normalize();

            // World-space right vector relative to direction of travel.
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
            path[i] = current + right * (rightHandTraffic ? offset : -offset);
        }
        return path;
    }

    /// <summary>
    /// Tries to connect the current route with another road of this intersection.
    /// Public API from 3.2 is used; crossing paths are estimated as Bezier curves.
    /// </summary>
    public bool GetConnectionLane()
    {
        if (road == null)
            return false;

        ERConnection intersection = forward ? road.GetConnectionAtEnd() : road.GetConnectionAtStart();
        if (intersection == null)
            return false;

        ERConnectionData[] connections = intersection.GetConnectionData();
        if (connections == null || connections.Length == 0)
            return false;

        // Exclude the current road; check route availability before selection.
        ERRoad selectedRoad = null;
        bool selectedForward = true;
        Vector3[] selectedPoints = null;
        int candidates = 0;
        bool rightHand = ERTrafficManager.trafficDirection == ERTrafficDirection.RHT;
        for (int i = 0; i < connections.Length; i++)
        {
            ERConnectionData data = connections[i];
            if (data == null || data.road == null || data.road == road || data.road.IsSideObject())
                continue;

            bool newForward = data.marker == 0;
            Vector3[] candidatePoints = BuildLanePoints(data.road, newForward, rightHand, laneOffsetAsRoadWidth);
            if (candidatePoints == null || candidatePoints.Length < 2)
                continue;

            // Reservoir sampling: all available connected roads get equal chance.
            candidates++;
            if (Random.Range(0, candidates) == 0)
            {
                selectedRoad = data.road;
                selectedForward = newForward;
                selectedPoints = candidatePoints;
            }
        }
        if (selectedRoad == null)
            return false;

        nextRoad = selectedRoad;
        nextForward = selectedForward;
        nextRoadPoints = selectedPoints;
        Vector3 start = points[points.Length - 1];
        Vector3 end = selectedPoints[0];
        Vector3 center = GetIntersectionCenter(intersection, start, end);
        points = BuildQuadraticCurve(start, center, end, 9);
        currentElement = 1;
        ERVehicleLocation = ERVehicleLocation.crossing;
        return true;
    }

    private void BeginTurnaround()
    {
        bool rightHand = ERTrafficManager.trafficDirection == ERTrafficDirection.RHT;
        Vector3[] returning = BuildLanePoints(road, !forward, rightHand, laneOffsetAsRoadWidth);
        if (returning == null || returning.Length < 2)
        {
            speed = targetSpeed = 0f;
            enabled = false;
            return;
        }

        Vector3 start = points[points.Length - 1];
        Vector3 end = returning[0];
        Vector3 heading = points[points.Length - 1] - points[points.Length - 2];
        heading.y = 0f;
        if (heading.sqrMagnitude < 0.0001f)
            heading = Vector3.forward;
        heading.Normalize();
        Vector3 control = (start + end) * 0.5f + heading * Mathf.Max(2f, road.GetWidth() * 0.65f);

        nextRoad = road;
        nextForward = !forward;
        nextRoadPoints = returning;
        points = BuildQuadraticCurve(start, control, end, 9);
        currentElement = 1;
        ERVehicleLocation = ERVehicleLocation.crossing;
    }

    private void FinishConnection()
    {
        if (nextRoad == null || nextRoadPoints == null || nextRoadPoints.Length < 2)
        {
            speed = targetSpeed = 0f;
            enabled = false;
            return;
        }
        road = nextRoad;
        forward = nextForward;
        lane = 0;
        laneDirection = forward ? ERLaneDirection.Right : ERLaneDirection.Left;
        points = nextRoadPoints;
        currentElement = 1;
        nextRoad = null;
        nextRoadPoints = null;
        ERVehicleLocation = ERVehicleLocation.road;
    }

    private static Vector3 GetIntersectionCenter(ERConnection connection, Vector3 start, Vector3 end)
    {
        Vector3[] anchors = connection.GetConnectionWorldPositions();
        if (anchors == null || anchors.Length == 0)
            return (start + end) * 0.5f;

        Vector3 center = Vector3.zero;
        for (int i = 0; i < anchors.Length; i++)
            center += anchors[i];
        center /= anchors.Length;
        center.y = (start.y + end.y) * 0.5f;
        return center;
    }

    private static Vector3[] BuildQuadraticCurve(Vector3 start, Vector3 control, Vector3 end, int count)
    {
        Vector3[] result = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / (count - 1);
            float u = 1f - t;
            result[i] = u * u * start + 2f * u * t * control + t * t * end;
        }
        return result;
    }
}

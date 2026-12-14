using UnityEngine;
using EasyRoads3Dv3;

/// <summary>
/// Lightweight traffic demo for EasyRoads3D 3.2.
/// Uses the public road centerline API, NOT the 3.3-beta traffic-lane API.
/// One approximate lane per travel direction. Intersection turns are approximate.
/// </summary>
public class ERTrafficManager : MonoBehaviour
{
    [Header("Traffic prefab")]
    public GameObject vehicle;

    [Header("Traffic setup (EasyRoads3D 3.2)")]
    [Min(1)] public int vehiclesPerRoad = 1;
    [Min(1f)] public float speedLimitKmH = 50f;
    [Min(0f)] public float vehicleHeight = 1f;
    [Range(0.05f, 0.48f)] public float laneOffsetAsRoadWidth = 0.25f;

    public static ERTrafficDirection trafficDirection;

    private void Start()
    {
        if (vehicle == null)
        {
            Debug.LogError("EasyRoads3D Traffic: assign a vehicle prefab to Traffic Manager.", this);
            return;
        }

        ERRoadNetwork network = new ERRoadNetwork();
        trafficDirection = network.GetTrafficDirection();
        ERRoad[] roads = network.GetRoadObjects();
        if (roads == null || roads.Length == 0)
        {
            Debug.LogWarning("EasyRoads3D Traffic: no roads were found in the road network.", this);
            return;
        }

        int created = 0;
        bool rightHandTraffic = trafficDirection == ERTrafficDirection.RHT;
        foreach (ERRoad road in roads)
        {
            if (road == null || road.IsSideObject())
                continue;

            for (int j = 0; j < vehiclesPerRoad; j++)
            {
                bool forward = (j % 2 == 0);
                Vector3[] route = ERVehicle.BuildLanePoints(road, forward,
                    rightHandTraffic, laneOffsetAsRoadWidth);
                if (route == null || route.Length < 2)
                {
                    Debug.LogWarning("EasyRoads3D Traffic: no road spline available: " + road.GetName(), this);
                    break;
                }

                // Avoid spawning exactly inside intersection geometry.
                int lower = route.Length > 6 ? 2 : 0;
                int upperExclusive = route.Length > 6 ? route.Length - 2 : route.Length - 1;
                int index = Random.Range(lower, upperExclusive);

                GameObject instance = Instantiate(vehicle);
                instance.name = "Traffic Vehicle " + (++created);
                ERVehicle controller = instance.GetComponent<ERVehicle>();
                if (controller == null)
                    controller = instance.AddComponent<ERVehicle>();

                controller.road = road;
                controller.forward = forward;
                controller.lane = 0;
                controller.laneDirection = forward ? ERLaneDirection.Right : ERLaneDirection.Left;
                controller.ERVehicleLocation = ERVehicleLocation.road;
                controller.currentElement = index + 1;
                controller.points = route;
                controller.vehicleHeight = vehicleHeight;
                controller.laneOffsetAsRoadWidth = laneOffsetAsRoadWidth;
                controller.profile = Random.Range(1, 10);
                controller.accelerator = Mathf.Lerp(0.5f, 5f, controller.profile / 10f);
                controller.decelerator = Mathf.Lerp(1f, 30f, controller.profile / 10f);
                float baseSpeed = speedLimitKmH / 3.6f;
                controller.targetSpeed = baseSpeed * Mathf.Lerp(0.9f, 1.1f, controller.profile / 10f);
                controller.speed = controller.targetSpeed;

                instance.transform.position = route[index] + Vector3.up * vehicleHeight;
                Vector3 heading = route[index + 1] - route[index];
                heading.y = 0f;
                if (heading.sqrMagnitude > 0.0001f)
                    instance.transform.rotation = Quaternion.LookRotation(heading.normalized, Vector3.up);
            }
        }

        Debug.Log("EasyRoads3D Traffic: created " + created +
            " vehicle(s) using the public 3.2 road geometry API.", this);
    }
}

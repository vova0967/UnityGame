#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(RailwayDraisineVehicle))]
public sealed class RailwayDraisineVehicleEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        RailwayDraisineVehicle vehicle = (RailwayDraisineVehicle)target;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Подготовка дрезины", EditorStyles.boldLabel);
        if (GUILayout.Button("Создать точки посадки, камеры и выхода"))
            CreateAnchors(vehicle);
        if (GUILayout.Button("Создать тестовые фары"))
            CreateLights(vehicle);

        if (Application.isPlaying)
        {
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("Водитель", vehicle.HasDriver ? "В кабине" : "Нет");
            EditorGUILayout.LabelField("Двигатель", vehicle.EngineRunning ? "Работает" : "Выключен");
            EditorGUILayout.LabelField("Направление", vehicle.Direction == RailwayDraisineVehicle.TravelDirection.Forward ? "Вперёд" : "Назад");
            EditorGUILayout.LabelField("Регулятор", $"{vehicle.Regulator01 * 100f:0}%");
            EditorGUILayout.LabelField("Скорость", $"{vehicle.SpeedKmh:0.0} км/ч");
            EditorGUILayout.LabelField("Топливо", $"{vehicle.FuelLitres:0.00} / {vehicle.FuelCapacityLitres:0.00} л");
            EditorGUILayout.LabelField("Фары", vehicle.LightsActuallyOn ? "Включены" : "Выключены");
            Repaint();
        }
    }

    public static void CreateAnchors(RailwayDraisineVehicle vehicle)
    {
        Transform root = vehicle.transform;
        Transform driver = GetOrCreate(root, "Railway_DriverSeat");
        Transform camera = GetOrCreate(root, "Railway_DriverCamera");
        Transform exit = GetOrCreate(root, "Railway_ExitPoint");
        Undo.RecordObject(driver, "Move driver's seat");
        Undo.RecordObject(camera, "Move driver camera");
        Undo.RecordObject(exit, "Move railway exit");
        driver.SetPositionAndRotation(root.position + root.up * 0.65f, root.rotation);
        camera.SetPositionAndRotation(root.position + root.up * 1.45f + root.forward * 0.12f, root.rotation);
        exit.SetPositionAndRotation(root.position + root.right * 1.7f + root.up * 0.15f, root.rotation);
        Undo.RecordObject(vehicle, "Configure railway draisine anchors");
        vehicle.ConfigureAnchors(driver, camera, exit);
        EditorUtility.SetDirty(vehicle);
        Selection.activeTransform = driver;
    }

    private static void CreateLights(RailwayDraisineVehicle vehicle)
    {
        Transform root = vehicle.transform;
        Light frontLeft = CreateLight(root, "Railway_FrontLightLeft", new Vector3(-0.3f, 0.5f, 1.15f),
            root.rotation, LightType.Spot, Color.white, 24f);
        Light frontRight = CreateLight(root, "Railway_FrontLightRight", new Vector3(0.3f, 0.5f, 1.15f),
            root.rotation, LightType.Spot, Color.white, 24f);
        Light rear = CreateLight(root, "Railway_RearLight", new Vector3(0f, 0.45f, -1.1f),
            root.rotation, LightType.Point, Color.red, 5f);
        Undo.RecordObject(vehicle, "Configure railway lights");
        vehicle.ConfigureLights(new[] { frontLeft, frontRight }, new[] { rear });
        EditorUtility.SetDirty(vehicle);
    }

    private static Light CreateLight(Transform parent, string name, Vector3 worldOffset,
        Quaternion rotation, LightType type, Color color, float range)
    {
        Transform t = GetOrCreate(parent, name);
        Undo.RecordObject(t, "Position railway light");
        t.SetPositionAndRotation(parent.position + parent.rotation * worldOffset, rotation);
        Light light = t.GetComponent<Light>();
        if (light == null)
            light = Undo.AddComponent<Light>(t.gameObject);
        Undo.RecordObject(light, "Configure railway light");
        light.type = type;
        light.color = color;
        light.range = range;
        light.intensity = type == LightType.Point ? 1.2f : 1.7f;
        if (type == LightType.Spot)
            light.spotAngle = 65f;
        light.enabled = false;
        return light;
    }

    private static Transform GetOrCreate(Transform parent, string name)
    {
        Transform found = parent.Find(name);
        if (found != null)
            return found;
        GameObject obj = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(obj, "Create " + name);
        obj.transform.SetParent(parent, false);
        return obj.transform;
    }
}
#endif

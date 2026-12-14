#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(RailwayDraisineController))]
public sealed class RailwayDraisineControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        RailwayDraisineController controller = (RailwayDraisineController)target;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Контроллер движения по рельсам", EditorStyles.boldLabel);
        if (controller.GetComponent<RailwayDraisineVehicle>() != null)
            EditorGUILayout.HelpBox("Управление W/S/R/X/L перенесено в RailwayDraisineVehicle. В этом компоненте Use Keyboard Input должно быть выключено. Не включайте его, иначе тестовое управление будет конфликтовать с кабиной.", MessageType.Info);
        else
            EditorGUILayout.HelpBox("Тестовое управление: W — вперёд, S — назад, Space — тормоз. Для посадки и системы двигателя добавьте RailwayDraisineVehicle.", MessageType.Info);

        if (Application.isPlaying)
        {
            EditorGUILayout.LabelField("Текущая колея", controller.CurrentSpline != null ? controller.CurrentSpline.name : "—");
            EditorGUILayout.LabelField("Положение по колее", $"{controller.DistanceOnSpline:0.00} м");
            EditorGUILayout.LabelField("Скорость", $"{controller.SpeedKilometresPerHour:0.0} км/ч");
            if (GUILayout.Button("Обновить список стрелок"))
                controller.RefreshTurnouts();
            Repaint();
        }
        else if (GUILayout.Button("Установить дрезину на стартовую колею"))
        {
            Undo.RecordObject(controller.transform, "Snap railway draisine");
            controller.InitializeOnTrack();
            EditorUtility.SetDirty(controller.transform);
        }
    }

    [MenuItem("GameObject/Railway/Create Test Draisine", false, 30)]
    private static void CreateTestDraisine(MenuCommand command)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Undo.RegisterCreatedObjectUndo(go, "Create test draisine");
        go.name = "Railway_TestDraisine";
        go.transform.localScale = new Vector3(0.95f, 0.7f, 2.2f);

        Rigidbody body = Undo.AddComponent<Rigidbody>(go);
        body.isKinematic = true;
        body.useGravity = false;
        RailwaySpline spline = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponent<RailwaySpline>()
            : null;
        RailwayDraisineController controller = Undo.AddComponent<RailwayDraisineController>(go);
        RailwayDraisineVehicle vehicle = Undo.AddComponent<RailwayDraisineVehicle>(go);
        RailwayDraisineVehicleEditor.CreateAnchors(vehicle);

        if (spline != null)
            controller.SetStartSpline(spline, 0f);

        Selection.activeGameObject = go;
        if (spline != null)
            controller.InitializeOnTrack();
    }
}
#endif

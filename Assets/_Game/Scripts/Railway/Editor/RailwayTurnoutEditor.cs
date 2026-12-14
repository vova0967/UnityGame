#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(RailwayTurnout))]
public sealed class RailwayTurnoutEditor : Editor
{
    private const int BranchPointCount = 5;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawDefaultInspector();
        serializedObject.ApplyModifiedProperties();

        RailwayTurnout turnout = (RailwayTurnout)target;
        RailwaySpline mainLine = turnout.MainLine;

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Инструменты развилки", EditorStyles.boldLabel);

        if (mainLine != null)
        {
            float mainLineLength = mainLine.TotalLength;
            EditorGUILayout.LabelField("Длина основной колеи", $"{mainLineLength:0.0} м");
            EditorGUILayout.LabelField("Положение развилки от начала", $"{turnout.JunctionDistance:0.0} м");
            EditorGUILayout.HelpBox(
                "Выбрать место можно двумя способами: изменить «Расстояние от начала пути» или перетащить маркер развилки прямо в Scene View. Маркер привязывается к центральной линии пути. После выбора места нажмите кнопку перестройки ответвления.",
                MessageType.Info);

            if (mainLineLength < 1f)
                EditorGUILayout.HelpBox("У основной колеи нет корректной длины. Проверьте контрольные точки RailwaySpline.", MessageType.Warning);
            else if (turnout.JunctionDistance > mainLineLength)
                EditorGUILayout.HelpBox("Указанное расстояние больше длины основной колеи. Точка развилки будет ограничена концом пути.", MessageType.Warning);
        }

        using (new EditorGUI.DisabledScope(mainLine == null))
        {
            string buttonLabel = turnout.BranchLine == null
                ? "Создать ответвление"
                : "Перестроить ответвление по параметрам";

            if (GUILayout.Button(buttonLabel))
                CreateOrRebuildBranch(turnout);
        }

        if (Application.isPlaying && turnout.IsOccupiedByDraisine)
            EditorGUILayout.HelpBox("Стрелка занята дрезиной: переключение заблокировано.", MessageType.Warning);

        using (new EditorGUI.DisabledScope(turnout.BranchLine == null || (Application.isPlaying && turnout.IsOccupiedByDraisine)))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Выбрать прямо"))
                SetRoute(turnout, RailwayTurnout.Route.Straight);
            if (GUILayout.Button("Выбрать ветку"))
                SetRoute(turnout, RailwayTurnout.Route.Branch);
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.HelpBox(
            "Основная RailwaySpline остаётся прямым маршрутом. Ветка создаётся отдельной RailwaySpline. RailwayDraisineController использует выбранное направление при проезде развилки. Для анимации тестовых остряков добавьте RailwaySwitchPointsVisual на этот же объект.",
            MessageType.None);
    }

    private void OnSceneGUI()
    {
        RailwayTurnout turnout = (RailwayTurnout)target;
        RailwaySpline mainLine = turnout.MainLine;
        if (mainLine == null || !turnout.TryGetJunctionFrame(
                out Vector3 position, out Vector3 tangent, out _, out Vector3 up))
            return;

        Vector3 markerPosition = position + up * 0.35f;
        float handleSize = HandleUtility.GetHandleSize(markerPosition);

        Handles.color = turnout.SelectedRoute == RailwayTurnout.Route.Branch
            ? new Color(0.2f, 1f, 0.3f, 1f)
            : new Color(1f, 0.65f, 0.05f, 1f);
        Handles.SphereHandleCap(0, markerPosition, Quaternion.identity, handleSize * 0.18f, EventType.Repaint);
        Handles.Label(markerPosition + up * (handleSize * 0.22f), $"Развилка: {turnout.JunctionDistance:0.0} м");

        EditorGUI.BeginChangeCheck();
        Vector3 movedPosition = Handles.PositionHandle(markerPosition, Quaternion.LookRotation(tangent, up));
        if (EditorGUI.EndChangeCheck() && mainLine.TryGetClosestDistance(movedPosition - up * 0.35f, out float newDistance))
        {
            Undo.RecordObject(turnout, "Move railway junction point");
            turnout.SetJunctionDistance(newDistance);
            EditorUtility.SetDirty(turnout);
            MarkSceneDirty(turnout.gameObject);
            Repaint();
        }
    }

    private static void CreateOrRebuildBranch(RailwayTurnout turnout)
    {
        RailwaySpline mainLine = turnout.MainLine;
        if (mainLine == null)
        {
            Debug.LogError("RailwayTurnout: назначьте основную RailwaySpline.", turnout);
            return;
        }

        mainLine.RebuildCache();
        if (mainLine.TotalLength < 1f)
        {
            Debug.LogError("RailwayTurnout: основная RailwaySpline должна содержать минимум две точки.", turnout);
            return;
        }

        float distance = Mathf.Clamp(turnout.JunctionDistance, 0f, mainLine.TotalLength);
        if (!mainLine.TryGetFrameAtDistance(distance, out Vector3 origin, out Vector3 tangent, out Vector3 right, out Vector3 up))
        {
            Debug.LogError("RailwayTurnout: не удалось получить точку на основной колее.", turnout);
            return;
        }

        RailwaySpline branchLine = turnout.BranchLine;
        RailwayTrackGenerator mainGenerator = mainLine.GetComponent<RailwayTrackGenerator>();

        if (branchLine == null)
        {
            GameObject branchObject = new GameObject(GetUniqueBranchObjectName(mainLine.transform));
            Undo.RegisterCreatedObjectUndo(branchObject, "Create railway branch");
            branchObject.transform.SetParent(mainLine.transform, false);
            branchObject.transform.localPosition = Vector3.zero;
            branchObject.transform.localRotation = Quaternion.identity;
            branchObject.transform.localScale = Vector3.one;

            branchLine = Undo.AddComponent<RailwaySpline>(branchObject);
            RailwayTrackGenerator branchGenerator = Undo.AddComponent<RailwayTrackGenerator>(branchObject);
            if (mainGenerator != null)
                branchGenerator.CopyVisualSettingsFrom(mainGenerator);

            turnout.SetBranchLine(branchLine);
            EditorUtility.SetDirty(turnout);
        }

        Undo.RecordObject(branchLine, "Rebuild railway branch spline");
        EnsureBranchPoints(branchLine);
        Vector3[] positions = CalculateBranchPoints(
            origin,
            tangent,
            right,
            (int)turnout.SelectedBranchSide,
            turnout.BranchLength,
            turnout.BranchAngleDegrees);

        for (int i = 0; i < BranchPointCount; i++)
        {
            Transform point = branchLine.GetControlPoint(i);
            if (point == null)
                continue;

            Undo.RecordObject(point, "Move railway branch point");
            point.position = positions[i];
            point.rotation = Quaternion.LookRotation(tangent, up);
            EditorUtility.SetDirty(point);
        }

        branchLine.SetGaugeMeters(mainLine.GaugeMeters);
        branchLine.RefreshControlPointsFromChildren();
        branchLine.RebuildCache();
        EditorUtility.SetDirty(branchLine);

        RailwayTrackGenerator branchTrackGenerator = branchLine.GetComponent<RailwayTrackGenerator>();
        if (branchTrackGenerator != null)
        {
            if (mainGenerator != null)
                branchTrackGenerator.CopyVisualSettingsFrom(mainGenerator);

            branchTrackGenerator.SetJunctionStartOffsets(
                turnout.BranchSleepersStartOffset,
                turnout.BranchBallastStartOffset);
            branchTrackGenerator.RebuildTrack();
            EditorUtility.SetDirty(branchTrackGenerator);
        }

        EditorUtility.SetDirty(turnout);
        MarkSceneDirty(turnout.gameObject);
        SceneView.RepaintAll();
    }

    private static Vector3[] CalculateBranchPoints(
        Vector3 origin,
        Vector3 tangent,
        Vector3 right,
        int side,
        float requestedLength,
        float angleDegrees)
    {
        float length = Mathf.Max(20f, requestedLength);
        float angle = Mathf.Clamp(angleDegrees, 5f, 40f) * Mathf.Deg2Rad;
        float sign = side < 0 ? -1f : 1f;

        float x1 = length * 0.17f;
        float x2 = length * 0.34f;
        float x3 = length * 0.60f;
        float x4 = length;

        float y1 = x1 * Mathf.Tan(angle * 0.08f);
        float y2 = y1 + (x2 - x1) * Mathf.Tan(angle * 0.40f);
        float y3 = y2 + (x3 - x2) * Mathf.Tan(angle * 0.70f);
        float y4 = y3 + (x4 - x3) * Mathf.Tan(angle);

        return new[]
        {
            origin,
            origin + tangent * x1 + right * (sign * y1),
            origin + tangent * x2 + right * (sign * y2),
            origin + tangent * x3 + right * (sign * y3),
            origin + tangent * x4 + right * (sign * y4)
        };
    }

    private static string GetUniqueBranchObjectName(Transform parent)
    {
        const string baseName = "Railway_Branch_";
        for (int index = 1; index < 1000; index++)
        {
            string candidate = baseName + index.ToString("00");
            if (parent.Find(candidate) == null)
                return candidate;
        }

        return baseName + System.Guid.NewGuid().ToString("N").Substring(0, 6);
    }

    private static void EnsureBranchPoints(RailwaySpline spline)
    {
        spline.RefreshControlPointsFromChildren();

        // This button regenerates a procedural branch, so keep its control-point count fixed.
        for (int i = spline.ControlPointCount - 1; i >= BranchPointCount; i--)
        {
            Transform extraPoint = spline.GetControlPoint(i);
            if (extraPoint != null)
                Undo.DestroyObjectImmediate(extraPoint.gameObject);
        }

        spline.RefreshControlPointsFromChildren();
        int count = spline.ControlPointCount;
        for (int i = count; i < BranchPointCount; i++)
        {
            GameObject pointObject = new GameObject($"Point_{i + 1:000}");
            Undo.RegisterCreatedObjectUndo(pointObject, "Create railway branch point");
            pointObject.transform.SetParent(spline.transform, true);
            pointObject.transform.position = spline.transform.position + spline.transform.forward * (i * 5f);
            spline.AddControlPoint(pointObject.transform);
        }

        spline.RefreshControlPointsFromChildren();
    }

    private static void SetRoute(RailwayTurnout turnout, RailwayTurnout.Route route)
    {
        Undo.RecordObject(turnout, "Set railway turnout route");
        turnout.SetRoute(route);
        EditorUtility.SetDirty(turnout);
        MarkSceneDirty(turnout.gameObject);
        SceneView.RepaintAll();
    }

    private static void MarkSceneDirty(GameObject gameObject)
    {
        if (gameObject != null && gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
}
#endif

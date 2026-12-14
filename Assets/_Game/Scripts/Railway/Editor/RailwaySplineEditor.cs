#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Direct manipulation of the RailwaySpline in Scene View.</summary>
[CustomEditor(typeof(RailwaySpline))]
public sealed class RailwaySplineEditor : Editor
{
    private int selectedIndex = -1;

    public override void OnInspectorGUI()
    {
        RailwaySpline spline = (RailwaySpline)target;
        serializedObject.Update();
        SerializedProperty iterator = serializedObject.GetIterator();
        bool enterChildren = true;
        while (iterator.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (iterator.propertyPath == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(iterator, true);
            }
            else if (iterator.propertyPath == "gaugeMeters")
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.LabelField("Ширина колеи", EditorStyles.boldLabel);
                float gaugeMillimeters = iterator.floatValue * 1000f;
                EditorGUI.BeginChangeCheck();
                gaugeMillimeters = EditorGUILayout.FloatField(
                    new GUIContent("Просвет между рельсами (мм)", "Просвет между внутренними гранями рельсов."), gaugeMillimeters);
                if (EditorGUI.EndChangeCheck())
                    iterator.floatValue = Mathf.Max(200f, gaugeMillimeters) * 0.001f;
            }
            else if (iterator.propertyPath == "controlPoints")
            {
                // Keep the raw references accessible, but avoid a huge expanded list by default.
                EditorGUILayout.PropertyField(iterator, false);
            }
            else
            {
                EditorGUILayout.PropertyField(iterator, true);
            }
        }

        if (serializedObject.ApplyModifiedProperties())
        {
            spline.MarkPathDirty();
            SceneView.RepaintAll();
        }

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Построение и редактирование", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Длина кривой", spline.TotalLength.ToString("0.0") + " м");
        EditorGUILayout.LabelField("Количество точек", spline.ControlPointCount.ToString());

        int count = spline.ControlPointCount;
        if (selectedIndex >= count)
            selectedIndex = count - 1;

        string[] choices = new string[count + 1];
        choices[0] = "Не выбрана";
        for (int i = 0; i < count; i++)
            choices[i + 1] = $"Точка {i + 1:00}";
        selectedIndex = EditorGUILayout.Popup("Активная точка", selectedIndex + 1, choices) - 1;

        if (GUILayout.Button("+ Добавить точку в конец пути"))
        {
            AddAtEnd(spline);
            selectedIndex = spline.ControlPointCount - 1;
        }

        using (new EditorGUI.DisabledScope(selectedIndex < 0 || selectedIndex >= count))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Вставить после точки"))
            {
                InsertAfter(spline, selectedIndex);
                selectedIndex++;
            }
            if (GUILayout.Button("Удалить выбранную"))
            {
                if (EditorUtility.DisplayDialog("Удалить точку пути?", "Удаление изменит форму пути. Действие можно отменить через Ctrl+Z.", "Удалить", "Отмена"))
                {
                    RemovePoint(spline, selectedIndex);
                    selectedIndex = Mathf.Min(selectedIndex, spline.ControlPointCount - 1);
                }
            }
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Опустить выбранную точку на Terrain"))
                SnapToTerrain(spline, selectedIndex);
        }

        if (GUILayout.Button("Обновить список точек из дочерних объектов"))
        {
            Undo.RecordObject(spline, "Refresh railway spline points");
            spline.RefreshControlPointsFromChildren();
            Changed(spline);
        }

        EditorGUILayout.HelpBox(
            "Кривая видна в Scene без выделения (при включённых Gizmos). " +
            "Перемещай цветные маркеры точек мышью; кнопки «+» между точками добавляют изгиб. " +
            "Рельсы обновляются автоматически при включённом Auto Rebuild In Editor на RailwayTrackGenerator. " +
            "Удаление и перетаскивание точек поддерживает Ctrl+Z.", MessageType.Info);
    }

    private void OnSceneGUI()
    {
        RailwaySpline spline = (RailwaySpline)target;
        int count = spline.ControlPointCount;
        if (count == 0)
            return;

        UnityEngine.Rendering.CompareFunction previousDepthTest = Handles.zTest;
        Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
        Color oldColor = Handles.color;

        for (int i = 0; i < count; i++)
        {
            Transform control = spline.GetControlPoint(i);
            if (control == null)
                continue;

            Vector3 position = control.position;
            float size = HandleUtility.GetHandleSize(position);
            Handles.color = i == selectedIndex ? new Color(1f, 0.8f, 0.12f) : new Color(0.16f, 0.95f, 0.95f);
            Handles.Label(position + Vector3.up * size * 0.19f, $"{i + 1:00}", EditorStyles.boldLabel);

            // All points can be dragged directly while the spline root is selected.
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(position, size * 0.13f, Vector3.zero, Handles.SphereHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(control, "Move railway point");
                control.position = moved;
                selectedIndex = i;
                spline.MarkPathDirty();
                EditorUtility.SetDirty(control);
                Changed(spline);
            }
        }

        int segments = spline.IsClosedLoop ? count : count - 1;
        for (int i = 0; i < segments; i++)
        {
            if (!spline.TryGetSegmentPosition(i, 0.5f, out Vector3 mid))
                continue;

            float size = HandleUtility.GetHandleSize(mid);
            Handles.color = new Color(0.3f, 1f, 0.35f, 0.95f);
            if (Handles.Button(mid, Quaternion.identity, size * 0.11f, size * 0.17f, Handles.RectangleHandleCap))
            {
                int insertIndex = i + 1;
                Handles.color = oldColor;
                Handles.zTest = previousDepthTest;
                CreatePoint(spline, insertIndex, mid);
                selectedIndex = insertIndex;
                GUIUtility.ExitGUI();
                return;
            }
            Handles.Label(mid + Vector3.up * size * 0.17f, "+", EditorStyles.boldLabel);
        }

        Handles.color = oldColor;
        Handles.zTest = previousDepthTest;
    }

    private static void AddAtEnd(RailwaySpline spline)
    {
        int count = spline.ControlPointCount;
        Vector3 pos = spline.transform.position;
        Vector3 direction = spline.transform.forward;
        if (count > 0)
        {
            Transform last = spline.GetControlPoint(count - 1);
            pos = last.position;
            if (count > 1)
            {
                Vector3 delta = last.position - spline.GetControlPoint(count - 2).position;
                if (delta.sqrMagnitude > 0.0001f)
                    direction = delta.normalized;
            }
            pos += direction.normalized * 5f;
        }
        CreatePoint(spline, count, pos);
    }

    private static void InsertAfter(RailwaySpline spline, int index)
    {
        if (spline.TryGetSegmentPosition(index, 0.5f, out Vector3 point))
        {
            CreatePoint(spline, index + 1, point);
            return;
        }

        Transform last = spline.GetControlPoint(index);
        if (last != null)
            CreatePoint(spline, index + 1, last.position + spline.transform.forward * 5f);
    }

    private static void CreatePoint(RailwaySpline spline, int index, Vector3 position)
    {
        Undo.RecordObject(spline, "Create railway control point");
        var obj = new GameObject("Point_New");
        Undo.RegisterCreatedObjectUndo(obj, "Create railway control point");
        Undo.SetTransformParent(obj.transform, spline.transform, "Parent railway control point");
        obj.transform.position = position;

        Transform next = spline.GetControlPoint(index);
        if (next != null)
            obj.transform.SetSiblingIndex(next.GetSiblingIndex());

        spline.InsertControlPoint(index, obj.transform);
        Renumber(spline);
        Changed(spline);
    }

    private static void RemovePoint(RailwaySpline spline, int index)
    {
        Transform point = spline.GetControlPoint(index);
        if (point == null)
            return;

        Undo.RecordObject(spline, "Delete railway control point");
        spline.RemoveControlPoint(point);
        Undo.DestroyObjectImmediate(point.gameObject);
        Renumber(spline);
        Changed(spline);
    }

    private static void Renumber(RailwaySpline spline)
    {
        for (int i = 0; i < spline.ControlPointCount; i++)
        {
            Transform point = spline.GetControlPoint(i);
            if (point == null)
                continue;

            string name = $"Point_{i + 1:000}";
            if (point.gameObject.name != name)
            {
                Undo.RecordObject(point.gameObject, "Rename railway control point");
                point.gameObject.name = name;
            }
        }
    }

    private static void SnapToTerrain(RailwaySpline spline, int index)
    {
        Transform point = spline.GetControlPoint(index);
        if (point == null)
            return;

        Terrain[] terrains = Terrain.activeTerrains;
        foreach (Terrain terrain in terrains)
        {
            if (terrain == null || terrain.terrainData == null)
                continue;
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (point.position.x < origin.x || point.position.x > origin.x + size.x ||
                point.position.z < origin.z || point.position.z > origin.z + size.z)
                continue;

            Undo.RecordObject(point, "Snap railway point to terrain");
            Vector3 pos = point.position;
            pos.y = terrain.SampleHeight(pos) + origin.y;
            point.position = pos;
            EditorUtility.SetDirty(point);
            Changed(spline);
            return;
        }
        EditorUtility.DisplayDialog("Нет поверхности Terrain", "Под выбранной точкой не найден Terrain. Перемести точку вручную по высоте.", "OK");
    }

    private static void Changed(RailwaySpline spline)
    {
        spline.MarkPathDirty();
        EditorUtility.SetDirty(spline);
        if (spline.gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(spline.gameObject.scene);
        SceneView.RepaintAll();
    }

    [MenuItem("GameObject/Railway/Create Editable Railway", false, 21)]
    private static void CreateTrack()
    {
        GameObject root = new GameObject("Railway_MainLine");
        Undo.RegisterCreatedObjectUndo(root, "Create editable railway");
        if (Selection.activeTransform != null)
            root.transform.position = Selection.activeTransform.position;
        RailwaySpline spline = Undo.AddComponent<RailwaySpline>(root);
        Undo.AddComponent<RailwayTrackGenerator>(root);

        for (int i = 0; i < 3; i++)
        {
            GameObject point = new GameObject($"Point_{i + 1:000}");
            Undo.RegisterCreatedObjectUndo(point, "Create railway point");
            Undo.SetTransformParent(point.transform, root.transform, "Parent railway point");
            point.transform.position = root.transform.position + root.transform.forward * (i * 5f);
            spline.AddControlPoint(point.transform);
        }
        spline.RebuildCache();
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.Frame(new Bounds(root.transform.position + root.transform.forward * 5f, Vector3.one * 15f), false);
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(RailwaySwitchLever))]
public sealed class RailwaySwitchLeverEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        RailwaySwitchLever lever = (RailwaySwitchLever)target;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Инструменты рычага", EditorStyles.boldLabel);

        if (lever.HandlePivot == null)
        {
            EditorGUILayout.HelpBox(
                "Можно назначить свою модель рукоятки вручную или создать простую тестовую модель из примитивов.",
                MessageType.Info);

            if (GUILayout.Button("Создать простую модель рычага"))
                CreateSimpleVisuals(lever);
        }
        else
        {
            if (GUILayout.Button("Установить рукоятку в текущее положение стрелки"))
            {
                Undo.RecordObject(lever.HandlePivot, "Set railway lever pose");
                lever.SnapHandleToCurrentRoute();
                EditorUtility.SetDirty(lever.HandlePivot);
            }
        }
    }

    private static void CreateSimpleVisuals(RailwaySwitchLever lever)
    {
        if (lever == null || lever.HandlePivot != null)
            return;

        Transform root = lever.transform;
        GameObject baseObject = CreatePrimitiveChild(
            PrimitiveType.Cube, "LeverBase", root,
            new Vector3(0f, 0.08f, 0f),
            new Vector3(0.38f, 0.16f, 0.38f));

        GameObject pivotObject = new GameObject("HandlePivot");
        Undo.RegisterCreatedObjectUndo(pivotObject, "Create railway lever pivot");
        pivotObject.transform.SetParent(root, false);
        pivotObject.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        pivotObject.transform.localRotation = Quaternion.Euler(0f, 0f, -25f);

        CreatePrimitiveChild(
            PrimitiveType.Cylinder, "HandleRod", pivotObject.transform,
            new Vector3(0f, 0.36f, 0f),
            new Vector3(0.07f, 0.36f, 0.07f));

        CreatePrimitiveChild(
            PrimitiveType.Sphere, "HandleGrip", pivotObject.transform,
            new Vector3(0f, 0.73f, 0f),
            new Vector3(0.15f, 0.12f, 0.15f));

        Undo.RecordObject(lever, "Assign railway lever pivot");
        lever.SetHandlePivot(pivotObject.transform);
        EditorUtility.SetDirty(lever);

        Selection.activeGameObject = lever.gameObject;
        EditorGUIUtility.PingObject(baseObject);
    }

    private static GameObject CreatePrimitiveChild(
        PrimitiveType type,
        string objectName,
        Transform parent,
        Vector3 localPosition,
        Vector3 localScale)
    {
        GameObject child = GameObject.CreatePrimitive(type);
        Undo.RegisterCreatedObjectUndo(child, "Create railway lever visual");
        child.name = objectName;
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPosition;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = localScale;
        return child;
    }
}
#endif

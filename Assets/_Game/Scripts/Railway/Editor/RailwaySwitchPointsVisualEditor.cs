#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(RailwaySwitchPointsVisual))]
public sealed class RailwaySwitchPointsVisualEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        RailwaySwitchPointsVisual visual = (RailwaySwitchPointsVisual)target;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Подвижные остряки", EditorStyles.boldLabel);
        if (!visual.HasBlades)
        {
            EditorGUILayout.HelpBox(
                "Создайте два тестовых остряка. Они показывают положение стрелки, но не заменяют полноценную геометрию стрелочного перевода.",
                MessageType.Info);
            if (GUILayout.Button("Создать тестовые подвижные остряки"))
                CreateTestBlades(visual);
        }
        else if (GUILayout.Button("Выровнять и обновить положение остряков"))
        {
            Undo.RecordObject(visual.VisualRoot, "Align switch point root");
            visual.SnapToSelectedRoute();
            EditorUtility.SetDirty(visual);
            EditorSceneManager.MarkSceneDirty(visual.gameObject.scene);
        }
    }

    private static void CreateTestBlades(RailwaySwitchPointsVisual visual)
    {
        if (visual == null || visual.HasBlades)
            return;

        GameObject root = new GameObject("Railway_SwitchPoints");
        Undo.RegisterCreatedObjectUndo(root, "Create railway switch points");
        root.transform.SetParent(visual.transform, false);

        Transform left = CreatePivot("LeftBladePivot", root.transform);
        Transform right = CreatePivot("RightBladePivot", root.transform);
        CreateBlade("LeftBlade", left, visual.BladeMaterial);
        CreateBlade("RightBlade", right, visual.BladeMaterial);

        Undo.RecordObject(visual, "Assign railway switch points");
        visual.SetBladeReferences(root.transform, left, right);
        EditorUtility.SetDirty(visual);
        EditorSceneManager.MarkSceneDirty(visual.gameObject.scene);
        Selection.activeGameObject = visual.gameObject;
    }

    private static Transform CreatePivot(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create railway blade pivot");
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void CreateBlade(string name, Transform pivot, Material material)
    {
        GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Undo.RegisterCreatedObjectUndo(blade, "Create railway blade");
        blade.name = name;
        blade.transform.SetParent(pivot, false);
        blade.transform.localPosition = new Vector3(0f, -0.055f, 1.5f);
        blade.transform.localScale = new Vector3(0.055f, 0.10f, 3f);
        Collider collider = blade.GetComponent<Collider>();
        if (collider != null)
            Undo.DestroyObjectImmediate(collider);
        if (material != null)
            blade.GetComponent<MeshRenderer>().sharedMaterial = material;
    }
}
#endif

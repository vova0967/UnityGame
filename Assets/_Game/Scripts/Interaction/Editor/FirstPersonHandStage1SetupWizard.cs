#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class FirstPersonHandStage1SetupWizard
{
    [MenuItem("Tools/Project/Player/Setup First Person Hand Stage 1")]
    public static void SetupPlayerHand()
    {
        Camera camera = Camera.main;

        if (camera == null)
        {
            camera = Object.FindAnyObjectByType<Camera>();
        }

        if (camera == null)
        {
            Debug.LogError("[First Person Hand] Камера игрока не найдена.");
            return;
        }

        FirstPersonHandController controller =
            camera.GetComponent<FirstPersonHandController>();

        if (controller == null)
        {
            controller =
                Undo.AddComponent<FirstPersonHandController>(
                    camera.gameObject);
        }

        controller.EnsureRig();
        EditorUtility.SetDirty(controller);

        Selection.activeGameObject = camera.gameObject;

        Debug.Log(
            "[First Person Hand] Созданы FirstPersonHandsRoot, " +
            "HandItemSocket и HandTransferPoint.",
            camera);
    }

    [MenuItem("Tools/Project/Items/Add Hand Usable To Selected")]
    public static void AddHandUsableToSelected()
    {
        GameObject selected = Selection.activeGameObject;

        if (selected == null)
        {
            Debug.LogError(
                "[First Person Hand] Выберите корневой GameObject предмета.");
            return;
        }

        HandUsableItem item =
            selected.GetComponent<HandUsableItem>();

        if (item == null)
        {
            item =
                Undo.AddComponent<HandUsableItem>(
                    selected);
        }

        Transform grip =
            selected.transform.Find("HandGripPoint");

        if (grip == null)
        {
            GameObject gripObject =
                new GameObject("HandGripPoint");

            Undo.RegisterCreatedObjectUndo(
                gripObject,
                "Create HandGripPoint");

            grip = gripObject.transform;
            grip.SetParent(selected.transform, false);
        }

        item.SetGripPoint(grip);
        EditorUtility.SetDirty(item);

        Selection.activeGameObject = grip.gameObject;

        Debug.Log(
            "[First Person Hand] HandUsableItem добавлен. " +
            "Настройте HandGripPoint на модели предмета.",
            selected);
    }
}
#endif

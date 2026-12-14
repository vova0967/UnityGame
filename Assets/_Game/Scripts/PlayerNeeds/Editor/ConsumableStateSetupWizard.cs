#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class ConsumableStateSetupWizard
{
    [MenuItem(
        "Tools/Project/Items/Add Portion Consumable To Selected")]
    public static void AddToSelected()
    {
        GameObject selected =
            Selection.activeGameObject;

        if (selected == null)
        {
            Debug.LogError(
                "[Consumable] Выберите корневой GameObject физического предмета.");
            return;
        }

        Rigidbody body =
            selected.GetComponent<Rigidbody>();

        if (body == null)
        {
            Debug.LogWarning(
                "[Consumable] На выбранном объекте нет Rigidbody. " +
                "CameraRayManager не сможет поднимать обычный предмет без Rigidbody.",
                selected);
        }

        PlayerNeedAction needAction =
            selected.GetComponent<PlayerNeedAction>();

        if (needAction == null)
        {
            needAction =
                Undo.AddComponent<PlayerNeedAction>(
                    selected);
        }

        ConsumableState consumable =
            selected.GetComponent<ConsumableState>();

        if (consumable == null)
        {
            consumable =
                Undo.AddComponent<ConsumableState>(
                    selected);
        }

        EditorUtility.SetDirty(
            needAction);

        EditorUtility.SetDirty(
            consumable);

        Selection.activeGameObject =
            selected;

        Debug.Log(
            "[Consumable] Готово. " +
            "Настройте PlayerNeedAction (effects/cooldown) " +
            "и ConsumableState (portions/alcohol/visuals).",
            selected);
    }
}
#endif

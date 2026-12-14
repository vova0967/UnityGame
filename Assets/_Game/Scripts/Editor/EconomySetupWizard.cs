#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class EconomySetupWizard
{
    [MenuItem(
        "Tools/Project/Economy/Setup Player Money System")]
    public static void SetupPlayerMoney()
    {
        TestCharecterController player =
            Object.FindAnyObjectByType<
                TestCharecterController>();

        if (player == null)
        {
            Debug.LogError(
                "[Economy] TestCharecterController не найден в сцене.");
            return;
        }

        PlayerMoneySystem money =
            player.GetComponent<
                PlayerMoneySystem>();

        if (money == null)
        {
            money =
                Undo.AddComponent<
                    PlayerMoneySystem>(
                        player.gameObject);
        }

        EditorUtility.SetDirty(
            money);

        Selection.activeGameObject =
            player.gameObject;

        Debug.Log(
            "[Economy] PlayerMoneySystem готов. " +
            "Настрой Starting Balance и валюту в Inspector.",
            money);
    }
}
#endif

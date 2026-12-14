using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>
/// Данные одного типа товара.
/// Один asset может использоваться всеми экземплярами товара на полках.
/// </summary>
[CreateAssetMenu(
    fileName = "ShopItem_",
    menuName = "Game/Shop/Item Definition")]
public sealed class ShopItemDefinition : ScriptableObject
{
    [Header("ID")]
    [SerializeField]
    private string itemId;

    [Header("Название")]
    [SerializeField]
    private string localizationTable =
        "DialoguesTable";

    [SerializeField]
    private string localizationKey;

    [SerializeField]
    private string fallbackName =
        "Товар";

    [Header("Цена")]
    [SerializeField, Min(0)]
    private int price;

    [Header("Для будущего пополнения полок")]
    [SerializeField]
    private GameObject productPrefab;

    public string ItemId =>
        itemId;

    public int Price =>
        Mathf.Max(
            0,
            price);

    public GameObject ProductPrefab =>
        productPrefab;

    public string GetDisplayName()
    {
        if (!string.IsNullOrWhiteSpace(
                localizationKey))
        {
            try
            {
                string localized =
                    LocalizationSettings
                        .StringDatabase
                        .GetLocalizedString(
                            localizationTable,
                            localizationKey);

                if (!string.IsNullOrWhiteSpace(
                        localized))
                {
                    return localized;
                }
            }
            catch
            {
                // Fallback ниже.
            }
        }

        if (!string.IsNullOrWhiteSpace(
                fallbackName))
        {
            return fallbackName;
        }

        return name;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        price =
            Mathf.Max(
                0,
                price);

        if (string.IsNullOrWhiteSpace(
                itemId))
        {
            itemId =
                name;
        }
    }
#endif
}

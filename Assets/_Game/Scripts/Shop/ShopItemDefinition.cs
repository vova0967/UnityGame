using UnityEngine;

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

    private readonly ItemNameLookup displayName = new ItemNameLookup();

    public string GetDisplayName()
    {
        string fallback = string.IsNullOrWhiteSpace(fallbackName) ? name : fallbackName;
        return displayName.Resolve(localizationTable, localizationKey, fallback);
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

using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Маркер физического магазинного товара.
///
/// До оплаты предмет остаётся обычным физическим объектом:
/// его можно взять, положить и перенести к кассе.
/// Использование Consumable/PlayerNeedAction блокируется до оплаты.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShopProduct : MonoBehaviour
{
    [Header("Товар")]
    [SerializeField]
    private ShopItemDefinition definition;

    [Header("Начальное состояние")]
    [Tooltip(
        "ON — предмет уже принадлежит игроку. " +
        "Для товара на магазинной полке оставьте OFF."
    )]
    [SerializeField]
    private bool startsPaid;

    [Header("Runtime")]
    [SerializeField]
    private bool isPaid;

    [Header("События")]
    [SerializeField]
    private UnityEvent onPaid;

    public ShopItemDefinition Definition =>
        definition;

    public bool IsPaid =>
        isPaid;

    public bool IsUnpaid =>
        !isPaid;

    public int Price =>
        definition != null
            ? definition.Price
            : 0;

    public string DisplayName
    {
        get
        {
            if (definition != null)
            {
                return definition
                    .GetDisplayName();
            }

            ItemInfo info =
                GetComponent<ItemInfo>();

            if (info != null &&
                !string.IsNullOrWhiteSpace(
                    info.itemName))
            {
                return info.itemName;
            }

            return name;
        }
    }

    public event Action<ShopProduct, bool>
        PaidStateChanged;

    private void Awake()
    {
        isPaid =
            startsPaid;
    }

    public void Configure(
        ShopItemDefinition itemDefinition,
        bool paid)
    {
        definition =
            itemDefinition;

        SetPaid(
            paid);
    }

    public void MarkPaid()
    {
        SetPaid(true);
    }

    public void SetPaid(
        bool paid)
    {
        if (isPaid == paid)
        {
            return;
        }

        isPaid =
            paid;

        PaidStateChanged?.Invoke(
            this,
            isPaid);

        if (isPaid)
        {
            onPaid?.Invoke();
        }
    }

    [ContextMenu("Shop/Mark Paid")]
    private void DebugMarkPaid()
    {
        MarkPaid();
    }

    [ContextMenu("Shop/Mark Unpaid")]
    private void DebugMarkUnpaid()
    {
        SetPaid(false);
    }
}

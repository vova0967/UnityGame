using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Физическая касса.
/// Товары регистрируются ShopCheckoutTrigger.
/// E по кассе оплачивает все неоплаченные товары в зоне одной транзакцией.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShopCheckout : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField]
    private PlayerMoneySystem moneySystem;

    [SerializeField]
    private ShopCheckoutTrigger checkoutTrigger;

    [SerializeField]
    private ShopOperatingHoursController operatingHours;

    [SerializeField]
    private ShopCashierStation cashierStation;

    [Tooltip(
        "Необязательный экран кассы в мире или UI."
    )]
    [SerializeField]
    private TMP_Text checkoutDisplay;

    [Header("Текст")]
    [SerializeField]
    private string emptyText =
        "Касса\nНет товаров";

    [SerializeField]
    private string insufficientMoneyText =
        "Недостаточно денег";

    [SerializeField]
    private string successText =
        "Покупка оплачена";

    [SerializeField]
    private string closedText =
        "Магазин закрыт";

    [SerializeField]
    private string cashierUnavailableText =
        "Кассир отсутствует";

    [Header("События")]
    [SerializeField]
    private UnityEvent onPurchaseSucceeded;

    [SerializeField]
    private UnityEvent onPurchaseFailed;

    private readonly HashSet<ShopProduct>
        products =
            new HashSet<ShopProduct>();

    private string statusMessage =
        string.Empty;

    public event Action CheckoutChanged;
    public event Action<int, int> PurchaseSucceeded;
    public event Action<int, int> PurchaseFailed;

    public int UnpaidProductCount
    {
        get
        {
            BuildUnpaidSnapshot(
                unpaidBuffer);

            return unpaidBuffer.Count;
        }
    }

    public int TotalPrice
    {
        get
        {
            BuildUnpaidSnapshot(
                unpaidBuffer);

            return CalculateTotal(
                unpaidBuffer);
        }
    }

    public string InteractionText
    {
        get
        {
            if (!IsCheckoutAvailable(
                    out string unavailableText))
            {
                return unavailableText;
            }

            BuildUnpaidSnapshot(
                unpaidBuffer);

            if (unpaidBuffer.Count == 0)
            {
                return "Касса";
            }

            int total =
                CalculateTotal(
                    unpaidBuffer);

            return
                $"Оплатить: {FormatMoney(total)}";
        }
    }

    private readonly List<ShopProduct>
        unpaidBuffer =
            new List<ShopProduct>();

    /*
     * Отдельный снимок конкретной покупки.
     *
     * Нельзя использовать unpaidBuffer для самой транзакции:
     * PaidStateChanged обновляет UI, а UI заново строит unpaidBuffer.
     * В результате старый код менял список прямо во время цикла оплаты
     * и покупал товары по одному/через один.
     */
    private readonly List<ShopProduct>
        checkoutTransactionBuffer =
            new List<ShopProduct>();

    private bool checkoutTransactionInProgress;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        SubscribeMoney();
        SubscribeOperatingHours();
        SubscribeCashierStation();

        foreach (
            ShopProduct product
            in products)
        {
            SubscribeProduct(
                product);
        }

        RefreshDisplay();
    }

    private void OnDisable()
    {
        UnsubscribeMoney();
        UnsubscribeOperatingHours();
        UnsubscribeCashierStation();

        foreach (
            ShopProduct product
            in products)
        {
            UnsubscribeProduct(
                product);
        }
    }

    public void RegisterProduct(
        ShopProduct product)
    {
        if (product == null)
        {
            return;
        }

        if (!products.Add(
                product))
        {
            return;
        }

        SubscribeProduct(
            product);

        statusMessage =
            string.Empty;

        RaiseChanged();
    }

    public void UnregisterProduct(
        ShopProduct product)
    {
        if (product == null)
        {
            return;
        }

        if (!products.Remove(
                product))
        {
            return;
        }

        UnsubscribeProduct(
            product);

        statusMessage =
            string.Empty;

        RaiseChanged();
    }

    /// <summary>
    /// Оплатить всё, что сейчас физически лежит в CheckoutTrigger.
    /// </summary>
    public bool TryCheckout()
    {
        ResolveReferences();

        if (!IsCheckoutAvailable(
                out string unavailableText))
        {
            statusMessage =
                unavailableText;

            RaiseChanged();
            return false;
        }

        CleanupDestroyedProducts();

        BuildUnpaidSnapshot(
            checkoutTransactionBuffer);

        if (checkoutTransactionBuffer.Count == 0)
        {
            statusMessage =
                "Нет товаров для оплаты";

            RaiseChanged();
            return false;
        }

        if (moneySystem == null)
        {
            statusMessage =
                "Система денег не найдена";

            Debug.LogError(
                "ShopCheckout: PlayerMoneySystem не найден.",
                this);

            RaiseChanged();
            return false;
        }

        int total =
            CalculateTotal(
                checkoutTransactionBuffer);

        if (!moneySystem.TrySpend(
                total))
        {
            statusMessage =
                insufficientMoneyText;

            onPurchaseFailed?.Invoke();

            PurchaseFailed?.Invoke(
                total,
                moneySystem.Balance);

            RaiseChanged();
            return false;
        }

        /*
         * Деньги уже списаны ОДИН раз за полную сумму снимка.
         *
         * Теперь помечаем Paid только объекты из неизменяемого
         * checkoutTransactionBuffer. События PaidStateChanged во время
         * этого цикла НЕ должны перестраивать UI и менять снимок.
         */
        checkoutTransactionInProgress =
            true;

        try
        {
            for (int i = 0;
                 i < checkoutTransactionBuffer.Count;
                 i++)
            {
                ShopProduct product =
                    checkoutTransactionBuffer[i];

                if (product != null &&
                    product.IsUnpaid)
                {
                    product.MarkPaid();
                }
            }
        }
        finally
        {
            checkoutTransactionInProgress =
                false;
        }

        statusMessage =
            successText;

        onPurchaseSucceeded?.Invoke();

        PurchaseSucceeded?.Invoke(
            total,
            moneySystem.Balance);

        RaiseChanged();
        return true;
    }

    public string BuildDisplayText()
    {
        if (!IsCheckoutAvailable(
                out string unavailableText))
        {
            return
                unavailableText +
                "\n" +
                BuildBalanceLine();
        }

        BuildUnpaidSnapshot(
            unpaidBuffer);

        if (unpaidBuffer.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(
                    statusMessage))
            {
                return
                    statusMessage +
                    "\n" +
                    BuildBalanceLine();
            }

            return
                emptyText +
                "\n" +
                BuildBalanceLine();
        }

        StringBuilder builder =
            new StringBuilder();

        builder.AppendLine(
            $"Товаров: {unpaidBuffer.Count}");

        int total =
            CalculateTotal(
                unpaidBuffer);

        builder.AppendLine(
            $"Итого: {FormatMoney(total)}");

        builder.Append(
            BuildBalanceLine());

        if (!string.IsNullOrWhiteSpace(
                statusMessage))
        {
            builder.AppendLine();
            builder.Append(
                statusMessage);
        }

        return builder.ToString();
    }

    private void ResolveReferences()
    {
        if (moneySystem == null)
        {
            moneySystem =
                PlayerMoneySystem.Instance;
        }

        if (checkoutTrigger == null)
        {
            checkoutTrigger =
                GetComponentInChildren<
                    ShopCheckoutTrigger>(
                        true);
        }

        if (operatingHours == null)
        {
            operatingHours =
                GetComponentInParent<
                    ShopOperatingHoursController>();
        }

        if (cashierStation == null)
        {
            cashierStation =
                GetComponentInParent<
                    ShopCashierStation>();
        }
    }

    private bool IsCheckoutAvailable(
        out string unavailableText)
    {
        unavailableText =
            string.Empty;

        if (operatingHours != null &&
            !operatingHours.IsOpen)
        {
            unavailableText =
                closedText;

            return false;
        }

        if (cashierStation != null &&
            !cashierStation.IsCashierReady)
        {
            unavailableText =
                cashierUnavailableText;

            return false;
        }

        return true;
    }

    private void SubscribeCashierStation()
    {
        ResolveReferences();

        if (cashierStation == null)
        {
            return;
        }

        cashierStation.CashierReadyChanged -=
            HandleCashierReadyChanged;

        cashierStation.CashierReadyChanged +=
            HandleCashierReadyChanged;
    }

    private void UnsubscribeCashierStation()
    {
        if (cashierStation != null)
        {
            cashierStation.CashierReadyChanged -=
                HandleCashierReadyChanged;
        }
    }

    private void HandleCashierReadyChanged(
        bool ready)
    {
        statusMessage =
            string.Empty;

        RaiseChanged();
    }

    private void SubscribeOperatingHours()
    {
        ResolveReferences();

        if (operatingHours == null)
        {
            return;
        }

        operatingHours.OpenStateChanged -=
            HandleOpenStateChanged;

        operatingHours.OpenStateChanged +=
            HandleOpenStateChanged;
    }

    private void UnsubscribeOperatingHours()
    {
        if (operatingHours != null)
        {
            operatingHours.OpenStateChanged -=
                HandleOpenStateChanged;
        }
    }

    private void HandleOpenStateChanged(
        bool open)
    {
        statusMessage =
            string.Empty;

        RaiseChanged();
    }

    private void SubscribeMoney()
    {
        ResolveReferences();

        if (moneySystem != null)
        {
            moneySystem.BalanceChanged -=
                HandleBalanceChanged;

            moneySystem.BalanceChanged +=
                HandleBalanceChanged;
        }
    }

    private void UnsubscribeMoney()
    {
        if (moneySystem != null)
        {
            moneySystem.BalanceChanged -=
                HandleBalanceChanged;
        }
    }

    private void HandleBalanceChanged(
        int oldBalance,
        int newBalance)
    {
        RefreshDisplay();
        CheckoutChanged?.Invoke();
    }

    private void SubscribeProduct(
        ShopProduct product)
    {
        if (product == null)
        {
            return;
        }

        product.PaidStateChanged -=
            HandlePaidStateChanged;

        product.PaidStateChanged +=
            HandlePaidStateChanged;
    }

    private void UnsubscribeProduct(
        ShopProduct product)
    {
        if (product == null)
        {
            return;
        }

        product.PaidStateChanged -=
            HandlePaidStateChanged;
    }

    private void HandlePaidStateChanged(
        ShopProduct product,
        bool isPaid)
    {
        /*
         * Во время массовой оплаты не обновляем UI после каждого товара.
         * Иначе UI может вмешаться в текущую транзакцию.
         *
         * После завершения TryCheckout() выполняется один общий RaiseChanged().
         */
        if (checkoutTransactionInProgress)
        {
            return;
        }

        RaiseChanged();
    }

    private void RaiseChanged()
    {
        RefreshDisplay();
        CheckoutChanged?.Invoke();
    }

    private void RefreshDisplay()
    {
        if (checkoutDisplay != null)
        {
            checkoutDisplay.text =
                BuildDisplayText();
        }
    }

    private void CleanupDestroyedProducts()
    {
        if (products.Count == 0)
        {
            return;
        }

        cleanupBuffer.Clear();

        foreach (
            ShopProduct product
            in products)
        {
            if (product == null)
            {
                cleanupBuffer.Add(
                    product);
            }
        }

        for (int i = 0;
             i < cleanupBuffer.Count;
             i++)
        {
            products.Remove(
                cleanupBuffer[i]);
        }
    }

    private readonly List<ShopProduct>
        cleanupBuffer =
            new List<ShopProduct>();

    private void BuildUnpaidSnapshot(
        List<ShopProduct> buffer)
    {
        buffer.Clear();

        foreach (
            ShopProduct product
            in products)
        {
            if (product == null ||
                product.IsPaid)
            {
                continue;
            }

            buffer.Add(
                product);
        }
    }

    private static int CalculateTotal(
        List<ShopProduct> list)
    {
        long total = 0L;

        for (int i = 0;
             i < list.Count;
             i++)
        {
            ShopProduct product =
                list[i];

            if (product == null)
            {
                continue;
            }

            total +=
                Mathf.Max(
                    0,
                    product.Price);

            if (total >= int.MaxValue)
            {
                return int.MaxValue;
            }
        }

        return (int)total;
    }

    private string FormatMoney(
        int amount)
    {
        return
            moneySystem != null
                ? moneySystem.FormatMoney(
                    amount)
                : Mathf.Max(
                    0,
                    amount).ToString();
    }

    private string BuildBalanceLine()
    {
        return
            moneySystem != null
                ? "Баланс: " +
                  moneySystem.FormatMoney(
                      moneySystem.Balance)
                : "Баланс: —";
    }
}

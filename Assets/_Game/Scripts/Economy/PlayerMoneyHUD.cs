using TMPro;
using UnityEngine;

/// <summary>
/// HUD текущего баланса.
/// Обновляется только по событию BalanceChanged.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerMoneyHUD : MonoBehaviour
{
    [SerializeField]
    private PlayerMoneySystem moneySystem;

    [SerializeField]
    private TMP_Text balanceText;

    [Tooltip(
        "Необязательный текст перед балансом, например 'Деньги: '."
    )]
    [SerializeField]
    private string prefixText =
        string.Empty;

    private bool subscribed;

    private void OnEnable()
    {
        TryBind();
        Refresh();
    }

    private void Start()
    {
        TryBind();
        Refresh();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    public void Configure(
        PlayerMoneySystem system,
        TMP_Text text)
    {
        Unsubscribe();

        moneySystem =
            system;

        balanceText =
            text;

        TryBind();
        Refresh();
    }

    private void TryBind()
    {
        if (moneySystem == null)
        {
            moneySystem =
                PlayerMoneySystem.Instance;
        }

        if (moneySystem == null ||
            subscribed)
        {
            return;
        }

        moneySystem.BalanceChanged +=
            HandleBalanceChanged;

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (moneySystem != null &&
            subscribed)
        {
            moneySystem.BalanceChanged -=
                HandleBalanceChanged;
        }

        subscribed = false;
    }

    private void HandleBalanceChanged(
        int oldBalance,
        int newBalance)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (balanceText == null)
        {
            return;
        }

        if (moneySystem == null)
        {
            TryBind();
        }

        balanceText.text =
            moneySystem != null
                ? prefixText +
                  moneySystem.FormatMoney(
                      moneySystem.Balance)
                : prefixText + "0";
    }
}

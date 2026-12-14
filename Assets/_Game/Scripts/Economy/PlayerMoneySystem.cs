using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Единственный владелец денег игрока.
///
/// Деньги хранятся как int, чтобы не было ошибок float.
/// По умолчанию баланс сохраняется в PlayerPrefs.
/// Позже этот класс можно без изменения API подключить к общей save-системе.
/// </summary>
[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class PlayerMoneySystem : MonoBehaviour
{
    public static PlayerMoneySystem Instance { get; private set; }

    [Header("Баланс")]
    [SerializeField, Min(0)]
    private int startingBalance = 1000;

    [Header("Сохранение")]
    [SerializeField]
    private bool loadFromPlayerPrefs = true;

    [SerializeField]
    private bool saveOnChange = true;

    [SerializeField]
    private string playerPrefsKey =
        "game.player.money.v1";

    [Header("Отображение валюты")]
    [Tooltip(
        "Например '$' или другое обозначение. " +
        "Можно оставить пустым."
    )]
    [SerializeField]
    private string currencyPrefix =
        string.Empty;

    [Tooltip(
        "Например ' руб.' или другое обозначение. " +
        "Можно оставить пустым."
    )]
    [SerializeField]
    private string currencySuffix =
        string.Empty;

    [Header("Runtime")]
    [SerializeField, Min(0)]
    private int balance;

    public int Balance =>
        Mathf.Max(
            0,
            balance);

    public int StartingBalance =>
        Mathf.Max(
            0,
            startingBalance);

    public event Action<int, int> BalanceChanged;

    private void Awake()
    {
        RegisterInstance();
        Load();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool CanAfford(
        int amount)
    {
        amount =
            Mathf.Max(
                0,
                amount);

        return Balance >= amount;
    }

    /// <summary>
    /// Атомарное списание.
    /// Если денег недостаточно, баланс вообще не изменяется.
    /// </summary>
    public bool TrySpend(
        int amount)
    {
        amount =
            Mathf.Max(
                0,
                amount);

        if (!CanAfford(amount))
        {
            return false;
        }

        SetBalanceInternal(
            Balance - amount);

        return true;
    }

    public void AddMoney(
        int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        long result =
            (long)Balance +
            amount;

        SetBalanceInternal(
            result > int.MaxValue
                ? int.MaxValue
                : (int)result);
    }

    public void SetBalance(
        int amount)
    {
        SetBalanceInternal(
            Mathf.Max(
                0,
                amount));
    }

    public string FormatMoney(
        int amount)
    {
        amount =
            Mathf.Max(
                0,
                amount);

        string number =
            amount
                .ToString(
                    "N0",
                    CultureInfo.InvariantCulture)
                .Replace(
                    ",",
                    " ");

        return
            $"{currencyPrefix}{number}{currencySuffix}";
    }

    [ContextMenu("Money/Save Now")]
    public void SaveNow()
    {
        if (string.IsNullOrWhiteSpace(
                playerPrefsKey))
        {
            return;
        }

        PlayerPrefs.SetInt(
            playerPrefsKey,
            Balance);

        PlayerPrefs.Save();
    }

    [ContextMenu("Money/Reset To Starting Balance")]
    public void ResetToStartingBalance()
    {
        SetBalanceInternal(
            StartingBalance);
    }

    [ContextMenu("Money/Add 100")]
    private void DebugAdd100()
    {
        AddMoney(100);
    }

    [ContextMenu("Money/Add 1000")]
    private void DebugAdd1000()
    {
        AddMoney(1000);
    }

    private void RegisterInstance()
    {
        if (Instance == null ||
            Instance == this)
        {
            Instance = this;
            return;
        }

        Debug.LogError(
            "PlayerMoneySystem: в сцене найден второй экземпляр. " +
            "Оставьте только один PlayerMoneySystem.",
            this);

        enabled = false;
    }

    private void Load()
    {
        int loadedBalance =
            StartingBalance;

        if (loadFromPlayerPrefs &&
            !string.IsNullOrWhiteSpace(
                playerPrefsKey) &&
            PlayerPrefs.HasKey(
                playerPrefsKey))
        {
            loadedBalance =
                PlayerPrefs.GetInt(
                    playerPrefsKey,
                    StartingBalance);
        }

        balance =
            Mathf.Max(
                0,
                loadedBalance);
    }

    private void SetBalanceInternal(
        int newBalance)
    {
        newBalance =
            Mathf.Max(
                0,
                newBalance);

        int oldBalance =
            Balance;

        if (oldBalance == newBalance)
        {
            return;
        }

        balance =
            newBalance;

        if (saveOnChange)
        {
            SaveNow();
        }

        BalanceChanged?.Invoke(
            oldBalance,
            Balance);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        startingBalance =
            Mathf.Max(
                0,
                startingBalance);

        balance =
            Mathf.Max(
                0,
                balance);

        if (string.IsNullOrWhiteSpace(
                playerPrefsKey))
        {
            playerPrefsKey =
                "game.player.money.v1";
        }
    }
#endif
}

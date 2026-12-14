using System;
using UnityEngine;

/// <summary>
/// Связь универсального NPC с рабочим местом кассира.
///
/// Компонент НЕ управляет расписанием NPC.
/// Он только определяет:
/// 1) находится ли назначенный NPC физически на кассе;
/// 2) готова ли касса обслуживать покупателя.
///
/// NPC может прийти раньше открытия или остаться после закрытия.
/// В таком случае IsCashierAtStation = true,
/// но IsCashierReady = false.
/// </summary>
[DisallowMultipleComponent]
public sealed class ShopCashierStation :
    MonoBehaviour
{
    [Header("NPC")]
    [SerializeField]
    private NPCBrainController cashier;

    [SerializeField]
    private NPCActivityPoint cashierPoint;

    [Header("Магазин")]
    [SerializeField]
    private ShopOperatingHoursController
        operatingHours;

    [Tooltip(
        "Если включено, кассир считается готовым только " +
        "во время официальных часов работы магазина."
    )]
    [SerializeField]
    private bool requireShopOpen =
        true;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool cashierAtStation;

    [SerializeField]
    private bool shopOpen;

    [SerializeField]
    private bool cashierReady;

    public NPCBrainController Cashier =>
        cashier;

    public NPCActivityPoint CashierPoint =>
        cashierPoint;

    public bool IsCashierAtStation
    {
        get
        {
            RefreshState(
                false);

            return cashierAtStation;
        }
    }

    public bool IsShopOpen
    {
        get
        {
            RefreshState(
                false);

            return shopOpen;
        }
    }

    public bool IsCashierReady
    {
        get
        {
            RefreshState(
                false);

            return cashierReady;
        }
    }

    public event Action<bool>
        CashierPresenceChanged;

    public event Action<bool>
        CashierReadyChanged;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        Subscribe();

        RefreshState(
            true);
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void Update()
    {
        /*
         * Прибытие происходит между событиями времени,
         * поэтому физическое присутствие проверяем локально.
         */
        RefreshState(
            false);
    }

    private void ResolveReferences()
    {
        if (operatingHours == null)
        {
            operatingHours =
                GetComponentInParent<
                    ShopOperatingHoursController>();
        }
    }

    private void Subscribe()
    {
        Unsubscribe();

        if (cashier != null)
        {
            cashier.StateChanged +=
                HandleBrainStateChanged;

            cashier.ActivityChanged +=
                HandleActivityChanged;
        }

        if (operatingHours != null)
        {
            operatingHours.OpenStateChanged +=
                HandleShopOpenChanged;
        }
    }

    private void Unsubscribe()
    {
        if (cashier != null)
        {
            cashier.StateChanged -=
                HandleBrainStateChanged;

            cashier.ActivityChanged -=
                HandleActivityChanged;
        }

        if (operatingHours != null)
        {
            operatingHours.OpenStateChanged -=
                HandleShopOpenChanged;
        }
    }

    private void HandleBrainStateChanged(
        NPCBrainController brain,
        NPCBrainState state)
    {
        RefreshState(
            false);
    }

    private void HandleActivityChanged(
        NPCBrainController brain,
        NPCActivityKind previous,
        NPCActivityKind current)
    {
        RefreshState(
            false);
    }

    private void HandleShopOpenChanged(
        bool open)
    {
        RefreshState(
            false);
    }

    private void RefreshState(
        bool force)
    {
        bool nextAtStation =
            cashier != null &&
            cashierPoint != null &&
            cashier.State ==
                NPCBrainState.AtActivity &&
            cashier.CurrentTargetPoint ==
                cashierPoint &&
            cashier.CurrentActivity ==
                NPCActivityKind.ShopWork;

        bool nextShopOpen =
            operatingHours == null ||
            operatingHours.IsOpen;

        bool nextReady =
            nextAtStation &&
            (
                !requireShopOpen ||
                nextShopOpen
            );

        bool presenceChanged =
            nextAtStation !=
            cashierAtStation;

        bool readyChanged =
            nextReady !=
            cashierReady;

        cashierAtStation =
            nextAtStation;

        shopOpen =
            nextShopOpen;

        cashierReady =
            nextReady;

        if (force ||
            presenceChanged)
        {
            CashierPresenceChanged?.Invoke(
                cashierAtStation);
        }

        if (force ||
            readyChanged)
        {
            CashierReadyChanged?.Invoke(
                cashierReady);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Недельный график работы физического магазина.
///
/// Использует существующий GameTimeSystem.
/// Day 1 считается понедельником.
///
/// Поддерживает:
/// - рабочие/выходные дни;
/// - обычный график, например 08:00 -> 20:00;
/// - ночной график, например 20:00 -> 04:00;
/// - события открытия/закрытия;
/// - включение/выключение объектов (кассир, свет, табличка и т.п.).
/// </summary>
[DefaultExecutionOrder(-40)]
[DisallowMultipleComponent]
public sealed class ShopOperatingHoursController : MonoBehaviour
{
    [Header("Время")]
    [SerializeField]
    private GameTimeSystem timeSystem;

    [Header("Рабочие дни")]
    [SerializeField]
    private bool monday = true;

    [SerializeField]
    private bool tuesday = true;

    [SerializeField]
    private bool wednesday = true;

    [SerializeField]
    private bool thursday = true;

    [SerializeField]
    private bool friday = true;

    [SerializeField]
    private bool saturday = true;

    [SerializeField]
    private bool sunday = true;

    [Header("Часы работы")]
    [SerializeField, Range(0, 23)]
    private int openingHour = 8;

    [SerializeField, Range(0, 59)]
    private int openingMinute = 0;

    [SerializeField, Range(0, 23)]
    private int closingHour = 20;

    [SerializeField, Range(0, 59)]
    private int closingMinute = 0;

    [Tooltip(
        "Если время открытия и закрытия одинаковое, " +
        "рабочий день считается круглосуточным."
    )]
    [SerializeField]
    private bool sameTimeMeans24Hours = true;

    [Header("Опциональные объекты")]
    [Tooltip(
        "Например кассир, свет кассы, зелёная табличка OPEN."
    )]
    [SerializeField]
    private GameObject[] activeWhenOpen =
        Array.Empty<GameObject>();

    [Tooltip(
        "Например табличка CLOSED."
    )]
    [SerializeField]
    private GameObject[] activeWhenClosed =
        Array.Empty<GameObject>();

    [Header("События")]
    [SerializeField]
    private UnityEvent onOpened;

    [SerializeField]
    private UnityEvent onClosed;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool isOpen;

    [SerializeField]
    private ShopWeekday currentWeekday;

    private bool subscribed;
    private bool initializedState;

    public bool IsOpen =>
        isOpen;

    public ShopWeekday CurrentWeekday =>
        currentWeekday;

    public string OpeningTimeText =>
        $"{openingHour:00}:{openingMinute:00}";

    public string ClosingTimeText =>
        $"{closingHour:00}:{closingMinute:00}";

    public string StatusText =>
        isOpen
            ? $"Магазин открыт до {ClosingTimeText}"
            : "Магазин закрыт";

    public event Action<bool>
        OpenStateChanged;

    private void Awake()
    {
        ResolveTimeSystem();
        RefreshState(
            true);
    }

    private void OnEnable()
    {
        ResolveTimeSystem();
        Subscribe();
        RefreshState(
            true);
    }

    private void Update()
    {
        if (!subscribed)
        {
            ResolveTimeSystem();
            Subscribe();

            if (subscribed)
            {
                RefreshState(
                    true);
            }
        }
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    [ContextMenu("Shop/Refresh Open State")]
    public void RefreshNow()
    {
        RefreshState(
            true);
    }

    public bool IsWorkingDay(
        ShopWeekday weekday)
    {
        switch (weekday)
        {
            case ShopWeekday.Monday:
                return monday;

            case ShopWeekday.Tuesday:
                return tuesday;

            case ShopWeekday.Wednesday:
                return wednesday;

            case ShopWeekday.Thursday:
                return thursday;

            case ShopWeekday.Friday:
                return friday;

            case ShopWeekday.Saturday:
                return saturday;

            case ShopWeekday.Sunday:
                return sunday;

            default:
                return false;
        }
    }

    public bool IsOpenAt(
        int day,
        int hour,
        int minute)
    {
        day =
            Mathf.Max(
                1,
                day);

        ShopWeekday weekday =
            ShopShelfStock.GetWeekday(
                day);

        int now =
            Mathf.Clamp(
                hour,
                0,
                23) *
            60 +
            Mathf.Clamp(
                minute,
                0,
                59);

        int opening =
            openingHour *
            60 +
            openingMinute;

        int closing =
            closingHour *
            60 +
            closingMinute;

        if (opening == closing)
        {
            return
                sameTimeMeans24Hours &&
                IsWorkingDay(
                    weekday);
        }

        if (opening < closing)
        {
            return
                IsWorkingDay(
                    weekday) &&
                now >= opening &&
                now < closing;
        }

        /*
         * Ночной график, например 20:00 -> 04:00.
         *
         * После полуночи смена относится к предыдущему рабочему дню.
         */
        if (now >= opening)
        {
            return
                IsWorkingDay(
                    weekday);
        }

        if (now < closing)
        {
            ShopWeekday previousDay =
                GetPreviousWeekday(
                    weekday);

            return
                IsWorkingDay(
                    previousDay);
        }

        return false;
    }

    private void HandleTimeChanged(
        int day,
        int hour,
        int minute)
    {
        RefreshState(
            false);
    }

    private void HandleDayChanged(
        int day)
    {
        RefreshState(
            false);
    }

    private void RefreshState(
        bool forceVisualRefresh)
    {
        ResolveTimeSystem();

        if (timeSystem == null)
        {
            return;
        }

        currentWeekday =
            ShopShelfStock.GetWeekday(
                timeSystem.CurrentDay);

        bool nextState =
            IsOpenAt(
                timeSystem.CurrentDay,
                timeSystem.CurrentHour,
                timeSystem.CurrentMinute);

        bool changed =
            !initializedState ||
            nextState != isOpen;

        isOpen =
            nextState;

        initializedState = true;

        if (changed ||
            forceVisualRefresh)
        {
            ApplyVisualState();
        }

        if (!changed)
        {
            return;
        }

        if (isOpen)
        {
            onOpened?.Invoke();
        }
        else
        {
            onClosed?.Invoke();
        }

        OpenStateChanged?.Invoke(
            isOpen);
    }

    private void ApplyVisualState()
    {
        SetObjectsActive(
            activeWhenOpen,
            isOpen);

        SetObjectsActive(
            activeWhenClosed,
            !isOpen);
    }

    private static void SetObjectsActive(
        GameObject[] objects,
        bool active)
    {
        if (objects == null)
        {
            return;
        }

        for (int i = 0;
             i < objects.Length;
             i++)
        {
            GameObject target =
                objects[i];

            if (target != null &&
                target.activeSelf != active)
            {
                target.SetActive(
                    active);
            }
        }
    }

    private void ResolveTimeSystem()
    {
        if (timeSystem == null)
        {
            timeSystem =
                GameTimeSystem.Instance;
        }
    }

    private void Subscribe()
    {
        if (subscribed ||
            timeSystem == null)
        {
            return;
        }

        timeSystem.TimeChanged +=
            HandleTimeChanged;

        timeSystem.DayChanged +=
            HandleDayChanged;

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (timeSystem != null &&
            subscribed)
        {
            timeSystem.TimeChanged -=
                HandleTimeChanged;

            timeSystem.DayChanged -=
                HandleDayChanged;
        }

        subscribed = false;
    }

    private static ShopWeekday
        GetPreviousWeekday(
            ShopWeekday weekday)
    {
        int value =
            (int)weekday - 1;

        if (value < 1)
        {
            value = 7;
        }

        return
            (ShopWeekday)value;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        openingHour =
            Mathf.Clamp(
                openingHour,
                0,
                23);

        openingMinute =
            Mathf.Clamp(
                openingMinute,
                0,
                59);

        closingHour =
            Mathf.Clamp(
                closingHour,
                0,
                23);

        closingMinute =
            Mathf.Clamp(
                closingMinute,
                0,
                59);
    }
#endif
}

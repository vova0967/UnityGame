using System;
using Game.Player.Survival;
using UnityEngine;
using UnityEngine.Events;

public enum ConsumableKind
{
    Food = 0,
    Drink = 1
}

/// <summary>
/// Состояние порционного физического предмета.
///
/// CameraRayManager отвечает за E.
/// PlayerNeedAction отвечает за влияние на потребности.
/// ConsumableState отвечает только за:
/// - количество порций;
/// - алкогольную дозу;
/// - визуал полной/пустой упаковки;
/// - события употребления.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerNeedAction))]
public sealed class ConsumableState : MonoBehaviour
{
    [Header("Тип")]
    [SerializeField]
    private ConsumableKind kind = ConsumableKind.Food;

    [Header("PlayerNeedAction")]
    [SerializeField]
    private PlayerNeedAction needAction;

    [Header("Порции")]
    [SerializeField, Min(1)]
    private int maxPortions = 1;

    [SerializeField, HideInInspector]
    private int currentPortions = -1;

    [Tooltip("Показывать [текущие/максимальные] порции рядом с названием предмета.")]
    [SerializeField]
    private bool showPortionsInHover = true;

    [Header("Алкоголь")]
    [Tooltip(
        "Сколько AlcoholLevel добавляет ОДНА порция. " +
        "0 = обычная еда/напиток без алкоголя."
    )]
    [SerializeField, Min(0f)]
    private float alcoholDosePerPortion;

    [Header("Визуал упаковки")]
    [Tooltip(
        "Опционально. Активен, пока в предмете есть хотя бы одна порция."
    )]
    [SerializeField]
    private GameObject fullVisualRoot;

    [Tooltip(
        "Опционально. Активируется после последней порции. " +
        "Сам физический предмет остаётся в руке и его можно положить/бросить."
    )]
    [SerializeField]
    private GameObject emptyVisualRoot;

    [Header("События")]
    [SerializeField]
    private UnityEvent onPortionUsed;

    [SerializeField]
    private UnityEvent onEmpty;

    private PlayerAlcoholSystem alcoholSystem;
    private bool missingAlcoholSystemWarningShown;

    public ConsumableKind Kind => kind;
    public int MaxPortions => Mathf.Max(1, maxPortions);
    public int CurrentPortions => Mathf.Clamp(currentPortions, 0, MaxPortions);
    public int UsedPortions => MaxPortions - CurrentPortions;
    public bool IsEmpty => CurrentPortions <= 0;
    public bool ShowPortionsInHover => showPortionsInHover;
    public float AlcoholDosePerPortion => alcoholDosePerPortion;
    public float Fill01 => MaxPortions > 0
        ? CurrentPortions / (float)MaxPortions
        : 0f;

    public event Action<ConsumableState> PortionUsed;
    public event Action<ConsumableState> Emptied;
    public event Action<ConsumableState, int, int> PortionsChanged;

    private void Awake()
    {
        ResolveReferences();
        EnsureRuntimeState();
        RefreshVisualState();
    }

    /// <summary>
    /// Использовать одну порцию.
    /// Возвращает true только если PlayerNeedAction реально применился.
    /// </summary>
    public bool TryConsume()
    {
        ResolveReferences();
        EnsureRuntimeState();

        if (IsEmpty || needAction == null)
        {
            return false;
        }

        // Магазинный товар нельзя употребить до оплаты.
        ShopProduct shopProduct =
            GetComponentInParent<
                ShopProduct>();

        if (shopProduct != null &&
            shopProduct.IsUnpaid)
        {
            return false;
        }

        /*
         * В старой версии алкогольный напиток сначала применял
         * PlayerNeedAction и списывал порцию, а PlayerAlcoholSystem
         * искался уже ПОСЛЕ этого.
         *
         * Если система алкоголя в этот кадр ещё не существовала /
         * перестраивалась при загрузке сцены, порция уходила навсегда,
         * но Drink() вообще не вызывался.
         *
         * Для алкогольных предметов теперь сначала гарантируем наличие
         * правильного PlayerAlcoholSystem. Если его нет — ничего не
         * списываем и TryConsume возвращает false.
         */
        if (alcoholDosePerPortion > 0f &&
            !TryResolveAlcoholSystem())
        {
            if (!missingAlcoholSystemWarningShown)
            {
                missingAlcoholSystemWarningShown = true;

                Debug.LogWarning(
                    $"ConsumableState '{name}': алкогольная порция не использована, " +
                    "потому что PlayerAlcoholSystem не найден.",
                    this);
            }

            return false;
        }

        // PlayerNeedAction остаётся единственным владельцем:
        // effects, cooldown, PlayerNeedsSystem и OnUsed.
        if (!needAction.TryInteract())
        {
            return false;
        }

        if (alcoholDosePerPortion > 0f)
        {
            alcoholSystem.Drink(
                alcoholDosePerPortion);
        }

        currentPortions =
            Mathf.Max(
                0,
                currentPortions - 1);

        PortionsChanged?.Invoke(
            this,
            currentPortions,
            MaxPortions);

        onPortionUsed?.Invoke();
        PortionUsed?.Invoke(this);

        RefreshVisualState();

        if (IsEmpty)
        {
            onEmpty?.Invoke();
            Emptied?.Invoke(this);
        }

        return true;
    }

    /// <summary>
    /// API для будущей системы сохранений.
    /// </summary>
    public void SetCurrentPortions(int value)
    {
        EnsureRuntimeState();

        currentPortions =
            Mathf.Clamp(
                value,
                0,
                MaxPortions);

        RefreshVisualState();

        PortionsChanged?.Invoke(
            this,
            currentPortions,
            MaxPortions);
    }

    [ContextMenu("Consumable/Refill")]
    public void Refill()
    {
        currentPortions = MaxPortions;
        RefreshVisualState();

        PortionsChanged?.Invoke(
            this,
            currentPortions,
            MaxPortions);
    }

    private void ResolveReferences()
    {
        if (needAction == null)
        {
            needAction =
                GetComponent<PlayerNeedAction>();
        }

        if (alcoholDosePerPortion > 0f)
        {
            TryResolveAlcoholSystem();
        }
    }

    private bool TryResolveAlcoholSystem()
    {
        if (alcoholSystem != null && alcoholSystem.isActiveAndEnabled)
        {
            return true;
        }

        /*
         * Сначала берём зарегистрированный экземпляр игрока.
         * FindAnyObjectByType оставлен только как fallback для старых сцен,
         * где PlayerAlcoholSystem ещё не успел зарегистрироваться.
         */
        alcoholSystem =
            PlayerAlcoholSystem.Instance;

        if (alcoholSystem == null)
        {
            alcoholSystem =
                FindAnyObjectByType<
                    PlayerAlcoholSystem>();
        }

        if (alcoholSystem != null && alcoholSystem.isActiveAndEnabled)
        {
            missingAlcoholSystemWarningShown = false;
            return true;
        }

        return false;
    }

    private void EnsureRuntimeState()
    {
        maxPortions =
            Mathf.Max(
                1,
                maxPortions);

        if (currentPortions < 0 ||
            currentPortions > maxPortions)
        {
            currentPortions = maxPortions;
        }
    }

    private void RefreshVisualState()
    {
        bool hasContent =
            !IsEmpty;

        if (fullVisualRoot != null)
        {
            fullVisualRoot.SetActive(
                hasContent);
        }

        if (emptyVisualRoot != null)
        {
            emptyVisualRoot.SetActive(
                !hasContent);
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        maxPortions =
            Mathf.Max(
                1,
                maxPortions);

        alcoholDosePerPortion =
            Mathf.Max(
                0f,
                alcoholDosePerPortion);

        if (!Application.isPlaying &&
            currentPortions > maxPortions)
        {
            currentPortions = maxPortions;
        }

        if (needAction == null)
        {
            needAction =
                GetComponent<PlayerNeedAction>();
        }

        RefreshVisualState();
    }
#endif
}

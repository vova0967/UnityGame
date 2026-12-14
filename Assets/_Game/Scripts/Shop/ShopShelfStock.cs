using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Физический запас одного типа товара на одной секции полки.
///
/// Один ShopShelfStock = один физический prefab товара.
/// ShopItemDefinition необязателен и используется только как данные товара.
/// Каждый SpawnPoint соответствует одному физическому месту на полке.
///
/// Логика:
/// - при старте может заполнить полку;
/// - взятый предмет остаётся обычным игровым объектом;
/// - если предмет унесён от своего SpawnPoint, место считается пустым;
/// - автоматическое пополнение происходит один раз в игровую неделю;
/// - день недели и время поставки настраиваются;
/// - если время перескочило через момент поставки, поставка не теряется.
///   Для календаря считается: Day 1 = Monday.
/// </summary>
public enum ShopWeekday
{
    Monday = 1,
    Tuesday = 2,
    Wednesday = 3,
    Thursday = 4,
    Friday = 5,
    Saturday = 6,
    Sunday = 7
}

[DisallowMultipleComponent]
public sealed class ShopShelfStock : MonoBehaviour
{
    [Header("Товар")]
    [Tooltip(
        "Физический prefab товара, который будет создаваться на этой полке. " +
        "Prefab назначается напрямую и сохраняет свой собственный масштаб."
    )]
    [SerializeField]
    private GameObject productPrefab;

    [Tooltip(
        "Необязательное описание товара для цены/названия. " +
        "Если не назначено, ShopProduct на самом prefab сохранит свою Definition."
    )]
    [SerializeField]
    private ShopItemDefinition itemDefinition;

    [Tooltip(
        "Точки физических экземпляров товара. " +
        "Позиция и rotation каждой точки задают положение товара на полке."
    )]
    [SerializeField]
    private Transform[] spawnPoints =
        Array.Empty<Transform>();

    [Tooltip(
        "Максимум экземпляров на этой секции. " +
        "0 = использовать все назначенные SpawnPoint."
    )]
    [SerializeField, Min(0)]
    private int maximumStock;

    [Header("Первичное заполнение")]
    [SerializeField]
    private bool fillOnStart = true;

    [Header("Еженедельное пополнение")]
    [SerializeField]
    private bool restockWeekly = true;

    [Tooltip(
        "День еженедельной поставки. " +
        "В календаре игры Day 1 считается понедельником."
    )]
    [SerializeField]
    private ShopWeekday restockWeekday =
        ShopWeekday.Monday;

    [SerializeField, Range(0, 23)]
    private int restockHour = 6;

    [SerializeField, Range(0, 59)]
    private int restockMinute = 0;

    [Tooltip(
        "Если товар дальше этого расстояния от своей точки, " +
        "место считается свободным при следующем пополнении."
    )]
    [SerializeField, Min(0.01f)]
    private float slotReleaseDistance = 0.22f;

    [Header("Безопасность спавна")]
    [Tooltip(
        "Не создавать новый товар, если в точке уже лежит посторонний " +
        "физический объект. Коллайдеры самой полки игнорируются."
    )]
    [SerializeField]
    private bool requireClearSpawnPoint = true;

    [SerializeField, Min(0.005f)]
    private float spawnClearanceRadius = 0.06f;

    [SerializeField]
    private LayerMask spawnBlockingLayers = ~0;

    [Header("Runtime Parent")]
    [Tooltip(
        "Необязательный контейнер для созданных товаров. " +
        "Если пусто, товары остаются без родителя. " +
        "Даже при назначенном контейнере мировой масштаб prefab сохраняется."
    )]
    [SerializeField]
    private Transform runtimeProductsRoot;

    [Header("События")]
    [SerializeField]
    private UnityEvent onStockChanged;

    [SerializeField]
    private UnityEvent onRestocked;

    [Header("Runtime Debug")]
    [SerializeField, Min(0)]
    private int currentShelfStock;

    [SerializeField]
    private int lastRestockedWeek = -1;

    private ShopProduct[] slotProducts =
        Array.Empty<ShopProduct>();

    private GameTimeSystem timeSystem;
    private bool timeSubscribed;
    private bool initialized;

    public GameObject ProductPrefab =>
        productPrefab;

    public ShopItemDefinition ItemDefinition =>
        itemDefinition;

    public int CurrentStock
    {
        get
        {
            RefreshSlotOccupancy(
                false);

            return currentShelfStock;
        }
    }

    public int Capacity =>
        CalculateCapacity();

    public int EmptySlots =>
        Mathf.Max(
            0,
            Capacity - CurrentStock);

    public int LastRestockedWeek =>
        lastRestockedWeek;

    public ShopWeekday RestockWeekday =>
        restockWeekday;

    public event Action<
        ShopShelfStock,
        int,
        int> StockChanged;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();
        TryBindTimeSystem();
    }

    private void Start()
    {
        EnsureInitialized();
        TryBindTimeSystem();

        if (fillOnStart)
        {
            RestockNow();

            if (timeSystem != null)
            {
                lastRestockedWeek =
                    GetWeekIndex(
                        timeSystem.CurrentDay);
            }
        }
        else
        {
            TryRestockForCurrentTime();
        }
    }

    private void Update()
    {
        /*
         * GameTimeSystem имеет singleton и может быть создан раньше/позже
         * этой полки. Ищем его только пока не удалось подписаться.
         */
        if (!timeSubscribed)
        {
            TryBindTimeSystem();

            if (timeSubscribed)
            {
                TryRestockForCurrentTime();
            }
        }
    }

    private void OnDisable()
    {
        UnbindTimeSystem();
    }

    private void OnDestroy()
    {
        UnbindTimeSystem();
    }

    /// <summary>
    /// Заполняет только реально пустые места.
    /// Уже взятые/оплаченные предметы вне полки не затрагиваются.
    /// </summary>
    [ContextMenu("Shop Shelf/Restock Empty Slots Now")]
    public void RestockNow()
    {
        EnsureInitialized();

        if (!ValidateConfiguration())
        {
            return;
        }

        RefreshSlotOccupancy(
            true);

        int before =
            currentShelfStock;

        int capacity =
            CalculateCapacity();

        for (int i = 0;
             i < capacity;
             i++)
        {
            if (slotProducts[i] != null)
            {
                continue;
            }

            Transform spawnPoint =
                GetSpawnPoint(i);

            if (spawnPoint == null)
            {
                continue;
            }

            if (requireClearSpawnPoint &&
                !IsSpawnPointClear(
                    spawnPoint))
            {
                continue;
            }

            ShopProduct product =
                SpawnProduct(
                    i,
                    spawnPoint);

            if (product != null)
            {
                slotProducts[i] =
                    product;
            }
        }

        RefreshSlotOccupancy(
            false);

        if (currentShelfStock != before)
        {
            RaiseStockChanged();
        }

        onRestocked?.Invoke();
    }

    /// <summary>
    /// Полезно при отладке сцены.
    /// Удаляет только те товары, которые всё ещё находятся
    /// рядом со своими исходными точками на этой полке.
    /// Уже унесённые игроком объекты не уничтожаются.
    /// </summary>
    [ContextMenu("Shop Shelf/Clear Products Still On Shelf")]
    public void ClearProductsStillOnShelf()
    {
        EnsureInitialized();

        int capacity =
            CalculateCapacity();

        for (int i = 0;
             i < capacity;
             i++)
        {
            ShopProduct product =
                slotProducts[i];

            if (product == null)
            {
                slotProducts[i] = null;
                continue;
            }

            Transform point =
                GetSpawnPoint(i);

            if (point == null ||
                !IsProductAtSlot(
                    product,
                    point))
            {
                // Товар уже был унесён. Не трогаем.
                slotProducts[i] = null;
                continue;
            }

            GameObject objectToDestroy =
                product.gameObject;

            slotProducts[i] = null;

            if (Application.isPlaying)
            {
                Destroy(
                    objectToDestroy);
            }
            else
            {
                DestroyImmediate(
                    objectToDestroy);
            }
        }

        RefreshSlotOccupancy(
            false);

        RaiseStockChanged();
    }

    /// <summary>
    /// Можно вызвать после ручного перемещения/удаления товара,
    /// если внешней системе нужно сразу обновить отображение запаса.
    /// </summary>
    public void RefreshStock()
    {
        int before =
            currentShelfStock;

        RefreshSlotOccupancy(
            true);

        if (currentShelfStock != before)
        {
            RaiseStockChanged();
        }
    }

    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        int capacity =
            CalculateCapacity();

        slotProducts =
            new ShopProduct[
                Mathf.Max(
                    0,
                    capacity)];

        currentShelfStock = 0;
        initialized = true;
    }

    private bool ValidateConfiguration()
    {
        if (productPrefab == null)
        {
            Debug.LogWarning(
                $"ShopShelfStock '{name}': Product Prefab не назначен.",
                this);

            return false;
        }

        if (CalculateCapacity() <= 0)
        {
            Debug.LogWarning(
                $"ShopShelfStock '{name}': нет SpawnPoint.",
                this);

            return false;
        }

        return true;
    }

    private ShopProduct SpawnProduct(
        int slotIndex,
        Transform spawnPoint)
    {
        if (productPrefab == null ||
            spawnPoint == null)
        {
            return null;
        }

        /*
         * Создаём prefab БЕЗ parent.
         * Так его исходный world-scale не зависит от масштаба полки.
         */
        GameObject instance =
            Instantiate(
                productPrefab,
                spawnPoint.position,
                spawnPoint.rotation);

        instance.name =
            productPrefab.name +
            "_Shop_" +
            slotIndex;

        /*
         * Если нужен общий контейнер, назначаем parent только после спавна
         * и сохраняем мировую трансформацию. Даже если ProductsRuntime или
         * сама полка масштабированы, размер товара останется как у prefab.
         */
        if (runtimeProductsRoot != null)
        {
            instance.transform.SetParent(
                runtimeProductsRoot,
                true);

            instance.transform.SetPositionAndRotation(
                spawnPoint.position,
                spawnPoint.rotation);
        }

        ShopProduct product =
            instance.GetComponent<
                ShopProduct>();

        if (product == null)
        {
            product =
                instance.AddComponent<
                    ShopProduct>();
        }

        // Definition теперь не отвечает за prefab. Она только описывает товар.
        if (itemDefinition != null)
        {
            product.Configure(
                itemDefinition,
                false);
        }
        else
        {
            // Если Definition уже настроена на самом prefab, сохраняем её.
            product.SetPaid(false);
        }

        Rigidbody body =
            instance.GetComponent<
                Rigidbody>();

        if (body != null)
        {
            body.linearVelocity =
                Vector3.zero;

            body.angularVelocity =
                Vector3.zero;
        }

        return product;
    }

    private void RefreshSlotOccupancy(
        bool releaseMovedProducts)
    {
        EnsureArrayMatchesCapacity();

        int stock = 0;
        int capacity =
            CalculateCapacity();

        for (int i = 0;
             i < capacity;
             i++)
        {
            ShopProduct product =
                slotProducts[i];

            if (product == null)
            {
                slotProducts[i] = null;
                continue;
            }

            Transform point =
                GetSpawnPoint(i);

            if (point == null)
            {
                if (releaseMovedProducts)
                {
                    slotProducts[i] = null;
                }

                continue;
            }

            if (!IsProductAtSlot(
                    product,
                    point))
            {
                if (releaseMovedProducts)
                {
                    /*
                     * ВАЖНО:
                     * только забываем ссылку слота.
                     * Сам объект остаётся у игрока/на кассе/на полу.
                     */
                    slotProducts[i] = null;
                }

                continue;
            }

            stock++;
        }

        currentShelfStock =
            stock;
    }

    private bool IsProductAtSlot(
        ShopProduct product,
        Transform spawnPoint)
    {
        if (product == null ||
            spawnPoint == null)
        {
            return false;
        }

        float maximumDistance =
            Mathf.Max(
                0.01f,
                slotReleaseDistance);

        return
            Vector3.SqrMagnitude(
                product.transform.position -
                spawnPoint.position) <=
            maximumDistance *
            maximumDistance;
    }

    private bool IsSpawnPointClear(
        Transform spawnPoint)
    {
        Collider[] overlaps =
            Physics.OverlapSphere(
                spawnPoint.position,
                Mathf.Max(
                    0.005f,
                    spawnClearanceRadius),
                spawnBlockingLayers,
                QueryTriggerInteraction.Ignore);

        if (overlaps == null ||
            overlaps.Length == 0)
        {
            return true;
        }

        for (int i = 0;
             i < overlaps.Length;
             i++)
        {
            Collider overlap =
                overlaps[i];

            if (overlap == null)
            {
                continue;
            }

            Transform overlapTransform =
                overlap.transform;

            /*
             * Геометрия самой полки не должна запрещать спавн товара.
             */
            if (overlapTransform == transform ||
                overlapTransform.IsChildOf(
                    transform))
            {
                continue;
            }

            if (runtimeProductsRoot != null &&
                (
                    overlapTransform ==
                        runtimeProductsRoot ||
                    overlapTransform.IsChildOf(
                        runtimeProductsRoot)
                ))
            {
                /*
                 * Существующий товар этой же полки учитывается
                 * через slotProducts. Здесь он не блокирует соседние точки.
                 */
                continue;
            }

            return false;
        }

        return true;
    }

    private int CalculateCapacity()
    {
        int pointCount =
            spawnPoints != null
                ? spawnPoints.Length
                : 0;

        if (maximumStock <= 0)
        {
            return pointCount;
        }

        return
            Mathf.Min(
                maximumStock,
                pointCount);
    }

    private Transform GetSpawnPoint(
        int index)
    {
        if (spawnPoints == null ||
            index < 0 ||
            index >= spawnPoints.Length)
        {
            return null;
        }

        return spawnPoints[index];
    }

    private void EnsureArrayMatchesCapacity()
    {
        int capacity =
            CalculateCapacity();

        if (slotProducts != null &&
            slotProducts.Length ==
                capacity)
        {
            return;
        }

        ShopProduct[] previous =
            slotProducts;

        slotProducts =
            new ShopProduct[
                Mathf.Max(
                    0,
                    capacity)];

        if (previous == null)
        {
            return;
        }

        int copyCount =
            Mathf.Min(
                previous.Length,
                slotProducts.Length);

        for (int i = 0;
             i < copyCount;
             i++)
        {
            slotProducts[i] =
                previous[i];
        }
    }

    private void TryBindTimeSystem()
    {
        if (timeSubscribed)
        {
            return;
        }

        if (timeSystem == null)
        {
            timeSystem =
                GameTimeSystem.Instance;
        }

        if (timeSystem == null)
        {
            return;
        }

        timeSystem.TimeChanged -=
            HandleTimeChanged;

        timeSystem.TimeChanged +=
            HandleTimeChanged;

        timeSubscribed = true;
    }

    private void UnbindTimeSystem()
    {
        if (timeSystem != null &&
            timeSubscribed)
        {
            timeSystem.TimeChanged -=
                HandleTimeChanged;
        }

        timeSubscribed = false;
    }

    private void HandleTimeChanged(
        int day,
        int hour,
        int minute)
    {
        if (!restockWeekly)
        {
            return;
        }

        TryRestockForMoment(
            day,
            hour,
            minute);
    }

    private void TryRestockForCurrentTime()
    {
        if (!restockWeekly ||
            timeSystem == null)
        {
            return;
        }

        TryRestockForMoment(
            timeSystem.CurrentDay,
            timeSystem.CurrentHour,
            timeSystem.CurrentMinute);
    }

    private void TryRestockForMoment(
        int day,
        int hour,
        int minute)
    {
        day =
            Mathf.Max(
                1,
                day);

        int currentWeek =
            GetWeekIndex(
                day);

        if (lastRestockedWeek >=
            currentWeek)
        {
            return;
        }

        double currentTotalMinutes =
            ((double)(day - 1) * 1440d) +
            Mathf.Clamp(
                hour,
                0,
                23) *
            60d +
            Mathf.Clamp(
                minute,
                0,
                59);

        double scheduledTotalMinutes =
            GetScheduledRestockTotalMinutes(
                currentWeek);

        /*
         * Не требуем попадания ровно в нужный день/минуту.
         * Если игра перескочила через момент поставки,
         * текущая неделя всё равно получит одну поставку.
         */
        if (currentTotalMinutes <
            scheduledTotalMinutes)
        {
            return;
        }

        RestockNow();

        lastRestockedWeek =
            currentWeek;
    }

    private double GetScheduledRestockTotalMinutes(
        int weekIndex)
    {
        int weekdayOffset =
            Mathf.Clamp(
                (int)restockWeekday,
                1,
                7) -
            1;

        int scheduledDay =
            weekIndex * 7 +
            1 +
            weekdayOffset;

        return
            ((double)(scheduledDay - 1) *
             1440d) +
            Mathf.Clamp(
                restockHour,
                0,
                23) *
            60d +
            Mathf.Clamp(
                restockMinute,
                0,
                59);
    }

    public static int GetWeekIndex(
        int day)
    {
        day =
            Mathf.Max(
                1,
                day);

        return
            (day - 1) /
            7;
    }

    public static ShopWeekday GetWeekday(
        int day)
    {
        day =
            Mathf.Max(
                1,
                day);

        int weekday =
            ((day - 1) % 7) +
            1;

        return
            (ShopWeekday)weekday;
    }

    private void RaiseStockChanged()
    {
        onStockChanged?.Invoke();

        StockChanged?.Invoke(
            this,
            currentShelfStock,
            Capacity);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        maximumStock =
            Mathf.Max(
                0,
                maximumStock);

        restockHour =
            Mathf.Clamp(
                restockHour,
                0,
                23);

        restockMinute =
            Mathf.Clamp(
                restockMinute,
                0,
                59);

        if ((int)restockWeekday < 1 ||
            (int)restockWeekday > 7)
        {
            restockWeekday =
                ShopWeekday.Monday;
        }

        slotReleaseDistance =
            Mathf.Max(
                0.01f,
                slotReleaseDistance);

        spawnClearanceRadius =
            Mathf.Max(
                0.005f,
                spawnClearanceRadius);
    }

    private void OnDrawGizmosSelected()
    {
        if (spawnPoints == null)
        {
            return;
        }

        int capacity =
            CalculateCapacity();

        for (int i = 0;
             i < capacity;
             i++)
        {
            Transform point =
                GetSpawnPoint(i);

            if (point == null)
            {
                continue;
            }

            Gizmos.DrawWireSphere(
                point.position,
                Mathf.Max(
                    0.005f,
                    spawnClearanceRadius));

            Gizmos.DrawLine(
                point.position,
                point.position +
                point.forward * 0.08f);
        }
    }
#endif
}

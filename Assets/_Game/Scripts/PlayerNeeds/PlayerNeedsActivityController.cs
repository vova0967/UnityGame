using UnityEngine;

/// <summary>
/// Добавляет к базовой симуляции PlayerNeedsSystem влияние реальных действий игрока.
/// Компонент не хранит показатели и не дублирует ввод персонажа.
/// </summary>
public class PlayerNeedsActivityController : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private PlayerNeedsSystem needsSystem;
    [SerializeField] private TestCharecterController movementController;
    [SerializeField] private CameraRayManager cameraRayManager;

    [Header("Обновление")]
    [SerializeField, Min(0.1f)] private float activityTickSeconds = 1f;

    [Header("Дополнительная нагрузка: ходьба, за минуту")]
    [SerializeField, Min(0f)] private float walkingThirstPerMinute = 0.20f;
    [SerializeField, Min(0f)] private float walkingFatiguePerMinute = 0.12f;
    [SerializeField, Min(0f)] private float walkingCleanlinessLossPerMinute = 0.04f;
    [Tooltip("Насколько обычная ходьба повышает стресс за минуту.")]
    [SerializeField, Min(0f)] private float walkingStressPerMinute = 0.10f;

    [Header("Дополнительная нагрузка: бег, за минуту")]
    [SerializeField, Min(0f)] private float runningThirstPerMinute = 1.20f;
    [SerializeField, Min(0f)] private float runningFatiguePerMinute = 1.50f;
    [SerializeField, Min(0f)] private float runningHungerPerMinute = 0.20f;
    [SerializeField, Min(0f)] private float runningCleanlinessLossPerMinute = 0.30f;
    [Tooltip("Бег повышает стресс сильнее обычной ходьбы.")]
    [SerializeField, Min(0f)] private float runningStressPerMinute = 0.25f;

    [Header("Дополнительная нагрузка: движение в приседе, за минуту")]
    [SerializeField, Min(0f)] private float crouchThirstPerMinute = 0.25f;
    [SerializeField, Min(0f)] private float crouchFatiguePerMinute = 0.35f;
    [SerializeField, Min(0f)] private float crouchCleanlinessLossPerMinute = 0.10f;
    [SerializeField, Min(0f)] private float crouchStressPerMinute = 0.12f;

    [Header("Прыжок")]
    [SerializeField, Min(0f)] private float jumpThirst = 0.03f;
    [SerializeField, Min(0f)] private float jumpFatigue = 0.10f;
    [SerializeField, Min(0f)] private float jumpStress = 0.02f;

    [Header("Перенос тяжёлых предметов")]
    [Tooltip("Масса до этого значения не создаёт дополнительную нагрузку.")]
    [SerializeField, Min(0f)] private float freeCarryMass = 3f;
    [Tooltip("Дополнительная жажда за минуту на каждые 10 кг сверх freeCarryMass.")]
    [SerializeField, Min(0f)] private float carriedThirstPer10KgPerMinute = 0.12f;
    [Tooltip("Дополнительная усталость за минуту на каждые 10 кг сверх freeCarryMass.")]
    [SerializeField, Min(0f)] private float carriedFatiguePer10KgPerMinute = 0.35f;

    [Header("Стресс: сборка и ремонт автомобиля")]
    [Tooltip("Сколько стресса добавляется за каждые реальные 10% изменения затяжки болта ключом. При 0.5 полностью обработанный болт добавит 5 единиц стресса.")]
    [SerializeField, Min(0f)] private float wrenchStressPer10PercentBoltProgress = 0.5f;

    [Header("Будущий режим вождения")]
    [Tooltip("Изменение стресса за минуту вождения. По текущему дизайну должно оставаться 0.")]
    [SerializeField] private float drivingStressPerMinute = 0f;

    private float accumulatedTime;
    private bool isDriving;
    private CameraRayManager subscribedRayManager;

    public bool IsDriving => isDriving;

    public void Configure(
        PlayerNeedsSystem needs,
        TestCharecterController movement,
        CameraRayManager rayManager)
    {
        UnsubscribeFromRayManager();

        needsSystem = needs;
        movementController = movement;
        cameraRayManager = rayManager;

        if (isActiveAndEnabled)
        {
            SubscribeToRayManager();
        }
    }

    /// <summary>
    /// Заготовка для будущего контроллера автомобиля.
    /// Пока drivingStressPerMinute = 0, поэтому само вождение не меняет стресс.
    /// </summary>
    public void SetDrivingState(bool driving)
    {
        isDriving = driving;
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();

        if (movementController != null)
        {
            movementController.Jumped += HandleJumped;
        }

        SubscribeToRayManager();
    }

    private void OnDisable()
    {
        if (movementController != null)
        {
            movementController.Jumped -= HandleJumped;
        }

        UnsubscribeFromRayManager();
    }

    private void Update()
    {
        if (needsSystem == null || movementController == null || needsSystem.IsDead)
        {
            return;
        }

        accumulatedTime += Time.deltaTime;

        float tick = Mathf.Max(0.1f, activityTickSeconds);
        if (accumulatedTime < tick)
        {
            return;
        }

        float elapsed = accumulatedTime;
        accumulatedTime = 0f;
        ApplyActivity(elapsed);
    }

    private void ApplyActivity(float elapsedSeconds)
    {
        float minutes = elapsedSeconds / 60f;

        // Когда появится управление автомобилем, оно явно переключит это состояние.
        // Вождение не должно одновременно считаться ходьбой или бегом.
        if (isDriving)
        {
            ApplySignedStress(drivingStressPerMinute * minutes);
            return;
        }

        if (movementController.IsMoving)
        {
            if (movementController.IsRunning)
            {
                needsSystem.AddThirst(runningThirstPerMinute * minutes);
                needsSystem.AddFatigue(runningFatiguePerMinute * minutes);
                needsSystem.AddHunger(runningHungerPerMinute * minutes);
                needsSystem.MakeDirty(runningCleanlinessLossPerMinute * minutes);
                needsSystem.AddStress(runningStressPerMinute * minutes);
            }
            else if (movementController.IsCrouching)
            {
                needsSystem.AddThirst(crouchThirstPerMinute * minutes);
                needsSystem.AddFatigue(crouchFatiguePerMinute * minutes);
                needsSystem.MakeDirty(crouchCleanlinessLossPerMinute * minutes);
                needsSystem.AddStress(crouchStressPerMinute * minutes);
            }
            else
            {
                needsSystem.AddThirst(walkingThirstPerMinute * minutes);
                needsSystem.AddFatigue(walkingFatiguePerMinute * minutes);
                needsSystem.MakeDirty(walkingCleanlinessLossPerMinute * minutes);
                needsSystem.AddStress(walkingStressPerMinute * minutes);
            }
        }

        ApplyCarryLoad(minutes);
    }

    private void ApplyCarryLoad(float minutes)
    {
        if (cameraRayManager == null || !cameraRayManager.IsHoldingObject)
        {
            return;
        }

        float carriedMass = cameraRayManager.HeldMass;
        float extraMass = Mathf.Max(0f, carriedMass - freeCarryMass);
        if (extraMass <= 0f)
        {
            return;
        }

        float tensOfKg = extraMass / 10f;
        needsSystem.AddThirst(carriedThirstPer10KgPerMinute * tensOfKg * minutes);
        needsSystem.AddFatigue(carriedFatiguePer10KgPerMinute * tensOfKg * minutes);
    }

    private void HandleJumped()
    {
        if (needsSystem == null || needsSystem.IsDead || isDriving)
        {
            return;
        }

        needsSystem.AddThirst(jumpThirst);
        needsSystem.AddFatigue(jumpFatigue);
        needsSystem.AddStress(jumpStress);
    }

    private void HandleWrenchWorked(float boltProgressDelta)
    {
        if (needsSystem == null || needsSystem.IsDead || boltProgressDelta <= 0f)
        {
            return;
        }

        float stressGain =
            wrenchStressPer10PercentBoltProgress * (boltProgressDelta / 10f);

        if (stressGain > 0f)
        {
            needsSystem.AddStress(stressGain);
        }
    }

    private void ApplySignedStress(float stressDelta)
    {
        if (needsSystem == null || Mathf.Approximately(stressDelta, 0f))
        {
            return;
        }

        if (stressDelta > 0f)
        {
            needsSystem.AddStress(stressDelta);
        }
        else
        {
            needsSystem.RelieveStress(-stressDelta);
        }
    }

    private void SubscribeToRayManager()
    {
        if (cameraRayManager == null || subscribedRayManager == cameraRayManager)
        {
            return;
        }

        UnsubscribeFromRayManager();
        cameraRayManager.WrenchWorked += HandleWrenchWorked;
        subscribedRayManager = cameraRayManager;
    }

    private void UnsubscribeFromRayManager()
    {
        if (subscribedRayManager == null)
        {
            return;
        }

        subscribedRayManager.WrenchWorked -= HandleWrenchWorked;
        subscribedRayManager = null;
    }

    private void ResolveReferences()
    {
        if (needsSystem == null)
        {
            needsSystem = PlayerNeedsSystem.Instance;
        }

        if (needsSystem == null)
        {
            needsSystem = FindAnyObjectByType<PlayerNeedsSystem>();
        }

        if (movementController == null)
        {
            movementController = GetComponent<TestCharecterController>();
        }

        if (movementController == null)
        {
            movementController = FindAnyObjectByType<TestCharecterController>();
        }

        if (cameraRayManager == null && movementController != null)
        {
            cameraRayManager = movementController.GetComponentInChildren<CameraRayManager>(true);
        }

        if (cameraRayManager == null)
        {
            cameraRayManager = FindAnyObjectByType<CameraRayManager>();
        }
    }
}

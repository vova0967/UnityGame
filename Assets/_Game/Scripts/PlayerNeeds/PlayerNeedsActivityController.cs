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

    [Header("Вождение")]
    [Tooltip("Изменение стресса за минуту вождения. По текущему дизайну должно оставаться 0.")]
    [SerializeField] private float drivingStressPerMinute = 0f;

    private float accumulatedTime;
    private float walkSeconds, runSeconds, crouchSeconds, driveSeconds;
    private float excessKgSeconds;
    private bool isDriving;
    private CameraRayManager subscribedRayManager;

    public bool IsDriving => isDriving;

    public void Configure(
        PlayerNeedsSystem needs,
        TestCharecterController movement,
        CameraRayManager rayManager)
    {
        UnsubscribeFromRayManager();
        if (movementController != null)
            movementController.Jumped -= HandleJumped;

        needsSystem = needs;
        movementController = movement;
        cameraRayManager = rayManager;

        if (isActiveAndEnabled)
        {
            if (movementController != null)
                movementController.Jumped += HandleJumped;
            SubscribeToRayManager();
        }
    }

    /// <summary>
    /// При посадке в транспорт исключаем затраты на ходьбу.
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

    // Sample after movement and boarding. Charge only the time actually spent
    // in each state, not the last frame's state multiplied by the entire tick.
    private void LateUpdate()
    {
        if (needsSystem == null || movementController == null || needsSystem.IsDead)
        {
            ResetActivity();
            return;
        }

        float dt = Time.deltaTime;
        accumulatedTime += dt;
        if (isDriving)
        {
            driveSeconds += dt;
        }
        else
        {
            if (movementController.isActiveAndEnabled && movementController.IsMoving)
            {
                if (movementController.IsRunning) runSeconds += dt;
                else if (movementController.IsCrouching) crouchSeconds += dt;
                else walkSeconds += dt;
            }

            if (cameraRayManager != null && cameraRayManager.IsHoldingObject)
                excessKgSeconds += Mathf.Max(0f, cameraRayManager.HeldMass - freeCarryMass) * dt;
        }

        if (accumulatedTime < Mathf.Max(0.1f, activityTickSeconds))
            return;

        float walk = walkSeconds / 60f;
        float run = runSeconds / 60f;
        float crouch = crouchSeconds / 60f;
        float drive = driveSeconds / 60f;
        float load = excessKgSeconds / 600f;
        ResetActivity();

        float thirst = walkingThirstPerMinute * walk + runningThirstPerMinute * run +
                       crouchThirstPerMinute * crouch + carriedThirstPer10KgPerMinute * load;
        float fatigue = walkingFatiguePerMinute * walk + runningFatiguePerMinute * run +
                        crouchFatiguePerMinute * crouch + carriedFatiguePer10KgPerMinute * load;
        float dirt = walkingCleanlinessLossPerMinute * walk + runningCleanlinessLossPerMinute * run +
                     crouchCleanlinessLossPerMinute * crouch;
        if (thirst > 0f) needsSystem.AddThirst(thirst);
        if (fatigue > 0f) needsSystem.AddFatigue(fatigue);
        if (dirt > 0f) needsSystem.MakeDirty(dirt);
        if (run > 0f) needsSystem.AddHunger(runningHungerPerMinute * run);
        ApplySignedStress(walkingStressPerMinute * walk + runningStressPerMinute * run +
                          crouchStressPerMinute * crouch + drivingStressPerMinute * drive);
    }

    private void ResetActivity()
    {
        accumulatedTime = walkSeconds = runSeconds = crouchSeconds = driveSeconds = excessKgSeconds = 0f;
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

    internal void HandleWrenchWorked(float boltProgressDelta)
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

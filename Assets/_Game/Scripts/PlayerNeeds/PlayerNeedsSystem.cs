using System;
using UnityEngine;

public class PlayerNeedsSystem : MonoBehaviour
{
    public static PlayerNeedsSystem Instance { get; private set; }

    [Serializable]
    public class NeedRates
    {
        [Min(0f)] public float thirstPerMinute = 0.8f;
        [Min(0f)] public float fatiguePerMinute = 0.35f;
        [Min(0f)] public float stressPerMinute = 0f;
        [Min(0f)] public float hungerPerMinute = 0.5f;
        [Min(0f)] public float cleanlinessLossPerMinute = 0.2f;
        [Min(0f)] public float naturalNeedPerMinute = 0.3f;
    }

    [Header("Начальные значения")]
    [SerializeField, Range(0f, 100f)] private float health = 100f;
    [SerializeField, Range(0f, 100f)] private float thirst;
    [SerializeField, Range(0f, 100f)] private float fatigue;
    [SerializeField, Range(0f, 100f)] private float stress;
    [SerializeField, Range(0f, 100f)] private float hunger;
    [SerializeField, Range(0f, 100f)] private float cleanliness = 100f;
    [SerializeField, Range(0f, 100f)] private float naturalNeed;

    [Header("Скорость изменения за реальную минуту")]
    [SerializeField] private NeedRates rates = new NeedRates();

    [Header("Обновление")]
    [SerializeField, Min(0.1f)] private float simulationTickSeconds = 1f;
    [SerializeField] private bool pauseSimulationWhenTimeScaleIsZero = true;
    [SerializeField] private bool persistBetweenScenes = true;

    [Header("Последствия критических потребностей")]
    [SerializeField] private bool enableCriticalHealthDrain = true;
    [SerializeField, Range(0f, 100f)] private float criticalNeedThreshold = 95f;
    [SerializeField, Min(0f)] private float thirstHealthDamagePerMinute = 1.2f;
    [SerializeField, Min(0f)] private float hungerHealthDamagePerMinute = 0.8f;
    [SerializeField, Min(0f)] private float fatigueHealthDamagePerMinute = 0.4f;

    public event Action<PlayerNeedType, float, float> NeedChanged;
    public event Action PlayerDied;

    public float Health => health;
    public float Thirst => thirst;
    public float Fatigue => fatigue;
    public float Stress => stress;
    public float Hunger => hunger;
    public float Cleanliness => cleanliness;
    public float NaturalNeed => naturalNeed;
    public bool IsDead => health <= 0f;

    private float accumulatedTime;
    private bool deathEventSent;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (persistBetweenScenes)
        {
            DontDestroyOnLoad(gameObject);
        }

        ClampAllValues();
    }

    private void Update()
    {
        if (pauseSimulationWhenTimeScaleIsZero && Mathf.Approximately(Time.timeScale, 0f))
        {
            return;
        }

        float deltaTime = !pauseSimulationWhenTimeScaleIsZero && Time.timeScale == 0f
            ? Time.unscaledDeltaTime : Time.deltaTime;
        accumulatedTime += deltaTime;

        float tick = Mathf.Max(0.1f, simulationTickSeconds);
        if (accumulatedTime < tick)
        {
            return;
        }

        float elapsed = accumulatedTime;
        accumulatedTime = 0f;
        Simulate(elapsed);
    }

    public float GetValue(PlayerNeedType type)
    {
        switch (type)
        {
            case PlayerNeedType.Health: return health;
            case PlayerNeedType.Thirst: return thirst;
            case PlayerNeedType.Fatigue: return fatigue;
            case PlayerNeedType.Stress: return stress;
            case PlayerNeedType.Hunger: return hunger;
            case PlayerNeedType.Cleanliness: return cleanliness;
            case PlayerNeedType.NaturalNeed: return naturalNeed;
            default: return 0f;
        }
    }

    public float GetSeverity(PlayerNeedType type)
    {
        float value = GetValue(type);

        switch (type)
        {
            case PlayerNeedType.Health:
            case PlayerNeedType.Cleanliness:
                return 100f - value;
            default:
                return value;
        }
    }

    public void SetValue(PlayerNeedType type, float value)
    {
        value = Mathf.Clamp(value, 0f, 100f);
        SetValueInternal(type, value, true);
    }

    public void ModifyValue(PlayerNeedType type, float delta)
    {
        SetValue(type, GetValue(type) + delta);
    }

    /// <summary>
    /// Изменяет именно степень проблемы, независимо от направления шкалы.
    /// Положительное значение ухудшает состояние, отрицательное улучшает.
    /// </summary>
    public void ModifySeverity(PlayerNeedType type, float severityDelta)
    {
        switch (type)
        {
            case PlayerNeedType.Health:
            case PlayerNeedType.Cleanliness:
                ModifyValue(type, -severityDelta);
                break;
            default:
                ModifyValue(type, severityDelta);
                break;
        }
    }

    public void Heal(float amount) => ModifyValue(PlayerNeedType.Health, Mathf.Abs(amount));
    public void Damage(float amount) => ModifyValue(PlayerNeedType.Health, -Mathf.Abs(amount));

    public void Drink(float amount) => ModifyValue(PlayerNeedType.Thirst, -Mathf.Abs(amount));
    public void Eat(float amount) => ModifyValue(PlayerNeedType.Hunger, -Mathf.Abs(amount));
    public void Rest(float amount) => ModifyValue(PlayerNeedType.Fatigue, -Mathf.Abs(amount));
    public void RelieveStress(float amount) => ModifyValue(PlayerNeedType.Stress, -Mathf.Abs(amount));
    public void Wash(float amount) => ModifyValue(PlayerNeedType.Cleanliness, Mathf.Abs(amount));
    public void UseToilet(float amount) => ModifyValue(PlayerNeedType.NaturalNeed, -Mathf.Abs(amount));

    public void AddThirst(float amount) => ModifyValue(PlayerNeedType.Thirst, Mathf.Abs(amount));
    public void AddFatigue(float amount) => ModifyValue(PlayerNeedType.Fatigue, Mathf.Abs(amount));
    public void AddStress(float amount) => ModifyValue(PlayerNeedType.Stress, Mathf.Abs(amount));
    public void AddHunger(float amount) => ModifyValue(PlayerNeedType.Hunger, Mathf.Abs(amount));
    public void AddNaturalNeed(float amount) => ModifyValue(PlayerNeedType.NaturalNeed, Mathf.Abs(amount));
    public void MakeDirty(float amount) => ModifyValue(PlayerNeedType.Cleanliness, -Mathf.Abs(amount));

    public void ResetToDefaults()
    {
        deathEventSent = false;
        SetValue(PlayerNeedType.Health, 100f);
        SetValue(PlayerNeedType.Thirst, 0f);
        SetValue(PlayerNeedType.Fatigue, 0f);
        SetValue(PlayerNeedType.Stress, 0f);
        SetValue(PlayerNeedType.Hunger, 0f);
        SetValue(PlayerNeedType.Cleanliness, 100f);
        SetValue(PlayerNeedType.NaturalNeed, 0f);
    }

    public void RefreshAllListeners()
    {
        Notify(PlayerNeedType.Health);
        Notify(PlayerNeedType.Thirst);
        Notify(PlayerNeedType.Fatigue);
        Notify(PlayerNeedType.Stress);
        Notify(PlayerNeedType.Hunger);
        Notify(PlayerNeedType.Cleanliness);
        Notify(PlayerNeedType.NaturalNeed);
    }

    private void Simulate(float elapsedSeconds)
    {
        float minutes = elapsedSeconds / 60f;
        float healthDamage = 0f;
        if (enableCriticalHealthDrain && health > 0f)
        {
            // Damage accrues only for the fraction of this tick spent above the threshold.
            healthDamage =
                CriticalMinutes(thirst, rates.thirstPerMinute, minutes) * thirstHealthDamagePerMinute +
                CriticalMinutes(hunger, rates.hungerPerMinute, minutes) * hungerHealthDamagePerMinute +
                CriticalMinutes(fatigue, rates.fatiguePerMinute, minutes) * fatigueHealthDamagePerMinute;
        }

        AddWithoutImmediateNotify(PlayerNeedType.Thirst, rates.thirstPerMinute * minutes);
        AddWithoutImmediateNotify(PlayerNeedType.Fatigue, rates.fatiguePerMinute * minutes);
        AddWithoutImmediateNotify(PlayerNeedType.Stress, rates.stressPerMinute * minutes);
        AddWithoutImmediateNotify(PlayerNeedType.Hunger, rates.hungerPerMinute * minutes);
        AddWithoutImmediateNotify(PlayerNeedType.Cleanliness, -rates.cleanlinessLossPerMinute * minutes);
        AddWithoutImmediateNotify(PlayerNeedType.NaturalNeed, rates.naturalNeedPerMinute * minutes);

        if (healthDamage > 0f)
            AddWithoutImmediateNotify(PlayerNeedType.Health, -healthDamage);

        RefreshAllListeners();
        CheckDeath();
    }

    private float CriticalMinutes(float value, float rate, float minutes)
    {
        if (rate == 0f)
            return value >= criticalNeedThreshold ? minutes : 0f;

        float untilThreshold = Mathf.Clamp((criticalNeedThreshold - value) / rate, 0f, minutes);
        return rate > 0f ? minutes - untilThreshold : untilThreshold;
    }

    private void AddWithoutImmediateNotify(PlayerNeedType type, float delta)
    {
        SetValueInternal(type, GetValue(type) + delta, false);
    }

    private void SetValueInternal(PlayerNeedType type, float value, bool notify)
    {
        value = Mathf.Clamp(value, 0f, 100f);

        switch (type)
        {
            case PlayerNeedType.Health: health = value; break;
            case PlayerNeedType.Thirst: thirst = value; break;
            case PlayerNeedType.Fatigue: fatigue = value; break;
            case PlayerNeedType.Stress: stress = value; break;
            case PlayerNeedType.Hunger: hunger = value; break;
            case PlayerNeedType.Cleanliness: cleanliness = value; break;
            case PlayerNeedType.NaturalNeed: naturalNeed = value; break;
        }

        if (notify)
        {
            Notify(type);
            CheckDeath();
        }
    }

    private void Notify(PlayerNeedType type)
    {
        NeedChanged?.Invoke(type, GetValue(type), GetSeverity(type));
    }

    private void CheckDeath()
    {
        if (health <= 0f)
        {
            if (!deathEventSent)
            {
                deathEventSent = true;
                PlayerDied?.Invoke();
            }
        }
        else
        {
            deathEventSent = false;
        }
    }

    private void ClampAllValues()
    {
        health = Mathf.Clamp(health, 0f, 100f);
        thirst = Mathf.Clamp(thirst, 0f, 100f);
        fatigue = Mathf.Clamp(fatigue, 0f, 100f);
        stress = Mathf.Clamp(stress, 0f, 100f);
        hunger = Mathf.Clamp(hunger, 0f, 100f);
        cleanliness = Mathf.Clamp(cleanliness, 0f, 100f);
        naturalNeed = Mathf.Clamp(naturalNeed, 0f, 100f);
    }
}

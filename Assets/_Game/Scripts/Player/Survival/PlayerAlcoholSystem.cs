using System;
using UnityEngine;

namespace Game.Player.Survival
{
    [DisallowMultipleComponent]
    public sealed class PlayerAlcoholSystem : MonoBehaviour
    {
        public static PlayerAlcoholSystem Instance { get; private set; }

        [Header("Ссылки")]
        [SerializeField]
        private PlayerAddictionSystem addiction;

        [SerializeField]
        private PlayerHangoverSystem hangover;

        [Header("Алкоголь")]
        [SerializeField, Range(0f, 100f)]
        private float alcoholLevel;

        [Tooltip("Сколько единиц AlcoholLevel выводится за игровой час.")]
        [SerializeField, Min(0.01f)]
        private float metabolismPerGameHour = 9f;

        [Header("Похмелье")]
        [Tooltip("Каждая единица выпитого алкоголя увеличивает потенциальную тяжесть похмелья.")]
        [SerializeField, Min(0f)]
        private float hangoverPotentialPerAlcoholUnit = 0.70f;

        [SerializeField, Range(0f, 100f)]
        private float minimumHangoverPotential = 10f;

        [Tooltip("Похмелье запускается, когда уровень алкоголя падает ниже этого значения.")]
        [SerializeField, Range(0f, 100f)]
        private float hangoverTriggerAlcoholLevel = 3f;

        [SerializeField, Range(0f, 100f)]
        private float hangoverPotential;

        private GameTimeSystem timeSystem;
        private bool timeSubscribed;

        public float AlcoholLevel => alcoholLevel;
        public float AlcoholLevel01 => alcoholLevel / 100f;
        public float HangoverPotential => hangoverPotential;
        public bool IsIntoxicated => alcoholLevel > 0.01f;

        public event Action<float> AlcoholLevelChanged;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            RegisterInstance();
            ResolveReferences();
            TryBindTime();
        }

        private void Update()
        {
            if (!timeSubscribed)
                TryBindTime();
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            UnbindTime();
        }

        private void OnDestroy()
        {
            UnbindTime();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void RegisterInstance()
        {
            if (Instance == null ||
                Instance == this)
            {
                Instance = this;
                return;
            }

            // Не уничтожаем второй компонент автоматически:
            // это мог бы быть временный объект сцены/префаба.
            // Но оставляем первый зарегистрированный экземпляр
            // единственным источником для ConsumableState.
#if UNITY_EDITOR
            Debug.LogWarning(
                "PlayerAlcoholSystem: найден второй экземпляр. " +
                "ConsumableState будет использовать первый зарегистрированный PlayerAlcoholSystem.",
                this);
#endif
        }

        public void Configure(
            PlayerAddictionSystem addictionSystem,
            PlayerHangoverSystem hangoverSystem)
        {
            addiction = addictionSystem;
            hangover = hangoverSystem;
        }

        public void Drink(float alcoholDose)
        {
            alcoholDose =
                Mathf.Max(0f, alcoholDose);

            if (alcoholDose <= 0f)
                return;

            ResolveReferences();
            TryBindTime();

            // Игровая механика: употребление алкоголя полностью
            // снимает текущее похмелье.
            if (hangover != null &&
                hangover.IsActive)
            {
                hangover.RelieveWithAlcohol();

                // Старое похмелье считается завершённым.
                // Новая выпивка формирует новый потенциальный цикл.
                hangoverPotential = 0f;
            }

            SetAlcoholLevel(
                alcoholLevel + alcoholDose);

            hangoverPotential =
                Mathf.Clamp(
                    hangoverPotential +
                    alcoholDose *
                    hangoverPotentialPerAlcoholUnit,
                    0f,
                    100f);

            if (addiction != null)
            {
                // Нормализуем условную дозу для роста зависимости.
                float dependenceDose =
                    Mathf.Max(
                        0.1f,
                        alcoholDose / 10f);

                addiction.RegisterAlcoholUse(
                    dependenceDose);
            }
        }

        public void SetAlcoholLevel(float value)
        {
            value =
                Mathf.Clamp(value, 0f, 100f);

            if (Mathf.Approximately(
                    value,
                    alcoholLevel))
            {
                return;
            }

            alcoholLevel = value;
            AlcoholLevelChanged?.Invoke(
                alcoholLevel);
        }

        private void HandleGameMinutesAdvanced(float minutes)
        {
            if (minutes <= 0f)
                return;

            if (alcoholLevel <= 0f)
                return;

            float previous = alcoholLevel;
            float hours = minutes / 60f;

            SetAlcoholLevel(
                alcoholLevel -
                metabolismPerGameHour * hours);

            bool crossedTrigger =
                previous >
                    hangoverTriggerAlcoholLevel &&
                alcoholLevel <=
                    hangoverTriggerAlcoholLevel;

            if (!crossedTrigger)
                return;

            if (hangoverPotential <
                minimumHangoverPotential)
            {
                hangoverPotential = 0f;
                return;
            }

            if (hangover != null)
            {
                hangover.Begin(
                    hangoverPotential);
            }

            hangoverPotential = 0f;
        }

        private void ResolveReferences()
        {
            if (addiction == null)
            {
                addiction =
                    GetComponent<
                        PlayerAddictionSystem>();
            }

            if (hangover == null)
            {
                hangover =
                    GetComponent<
                        PlayerHangoverSystem>();
            }
        }

        private void TryBindTime()
        {
            GameTimeSystem instance =
                GameTimeSystem.Instance;

            if (instance == null)
                return;

            if (timeSystem == instance &&
                timeSubscribed)
            {
                return;
            }

            UnbindTime();

            timeSystem = instance;
            timeSystem.GameMinutesAdvanced +=
                HandleGameMinutesAdvanced;

            timeSubscribed = true;
        }

        private void UnbindTime()
        {
            if (timeSystem != null &&
                timeSubscribed)
            {
                timeSystem.GameMinutesAdvanced -=
                    HandleGameMinutesAdvanced;
            }

            timeSubscribed = false;
            timeSystem = null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            alcoholLevel =
                Mathf.Clamp(
                    alcoholLevel,
                    0f,
                    100f);

            hangoverPotential =
                Mathf.Clamp(
                    hangoverPotential,
                    0f,
                    100f);
        }
#endif
    }
}

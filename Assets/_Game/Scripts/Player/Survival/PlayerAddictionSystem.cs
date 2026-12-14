using System;
using UnityEngine;

namespace Game.Player.Survival
{
    [DisallowMultipleComponent]
    public sealed class PlayerAddictionSystem : MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField]
        private PlayerNeedsSystem needs;

        [Header("Никотиновая зависимость")]
        [SerializeField, Range(0f, 100f)]
        private float nicotineDependence;

        [SerializeField, Range(0f, 100f)]
        private float smokingFrequency;

        [Tooltip("Базовый прирост зависимости за одну условную дозу.")]
        [SerializeField, Min(0f)]
        private float nicotineBaseDependenceGain = 0.30f;

        [Tooltip("Дополнительный прирост зависимости при частом курении.")]
        [SerializeField, Min(0f)]
        private float nicotineFrequencyDependenceGain = 1.20f;

        [SerializeField, Min(0f)]
        private float smokingFrequencyGainPerUse = 12f;

        [SerializeField, Min(0f)]
        private float smokingFrequencyDecayPerGameHour = 5f;

        [SerializeField, Min(0f)]
        private float nicotineDependenceDecayPerGameHour = 0.10f;

        [SerializeField, Min(0f)]
        private float nicotineDependenceDecayDelayHours = 10f;

        [Tooltip("Через сколько игровых часов без никотина начинается рост стресса.")]
        [SerializeField, Min(0f)]
        private float nicotineWithdrawalDelayHours = 2f;

        [Tooltip("Через сколько часов после начала абстиненции её сила достигает максимума.")]
        [SerializeField, Min(0.01f)]
        private float nicotineWithdrawalRampHours = 4f;

        [Tooltip("Максимальный стресс в игровой час при зависимости 100.")]
        [SerializeField, Min(0f)]
        private float nicotineStressPerGameHour = 2.2f;

        [Header("Алкогольная зависимость")]
        [SerializeField, Range(0f, 100f)]
        private float alcoholDependence;

        [SerializeField, Range(0f, 100f)]
        private float alcoholFrequency;

        [SerializeField, Min(0f)]
        private float alcoholBaseDependenceGain = 0.20f;

        [SerializeField, Min(0f)]
        private float alcoholFrequencyDependenceGain = 1.10f;

        [SerializeField, Min(0f)]
        private float alcoholFrequencyGainPerUse = 8f;

        [SerializeField, Min(0f)]
        private float alcoholFrequencyDecayPerGameHour = 2.5f;

        [SerializeField, Min(0f)]
        private float alcoholDependenceDecayPerGameHour = 0.06f;

        [SerializeField, Min(0f)]
        private float alcoholDependenceDecayDelayHours = 24f;

        [Tooltip("Через сколько игровых часов без алкоголя начинается зависимый рост стресса.")]
        [SerializeField, Min(0f)]
        private float alcoholWithdrawalDelayHours = 8f;

        [SerializeField, Min(0.01f)]
        private float alcoholWithdrawalRampHours = 12f;

        [SerializeField, Min(0f)]
        private float alcoholStressPerGameHour = 2.8f;

        private GameTimeSystem timeSystem;
        private bool timeSubscribed;

        private double lastNicotineUseMinutes = -1d;
        private double lastAlcoholUseMinutes = -1d;

        private float currentNicotineWithdrawal;
        private float currentAlcoholWithdrawal;

        public PlayerNeedsSystem Needs => needs;
        public float NicotineDependence => nicotineDependence;
        public float AlcoholDependence => alcoholDependence;
        public float SmokingFrequency => smokingFrequency;
        public float AlcoholFrequency => alcoholFrequency;
        public float NicotineWithdrawal => currentNicotineWithdrawal;
        public float AlcoholWithdrawal => currentAlcoholWithdrawal;

        public event Action DependenceChanged;
        public event Action WithdrawalChanged;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            TryBindTime();
        }

        private void Start()
        {
            TryBindTime();

            if (timeSystem != null)
            {
                double now = timeSystem.TotalGameMinutes;

                if (lastNicotineUseMinutes < 0d)
                    lastNicotineUseMinutes = now;

                if (lastAlcoholUseMinutes < 0d)
                    lastAlcoholUseMinutes = now;
            }
        }

        private void Update()
        {
            ResolveReferences();

            if (!timeSubscribed)
                TryBindTime();
        }

        private void OnDisable()
        {
            UnbindTime();
        }

        public void Configure(PlayerNeedsSystem playerNeeds)
        {
            needs = playerNeeds;
        }

        public void RegisterNicotineUse(float dose = 1f)
        {
            dose = Mathf.Max(0f, dose);

            if (dose <= 0f)
                return;

            ResolveReferences();
            TryBindTime();

            smokingFrequency = Mathf.Clamp(
                smokingFrequency +
                smokingFrequencyGainPerUse * dose,
                0f,
                100f);

            float frequency01 =
                smokingFrequency / 100f;

            float gain =
                dose *
                (nicotineBaseDependenceGain +
                 nicotineFrequencyDependenceGain *
                 frequency01);

            nicotineDependence =
                Mathf.Clamp(
                    nicotineDependence + gain,
                    0f,
                    100f);

            lastNicotineUseMinutes = GetNowMinutes();
            currentNicotineWithdrawal = 0f;

            DependenceChanged?.Invoke();
            WithdrawalChanged?.Invoke();
        }

        public void RegisterAlcoholUse(float dose = 1f)
        {
            dose = Mathf.Max(0f, dose);

            if (dose <= 0f)
                return;

            ResolveReferences();
            TryBindTime();

            alcoholFrequency = Mathf.Clamp(
                alcoholFrequency +
                alcoholFrequencyGainPerUse * dose,
                0f,
                100f);

            float frequency01 =
                alcoholFrequency / 100f;

            float gain =
                dose *
                (alcoholBaseDependenceGain +
                 alcoholFrequencyDependenceGain *
                 frequency01);

            alcoholDependence =
                Mathf.Clamp(
                    alcoholDependence + gain,
                    0f,
                    100f);

            lastAlcoholUseMinutes = GetNowMinutes();
            currentAlcoholWithdrawal = 0f;

            DependenceChanged?.Invoke();
            WithdrawalChanged?.Invoke();
        }

        private void HandleGameMinutesAdvanced(float minutes)
        {
            if (minutes <= 0f)
                return;

            ResolveReferences();

            float hours = minutes / 60f;

            float oldNicotineDependence = nicotineDependence;
            float oldAlcoholDependence = alcoholDependence;
            float oldSmokingFrequency = smokingFrequency;
            float oldAlcoholFrequency = alcoholFrequency;
            float oldNicotineWithdrawal = currentNicotineWithdrawal;
            float oldAlcoholWithdrawal = currentAlcoholWithdrawal;

            smokingFrequency =
                Mathf.MoveTowards(
                    smokingFrequency,
                    0f,
                    smokingFrequencyDecayPerGameHour * hours);

            alcoholFrequency =
                Mathf.MoveTowards(
                    alcoholFrequency,
                    0f,
                    alcoholFrequencyDecayPerGameHour * hours);

            double now = GetNowMinutes();

            float nicotineHoursSinceUse =
                HoursSince(now, lastNicotineUseMinutes);

            float alcoholHoursSinceUse =
                HoursSince(now, lastAlcoholUseMinutes);

            if (nicotineHoursSinceUse >=
                nicotineDependenceDecayDelayHours)
            {
                nicotineDependence =
                    Mathf.MoveTowards(
                        nicotineDependence,
                        0f,
                        nicotineDependenceDecayPerGameHour * hours);
            }

            if (alcoholHoursSinceUse >=
                alcoholDependenceDecayDelayHours)
            {
                alcoholDependence =
                    Mathf.MoveTowards(
                        alcoholDependence,
                        0f,
                        alcoholDependenceDecayPerGameHour * hours);
            }

            currentNicotineWithdrawal =
                CalculateWithdrawal(
                    nicotineHoursSinceUse,
                    nicotineWithdrawalDelayHours,
                    nicotineWithdrawalRampHours);

            currentAlcoholWithdrawal =
                CalculateWithdrawal(
                    alcoholHoursSinceUse,
                    alcoholWithdrawalDelayHours,
                    alcoholWithdrawalRampHours);

            ApplyWithdrawalStress(hours);

            if (!Mathf.Approximately(oldNicotineDependence, nicotineDependence) ||
                !Mathf.Approximately(oldAlcoholDependence, alcoholDependence) ||
                !Mathf.Approximately(oldSmokingFrequency, smokingFrequency) ||
                !Mathf.Approximately(oldAlcoholFrequency, alcoholFrequency))
            {
                DependenceChanged?.Invoke();
            }

            if (!Mathf.Approximately(oldNicotineWithdrawal, currentNicotineWithdrawal) ||
                !Mathf.Approximately(oldAlcoholWithdrawal, currentAlcoholWithdrawal))
            {
                WithdrawalChanged?.Invoke();
            }
        }

        private void ApplyWithdrawalStress(float hours)
        {
            if (needs == null || needs.IsDead || hours <= 0f)
                return;

            float nicotineStress =
                nicotineStressPerGameHour *
                (nicotineDependence / 100f) *
                currentNicotineWithdrawal *
                hours;

            float alcoholStress =
                alcoholStressPerGameHour *
                (alcoholDependence / 100f) *
                currentAlcoholWithdrawal *
                hours;

            needs.AddStress(
                nicotineStress +
                alcoholStress);
        }

        private static float CalculateWithdrawal(
            float hoursSinceUse,
            float delayHours,
            float rampHours)
        {
            if (hoursSinceUse <= delayHours)
                return 0f;

            return Mathf.Clamp01(
                (hoursSinceUse - delayHours) /
                Mathf.Max(0.01f, rampHours));
        }

        private static float HoursSince(
            double nowMinutes,
            double lastUseMinutes)
        {
            if (lastUseMinutes < 0d)
                return 0f;

            return Mathf.Max(
                0f,
                (float)((nowMinutes - lastUseMinutes) / 60d));
        }

        private double GetNowMinutes()
        {
            return timeSystem != null
                ? timeSystem.TotalGameMinutes
                : 0d;
        }

        private void ResolveReferences()
        {
            if (needs == null)
            {
                needs = PlayerNeedsSystem.Instance;

                if (needs == null)
                    needs = FindAnyObjectByType<PlayerNeedsSystem>();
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
            nicotineDependence =
                Mathf.Clamp(nicotineDependence, 0f, 100f);

            smokingFrequency =
                Mathf.Clamp(smokingFrequency, 0f, 100f);

            alcoholDependence =
                Mathf.Clamp(alcoholDependence, 0f, 100f);

            alcoholFrequency =
                Mathf.Clamp(alcoholFrequency, 0f, 100f);
        }
#endif
    }
}

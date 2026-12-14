using System;
using UnityEngine;

namespace Game.Player.Survival
{
    [DisallowMultipleComponent]
    public sealed class PlayerHangoverSystem : MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField]
        private PlayerNeedsSystem needs;

        [Header("Состояние")]
        [SerializeField, Range(0f, 100f)]
        private float severity;

        [Header("Восстановление")]
        [SerializeField, Min(0f)]
        private float recoveryPerGameHour = 9f;

        [Header("Влияние в игровой час при Severity = 100")]
        [SerializeField, Min(0f)]
        private float stressPerGameHour = 2.5f;

        [SerializeField, Min(0f)]
        private float thirstPerGameHour = 4f;

        [SerializeField, Min(0f)]
        private float fatiguePerGameHour = 2f;

        private GameTimeSystem timeSystem;
        private bool timeSubscribed;

        public PlayerNeedsSystem Needs => needs;
        public float Severity => severity;
        public float Severity01 => severity / 100f;
        public bool IsActive => severity > 0.01f;

        public event Action<float> SeverityChanged;
        public event Action Started;
        public event Action Ended;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            TryBindTime();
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

        public void Begin(float newSeverity)
        {
            newSeverity =
                Mathf.Clamp(newSeverity, 0f, 100f);

            if (newSeverity <= 0f)
                return;

            bool wasActive = IsActive;

            severity =
                Mathf.Max(
                    severity,
                    newSeverity);

            SeverityChanged?.Invoke(severity);

            if (!wasActive && IsActive)
                Started?.Invoke();
        }

        public void RelieveWithAlcohol()
        {
            if (!IsActive)
                return;

            SetSeverity(0f);
        }

        public void SetSeverity(float value)
        {
            value = Mathf.Clamp(value, 0f, 100f);

            bool wasActive = IsActive;

            if (Mathf.Approximately(severity, value))
                return;

            severity = value;
            SeverityChanged?.Invoke(severity);

            if (wasActive && !IsActive)
                Ended?.Invoke();

            if (!wasActive && IsActive)
                Started?.Invoke();
        }

        private void HandleGameMinutesAdvanced(float minutes)
        {
            if (minutes <= 0f || !IsActive)
                return;

            ResolveReferences();

            float hours = minutes / 60f;
            float severity01 = Severity01;

            if (needs != null && !needs.IsDead)
            {
                needs.AddStress(
                    stressPerGameHour *
                    severity01 *
                    hours);

                needs.AddThirst(
                    thirstPerGameHour *
                    severity01 *
                    hours);

                needs.AddFatigue(
                    fatiguePerGameHour *
                    severity01 *
                    hours);
            }

            SetSeverity(
                severity -
                recoveryPerGameHour * hours);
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
    }
}

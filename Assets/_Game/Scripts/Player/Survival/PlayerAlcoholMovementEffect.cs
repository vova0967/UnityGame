using UnityEngine;

namespace Game.Player.Survival
{
    /// <summary>
    /// Добавляет короткие непредсказуемые боковые смещения движения
    /// при опьянении. Не заменяет основной контроллер персонажа.
    /// Работает отдельным CharacterController.Move в LateUpdate.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public sealed class PlayerAlcoholMovementEffect : MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField]
        private PlayerAlcoholSystem alcohol;

        [SerializeField]
        private CharacterController characterController;

        [Header("Активация")]
        [Tooltip("Ниже этого AlcoholLevel шатание движения отсутствует.")]
        [SerializeField, Range(0f, 100f)]
        private float minimumAlcoholLevel = 12f;

        [Tooltip("Шатание применяется только когда игрок действительно движется.")]
        [SerializeField, Min(0f)]
        private float minimumHorizontalSpeed = 0.15f;

        [Tooltip("Не применять шатание в воздухе.")]
        [SerializeField]
        private bool groundedOnly = true;

        [Header("Интервал между шатаниями")]
        [Tooltip("Интервал при слабом опьянении около порога.")]
        [SerializeField]
        private Vector2 lowAlcoholInterval = new Vector2(8f, 15f);

        [Tooltip("Интервал при AlcoholLevel = 100.")]
        [SerializeField]
        private Vector2 highAlcoholInterval = new Vector2(1.4f, 3.5f);

        [Header("Длительность одного смещения")]
        [SerializeField]
        private Vector2 lowAlcoholDuration = new Vector2(0.18f, 0.32f);

        [SerializeField]
        private Vector2 highAlcoholDuration = new Vector2(0.35f, 0.75f);

        [Header("Сила")]
        [Tooltip(
            "Максимальная боковая скорость как доля от текущей скорости игрока. " +
            "0.5 = боковой рывок до половины текущей скорости."
        )]
        [SerializeField, Range(0f, 1.5f)]
        private float maximumSideVelocityRatio = 0.52f;

        [Tooltip("Случайный множитель силы каждого отдельного шатания.")]
        [SerializeField]
        private Vector2 randomStrengthRange = new Vector2(0.65f, 1f);

        [Header("Форма рывка")]
        [Tooltip(
            "Доля длительности, за которую боковой рывок быстро набирает полную силу. " +
            "После этого плавно затухает."
        )]
        [SerializeField, Range(0.02f, 0.5f)]
        private float attackFraction = 0.14f;

        [Header("Runtime")]
        [SerializeField]
        private bool isStaggering;

        [SerializeField, Range(-1f, 1f)]
        private float currentSide;

        [SerializeField, Range(0f, 1f)]
        private float currentEnvelope;

        [SerializeField, Range(0f, 1f)]
        private float currentAlcoholStrength;

        private float nextStaggerTime;
        private float staggerStartTime;
        private float staggerDuration;
        private float staggerSideSign;
        private float staggerStrengthMultiplier = 1f;
        private bool scheduleInitialized;
        private TestCharecterController motor;

        public bool IsStaggering => isStaggering;
        public float CurrentSide => currentSide;
        public float CurrentEnvelope => currentEnvelope;
        public float CurrentAlcoholStrength => currentAlcoholStrength;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            if (characterController) motor = characterController.GetComponent<TestCharecterController>();
            ResetSchedule();
        }

        private void LateUpdate()
        {
            ResolveReferences();

            if (alcohol == null || !characterController || !characterController.enabled ||
                (motor && !motor.isActiveAndEnabled) || Time.deltaTime <= 0f)
            {
                StopStagger();
                return;
            }

            float alcoholLevel =
                Mathf.Clamp(
                    alcohol.AlcoholLevel,
                    0f,
                    100f);

            currentAlcoholStrength =
                CalculateAlcoholStrength(
                    alcoholLevel);

            if (currentAlcoholStrength <= 0f)
            {
                StopStagger();
                scheduleInitialized = false;
                return;
            }

            if (groundedOnly &&
                !characterController.isGrounded)
            {
                currentEnvelope = 0f;
                currentSide = 0f;
                return;
            }

            Vector3 horizontalVelocity =
                characterController.velocity;

            horizontalVelocity.y = 0f;

            float horizontalSpeed =
                horizontalVelocity.magnitude;

            if (horizontalSpeed <
                minimumHorizontalSpeed)
            {
                // Пока игрок стоит, не запускаем новый рывок.
                // Уже начавшийся рывок также не двигает стоящего игрока.
                currentEnvelope = 0f;
                currentSide = 0f;
                return;
            }

            if (!scheduleInitialized)
            {
                ScheduleNextStagger(
                    currentAlcoholStrength);

                scheduleInitialized = true;
            }

            float now =
                Time.unscaledTime;

            if (!isStaggering &&
                now >= nextStaggerTime)
            {
                BeginRandomStagger(
                    currentAlcoholStrength);
            }

            if (!isStaggering)
            {
                currentEnvelope = 0f;
                currentSide = 0f;
                return;
            }

            float elapsed =
                now - staggerStartTime;

            float normalized =
                staggerDuration > 0f
                    ? Mathf.Clamp01(
                        elapsed /
                        staggerDuration)
                    : 1f;

            if (normalized >= 1f)
            {
                FinishStagger(
                    currentAlcoholStrength);

                return;
            }

            float envelope =
                EvaluateEnvelope(
                    normalized);

            currentEnvelope = envelope;

            float sideAmount =
                staggerSideSign *
                staggerStrengthMultiplier *
                currentAlcoholStrength *
                envelope;

            currentSide = sideAmount;

            Vector3 moveDirection =
                horizontalVelocity.normalized;

            Vector3 sideDirection =
                Vector3.Cross(
                    Vector3.up,
                    moveDirection);

            if (sideDirection.sqrMagnitude <=
                0.0001f)
            {
                return;
            }

            sideDirection.Normalize();

            float sideVelocity =
                horizontalSpeed *
                maximumSideVelocityRatio *
                sideAmount;

            Vector3 extraDisplacement =
                sideDirection *
                sideVelocity *
                Time.deltaTime;

            characterController.Move(
                extraDisplacement);
        }

        /// <summary>
        /// Принудительно запускает шатание для теста.
        /// Видно только если персонаж движется.
        /// </summary>
        public void ForceStagger(float strength = 1f)
        {
            ResolveReferences();

            float clampedStrength =
                Mathf.Clamp01(strength);

            isStaggering = true;
            staggerStartTime =
                Time.unscaledTime;

            staggerDuration =
                Mathf.Lerp(
                    Mathf.Max(
                        0.08f,
                        lowAlcoholDuration.y),
                    Mathf.Max(
                        0.08f,
                        highAlcoholDuration.y),
                    clampedStrength);

            staggerSideSign =
                Random.value < 0.5f
                    ? -1f
                    : 1f;

            staggerStrengthMultiplier =
                Mathf.Lerp(
                    Mathf.Max(
                        0f,
                        randomStrengthRange.x),
                    Mathf.Max(
                        randomStrengthRange.x,
                        randomStrengthRange.y),
                    Random.value);

            currentAlcoholStrength =
                Mathf.Max(
                    currentAlcoholStrength,
                    clampedStrength);

            scheduleInitialized = true;
        }

        public void Configure(
            PlayerAlcoholSystem alcoholSystem,
            CharacterController controller)
        {
            alcohol = alcoholSystem;
            characterController = controller;
            motor = controller ? controller.GetComponent<TestCharecterController>() : null;
            ResetSchedule();
        }

        private void BeginRandomStagger(
            float alcoholStrength)
        {
            isStaggering = true;

            staggerStartTime =
                Time.unscaledTime;

            Vector2 durationRange =
                LerpRange(
                    lowAlcoholDuration,
                    highAlcoholDuration,
                    alcoholStrength);

            staggerDuration =
                Random.Range(
                    Mathf.Max(
                        0.05f,
                        Mathf.Min(
                            durationRange.x,
                            durationRange.y)),
                    Mathf.Max(
                        0.05f,
                        Mathf.Max(
                            durationRange.x,
                            durationRange.y)));

            staggerSideSign =
                Random.value < 0.5f
                    ? -1f
                    : 1f;

            float minStrength =
                Mathf.Max(
                    0f,
                    Mathf.Min(
                        randomStrengthRange.x,
                        randomStrengthRange.y));

            float maxStrength =
                Mathf.Max(
                    minStrength,
                    Mathf.Max(
                        randomStrengthRange.x,
                        randomStrengthRange.y));

            staggerStrengthMultiplier =
                Random.Range(
                    minStrength,
                    maxStrength);
        }

        private void FinishStagger(
            float alcoholStrength)
        {
            StopStagger();
            ScheduleNextStagger(
                alcoholStrength);
        }

        private void StopStagger()
        {
            isStaggering = false;
            currentEnvelope = 0f;
            currentSide = 0f;
        }

        private void ResetSchedule()
        {
            StopStagger();
            scheduleInitialized = false;
            nextStaggerTime = 0f;
        }

        private void ScheduleNextStagger(
            float alcoholStrength)
        {
            Vector2 interval =
                LerpRange(
                    lowAlcoholInterval,
                    highAlcoholInterval,
                    alcoholStrength);

            float minInterval =
                Mathf.Max(
                    0.05f,
                    Mathf.Min(
                        interval.x,
                        interval.y));

            float maxInterval =
                Mathf.Max(
                    minInterval,
                    Mathf.Max(
                        interval.x,
                        interval.y));

            nextStaggerTime =
                Time.unscaledTime +
                Random.Range(
                    minInterval,
                    maxInterval);
        }

        private float CalculateAlcoholStrength(
            float alcoholLevel)
        {
            if (alcoholLevel <=
                minimumAlcoholLevel)
            {
                return 0f;
            }

            float linear =
                Mathf.InverseLerp(
                    minimumAlcoholLevel,
                    100f,
                    alcoholLevel);

            // SmoothStep:
            // слабое опьянение почти не влияет,
            // сильное быстро повышает выраженность эффекта.
            return
                linear *
                linear *
                (3f - 2f * linear);
        }

        private float EvaluateEnvelope(
            float normalizedTime)
        {
            float attack =
                Mathf.Clamp(
                    attackFraction,
                    0.02f,
                    0.5f);

            if (normalizedTime <= attack)
            {
                return Mathf.Clamp01(
                    normalizedTime /
                    attack);
            }

            float releaseT =
                Mathf.InverseLerp(
                    attack,
                    1f,
                    normalizedTime);

            // Быстрый удар и более плавное возвращение.
            float release =
                1f - releaseT;

            return
                release *
                release *
                (3f - 2f * release);
        }

        private static Vector2 LerpRange(
            Vector2 a,
            Vector2 b,
            float t)
        {
            t = Mathf.Clamp01(t);

            return new Vector2(
                Mathf.Lerp(
                    a.x,
                    b.x,
                    t),
                Mathf.Lerp(
                    a.y,
                    b.y,
                    t));
        }

        private void ResolveReferences()
        {
            if (alcohol == null)
            {
                alcohol =
                    GetComponent<
                        PlayerAlcoholSystem>();
            }

            if (characterController == null)
            {
                characterController =
                    GetComponent<
                        CharacterController>();
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            minimumAlcoholLevel =
                Mathf.Clamp(
                    minimumAlcoholLevel,
                    0f,
                    100f);

            minimumHorizontalSpeed =
                Mathf.Max(
                    0f,
                    minimumHorizontalSpeed);

            maximumSideVelocityRatio =
                Mathf.Max(
                    0f,
                    maximumSideVelocityRatio);

            attackFraction =
                Mathf.Clamp(
                    attackFraction,
                    0.02f,
                    0.5f);
        }
#endif
    }
}

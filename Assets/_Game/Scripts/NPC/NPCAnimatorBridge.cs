using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Универсальный мост между NavMeshAgent / NPCBrainController и Animator.
///
/// Поддерживает как обычное движение NavMeshAgent, так и ручное
/// перемещение Transform во время NavMeshLink / специальных переходов.
///
/// Параметры Animator по умолчанию:
/// Speed      (float)
/// IsMoving   (bool)
/// Activity   (int)
/// AtActivity (bool)
/// BrainState (int)
///
/// Любой параметр можно отключить, оставив его имя пустым.
/// Если параметра нет в Animator Controller, ошибок не будет.
/// </summary>
[DisallowMultipleComponent]
public sealed class NPCAnimatorBridge :
    MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField]
    private NavMeshAgent agent;

    [SerializeField]
    private NPCBrainController brain;

    [SerializeField]
    private Animator animator;

    [Header("Движение")]
    [SerializeField]
    private string speedParameter =
        "Speed";

    [SerializeField]
    private string movingParameter =
        "IsMoving";

    [SerializeField, Min(0.01f)]
    private float speedDampTime =
        0.12f;

    [Tooltip(
        "Минимальная фактическая скорость Transform, " +
        "после которой NPC считается движущимся."
    )]
    [SerializeField, Min(0f)]
    private float transformMovingThreshold =
        0.03f;

    [Tooltip(
        "Игнорировать слишком большие скачки Transform как телепорт, " +
        "чтобы после Warp/смены сцены не запускалась Walk-анимация."
    )]
    [SerializeField, Min(0.1f)]
    private float teleportSpeedThreshold =
        25f;

    [Header("Универсальное состояние NPC")]
    [SerializeField]
    private string activityParameter =
        "Activity";

    [SerializeField]
    private string atActivityParameter =
        "AtActivity";

    [SerializeField]
    private string brainStateParameter =
        "BrainState";

    [Header("Runtime Debug")]
    [SerializeField]
    private float agentSpeed;

    [SerializeField]
    private float transformSpeed;

    [SerializeField]
    private float effectiveSpeed;

    [SerializeField]
    private bool movingByTransform;

    private int speedHash;
    private int movingHash;
    private int activityHash;
    private int atActivityHash;
    private int brainStateHash;

    private bool hasSpeedParameter;
    private bool hasMovingParameter;
    private bool hasActivityParameter;
    private bool hasAtActivityParameter;
    private bool hasBrainStateParameter;

    private Vector3 previousPosition;
    private bool hasPreviousPosition;

    private void Awake()
    {
        ResolveReferences();
        CacheParameters();
        ResetTransformTracking();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CacheParameters();
        ResetTransformTracking();
        ApplyBrainState();
    }

    private void OnDisable()
    {
        hasPreviousPosition = false;
    }

    private void Update()
    {
        ResolveReferences();
        if (animator && !animator.isActiveAndEnabled)
        {
            ResetTransformTracking();
            return;
        }

        UpdateMovementParameters();
        ApplyBrainState();
    }

    private void UpdateMovementParameters()
    {
        if (animator == null)
        {
            TrackCurrentPosition();
            return;
        }

        Vector3 velocity = agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh
            ? agent.velocity : Vector3.zero;
        velocity.y = 0f;
        agentSpeed = velocity.magnitude;

        transformSpeed =
            CalculateTransformSpeed();

        /*
         * Во время обычного движения NavMeshAgent даёт корректную velocity.
         * Во время ручного прохода NavMeshLink velocity может быть 0,
         * хотя Transform реально движется.
         */
        effectiveSpeed =
            Mathf.Max(
                agentSpeed,
                transformSpeed);

        movingByTransform =
            transformSpeed >
            agentSpeed +
            0.01f;

        if (hasSpeedParameter)
        {
            animator.SetFloat(
                speedHash,
                effectiveSpeed,
                speedDampTime,
                Time.deltaTime);
        }

        if (hasMovingParameter)
        {
            bool isMoving =
                effectiveSpeed >
                Mathf.Max(
                    0f,
                    transformMovingThreshold);

            animator.SetBool(
                movingHash,
                isMoving);
        }
    }

    private float CalculateTransformSpeed()
    {
        Vector3 currentPosition =
            transform.position;

        if (!hasPreviousPosition)
        {
            previousPosition =
                currentPosition;

            hasPreviousPosition =
                true;

            return 0f;
        }

        float deltaTime =
            Time.deltaTime;

        if (deltaTime <=
            0.000001f)
        {
            previousPosition =
                currentPosition;

            return 0f;
        }

        Vector3 delta =
            currentPosition -
            previousPosition;

        previousPosition =
            currentPosition;

        /*
         * Для анимации шага нужна скорость по плоскости.
         * Изменение высоты на лестницах/линках не должно само по себе
         * запускать ходьбу.
         */
        delta.y = 0f;

        float speed =
            delta.magnitude /
            deltaTime;

        /*
         * Warp/NavMesh.SamplePosition/телепорт не считаем движением.
         */
        if (speed >
            Mathf.Max(
                0.1f,
                teleportSpeedThreshold))
        {
            return 0f;
        }

        return speed;
    }

    private void TrackCurrentPosition()
    {
        previousPosition =
            transform.position;

        hasPreviousPosition =
            true;
    }

    private void ResetTransformTracking()
    {
        previousPosition =
            transform.position;

        hasPreviousPosition =
            true;

        agentSpeed = 0f;
        transformSpeed = 0f;
        effectiveSpeed = 0f;
        movingByTransform = false;
    }

    private void ApplyBrainState()
    {
        if (brain == null ||
            animator == null)
        {
            return;
        }

        if (hasActivityParameter)
        {
            animator.SetInteger(
                activityHash,
                (int)brain.CurrentActivity);
        }

        if (hasAtActivityParameter)
        {
            animator.SetBool(
                atActivityHash,
                brain.State ==
                    NPCBrainState.AtActivity);
        }

        if (hasBrainStateParameter)
        {
            animator.SetInteger(
                brainStateHash,
                (int)brain.State);
        }
    }

    private void ResolveReferences()
    {
        if (agent == null)
        {
            agent =
                GetComponent<
                    NavMeshAgent>();
        }

        if (brain == null)
        {
            brain =
                GetComponent<
                    NPCBrainController>();
        }

        if (animator == null)
        {
            animator =
                GetComponentInChildren<
                    Animator>();
        }
    }

    private void CacheParameters()
    {
        if (animator == null)
        {
            hasSpeedParameter = false;
            hasMovingParameter = false;
            hasActivityParameter = false;
            hasAtActivityParameter = false;
            hasBrainStateParameter = false;
            return;
        }

        speedHash =
            Animator.StringToHash(
                speedParameter ??
                string.Empty);

        movingHash =
            Animator.StringToHash(
                movingParameter ??
                string.Empty);

        activityHash =
            Animator.StringToHash(
                activityParameter ??
                string.Empty);

        atActivityHash =
            Animator.StringToHash(
                atActivityParameter ??
                string.Empty);

        brainStateHash =
            Animator.StringToHash(
                brainStateParameter ??
                string.Empty);

        hasSpeedParameter =
            HasParameter(
                speedParameter,
                AnimatorControllerParameterType.Float);

        hasMovingParameter =
            HasParameter(
                movingParameter,
                AnimatorControllerParameterType.Bool);

        hasActivityParameter =
            HasParameter(
                activityParameter,
                AnimatorControllerParameterType.Int);

        hasAtActivityParameter =
            HasParameter(
                atActivityParameter,
                AnimatorControllerParameterType.Bool);

        hasBrainStateParameter =
            HasParameter(
                brainStateParameter,
                AnimatorControllerParameterType.Int);
    }

    private bool HasParameter(
        string parameterName,
        AnimatorControllerParameterType type)
    {
        if (animator == null ||
            string.IsNullOrWhiteSpace(
                parameterName))
        {
            return false;
        }

        int expectedHash =
            Animator.StringToHash(
                parameterName);

        AnimatorControllerParameter[]
            parameters =
                animator.parameters;

        for (int i = 0;
             i < parameters.Length;
             i++)
        {
            AnimatorControllerParameter parameter =
                parameters[i];

            if (parameter.type == type &&
                parameter.nameHash ==
                expectedHash)
            {
                return true;
            }
        }

        return false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        speedDampTime =
            Mathf.Max(
                0.01f,
                speedDampTime);

        transformMovingThreshold =
            Mathf.Max(
                0f,
                transformMovingThreshold);

        teleportSpeedThreshold =
            Mathf.Max(
                0.1f,
                teleportSpeedThreshold);
    }
#endif
}

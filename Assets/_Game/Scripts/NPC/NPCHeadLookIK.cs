using UnityEngine;

/// <summary>
/// Универсальный IK-взгляд головы NPC.
///
/// ВАЖНО:
/// Этот компонент должен находиться НА ТОМ ЖЕ GameObject,
/// что и Animator, потому что Unity вызывает OnAnimatorIK
/// на объекте Animator.
///
/// Требования:
/// - Rig Import Settings = Humanoid;
/// - у Animator должен быть валидный Avatar;
/// - на используемом Animator Layer должен быть включён IK Pass.
///
/// Компонент не вращает корень NPC и не трогает NavMeshAgent.
/// Поворот выполняется только средствами Mecanim LookAt IK.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class NPCHeadLookIK :
    MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField]
    private Animator animator;

    [SerializeField]
    private Transform lookTarget;

    [Header("Точка взгляда")]
    [Tooltip(
        "Дополнительное смещение относительно Look Target в мировых осях. " +
        "Для камеры игрока обычно оставьте 0,0,0."
    )]
    [SerializeField]
    private Vector3 targetWorldOffset;

    [Header("Вес IK")]
    [SerializeField, Range(0f, 1f)]
    private float maximumWeight =
        1f;

    [Tooltip(
        "Вес корпуса. Для взгляда только головой оставляем 0."
    )]
    [SerializeField, Range(0f, 1f)]
    private float bodyWeight =
        0f;

    [SerializeField, Range(0f, 1f)]
    private float headWeight =
        1f;

    [Tooltip(
        "Вес глаз. 0 = вращается только голова/шея."
    )]
    [SerializeField, Range(0f, 1f)]
    private float eyesWeight =
        0f;

    [Tooltip(
        "Ограничение экстремального поворота. " +
        "Чем ближе к 1, тем сильнее ограничен взгляд."
    )]
    [SerializeField, Range(0f, 1f)]
    private float clampWeight =
        0.65f;

    [Header("Плавность")]
    [SerializeField, Min(0.01f)]
    private float weightInSpeed =
        3.5f;

    [SerializeField, Min(0.01f)]
    private float weightOutSpeed =
        4.5f;

    [Header("Runtime Debug")]
    [SerializeField]
    private bool lookEnabled;

    [SerializeField, Range(0f, 1f)]
    private float currentWeight;

    [SerializeField]
    private bool humanoidAnimator;

    [SerializeField]
    private Vector3 currentLookPosition;

    public Transform LookTarget =>
        lookTarget;

    public bool LookEnabled =>
        lookEnabled;

    public float CurrentWeight =>
        currentWeight;

    public bool IsSupported =>
        animator != null &&
        animator.isHuman &&
        animator.avatar != null &&
        animator.avatar.isValid;

    private void Awake()
    {
        ResolveAnimator();
        RefreshSupportState();
    }

    private void OnEnable()
    {
        ResolveAnimator();
        RefreshSupportState();
    }

    private void OnDisable()
    {
        currentWeight = 0f;
        lookEnabled = false;
    }

    private void Update()
    {
        ResolveAnimator();
        RefreshSupportState();

        bool shouldLook =
            lookEnabled &&
            lookTarget != null &&
            IsSupported;

        float targetWeight =
            shouldLook
                ? Mathf.Clamp01(
                    maximumWeight)
                : 0f;

        float speed =
            targetWeight >
            currentWeight
                ? weightInSpeed
                : weightOutSpeed;

        currentWeight =
            Mathf.MoveTowards(
                currentWeight,
                targetWeight,
                Mathf.Max(
                    0.01f,
                    speed) *
                Time.deltaTime);

        if (lookTarget != null)
        {
            currentLookPosition =
                lookTarget.position +
                targetWorldOffset;
        }
    }

    private void OnAnimatorIK(
        int layerIndex)
    {
        if (animator == null ||
            !IsSupported)
        {
            return;
        }

        if (currentWeight <= 0.0001f)
        {
            animator.SetLookAtWeight(
                0f);

            return;
        }

        // Retain the last valid world point while fading out a lost target.
        if (lookTarget != null)
            currentLookPosition = lookTarget.position + targetWorldOffset;

        animator.SetLookAtWeight(
            currentWeight,
            Mathf.Clamp01(
                bodyWeight),
            Mathf.Clamp01(
                headWeight),
            Mathf.Clamp01(
                eyesWeight),
            Mathf.Clamp01(
                clampWeight));

        animator.SetLookAtPosition(
            currentLookPosition);
    }

    public void SetLookTarget(
        Transform target)
    {
        lookTarget =
            target;
    }

    public void SetLookEnabled(
        bool enabled)
    {
        lookEnabled =
            enabled;

        if (!enabled && lookTarget == null && currentWeight <= 0f)
        {
            currentLookPosition =
                Vector3.zero;
        }
    }

    public void SetLook(
        Transform target,
        bool enabled)
    {
        lookTarget =
            target;

        lookEnabled =
            enabled;
    }

    public void ClearLookTarget()
    {
        lookEnabled = false;
        lookTarget = null;
    }

    [ContextMenu("NPC Head IK/Enable Look")]
    private void DebugEnableLook()
    {
        lookEnabled = true;
    }

    [ContextMenu("NPC Head IK/Disable Look")]
    private void DebugDisableLook()
    {
        lookEnabled = false;
    }

    private void ResolveAnimator()
    {
        if (animator == null)
        {
            animator =
                GetComponent<
                    Animator>();
        }
    }

    private void RefreshSupportState()
    {
        humanoidAnimator =
            IsSupported;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        maximumWeight =
            Mathf.Clamp01(
                maximumWeight);

        bodyWeight =
            Mathf.Clamp01(
                bodyWeight);

        headWeight =
            Mathf.Clamp01(
                headWeight);

        eyesWeight =
            Mathf.Clamp01(
                eyesWeight);

        clampWeight =
            Mathf.Clamp01(
                clampWeight);

        weightInSpeed =
            Mathf.Max(
                0.01f,
                weightInSpeed);

        weightOutSpeed =
            Mathf.Max(
                0.01f,
                weightOutSpeed);
    }
#endif
}

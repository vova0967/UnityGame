using UnityEngine;

/// <summary>
/// Ручной рычаг железнодорожной стрелки.
/// Переключает сохранённый маршрут RailwayTurnout и визуально поворачивает рукоятку.
/// </summary>
[DisallowMultipleComponent]
public sealed class RailwaySwitchLever : MonoBehaviour
{
    [Header("Связь со стрелкой")]
    [SerializeField] private RailwayTurnout turnout;

    [Header("Визуальная рукоятка")]
    [Tooltip("Точка вращения рукоятки. Обычно это пустой дочерний объект в месте шарнира.")]
    [SerializeField] private Transform handlePivot;
    [Tooltip("Локальный поворот рукоятки, когда выбран прямой маршрут.")]
    [SerializeField] private Vector3 straightLocalEulerAngles = new Vector3(0f, 0f, -25f);
    [Tooltip("Локальный поворот рукоятки, когда выбрано ответвление.")]
    [SerializeField] private Vector3 branchLocalEulerAngles = new Vector3(0f, 0f, 25f);
    [SerializeField, Min(0.1f)] private float handleAnimationSpeed = 8f;

    [Header("Безопасность")]
    [Tooltip("Если назначен датчик занятости, запрещает переключать стрелку, пока в его зоне находится подвижный объект.")]
    [SerializeField] private RailwayTurnoutOccupancySensor occupancySensor;
    [SerializeField] private bool preventSwitchingWhileOccupied = true;

    [Header("Звук (необязательно)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip switchSound;

    public RailwayTurnout Turnout => turnout;
    public Transform HandlePivot => handlePivot;

    private void Reset()
    {
        if (turnout == null)
            turnout = GetComponentInParent<RailwayTurnout>();

        if (handlePivot == null)
            handlePivot = transform.Find("HandlePivot");

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    private void Awake()
    {
        if (turnout == null)
            turnout = GetComponentInParent<RailwayTurnout>();

        if (handlePivot == null)
            handlePivot = transform.Find("HandlePivot");

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        ApplyHandleRotationImmediately();
    }

    private void Update()
    {
        if (handlePivot == null || turnout == null)
            return;

        Quaternion targetRotation = GetTargetHandleRotation();
        float blend = 1f - Mathf.Exp(-Mathf.Max(0.1f, handleAnimationSpeed) * Time.deltaTime);
        handlePivot.localRotation = Quaternion.Slerp(handlePivot.localRotation, targetRotation, blend);
    }

    public void SetTurnout(RailwayTurnout value)
    {
        turnout = value;
        ApplyHandleRotationImmediately();
    }

    public void SetHandlePivot(Transform value)
    {
        handlePivot = value;
        ApplyHandleRotationImmediately();
    }

    public void SnapHandleToCurrentRoute()
    {
        ApplyHandleRotationImmediately();
    }

    public bool CanInteract(out string reason)
    {
        if (turnout == null)
        {
            reason = "У рычага не назначена RailwayTurnout.";
            return false;
        }

        if (turnout.BranchLine == null)
        {
            reason = "Сначала создайте ответвление в компоненте RailwayTurnout.";
            return false;
        }

        if (turnout.IsOccupiedByDraisine ||
            (preventSwitchingWhileOccupied && occupancySensor != null && occupancySensor.IsOccupied))
        {
            reason = "Стрелка занята — дождитесь, пока дрезина освободит её.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public string GetInteractionPrompt(KeyCode interactionKey)
    {
        if (!CanInteract(out string reason))
            return reason;

        string current = GetRouteLabel(turnout.SelectedRoute);
        string next = turnout.SelectedRoute == RailwayTurnout.Route.Straight ? "Ответвление" : "Прямо";
        return $"{interactionKey} — переключить стрелку\nСейчас: {current} → {next}";
    }

    public bool TryToggleRoute(out string message)
    {
        if (!CanInteract(out message))
            return false;

        if (turnout.SelectedRoute == RailwayTurnout.Route.Straight)
            turnout.SelectBranchRoute();
        else
            turnout.SelectStraightRoute();

        // Проверяем, что маршрут действительно изменился (например, ветка могла отсутствовать).
        if (turnout.SelectedRoute == RailwayTurnout.Route.Branch && turnout.BranchLine == null)
        {
            turnout.SelectStraightRoute();
            message = "Ответвление не назначено. Создайте его в RailwayTurnout.";
            return false;
        }

        if (audioSource != null && switchSound != null)
            audioSource.PlayOneShot(switchSound);

        message = $"Стрелка переведена: {GetRouteLabel(turnout.SelectedRoute)}.";
        return true;
    }

    public bool TrySetRoute(RailwayTurnout.Route route, out string message)
    {
        if (!CanInteract(out message))
            return false;

        if (route == RailwayTurnout.Route.Branch)
            turnout.SelectBranchRoute();
        else
            turnout.SelectStraightRoute();

        if (audioSource != null && switchSound != null)
            audioSource.PlayOneShot(switchSound);

        message = $"Выбран маршрут: {GetRouteLabel(turnout.SelectedRoute)}.";
        return true;
    }

    private Quaternion GetTargetHandleRotation()
    {
        Vector3 euler = turnout != null && turnout.SelectedRoute == RailwayTurnout.Route.Branch
            ? branchLocalEulerAngles
            : straightLocalEulerAngles;
        return Quaternion.Euler(euler);
    }

    private void ApplyHandleRotationImmediately()
    {
        if (handlePivot != null)
            handlePivot.localRotation = GetTargetHandleRotation();
    }

    private static string GetRouteLabel(RailwayTurnout.Route route)
    {
        return route == RailwayTurnout.Route.Branch ? "Ответвление" : "Прямо";
    }
}

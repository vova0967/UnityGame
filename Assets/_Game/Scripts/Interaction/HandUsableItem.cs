using UnityEngine;

/// <summary>
/// Настройки предмета, который можно перевести из телекинеза в руку
/// и при необходимости использовать через IK.
/// </summary>
[DisallowMultipleComponent]
public sealed class HandUsableItem : MonoBehaviour
{
    [Header("Точка хвата")]
    [Tooltip(
        "Точка на предмете, которая должна совпасть с HandItemSocket. " +
        "Position задаёт место хвата, Rotation — ориентацию предмета в ладони."
    )]
    [SerializeField]
    private Transform gripPoint;

    [Header("Тип хвата")]
    [SerializeField]
    private HandPoseType handPose = HandPoseType.Generic;

    [Header("Переход предмета")]
    [Tooltip(
        "Время перемещения предмета из позиции телекинеза к HandTransferPoint " +
        "и обратно после отпускания."
    )]
    [SerializeField, Min(0.01f)]
    private float transitionDuration = 0.25f;

    [Header("IK использование")]
    [Tooltip(
        "Auto: для ConsumableState тип берётся из ConsumableKind. " +
        "Drink/Food можно назначить вручную. None отключает IK-использование."
    )]
    [SerializeField]
    private HandIKUseType useType = HandIKUseType.Auto;

    [Tooltip(
        "OFF — используются общие настройки Drink/Food с PlayerHandItemUseIKController. " +
        "ON — этот конкретный предмет использует свои offsets/длительности."
    )]
    [SerializeField]
    private bool overrideUseMotion;

    [SerializeField]
    private HandIKUseMotionSettings customUseMotion;

    public Transform GripPoint =>
        gripPoint != null
            ? gripPoint
            : transform;

    public HandPoseType HandPose => handPose;

    public float TransitionDuration =>
        Mathf.Max(0.01f, transitionDuration);

    public HandIKUseType UseType => useType;
    public bool OverrideUseMotion => overrideUseMotion;
    public HandIKUseMotionSettings CustomUseMotion => customUseMotion.Sanitized();

    public HandIKUseType ResolveUseType(ConsumableState consumable)
    {
        if (useType != HandIKUseType.Auto)
        {
            return useType;
        }

        if (consumable == null)
        {
            return HandIKUseType.None;
        }

        return consumable.Kind == ConsumableKind.Drink
            ? HandIKUseType.Drink
            : HandIKUseType.Food;
    }

    public void SetGripPoint(Transform value)
    {
        gripPoint = value;
    }

    /// <summary>
    /// Быстрая настройка предмета как инструмента.
    /// Используется WrenchTool при добавлении компонента в Editor.
    /// </summary>
    public void ConfigureAsTool()
    {
        handPose = HandPoseType.Tool;
        useType = HandIKUseType.None;
        overrideUseMotion = false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        transitionDuration = Mathf.Max(0.01f, transitionDuration);

        if (overrideUseMotion)
        {
            customUseMotion = customUseMotion.Sanitized();
        }
    }
#endif
}

using System;
using UnityEngine;

/// <summary>
/// Тип IK-движения при использовании предмета в руке.
/// Auto для ConsumableState автоматически выбирает Drink/Food.
/// Перечень намеренно расширяемый: сюда позже можно добавить Smoke,
/// Medicine, Phone, Tool и другие действия без переделки системы удержания.
/// </summary>
public enum HandIKUseType
{
    Auto = 0,
    None = 1,
    Drink = 2,
    Food = 3
}

/// <summary>
/// Настройки одного IK-цикла использования.
/// Все offsets задаются относительно DrinkUseTarget/FoodUseTarget.
/// Action offsets — дополнительное движение в момент глотка/укуса.
/// </summary>
[Serializable]
public struct HandIKUseMotionSettings
{
    [Min(0.01f)]
    public float moveToUseDuration;

    [Min(0.01f)]
    public float actionInDuration;

    [Min(0f)]
    public float actionHoldDuration;

    [Min(0.01f)]
    public float actionOutDuration;

    [Min(0.01f)]
    public float returnToHoldDuration;

    [Tooltip("Дополнительное смещение базовой точки использования в local-space UseTarget.")]
    public Vector3 useLocalPositionOffset;

    [Tooltip("Дополнительный поворот базовой точки использования в local-space UseTarget.")]
    public Vector3 useLocalEulerOffset;

    [Tooltip("Дополнительное смещение в момент глотка/укуса относительно базовой use-pose.")]
    public Vector3 actionLocalPositionOffset;

    [Tooltip("Дополнительный наклон в момент глотка/укуса относительно базовой use-pose.")]
    public Vector3 actionLocalEulerOffset;

    public HandIKUseMotionSettings Sanitized()
    {
        HandIKUseMotionSettings value = this;
        value.moveToUseDuration = Mathf.Max(0.01f, value.moveToUseDuration);
        value.actionInDuration = Mathf.Max(0.01f, value.actionInDuration);
        value.actionHoldDuration = Mathf.Max(0f, value.actionHoldDuration);
        value.actionOutDuration = Mathf.Max(0.01f, value.actionOutDuration);
        value.returnToHoldDuration = Mathf.Max(0.01f, value.returnToHoldDuration);
        return value;
    }

    public static HandIKUseMotionSettings CreateDrinkDefault()
    {
        return new HandIKUseMotionSettings
        {
            moveToUseDuration = 0.32f,
            actionInDuration = 0.22f,
            actionHoldDuration = 0.70f,
            actionOutDuration = 0.22f,
            returnToHoldDuration = 0.32f,
            useLocalPositionOffset = Vector3.zero,
            useLocalEulerOffset = Vector3.zero,
            actionLocalPositionOffset = new Vector3(0f, 0.01f, -0.015f),
            actionLocalEulerOffset = new Vector3(-55f, 0f, 0f)
        };
    }

    public static HandIKUseMotionSettings CreateFoodDefault()
    {
        return new HandIKUseMotionSettings
        {
            moveToUseDuration = 0.28f,
            actionInDuration = 0.12f,
            actionHoldDuration = 0.12f,
            actionOutDuration = 0.12f,
            returnToHoldDuration = 0.28f,
            useLocalPositionOffset = Vector3.zero,
            useLocalEulerOffset = Vector3.zero,
            actionLocalPositionOffset = new Vector3(0f, 0.008f, -0.018f),
            actionLocalEulerOffset = new Vector3(-12f, 0f, 0f)
        };
    }
}

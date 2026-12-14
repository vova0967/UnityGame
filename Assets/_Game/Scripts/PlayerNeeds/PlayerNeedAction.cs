using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Универсальное взаимодействие с жизненными показателями.
/// Можно использовать для еды, напитков, кровати, душа, туалета, аптечки и т.п.
/// В effects положительное Severity Delta ухудшает состояние, отрицательное улучшает.
/// </summary>
public class PlayerNeedAction : MonoBehaviour
{
    [Serializable]
    public struct NeedEffect
    {
        public PlayerNeedType type;

        [Tooltip("Изменение степени проблемы. Отрицательное значение улучшает состояние, положительное ухудшает.")]
        [Range(-100f, 100f)]
        public float severityDelta;
    }

    [Header("Взаимодействие")]
    [SerializeField] private string displayName = "Использовать";
    [SerializeField] private NeedEffect[] effects;

    [Header("Повторное использование")]
    [SerializeField, Min(0f)] private float cooldownSeconds;
    [SerializeField] private bool oneShot;
    [SerializeField] private bool destroyObjectAfterUse;
    [SerializeField] private bool disableObjectAfterUse;

    [Header("События")]
    [SerializeField] private UnityEvent onUsed;

    private float nextAllowedUseTime;
    private bool wasUsed;

    public string DisplayName => displayName;
    public bool CanUse => !oneShot || !wasUsed;

    public bool TryInteract()
    {
        if (!CanUse || Time.time < nextAllowedUseTime)
        {
            return false;
        }

        PlayerNeedsSystem needs = PlayerNeedsSystem.Instance;
        if (needs == null)
        {
            needs = FindAnyObjectByType<PlayerNeedsSystem>();
        }

        if (needs == null || needs.IsDead)
        {
            return false;
        }

        if (effects != null)
        {
            for (int i = 0; i < effects.Length; i++)
            {
                needs.ModifySeverity(effects[i].type, effects[i].severityDelta);
            }
        }

        wasUsed = true;
        nextAllowedUseTime = Time.time + Mathf.Max(0f, cooldownSeconds);
        onUsed?.Invoke();

        if (destroyObjectAfterUse)
        {
            Destroy(gameObject);
        }
        else if (disableObjectAfterUse)
        {
            gameObject.SetActive(false);
        }

        return true;
    }
}

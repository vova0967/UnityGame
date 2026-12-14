using UnityEngine;

public class PlayerNeedsHUD : MonoBehaviour
{
    [SerializeField] private PlayerNeedsSystem needsSystem;
    [SerializeField] private PlayerNeedIndicator[] indicators;
    [SerializeField] private bool autoCollectIndicators = true;

    private PlayerNeedsSystem subscribedSystem;

    private void Awake()
    {
        if (autoCollectIndicators && (indicators == null || indicators.Length == 0))
        {
            indicators = GetComponentsInChildren<PlayerNeedIndicator>(true);
        }
    }

    private void Start()
    {
        Bind();
    }

    private void OnEnable()
    {
        if (needsSystem != null || PlayerNeedsSystem.Instance != null)
        {
            Bind();
        }
    }

    private void OnDisable()
    {
        Unbind();
    }

    public void Bind()
    {
        PlayerNeedsSystem target = needsSystem != null
            ? needsSystem
            : PlayerNeedsSystem.Instance;

        if (target == null)
        {
            target = FindAnyObjectByType<PlayerNeedsSystem>();
        }

        if (target == null)
        {
            return;
        }

        if (subscribedSystem != target)
        {
            Unbind();
            subscribedSystem = target;
            subscribedSystem.NeedChanged += HandleNeedChanged;
        }

        RefreshAll();
    }

    public void RefreshAll()
    {
        if (subscribedSystem == null || indicators == null)
        {
            return;
        }

        for (int i = 0; i < indicators.Length; i++)
        {
            PlayerNeedIndicator indicator = indicators[i];
            if (indicator == null)
            {
                continue;
            }

            indicator.Refresh(subscribedSystem.GetSeverity(indicator.NeedType));
        }
    }

    private void HandleNeedChanged(PlayerNeedType type, float value, float severity)
    {
        if (indicators == null)
        {
            return;
        }

        for (int i = 0; i < indicators.Length; i++)
        {
            PlayerNeedIndicator indicator = indicators[i];
            if (indicator != null && indicator.NeedType == type)
            {
                indicator.Refresh(severity);
            }
        }
    }

    private void Unbind()
    {
        if (subscribedSystem != null)
        {
            subscribedSystem.NeedChanged -= HandleNeedChanged;
            subscribedSystem = null;
        }
    }
}

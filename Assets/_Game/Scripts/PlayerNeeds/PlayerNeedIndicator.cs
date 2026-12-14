using UnityEngine;
using UnityEngine.UI;

public class PlayerNeedIndicator : MonoBehaviour
{
    [SerializeField] private PlayerNeedType needType;
    [SerializeField] private Image icon;

    [Header("Пороги степени проблемы")]
    [SerializeField, Range(0f, 100f)] private float showFrom = 25f;
    [SerializeField, Range(0f, 100f)] private float warningFrom = 50f;
    [SerializeField, Range(0f, 100f)] private float dangerFrom = 70f;
    [SerializeField, Range(0f, 100f)] private float criticalFrom = 85f;

    [Header("Цвета")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color warningColor = new Color(1f, 0.85f, 0.15f, 1f);
    [SerializeField] private Color dangerColor = new Color(1f, 0.45f, 0.05f, 1f);
    [SerializeField] private Color criticalColor = new Color(1f, 0.08f, 0.05f, 1f);

    public PlayerNeedType NeedType => needType;

    private void Reset()
    {
        icon = GetComponent<Image>();
        if (icon != null)
        {
            icon.raycastTarget = false;
        }
    }

    public void Configure(PlayerNeedType type, Image image)
    {
        needType = type;
        icon = image;

        if (icon != null)
        {
            icon.raycastTarget = false;
        }
    }

    public void Refresh(float severity)
    {
        if (icon == null)
        {
            return;
        }

        severity = Mathf.Clamp(severity, 0f, 100f);
        bool visible = icon.sprite != null && severity >= showFrom;
        icon.enabled = visible;

        if (!visible)
        {
            return;
        }

        if (severity >= criticalFrom)
        {
            icon.color = criticalColor;
        }
        else if (severity >= dangerFrom)
        {
            icon.color = dangerColor;
        }
        else if (severity >= warningFrom)
        {
            icon.color = warningColor;
        }
        else
        {
            icon.color = normalColor;
        }
    }
}

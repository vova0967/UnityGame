using UnityEngine;

/// <summary>
/// Proxy для Animation Events на ОСНОВНОМ Animator персонажа.
/// Компонент должен находиться на том же GameObject, где Animator полной модели.
/// </summary>
[DisallowMultipleComponent]
public sealed class FirstPersonHandAnimationEvents : MonoBehaviour
{
    [SerializeField]
    private FirstPersonHandController controller;

    private void Awake()
    {
        ResolveController();
    }

    public void Configure(
        FirstPersonHandController value)
    {
        controller =
            value;
    }

    public void GrabItem()
    {
        ResolveController();

        if (controller != null)
        {
            controller.AnimationEventGrabItem();
        }
    }

    public void ReachFinished()
    {
        ResolveController();

        if (controller != null)
        {
            controller.AnimationEventReachFinished();
        }
    }

    public void ReleaseItem()
    {
        ResolveController();

        if (controller != null)
        {
            controller.AnimationEventReleaseItem();
        }
    }

    public void ReleaseFinished()
    {
        ResolveController();

        if (controller != null)
        {
            controller.AnimationEventReleaseFinished();
        }
    }

    private void ResolveController()
    {
        if (controller != null)
        {
            return;
        }

        Camera main =
            Camera.main;

        if (main != null)
        {
            controller =
                main.GetComponent<
                    FirstPersonHandController>();
        }

        if (controller == null)
        {
            controller =
                FindAnyObjectByType<
                    FirstPersonHandController>();
        }
    }
}

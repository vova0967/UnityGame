using UnityEngine;

/// <summary>
/// Интерактивная ручка двери.
/// Компонент ставится именно на объект ручки с Collider.
///
/// Никакой IK/анимации руки нет:
/// CameraRayManager определяет ручку под прицелом,
/// а клавиша E переключает состояние DoorController.
/// </summary>
[DisallowMultipleComponent]
public sealed class DoorHandleInteractable : MonoBehaviour
{
    [Header("Дверь")]
    [SerializeField]
    private DoorController door;

    [Header("Дистанция")]
    [SerializeField, Min(0.2f)]
    private float maximumInteractionDistance =
        2.0f;

    [Header("UI")]
    [SerializeField]
    private string openText =
        "Открыть дверь";

    [SerializeField]
    private string closeText =
        "Закрыть дверь";

    public DoorController Door =>
        door;

    public float MaximumInteractionDistance =>
        Mathf.Max(
            0.2f,
            maximumInteractionDistance);

    public string HoverText
    {
        get
        {
            if (door == null)
            {
                return string.Empty;
            }

            return
                door.TargetOpen
                    ? closeText
                    : openText;
        }
    }

    private void Reset()
    {
        ResolveDoor();
    }

    private void Awake()
    {
        ResolveDoor();
    }

    public bool TryInteract(
        Transform interactor)
    {
        ResolveDoor();

        if (door == null)
        {
            return false;
        }

        return door.TryToggle(
            interactor);
    }

    private void ResolveDoor()
    {
        if (door != null)
        {
            return;
        }

        door =
            GetComponentInParent<
                DoorController>();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        maximumInteractionDistance =
            Mathf.Max(
                0.2f,
                maximumInteractionDistance);

        ResolveDoor();
    }
#endif
}

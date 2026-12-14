using TMPro;
using UnityEngine;

/// <summary>
/// Считывает наведение из центра камеры и передаёт нажатие клавиши рычагу стрелки.
/// Добавляется один раз на камеру игрока, а не на каждый рычаг.
/// </summary>
[DisallowMultipleComponent]
public sealed class RailwaySwitchLeverInteractor : MonoBehaviour
{
    [Header("Камера и дистанция")]
    [SerializeField] private Camera playerCamera;
    [SerializeField, Min(0.5f)] private float maxDistance = 2.5f;
    [SerializeField] private LayerMask raycastMask = ~0;
    [SerializeField] private QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide;

    [Header("Управление")]
    [SerializeField] private KeyCode interactionKey = KeyCode.E;
    [Tooltip("Необязательный отдельный TMP-текст для подсказки. Не используйте тот же текст, которым управляет CameraRayManager.")]
    [SerializeField] private TMP_Text promptText;

    private RailwaySwitchLever currentLever;

    private void Reset()
    {
        playerCamera = GetComponent<Camera>();
        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    private void Awake()
    {
        if (playerCamera == null)
            playerCamera = GetComponent<Camera>();
        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    private void Update()
    {
        if (playerCamera == null)
        {
            SetPrompt(string.Empty);
            currentLever = null;
            return;
        }

        currentLever = FindTargetLever();
        if (currentLever == null)
        {
            SetPrompt(string.Empty);
            return;
        }

        SetPrompt(currentLever.GetInteractionPrompt(interactionKey));

        if (Input.GetKeyDown(interactionKey))
        {
            if (currentLever.TryToggleRoute(out string result))
                SetPrompt(result);
            else
                SetPrompt(result);
        }
    }

    private RailwaySwitchLever FindTargetLever()
    {
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance, raycastMask, triggerInteraction))
            return null;

        return hit.collider.GetComponentInParent<RailwaySwitchLever>();
    }

    private void SetPrompt(string value)
    {
        if (promptText != null && promptText.text != value)
            promptText.text = value;
    }

    private void OnDisable()
    {
        SetPrompt(string.Empty);
        currentLever = null;
    }
}

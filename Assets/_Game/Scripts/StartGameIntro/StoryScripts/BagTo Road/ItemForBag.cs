using UnityEngine;
using UnityEngine.UI;

public class ItemForBag : MonoBehaviour
{
    [Header("Ссылки")]
    public BagManager bagManager;
    public Transform playerItemHandSlot;

    [Header("Удержание клавиши")]
    [Min(0.05f)] public float holdDuration = 2f;
    public KeyCode interactKey = KeyCode.E;

    [Header("UI")]
    public GameObject progressUIPanel;
    public Image progressBarCircle;

    [Header("Звук")]
    public AudioClip holdProgressSound;
    public AudioClip finalPickupSound;
    public AudioSource itemAudioSource;

    private float currentHoldTime;
    private bool isBeingInteracted;

    private CameraRayManager rayManager;
    private Rigidbody cachedRigidbody;
    private Collider[] cachedColliders;

    private void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody>();
        cachedColliders = GetComponentsInChildren<Collider>(true);
    }

    private void Start()
    {
        rayManager = FindAnyObjectByType<CameraRayManager>();

        if (itemAudioSource == null)
        {
            itemAudioSource = GetComponent<AudioSource>();

            if (itemAudioSource == null && Camera.main != null)
            {
                itemAudioSource = Camera.main.GetComponent<AudioSource>();
            }
        }

        ResetProgress();
    }

    private void Update()
    {
        if (rayManager == null || rayManager.objectHit != gameObject)
        {
            if (isBeingInteracted)
            {
                ResetProgress();
            }

            return;
        }

        if (!LetterPickup.hasBeenReadAtLeastOnce ||
            bagManager == null ||
            bagManager.HasItemInHand() ||
            rayManager.HasBusyHands)
        {
            ResetProgress();
            return;
        }

        if (!Input.GetKey(interactKey))
        {
            if (isBeingInteracted)
            {
                ResetProgress();
            }

            return;
        }

        if (!isBeingInteracted)
        {
            BeginProgress();
        }

        currentHoldTime += Time.deltaTime;

        if (progressBarCircle != null)
        {
            progressBarCircle.fillAmount =
                Mathf.Clamp01(currentHoldTime / Mathf.Max(holdDuration, 0.05f));
        }

        if (currentHoldTime >= holdDuration)
        {
            ExecutePickup();
        }
    }

    private void BeginProgress()
    {
        isBeingInteracted = true;

        if (progressUIPanel != null)
        {
            progressUIPanel.SetActive(true);
        }

        if (itemAudioSource != null && holdProgressSound != null)
        {
            itemAudioSource.clip = holdProgressSound;
            itemAudioSource.loop = true;
            itemAudioSource.Play();
        }
    }

    private void ResetProgress()
    {
        isBeingInteracted = false;
        currentHoldTime = 0f;

        if (itemAudioSource != null)
        {
            if (itemAudioSource.loop)
            {
                itemAudioSource.Stop();
            }

            itemAudioSource.loop = false;
            itemAudioSource.clip = null;
        }

        if (progressBarCircle != null)
        {
            progressBarCircle.fillAmount = 0f;
        }

        if (progressUIPanel != null)
        {
            progressUIPanel.SetActive(false);
        }
    }

    private void ExecutePickup()
    {
        if (playerItemHandSlot == null || bagManager == null)
        {
            ResetProgress();
            return;
        }

        if (rayManager != null && !rayManager.TryClaimExternalHands(gameObject))
        {
            ResetProgress();
            return;
        }

        if (itemAudioSource != null)
        {
            itemAudioSource.Stop();
            itemAudioSource.loop = false;

            if (finalPickupSound != null)
            {
                itemAudioSource.PlayOneShot(finalPickupSound);
            }
        }

        ResetProgress();

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector3.zero;
            cachedRigidbody.angularVelocity = Vector3.zero;
            cachedRigidbody.isKinematic = true;
        }

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            if (cachedColliders[i] != null)
            {
                cachedColliders[i].enabled = false;
            }
        }

        AttachToHandPreservingWorldScale(playerItemHandSlot);

        bagManager.SetItemInHand(gameObject);
    }
    private void AttachToHandPreservingWorldScale(Transform handSlot)
    {
        Vector3 worldScale = transform.lossyScale;

        // Поведение старого билда: worldPositionStays = true.
        // После этого выставляем штатную позу в руке и возвращаем реальный мировой размер.
        transform.SetParent(handSlot, true);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        RestoreWorldScale(transform, worldScale);
    }

    private static void RestoreWorldScale(Transform target, Vector3 desiredWorldScale)
    {
        Transform parent = target.parent;
        if (parent == null)
        {
            target.localScale = desiredWorldScale;
            return;
        }

        Vector3 parentScale = parent.lossyScale;
        Vector3 currentLocalScale = target.localScale;

        target.localScale = new Vector3(
            SafeScaleDivide(desiredWorldScale.x, parentScale.x, currentLocalScale.x),
            SafeScaleDivide(desiredWorldScale.y, parentScale.y, currentLocalScale.y),
            SafeScaleDivide(desiredWorldScale.z, parentScale.z, currentLocalScale.z));
    }

    private static float SafeScaleDivide(float value, float divisor, float fallback)
    {
        return Mathf.Abs(divisor) > 0.000001f ? value / divisor : fallback;
    }

}

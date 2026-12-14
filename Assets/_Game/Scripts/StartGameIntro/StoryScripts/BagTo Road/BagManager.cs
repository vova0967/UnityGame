using UnityEngine;

public class BagManager : MonoBehaviour
{
    [Header("Модели сумки")]
    public GameObject openBagModel;
    public GameObject closedBagModel;

    [Header("Слот в руках")]
    public Transform playerHandSlot;

    [Header("Условия")]
    [Min(1)] public int requiredItemsCount = 4;

    [Header("Звук")]
    public AudioClip itemPutInSound;
    public AudioClip bagClosedSound;
    public AudioSource bagAudioSource;

    [HideInInspector] public int collectedItemsCount;
    [HideInInspector] public bool isBagComplete;

    private GameObject currentItemInHand;
    private CameraRayManager rayManager;

    private void Start()
    {
        if (openBagModel != null) openBagModel.SetActive(true);
        if (closedBagModel != null) closedBagModel.SetActive(false);

        if (bagAudioSource == null)
        {
            bagAudioSource = GetComponent<AudioSource>();

            if (bagAudioSource == null && Camera.main != null)
            {
                bagAudioSource = Camera.main.GetComponent<AudioSource>();
            }
        }

        rayManager = FindAnyObjectByType<CameraRayManager>();
    }

    public bool HasItemInHand()
    {
        return currentItemInHand != null;
    }

    public void SetItemInHand(GameObject item)
    {
        currentItemInHand = item;
    }

    public void PutItemInBag()
    {
        if (currentItemInHand == null || isBagComplete)
        {
            return;
        }

        if (bagAudioSource != null && itemPutInSound != null)
        {
            bagAudioSource.PlayOneShot(itemPutInSound);
        }

        GameObject item = currentItemInHand;
        currentItemInHand = null;

        if (rayManager != null)
        {
            rayManager.ReleaseExternalHands(item);
        }

        Destroy(item);

        collectedItemsCount++;

        if (collectedItemsCount >= requiredItemsCount)
        {
            CompleteBagSequence();
        }
    }

    private void CompleteBagSequence()
    {
        if (isBagComplete)
        {
            return;
        }

        isBagComplete = true;

        if (bagAudioSource != null && bagClosedSound != null)
        {
            bagAudioSource.PlayOneShot(bagClosedSound);
        }

        if (openBagModel != null)
        {
            openBagModel.SetActive(false);
        }

        if (closedBagModel == null)
        {
            return;
        }

        closedBagModel.SetActive(true);

        if (playerHandSlot == null)
        {
            return;
        }

        Rigidbody bagBody = closedBagModel.GetComponent<Rigidbody>();
        if (bagBody != null)
        {
            bagBody.linearVelocity = Vector3.zero;
            bagBody.angularVelocity = Vector3.zero;
            bagBody.isKinematic = true;
        }

        Collider[] colliders = closedBagModel.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }

        AttachToHandPreservingWorldScale(closedBagModel.transform, playerHandSlot);

        if (rayManager != null)
        {
            rayManager.TryClaimExternalHands(closedBagModel);
        }
    }
    private static void AttachToHandPreservingWorldScale(Transform item, Transform handSlot)
    {
        Vector3 worldScale = item.lossyScale;

        item.SetParent(handSlot, true);
        item.localPosition = Vector3.zero;
        item.localRotation = Quaternion.identity;
        RestoreWorldScale(item, worldScale);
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

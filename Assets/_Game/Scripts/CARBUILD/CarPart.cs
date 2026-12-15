using System;
using System.Collections.Generic;
using UnityEngine;

public class CarPart : MonoBehaviour
{
    private static readonly HashSet<CarPart> ActiveParts = new HashSet<CarPart>();

    /// <summary>
    /// Событие вызывается только при реальном изменении состояния установки/фиксации детали.
    /// Оно заменяет постоянные поиски деталей каждый кадр.
    /// </summary>
    public static event Action<CarPart> AnyPartStateChanged;

    [Header("Идентификация")]
    public string partID;

    [Header("Зависимости крепления")]
    public CarPart[] requiredParentParts;
    public bool requireParentsToBeBolted = true;

    [Header("Болты")]
    public CarBolt[] bolts;

    [Header("Самовкручивающиеся детали")]
    public bool isSelfScrewingPart;
    public Transform visualMesh;
    public float maxScrewOffset = 0.03f;
    [Range(0f, 1f)] public float screwProgress;
    public float screwSpeed = 0.5f;
    public Vector3 screwRotationAxis = Vector3.up;
    public float totalScrewDegrees = 720f;

    [Header("Фиксация внешними деталями")]
    public string[] securedByPartIDs;

    [Header("Звук")]
    public AudioClip attachSound;
    public AudioClip detachSound;

    [Header("Состояние")]
    public bool isBolted;

    [Header("Подвеска")]
    public bool isSuspensionPart;
    public float customWheelRadius = 0.3f;

    private bool isAttached;
    public bool IsAttached => isAttached;

    private bool isBeingHeldInternal;
    public bool isBeingHeld
    {
        get => isBeingHeldInternal;
        set
        {
            if (isBeingHeldInternal == value)
            {
                return;
            }

            bool wasHeld = isBeingHeldInternal;
            isBeingHeldInternal = value;

            if (wasHeld && !isBeingHeldInternal)
            {
                OnDrop();
            }
        }
    }

    private Rigidbody cachedRigidbody;
    private Collider[] ownColliders;
    private Transform originalParent;
    private PartSlot currentSlot;
    private PartSlot potentialSlot;
    private CameraRayManager rayManager;
    private AudioSource playerAudioSource;

    private float savedMass = 1f;
    private float savedLinearDamping;
    private float savedAngularDamping = 0.05f;
    private CollisionDetectionMode savedCollisionMode = CollisionDetectionMode.Discrete;
    private bool savedUseGravity = true;
    private bool savedDetectCollisions = true;
    private RigidbodyConstraints savedConstraints = RigidbodyConstraints.None;
    private RigidbodyInterpolation savedInterpolation = RigidbodyInterpolation.None;

    private void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody>();
        ownColliders = GetComponentsInChildren<Collider>(true);
        originalParent = transform.parent;

        CacheRigidbodySettings();
    }

    private void OnEnable()
    {
        ActiveParts.Add(this);
        AnyPartStateChanged += HandleAnyPartStateChanged;
        SubscribeToBolts();
    }

    private void Start()
    {
        rayManager = FindAnyObjectByType<CameraRayManager>();

        if (rayManager != null)
        {
            playerAudioSource = rayManager.GetComponent<AudioSource>();
        }

        RefreshSelfScrewVisual();
        RefreshBoltVisibility();
        CheckBoltsCondition();
    }

    private void OnDisable()
    {
        UnsubscribeFromBolts();
        AnyPartStateChanged -= HandleAnyPartStateChanged;
        ActiveParts.Remove(this);
    }

    private void SubscribeToBolts()
    {
        if (bolts == null)
        {
            return;
        }

        for (int i = 0; i < bolts.Length; i++)
        {
            if (bolts[i] != null)
            {
                bolts[i].ProgressChanged -= HandleBoltProgressChanged;
                bolts[i].ProgressChanged += HandleBoltProgressChanged;
            }
        }
    }

    private void UnsubscribeFromBolts()
    {
        if (bolts == null)
        {
            return;
        }

        for (int i = 0; i < bolts.Length; i++)
        {
            if (bolts[i] != null)
            {
                bolts[i].ProgressChanged -= HandleBoltProgressChanged;
            }
        }
    }

    private void HandleBoltProgressChanged(CarBolt bolt)
    {
        if (!isAttached)
        {
            return;
        }

        RefreshSelfScrewVisual();
        CheckBoltsCondition();
    }

    private void HandleAnyPartStateChanged(CarPart changedPart)
    {
        if (changedPart == null || changedPart == this || !isAttached)
        {
            return;
        }

        bool affectsThisPart = IsRequiredParent(changedPart) || IsSecuringPartId(changedPart.partID);

        if (!affectsThisPart)
        {
            return;
        }

        RefreshBoltVisibility();
        CheckBoltsCondition();
    }

    private bool IsRequiredParent(CarPart candidate)
    {
        if (requiredParentParts == null)
        {
            return false;
        }

        for (int i = 0; i < requiredParentParts.Length; i++)
        {
            if (requiredParentParts[i] == candidate)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsSecuringPartId(string candidatePartId)
    {
        if (string.IsNullOrEmpty(candidatePartId) || securedByPartIDs == null)
        {
            return false;
        }

        for (int i = 0; i < securedByPartIDs.Length; i++)
        {
            if (securedByPartIDs[i] == candidatePartId)
            {
                return true;
            }
        }

        return false;
    }

    private void CacheRigidbodySettings()
    {
        if (cachedRigidbody == null)
        {
            return;
        }

        savedMass = cachedRigidbody.mass;
        savedLinearDamping = cachedRigidbody.linearDamping;
        savedAngularDamping = cachedRigidbody.angularDamping;
        savedCollisionMode = cachedRigidbody.collisionDetectionMode;
        savedUseGravity = cachedRigidbody.useGravity;
        savedDetectCollisions = cachedRigidbody.detectCollisions;
        savedConstraints = cachedRigidbody.constraints;
        savedInterpolation = cachedRigidbody.interpolation;
    }

    public void SyncTransformWithSlot(Vector3 targetPosition, Quaternion targetRotation)
    {
        if (isSuspensionPart)
        {
            return;
        }

        transform.SetPositionAndRotation(targetPosition, targetRotation);
    }

    public bool CanBeRemovedManually()
    {
        if (HasActiveSecuringPart())
        {
            return false;
        }

        if (isSelfScrewingPart && screwProgress > 0.0001f)
        {
            return false;
        }

        if (bolts != null)
        {
            for (int i = 0; i < bolts.Length; i++)
            {
                CarBolt bolt = bolts[i];

                if (bolt != null && bolt.progress > 0.0001f)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool HasActiveSecuringPart()
    {
        if (securedByPartIDs == null || securedByPartIDs.Length == 0)
        {
            return false;
        }

        Transform vehicleRoot = transform.root;

        foreach (CarPart part in ActiveParts)
        {
            if (part == null || part == this || !part.IsAttached)
            {
                continue;
            }

            if (part.transform.root != vehicleRoot)
            {
                continue;
            }

            if (!IsSecuringPartId(part.partID))
            {
                continue;
            }

            if (Vector3.SqrMagnitude(transform.position - part.transform.position) < 0.25f)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDrop()
    {
        if (potentialSlot == null ||
            potentialSlot.isOccupied ||
            potentialSlot.targetPartID != partID ||
            !AreAllRequiredPartsReady())
        {
            return;
        }

        AttachToSlot(potentialSlot);
    }

    private bool AreAllRequiredPartsReady()
    {
        if (requiredParentParts == null || requiredParentParts.Length == 0)
        {
            return true;
        }

        for (int i = 0; i < requiredParentParts.Length; i++)
        {
            CarPart parentPart = requiredParentParts[i];

            if (parentPart == null)
            {
                continue;
            }

            if (!parentPart.IsAttached)
            {
                return false;
            }

            if (requireParentsToBeBolted && !parentPart.isBolted)
            {
                return false;
            }
        }

        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isAttached)
        {
            return;
        }

        PartSlot slot = other.GetComponent<PartSlot>();

        if (slot == null || slot.isOccupied || slot.targetPartID != partID)
        {
            return;
        }

        potentialSlot = slot;

        if (isBeingHeld && AreAllRequiredPartsReady())
        {
            rayManager?.ShowWrenchIcon(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        PartSlot slot = other.GetComponent<PartSlot>();

        if (slot == null || slot != potentialSlot)
        {
            return;
        }

        potentialSlot = null;
        rayManager?.ShowWrenchIcon(false);
    }

    private void AttachToSlot(PartSlot slot)
    {
        currentSlot = slot;
        potentialSlot = null;
        isAttached = true;

        rayManager?.RestoreHoldingObjectLayers();
        rayManager?.ShowWrenchIcon(false);

        cachedRigidbody = GetComponent<Rigidbody>();

        if (cachedRigidbody != null)
        {
            // A part dropped into a slot is already kinematic while held.
            if (!cachedRigidbody.isKinematic)
            {
                cachedRigidbody.linearVelocity = Vector3.zero;
                cachedRigidbody.angularVelocity = Vector3.zero;
                cachedRigidbody.isKinematic = true;
            }
            cachedRigidbody.detectCollisions = true;
        }

        // Сохраняем мировой размер детали до переподчинения.
        // SetParent(..., false) здесь использовать нельзя: если автомобиль/слот
        // имеет масштаб 0.01 или 100, деталь визуально изменится во столько же раз.
        Vector3 worldScaleBeforeAttach = transform.lossyScale;

        transform.SetParent(slot.transform, true);
        transform.SetPositionAndRotation(slot.transform.position, slot.transform.rotation);
        RestoreWorldScale(worldScaleBeforeAttach);

        if (isSelfScrewingPart)
        {
            screwProgress = 0f;

            if (bolts != null && bolts.Length > 0 && bolts[0] != null)
            {
                bolts[0].ResetBolt();
            }

            RefreshSelfScrewVisual();
        }

        if (isSuspensionPart)
        {
            CarSuspensionSystem suspension = slot.suspensionSystem;

            if (suspension == null)
            {
                suspension = slot.GetComponentInParent<CarSuspensionSystem>();
            }

            if (suspension == null)
            {
                suspension = slot.transform.root.GetComponentInChildren<CarSuspensionSystem>();
            }

            suspension?.OnPartAttachedToSlot(this);
        }

        CarShockAbsorber shock = GetComponent<CarShockAbsorber>();
        if (shock != null)
        {
            shock.upperMountOnChassis = slot.customUpperMount;
            shock.lowerMountOnArm = slot.customLowerMount;
        }

        slot.RegisterAttachedPart(this);
        RefreshBoltVisibility();
        IgnoreVehicleCollisions(true);
        PlaySound(attachSound);

        CheckBoltsCondition();
        NotifyStateChanged();
    }

    private void RestoreWorldScale(Vector3 desiredWorldScale)
    {
        Transform parent = transform.parent;

        if (parent == null)
        {
            transform.localScale = desiredWorldScale;
            return;
        }

        Vector3 parentScale = parent.lossyScale;
        transform.localScale = new Vector3(
            SafeScaleDivide(desiredWorldScale.x, parentScale.x, transform.localScale.x),
            SafeScaleDivide(desiredWorldScale.y, parentScale.y, transform.localScale.y),
            SafeScaleDivide(desiredWorldScale.z, parentScale.z, transform.localScale.z));
    }

    private static float SafeScaleDivide(float value, float divisor, float fallback)
    {
        return Mathf.Abs(divisor) > 0.000001f ? value / divisor : fallback;
    }

    public void DetachFromSlot()
    {
        if (!isAttached)
        {
            return;
        }

        PlaySound(detachSound);
        IgnoreVehicleCollisions(false);

        if (currentSlot != null)
        {
            currentSlot.RegisterAttachedPart(null);
            currentSlot = null;
        }

        isAttached = false;
        SetBolted(false, false);

        RestoreDetachedPhysics();

        if (bolts != null)
        {
            for (int i = 0; i < bolts.Length; i++)
            {
                bolts[i]?.ResetBolt();
            }
        }

        screwProgress = 0f;

        if (visualMesh != null)
        {
            visualMesh.localPosition = Vector3.zero;
            visualMesh.localRotation = Quaternion.identity;
        }

        SetBoltsVisibility(false);
        transform.SetParent(originalParent, true);

        DetachAllDependentParts();
        NotifyStateChanged();
    }


    /// <summary>
    /// Возвращает физику снятой автомобильной детали в динамическое состояние.
    /// Вызывается как при снятии со слота, так и после отпускания детали из рук.
    /// </summary>
    public void RestoreDetachedPhysics()
    {
        cachedRigidbody = GetComponent<Rigidbody>();

        if (cachedRigidbody == null)
        {
            cachedRigidbody = gameObject.AddComponent<Rigidbody>();
        }

        cachedRigidbody.isKinematic = false;
        cachedRigidbody.linearVelocity = Vector3.zero;
        cachedRigidbody.angularVelocity = Vector3.zero;
        cachedRigidbody.useGravity = savedUseGravity;
        cachedRigidbody.detectCollisions = savedDetectCollisions;
        cachedRigidbody.mass = savedMass;
        cachedRigidbody.linearDamping = savedLinearDamping;
        cachedRigidbody.angularDamping = savedAngularDamping;
        cachedRigidbody.collisionDetectionMode = savedCollisionMode;
        cachedRigidbody.constraints = savedConstraints;
        cachedRigidbody.interpolation = savedInterpolation;
    }

    private void IgnoreVehicleCollisions(bool ignore)
    {
        Transform vehicleRoot = currentSlot != null ? currentSlot.transform.root : transform.root;

        if (vehicleRoot == null)
        {
            return;
        }

        Collider[] vehicleColliders = vehicleRoot.GetComponentsInChildren<Collider>(true);

        for (int i = 0; i < ownColliders.Length; i++)
        {
            Collider ownCollider = ownColliders[i];

            if (ownCollider == null || ownCollider.isTrigger)
            {
                continue;
            }

            for (int j = 0; j < vehicleColliders.Length; j++)
            {
                Collider vehicleCollider = vehicleColliders[j];

                if (vehicleCollider == null ||
                    vehicleCollider == ownCollider ||
                    vehicleCollider.isTrigger)
                {
                    continue;
                }

                Physics.IgnoreCollision(ownCollider, vehicleCollider, ignore);
            }
        }
    }

    private void CheckBoltsCondition()
    {
        if (!isAttached)
        {
            SetBolted(false);
            return;
        }

        if (isSelfScrewingPart)
        {
            bool tightened =
                bolts != null &&
                bolts.Length > 0 &&
                bolts[0] != null &&
                bolts[0].IsTightened();

            SetBolted(tightened);
            return;
        }

        if (bolts == null || bolts.Length == 0)
        {
            SetBolted(
                securedByPartIDs != null && securedByPartIDs.Length > 0
                    ? AreSecuringPartsBolted()
                    : true);

            return;
        }

        for (int i = 0; i < bolts.Length; i++)
        {
            CarBolt bolt = bolts[i];

            if (bolt != null && !bolt.IsTightened())
            {
                SetBolted(false);
                return;
            }
        }

        SetBolted(true);
    }

    private bool AreSecuringPartsBolted()
    {
        if (securedByPartIDs == null || securedByPartIDs.Length == 0)
        {
            return true;
        }

        Transform vehicleRoot = transform.root;

        for (int idIndex = 0; idIndex < securedByPartIDs.Length; idIndex++)
        {
            string targetId = securedByPartIDs[idIndex];

            if (string.IsNullOrEmpty(targetId))
            {
                continue;
            }

            CarPart matchingPart = null;

            foreach (CarPart part in ActiveParts)
            {
                if (part == null ||
                    part == this ||
                    !part.IsAttached ||
                    part.partID != targetId ||
                    part.transform.root != vehicleRoot)
                {
                    continue;
                }

                if (Vector3.SqrMagnitude(transform.position - part.transform.position) < 0.25f)
                {
                    matchingPart = part;
                    break;
                }
            }

            if (matchingPart == null || !matchingPart.isBolted)
            {
                return false;
            }
        }

        return true;
    }

    private void SetBolted(bool value, bool notify = true)
    {
        if (isBolted == value)
        {
            return;
        }

        isBolted = value;

        if (notify)
        {
            NotifyStateChanged();
        }
    }

    private void DetachAllDependentParts()
    {
        List<CarPart> snapshot = new List<CarPart>(ActiveParts);

        for (int i = 0; i < snapshot.Count; i++)
        {
            CarPart part = snapshot[i];

            if (part == null || part == this || !part.IsAttached || part.requiredParentParts == null)
            {
                continue;
            }

            for (int parentIndex = 0; parentIndex < part.requiredParentParts.Length; parentIndex++)
            {
                if (part.requiredParentParts[parentIndex] == this)
                {
                    part.DetachFromSlot();
                    break;
                }
            }
        }
    }

    private void PlaySound(AudioClip clip)
    {
        if (playerAudioSource != null && clip != null)
        {
            playerAudioSource.PlayOneShot(clip);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isAttached || isBolted || isBeingHeld)
        {
            return;
        }

        if (collision.gameObject.CompareTag("CarBody") ||
            collision.transform.root == transform.root)
        {
            return;
        }

        DetachFromSlot();
    }

    public void SetBoltsVisibility(bool visible)
    {
        if (visible)
        {
            visible = isAttached && AreAllRequiredPartsReady();
        }

        if (bolts == null)
        {
            return;
        }

        for (int i = 0; i < bolts.Length; i++)
        {
            if (bolts[i] != null)
            {
                bolts[i].gameObject.SetActive(visible);
            }
        }
    }

    private void RefreshBoltVisibility()
    {
        SetBoltsVisibility(true);
    }

    private void RefreshSelfScrewVisual()
    {
        if (!isSelfScrewingPart || !isAttached)
        {
            return;
        }

        if (bolts != null && bolts.Length > 0 && bolts[0] != null)
        {
            screwProgress = Mathf.Clamp01(bolts[0].progress * 0.01f);
        }

        Transform mesh = visualMesh != null ? visualMesh : transform;
        Vector3 axis = screwRotationAxis.sqrMagnitude > 0.0001f
            ? screwRotationAxis.normalized
            : Vector3.up;

        float currentAngle = screwProgress * totalScrewDegrees;
        float currentOffset = (1f - screwProgress) * maxScrewOffset;

        mesh.localRotation = Quaternion.AngleAxis(currentAngle, axis);

        if (visualMesh != null)
        {
            visualMesh.localPosition = axis * currentOffset;

            if (bolts != null && bolts.Length > 0 && bolts[0] != null)
            {
                bolts[0].transform.localPosition = visualMesh.localPosition;
            }
        }
        else
        {
            transform.localPosition = axis * currentOffset;

            if (bolts != null && bolts.Length > 0 && bolts[0] != null)
            {
                bolts[0].transform.localPosition = Vector3.zero;
            }
        }
    }

    /// <summary>
    /// Оставлено для совместимости со старыми AnimationEvent/UnityEvent.
    /// Основной игровой путь теперь использует CarBolt.Screw().
    /// </summary>
    public void RotateScrewThread(bool isTightening)
    {
        if (!isAttached || !isSelfScrewingPart ||
            bolts == null || bolts.Length == 0 || bolts[0] == null)
        {
            return;
        }

        float direction = isTightening ? 1f : -1f;
        bolts[0].Screw(direction * Mathf.Max(0.01f, screwSpeed));
    }

    private void NotifyStateChanged()
    {
        AnyPartStateChanged?.Invoke(this);
    }
}

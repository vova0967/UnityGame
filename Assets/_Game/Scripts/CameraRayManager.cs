using System;
using UnityEngine;
using TMPro;

/// <summary>
/// Центральная точка взаимодействия от камеры:
/// наведение, обычные взаимодействия, режим ключа и передача предмета системе удержания.
/// Физика удерживаемого объекта вынесена в HeldObjectController.
/// </summary>
public class CameraRayManager : MonoBehaviour
{
    [Header("Основные ссылки")]
    public GameObject key;
    public TestCharecterController controller;
    public TextMeshProUGUI itemHoverText;

    [Header("Raycast")]
    public LayerMask interactableLayer;
    public float maxDistance = 10f;

    [Header("Удержание предметов")]
    public FirstPersonHandController firstPersonHandController;
    public float throwForce = 10f;
    public float minHoldDistance = 0.7f;
    public float maxHoldDistance = 3f;
    public float holdDistancePerScrollStep = 0.2f;

    [Tooltip(
        "Локальное смещение HeldObjectPivot относительно камеры. " +
        "X = вправо/влево, Y = вверх/вниз, Z = дополнительное смещение по глубине. " +
        "Основная дистанция по Z всё ещё меняется колесом мыши."
    )]
    public Vector3 heldObjectPivotLocalOffset = Vector3.zero;

    public float heldRotationSensitivity = 4f;
    public float heldRollDegreesPerScrollStep = 15f;

    [Tooltip("Слой HoldingItem. Он должен быть исключён из interactableLayer.")]
    public int holdingLayerIndex;

    [Header("UI Иконка установки")]
    public GameObject wrenchInstallIcon;

    [Header("Гаечный ключ")]
    public bool wrenchMode;
    public LayerMask boltLayer;
    public AudioClip wrenchScrewSound;
    public Material boltHighlightMaterial;

    // Сохранены публичными для совместимости со старой сценой и другими скриптами.
    [HideInInspector] public GameObject objectHit;
    [HideInInspector] public bool selectedItem;
    [HideInInspector] public bool _DragON;
    [HideInInspector] public float _defaultMoveSpeed;
    [HideInInspector] public float _defaultRunSpeed;

    // Старые сериализованные поля больше не используются, но оставлены,
    // чтобы обновление скрипта не создавало лишних Missing Serialized Field.
    [HideInInspector] public GameObject pointRayPrefab;
    [HideInInspector] public float rotateSpeed = 50f;

    private Camera cachedCamera;
    private Transform cameraTransform;
    private AudioSource playerAudioSource;
    private RaycastHit currentHit;
    private RaycastHit[] hoverHits = new RaycastHit[16];
    private Rigidbody currentRigidbody;
    private Button_Manager currentButton;

    private HeldObjectController heldObjectController;
    private PlayerHandItemUseIKController handItemUseIKController;
    private PlayerWrenchIKController wrenchIKController;
    private GameObject externalHeldObject;

    private bool showingWrenchTargetThisFrame;

    private CarBolt lastHoveredBolt;
    private MeshRenderer lastBoltRenderer;
    private Material originalBoltMaterial;

    public bool IsHoldingObject => heldObjectController != null && heldObjectController.IsHolding;
    public GameObject HeldObject => heldObjectController != null ? heldObjectController.HeldObject : null;
    public Rigidbody HeldRigidbody => heldObjectController != null ? heldObjectController.HeldRigidbody : null;
    public float HeldMass => HeldRigidbody != null ? Mathf.Max(0f, HeldRigidbody.mass) : 0f;
    public HeldItemMode HeldMode => heldObjectController != null
        ? heldObjectController.Mode
        : HeldItemMode.Telekinesis;
    public bool IsHeldItemInHand =>
        heldObjectController != null &&
        heldObjectController.IsInHand;

    /// <summary>
    /// True, если руки заняты либо физически удерживаемым объектом,
    /// либо сюжетным предметом (ItemForBag/закрытая сумка).
    /// </summary>
    public bool HasBusyHands => IsHoldingObject || externalHeldObject != null;

    /// <summary>
    /// Вызывается только когда работа ключом реально изменила затяжку болта.
    /// Параметр — абсолютное изменение progress в процентах (0..100).
    /// </summary>
    public event Action<float> WrenchWorked;

    private void Start()
    {
        cachedCamera = GetComponent<Camera>();
        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
        }

        if (cachedCamera == null)
        {
            enabled = false;
            return;
        }

        cameraTransform = cachedCamera.transform;
        playerAudioSource = GetComponent<AudioSource>();

        if (controller == null)
        {
            controller = GetComponentInParent<TestCharecterController>();
        }

        if (controller != null)
        {
            _defaultRunSpeed = controller.runSpeed;
            _defaultMoveSpeed = controller.normalMoveSpeed;
        }

        if (firstPersonHandController == null)
        {
            firstPersonHandController =
                cachedCamera.GetComponent<FirstPersonHandController>();
        }

        if (firstPersonHandController == null)
        {
            firstPersonHandController =
                cachedCamera.gameObject.AddComponent<FirstPersonHandController>();
        }

        firstPersonHandController.EnsureRig();

        handItemUseIKController =
            cachedCamera.GetComponent<PlayerHandItemUseIKController>();

        if (handItemUseIKController == null)
        {
            handItemUseIKController =
                cachedCamera.gameObject.AddComponent<PlayerHandItemUseIKController>();
        }

        wrenchIKController =
            cachedCamera.GetComponent<PlayerWrenchIKController>();

        if (wrenchIKController == null)
        {
            wrenchIKController =
                cachedCamera.gameObject.AddComponent<PlayerWrenchIKController>();
        }

        PlayerHandIKController handIKController =
            cachedCamera.GetComponent<PlayerHandIKController>();

        if (wrenchIKController != null &&
            handIKController != null)
        {
            wrenchIKController.Configure(
                handIKController);
        }

        heldObjectController = new HeldObjectController(
            cameraTransform,
            Mathf.Clamp(holdingLayerIndex, 0, 31),
            minHoldDistance,
            maxHoldDistance,
            heldObjectPivotLocalOffset,
            firstPersonHandController);

        // Старый виртуальный гаечный ключ по R временно отключён.
        wrenchMode = false;

        if (key != null)
        {
            key.SetActive(false);
        }

        ShowWrenchIcon(false);
    }

    private void Update()
    {
        if (heldObjectController == null)
        {
            return;
        }

        if (!heldObjectController.ValidateHeldObject())
        {
            _DragON = false;
            RestorePlayerSpeed();
            ClearHoverTarget();
        }

        if (LetterPickup.CurrentReading != null)
        {
            HandleLetterCloseInput();
            return;
        }

        heldObjectController.Tick(Time.deltaTime);

        // R больше не включает старый виртуальный ключ.
        // Эта клавиша используется для Telekinesis <-> Hand.

        if (IsHoldingObject)
        {
            showingWrenchTargetThisFrame = false;

            HandleHeldObjectInput();

            if (!showingWrenchTargetThisFrame &&
                itemHoverText != null &&
                HeldObject != null)
            {
                UpdateHoverText(HeldObject);
            }

            return;
        }

        _DragON = false;

        if (wrenchMode)
        {
            HandleBoltHoverAndScrewing();
            HandleLetterCloseInput();
            return;
        }

        HandleRaycast();
        HandleInteractionInput();
    }

    private void HandleWrenchToggle()
    {
        if (!Input.GetKeyDown(KeyCode.R) || HasBusyHands)
        {
            return;
        }

        wrenchMode = !wrenchMode;

        if (key != null)
        {
            key.SetActive(wrenchMode);
        }

        ClearHoverTarget();

        if (!wrenchMode)
        {
            ResetBoltHighlight();
        }
    }

    private void HandleRaycast()
    {
        Ray ray =
            cachedCamera.ViewportPointToRay(
                new Vector3(
                    0.5f,
                    0.5f,
                    0f));

        // A full NonAlloc buffer can omit the closest collider. Grow and retry
        // until we have the whole query, then choose the nearest eligible hit.
        int hitCount;
        while (true)
        {
            hitCount = Physics.RaycastNonAlloc(ray, hoverHits, maxDistance,
                interactableLayer, QueryTriggerInteraction.Collide);
            if (hitCount < hoverHits.Length)
                break;
            Array.Resize(ref hoverHits, hoverHits.Length * 2);
        }

        bool foundTarget =
            false;

        RaycastHit selectedHit =
            default;

        GameObject target =
            null;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit candidateHit = hoverHits[i];
            if (foundTarget && candidateHit.distance >= selectedHit.distance)
                continue;

            Collider candidateCollider =
                candidateHit.collider;

            if (candidateCollider == null)
            {
                continue;
            }

            /*
             * Эта зона нужна только ShopCheckout для подсчёта товаров.
             * Для прицела игрока она всегда прозрачна.
             */
            ShopCheckoutTrigger checkoutTrigger =
                candidateCollider
                    .GetComponentInParent<
                        ShopCheckoutTrigger>();

            if (checkoutTrigger != null)
            {
                continue;
            }

            GameObject candidateTarget =
                ResolveInteractionTarget(
                    candidateCollider);

            if (candidateTarget == null)
            {
                continue;
            }

            DoorHandleInteractable doorHandle =
                candidateTarget.GetComponent<
                    DoorHandleInteractable>();

            if (doorHandle != null &&
                candidateHit.distance >
                doorHandle.MaximumInteractionDistance)
            {
                continue;
            }

            selectedHit =
                candidateHit;

            target =
                candidateTarget;

            foundTarget = true;
        }

        if (!foundTarget ||
            target == null)
        {
            ClearHoverTarget();
            return;
        }

        currentHit =
            selectedHit;

        if (objectHit == target)
        {
            // Цена, статус оплаты и текст кассы могут изменяться
            // без смены объекта под прицелом.
            UpdateHoverText(
                target);

            return;
        }

        objectHit =
            target;

        currentRigidbody =
            objectHit.GetComponent<
                Rigidbody>();

        currentButton =
            objectHit.GetComponent<
                Button_Manager>();

        selectedItem =
            true;

        UpdateHoverText(
            objectHit);
    }

    private GameObject ResolveInteractionTarget(Collider hitCollider)
    {
        if (hitCollider == null)
        {
            return null;
        }

        CarPart carPart = hitCollider.GetComponentInParent<CarPart>();
        if (carPart != null) return carPart.gameObject;

        LetterPickup letter = hitCollider.GetComponentInParent<LetterPickup>();
        if (letter != null) return letter.gameObject;

        DoorHandleInteractable doorHandle =
            hitCollider.GetComponentInParent<
                DoorHandleInteractable>();

        if (doorHandle != null)
        {
            return doorHandle.gameObject;
        }

        RoomExitDoor door = hitCollider.GetComponentInParent<RoomExitDoor>();
        if (door != null) return door.gameObject;

        BagManager bag = hitCollider.GetComponentInParent<BagManager>();
        if (bag != null) return bag.gameObject;

        ItemForBag bagItem = hitCollider.GetComponentInParent<ItemForBag>();
        if (bagItem != null) return bagItem.gameObject;

        CarJack jack = hitCollider.GetComponentInParent<CarJack>();
        if (jack != null) return jack.gameObject;

        ShopCheckout checkout =
            hitCollider.GetComponentInParent<
                ShopCheckout>();

        if (checkout != null)
        {
            return checkout.gameObject;
        }

        ShopProduct shopProduct =
            hitCollider.GetComponentInParent<
                ShopProduct>();

        if (shopProduct != null)
        {
            return shopProduct.gameObject;
        }

        ConsumableState consumable = hitCollider.GetComponentInParent<ConsumableState>();
        if (consumable != null) return consumable.gameObject;

        PlayerNeedAction needAction = hitCollider.GetComponentInParent<PlayerNeedAction>();
        if (needAction != null) return needAction.gameObject;

        Button_Manager button = hitCollider.GetComponentInParent<Button_Manager>();
        if (button != null) return button.gameObject;

        WrenchTool wrench =
            hitCollider.GetComponentInParent<WrenchTool>();

        if (wrench != null)
        {
            return wrench.gameObject;
        }

        ItemInfo info = hitCollider.GetComponentInParent<ItemInfo>();
        if (info != null) return info.gameObject;

        return null;
    }

    private void HandleInteractionInput()
    {
        if (HandleLetterCloseInput())
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.E) && objectHit != null)
        {
            if (TryUseCurrentTarget())
            {
                return;
            }
        }

        if (Input.GetMouseButtonDown(0))
        {
            if (IsHoldingObject)
            {
                DropObject();
                return;
            }

            TryPickUpCurrentTarget();
        }

    }

    private bool HandleLetterCloseInput()
    {
        if (!Input.GetKeyDown(KeyCode.E))
        {
            return false;
        }

        LetterPickup activeLetter = LetterPickup.CurrentReading;
        if (activeLetter == null)
        {
            return false;
        }

        activeLetter.Interact();
        ClearHoverTarget();
        return true;
    }

    private bool TryUseCurrentTarget()
    {
        DoorHandleInteractable doorHandle =
            objectHit.GetComponent<
                DoorHandleInteractable>();

        if (doorHandle != null)
        {
            Transform interactor =
                controller != null
                    ? controller.transform
                    : cameraTransform;

            bool toggled =
                doorHandle.TryInteract(
                    interactor);

            UpdateHoverText(
                objectHit);

            return true;
        }

        ShopCheckout checkout =
            objectHit.GetComponent<
                ShopCheckout>();

        if (checkout != null)
        {
            checkout.TryCheckout();

            UpdateHoverText(
                objectHit);

            return true;
        }

        ShopProduct shopProduct =
            objectHit.GetComponent<
                ShopProduct>();

        if (shopProduct == null)
        {
            shopProduct =
                objectHit.GetComponentInChildren<
                    ShopProduct>(true);
        }

        if (shopProduct != null &&
            shopProduct.IsUnpaid)
        {
            if (itemHoverText != null)
            {
                itemHoverText.text =
                    $"{shopProduct.DisplayName}\n" +
                    "Сначала оплатите товар";
            }

            return true;
        }

        RoomExitDoor door = objectHit.GetComponent<RoomExitDoor>();
        if (door != null)
        {
            door.InteractWithDoor();
            return true;
        }

        BagManager bag = objectHit.GetComponent<BagManager>();
        if (bag != null)
        {
            if (bag.HasItemInHand())
            {
                bag.PutItemInBag();
            }

            return true;
        }

        LetterPickup letter = objectHit.GetComponent<LetterPickup>();
        if (letter != null && letter.enabled)
        {
            letter.Interact();
            return true;
        }

        CarJack jack = objectHit.GetComponent<CarJack>();
        if (jack != null)
        {
            if (jack.isPlayerInteracting)
            {
                jack.ExitJackMode();
            }
            else
            {
                jack.EnterJackMode();
            }

            return true;
        }

        // Порционная еда/напитки используются только когда предмет в руках.
        // E по предмету на земле не должен обходить ConsumableState и тратить
        // PlayerNeedAction напрямую.
        ConsumableState consumable =
            objectHit.GetComponent<ConsumableState>();

        if (consumable == null)
        {
            consumable =
                objectHit.GetComponentInChildren<
                    ConsumableState>(true);
        }

        if (consumable != null)
        {
            return true;
        }

        PlayerNeedAction needAction = objectHit.GetComponent<PlayerNeedAction>();
        if (needAction != null)
        {
            needAction.TryInteract();
            return true;
        }

        if (currentButton != null)
        {
            currentButton.vkl = !currentButton.vkl;
            return true;
        }

        return false;
    }

    private void TryPickUpCurrentTarget()
    {
        if (objectHit == null || HasBusyHands)
        {
            return;
        }

        // Сюжетные объекты обрабатываются только их собственным взаимодействием.
        if (objectHit.GetComponent<ItemForBag>() != null ||
            objectHit.GetComponent<LetterPickup>() != null ||
            objectHit.GetComponent<DoorHandleInteractable>() != null ||
            objectHit.GetComponent<ShopCheckout>() != null ||
            objectHit.GetComponent<RoomExitDoor>() != null ||
            objectHit.GetComponent<BagManager>() != null ||
            objectHit.GetComponent<CarJack>() != null)
        {
            return;
        }

        CarPart carPart = objectHit.GetComponent<CarPart>();

        if (carPart != null && carPart.IsAttached)
        {
            if (!carPart.CanBeRemovedManually())
            {
                return;
            }

            carPart.DetachFromSlot();
        }

        currentRigidbody = objectHit.GetComponent<Rigidbody>();

        if (currentRigidbody == null && carPart == null)
        {
            return;
        }

        if (heldObjectController.PickUp(objectHit, currentHit))
        {
            _DragON = true;
            wrenchMode = false;

            if (key != null)
            {
                key.SetActive(false);
            }

            ApplyHeldObjectSpeedPenalty();
        }
    }

    private void HandleHeldObjectInput()
    {
        _DragON = true;

        if (HeldObject == null)
        {
            return;
        }

        // Пока выполняется процедурная IK-анимация использования,
        // блокируем R/повторный E/телекинезный ввод до возврата в Hold.
        if ((handItemUseIKController != null &&
             handItemUseIKController.IsUsingItem) ||
            (wrenchIKController != null &&
             wrenchIKController.IsUsingWrench))
        {
            return;
        }

        // R — Telekinesis <-> Hand только для HandUsableItem.
        if (Input.GetKeyDown(KeyCode.R))
        {
            ResetBoltHighlight();
            ShowWrenchIcon(false);

            heldObjectController.ToggleHandMode();
            return;
        }

        // Пока предмет перемещается между режимами, весь остальной ввод блокируем.
        if (heldObjectController.IsTransitioning)
        {
            return;
        }

        // В режиме Hand предмет больше нельзя двигать телекинезом,
        // положить ЛКМ или бросить СКМ.
        if (heldObjectController.IsInHand)
        {
            ShopProduct heldShopProduct =
                HeldObject.GetComponent<
                    ShopProduct>();

            if (heldShopProduct == null)
            {
                heldShopProduct =
                    HeldObject.GetComponentInChildren<
                        ShopProduct>(true);
            }

            if (heldShopProduct != null &&
                heldShopProduct.IsUnpaid)
            {
                ResetBoltHighlight();
                ShowWrenchIcon(false);

                if (Input.GetKeyDown(
                        KeyCode.E) &&
                    itemHoverText != null)
                {
                    itemHoverText.text =
                        $"{heldShopProduct.DisplayName}\n" +
                        "Сначала оплатите товар";
                }

                // Сам предмет всё ещё можно вернуть из руки
                // в телекинез клавишей R — обработка R уже была выше.
                return;
            }

            WrenchTool heldWrench =
                HeldObject.GetComponent<WrenchTool>();

            if (heldWrench == null)
            {
                heldWrench =
                    HeldObject.GetComponentInChildren<WrenchTool>(true);
            }

            if (heldWrench != null)
            {
                HandleHeldWrenchInput(
                    heldWrench);

                return;
            }

            ResetBoltHighlight();
            ShowWrenchIcon(false);

            // Использование разрешено только здесь.
            if (Input.GetKeyDown(KeyCode.E))
            {
                ConsumableState consumable =
                    HeldObject.GetComponent<ConsumableState>();

                if (consumable == null)
                {
                    consumable =
                        HeldObject.GetComponentInChildren<ConsumableState>(true);
                }

                if (consumable != null)
                {
                    // ConsumableState больше не списывается мгновенно по E.
                    // Сначала запускается процедурная IK-анимация, а TryConsume()
                    // вызывается PlayerHandItemUseIKController в момент глотка/укуса.
                    if (handItemUseIKController != null)
                    {
                        handItemUseIKController.TryUseConsumable(
                            consumable,
                            HeldObject);
                    }

                    return;
                }

                PlayerNeedAction needAction =
                    HeldObject.GetComponent<PlayerNeedAction>();

                if (needAction == null)
                {
                    needAction =
                        HeldObject.GetComponentInChildren<PlayerNeedAction>(true);
                }

                if (needAction != null)
                {
                    needAction.TryInteract();
                }
            }

            return;
        }

        // Telekinesis: E специально ничего не использует.

        if (Input.GetMouseButtonDown(0))
        {
            DropObject();
            return;
        }

        if (Input.GetMouseButtonDown(2))
        {
            PowerDropObject();
            return;
        }

        float wheel = Input.mouseScrollDelta.y;

        if (Input.GetMouseButton(1))
        {
            heldObjectController.Rotate(
                Input.GetAxis("Mouse X"),
                Input.GetAxis("Mouse Y"),
                heldRotationSensitivity);

            heldObjectController.RotateRoll(
                wheel,
                heldRollDegreesPerScrollStep);

            return;
        }

        heldObjectController.AdjustDistance(
            wheel,
            holdDistancePerScrollStep);
    }

    /// <summary>
    /// Новый рабочий путь для физического гаечного ключа.
    /// Старый wrenchMode оставлен только ради совместимости со сценой,
    /// но реальный ключ работает как обычный HeldObject в режиме Hand.
    /// </summary>
    private void HandleHeldWrenchInput(
        WrenchTool wrench)
    {
        if (wrench == null ||
            cachedCamera == null)
        {
            ResetBoltHighlight();
            ShowWrenchIcon(false);
            return;
        }

        float useDistance =
            Mathf.Min(
                maxDistance,
                wrench.MaximumUseDistance);

        Ray ray =
            cachedCamera.ViewportPointToRay(
                new Vector3(
                    0.5f,
                    0.5f,
                    0f));

        CarBolt currentBolt = null;
        if (Input.GetKey(KeyCode.LeftAlt))
        {
            if (Input.GetKeyDown(KeyCode.T) || !lastHoveredBolt)
                currentBolt = CarBolt.SelectNearby(ray, useDistance, wrench, lastHoveredBolt);
            else
            {
                Vector3 delta = lastHoveredBolt.transform.position - ray.origin;
                if (delta.sqrMagnitude <= useDistance * useDistance &&
                    Vector3.Dot(delta, ray.direction) > 0 &&
                    Vector3.Cross(delta, ray.direction).sqrMagnitude < .13f * .13f &&
                    lastHoveredBolt.AcceptsWrench(wrench))
                    currentBolt = lastHoveredBolt;
                else currentBolt = CarBolt.SelectNearby(ray, useDistance, wrench, null);
            }
        }
        else if (Physics.Raycast(ray, out RaycastHit boltHit, useDistance,
                     boltLayer, QueryTriggerInteraction.Ignore))
        {
            currentBolt = boltHit.collider.GetComponentInParent<CarBolt>();
        }

        if (currentBolt == null)
        {
            ResetBoltHighlight();
            ShowWrenchIcon(false);
            return;
        }

        SetBoltHighlight(
            currentBolt);

        bool compatible =
            currentBolt.AcceptsWrench(
                wrench);

        showingWrenchTargetThisFrame =
            true;

        if (itemHoverText != null)
        {
            int progressPercent =
                Mathf.RoundToInt(
                    currentBolt.progress);

            if (currentBolt.RequiredWrenchSizeMm == 1)
                itemHoverText.text = compatible ? $"Винт ({progressPercent}%)" : "Винт — нужна отвёртка";
            else if (compatible)
            {
                itemHoverText.text =
                    $"Болт {currentBolt.RequiredWrenchSizeMm} мм " +
                    $"({progressPercent}%)";
            }
            else
            {
                itemHoverText.text =
                    $"Болт {currentBolt.RequiredWrenchSizeMm} мм — " +
                    $"нужен ключ {currentBolt.RequiredWrenchSizeMm} мм " +
                    $"(в руке {wrench.WrenchSizeMm} мм)";
            }
        }

        ShowWrenchIcon(
            compatible);

        if (!compatible)
        {
            return;
        }

        float scrollInput =
            Input.mouseScrollDelta.y;

        if (Mathf.Approximately(
                scrollInput,
                0f))
        {
            return;
        }

        float direction =
            Mathf.Sign(
                scrollInput);

        if (wrenchIKController != null &&
            wrenchIKController.TryUseWrench(
                wrench,
                currentBolt,
                direction,
                () =>
                    ApplyPhysicalWrenchWork(
                        wrench,
                        currentBolt,
                        direction)))
        {
            return;
        }

        // Fallback: если IK по какой-то причине ещё не настроен,
        // механика ключа всё равно остаётся рабочей.
        ApplyPhysicalWrenchWork(
            wrench,
            currentBolt,
            direction);
    }

    private void ApplyPhysicalWrenchWork(
        WrenchTool wrench,
        CarBolt bolt,
        float direction)
    {
        if (wrench == null ||
            bolt == null)
        {
            return;
        }

        if (!bolt.TryScrew(
                wrench,
                direction,
                out float progressDelta))
        {
            return;
        }

        WrenchWorked?.Invoke(
            progressDelta);

        if (playerAudioSource != null &&
            wrenchScrewSound != null)
        {
            playerAudioSource.PlayOneShot(
                wrenchScrewSound);
        }
    }

    private void SetBoltHighlight(
        CarBolt bolt)
    {
        if (bolt == null)
        {
            ResetBoltHighlight();
            return;
        }

        if (bolt == lastHoveredBolt)
        {
            return;
        }

        ResetBoltHighlight();

        lastHoveredBolt =
            bolt;

        lastBoltRenderer =
            bolt.GetComponentInChildren<
                MeshRenderer>();

        if (lastBoltRenderer != null &&
            boltHighlightMaterial != null)
        {
            originalBoltMaterial =
                lastBoltRenderer.sharedMaterial;

            lastBoltRenderer.sharedMaterial =
                boltHighlightMaterial;
        }
    }

    private void HandleBoltHoverAndScrewing()
    {
        Ray ray = cachedCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (!Physics.Raycast(
                ray,
                out RaycastHit boltHit,
                maxDistance,
                boltLayer,
                QueryTriggerInteraction.Ignore))
        {
            ResetBoltHighlight();
            return;
        }

        CarBolt currentBolt = boltHit.collider.GetComponentInParent<CarBolt>();

        if (currentBolt == null)
        {
            ResetBoltHighlight();
            return;
        }

        SetBoltHighlight(
            currentBolt);

        if (itemHoverText != null)
        {
            itemHoverText.text = $"Болт ({Mathf.RoundToInt(currentBolt.progress)}%)";
        }

        float scrollInput = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scrollInput, 0f))
        {
            return;
        }

        float progressBefore = currentBolt.progress;
        currentBolt.Screw(scrollInput);

        float progressDelta = Mathf.Abs(currentBolt.progress - progressBefore);
        if (progressDelta > 0.0001f)
        {
            WrenchWorked?.Invoke(progressDelta);

            if (playerAudioSource != null && wrenchScrewSound != null)
            {
                playerAudioSource.PlayOneShot(wrenchScrewSound);
            }
        }
    }

    private void ResetBoltHighlight()
    {
        if (lastBoltRenderer != null)
        {
            lastBoltRenderer.sharedMaterial = originalBoltMaterial;
        }

        lastHoveredBolt = null;
        lastBoltRenderer = null;
        originalBoltMaterial = null;

        if (wrenchMode && itemHoverText != null)
        {
            itemHoverText.text = string.Empty;
        }
    }

    private readonly ItemNameLookup hoverName = new ItemNameLookup();

    private void UpdateHoverText(GameObject target)
    {
        if (itemHoverText == null || target == null)
        {
            return;
        }

        DoorHandleInteractable doorHandle =
            target.GetComponent<
                DoorHandleInteractable>();

        if (doorHandle != null)
        {
            itemHoverText.text =
                doorHandle.HoverText;

            return;
        }

        ShopCheckout checkout =
            target.GetComponent<
                ShopCheckout>();

        if (checkout != null)
        {
            itemHoverText.text =
                checkout.InteractionText;

            return;
        }

        string displayName = string.Empty;

        ItemInfo info = target.GetComponent<ItemInfo>();
        if (info == null)
        {
            info = target.GetComponentInChildren<ItemInfo>();
        }

        if (info != null)
        {
            displayName = hoverName.Resolve(info.tableName, info.itemLocalizationKey, info.itemName);
        }
        else
        {
            PlayerNeedAction needAction = target.GetComponent<PlayerNeedAction>();
            if (needAction != null && !string.IsNullOrWhiteSpace(needAction.DisplayName))
            {
                displayName = needAction.DisplayName;
            }
            else if (target.GetComponent<CarPart>() != null)
            {
                displayName = target.name;
            }
        }

        WrenchTool wrench =
            target.GetComponent<WrenchTool>();

        if (wrench == null)
        {
            wrench =
                target.GetComponentInChildren<WrenchTool>(true);
        }

        if (wrench != null)
        {
            string wrenchName =
                $"Гаечный ключ {wrench.WrenchSizeMm} мм";

            if (wrench.WrenchSizeMm == 1) displayName = "Отвёртка";
            else if (string.IsNullOrWhiteSpace(displayName) ||
                displayName == target.name)
            {
                displayName =
                    wrenchName;
            }
            else if (!displayName.Contains(
                         $"{wrench.WrenchSizeMm} мм"))
            {
                displayName =
                    $"{displayName} ({wrench.WrenchSizeMm} мм)";
            }
        }

        ConsumableState consumableState =
            target.GetComponent<ConsumableState>();

        if (consumableState == null)
        {
            consumableState =
                target.GetComponentInChildren<
                    ConsumableState>(true);
        }

        if (consumableState != null &&
            consumableState.ShowPortionsInHover)
        {
            string portions =
                $"[{consumableState.CurrentPortions}/{consumableState.MaxPortions}]";

            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = portions;
            }
            else
            {
                displayName =
                    displayName + " " + portions;
            }
        }

        ShopProduct shopProduct =
            target.GetComponent<
                ShopProduct>();

        if (shopProduct == null)
        {
            shopProduct =
                target.GetComponentInChildren<
                    ShopProduct>(true);
        }

        if (shopProduct != null &&
            shopProduct.IsUnpaid)
        {
            if (string.IsNullOrWhiteSpace(
                    displayName))
            {
                displayName =
                    shopProduct.DisplayName;
            }

            string price =
                PlayerMoneySystem.Instance != null
                    ? PlayerMoneySystem.Instance
                        .FormatMoney(
                            shopProduct.Price)
                    : shopProduct.Price.ToString();

            displayName =
                $"{displayName}\n" +
                $"Цена: {price}\n" +
                "Не оплачено";
        }

        itemHoverText.text =
            displayName ?? string.Empty;
    }

    private void ClearHoverTarget()
    {
        if (IsHoldingObject)
        {
            return;
        }


        objectHit = null;
        currentRigidbody = null;
        currentButton = null;
        selectedItem = false;

        if (itemHoverText != null)
        {
            itemHoverText.text = string.Empty;
        }
    }

    // Сохранено как публичный API для CarPart и старых UnityEvent.
    public void DragObject()
    {
        if (objectHit != null && !IsHoldingObject)
        {
            TryPickUpCurrentTarget();
        }
    }

    public void DropObject()
    {
        if (!IsHoldingObject)
        {
            return;
        }

        if (wrenchIKController != null)
        {
            wrenchIKController.CancelUseImmediate();
        }

        ResetBoltHighlight();

        heldObjectController.Drop();
        _DragON = false;

        RestorePlayerSpeed();
        ShowWrenchIcon(false);

        objectHit = null;
        currentRigidbody = null;
        currentButton = null;
        selectedItem = false;

        if (itemHoverText != null)
        {
            itemHoverText.text = string.Empty;
        }
    }

    public void PowerDropObject()
    {
        if (!IsHoldingObject)
        {
            return;
        }

        if (wrenchIKController != null)
        {
            wrenchIKController.CancelUseImmediate();
        }

        ResetBoltHighlight();

        heldObjectController.Throw(throwForce);
        _DragON = false;

        RestorePlayerSpeed();
        ShowWrenchIcon(false);

        objectHit = null;
        currentRigidbody = null;
        currentButton = null;
        selectedItem = false;

        if (itemHoverText != null)
        {
            itemHoverText.text = string.Empty;
        }
    }

    public void RestoreHoldingObjectLayers()
    {
        if (heldObjectController != null)
        {
            heldObjectController.RestoreLayers();
        }
    }

    public void ShowWrenchIcon(bool show)
    {
        if (wrenchInstallIcon != null)
        {
            wrenchInstallIcon.SetActive(show);
        }
    }

    public bool TryClaimExternalHands(GameObject item)
    {
        if (item == null || HasBusyHands)
        {
            return false;
        }

        externalHeldObject = item;
        return true;
    }

    public void ReleaseExternalHands(GameObject item)
    {
        if (externalHeldObject == item || externalHeldObject == null)
        {
            externalHeldObject = null;
        }
    }

    private void ApplyHeldObjectSpeedPenalty()
    {
        if (controller == null)
        {
            return;
        }

        Rigidbody body = heldObjectController.HeldRigidbody;
        if (body == null)
        {
            RestorePlayerSpeed();
            return;
        }

        float penalty = Mathf.Max(0f, body.mass) / 10f;

        controller.normalMoveSpeed = Mathf.Max(_defaultMoveSpeed * 0.25f, _defaultMoveSpeed - penalty);
        controller.runSpeed = Mathf.Max(_defaultRunSpeed * 0.25f, _defaultRunSpeed - penalty);
    }

    private void RestorePlayerSpeed()
    {
        if (controller == null)
        {
            return;
        }

        controller.normalMoveSpeed = _defaultMoveSpeed;
        controller.runSpeed = _defaultRunSpeed;
    }

    private void OnDisable()
    {
        if (wrenchIKController != null)
        {
            wrenchIKController.CancelUseImmediate();
        }

        ResetBoltHighlight();

        // Если выключается сама MainCamera / её родитель / вся сцена,
        // Unity в этот момент запрещает менять parent дочерних объектов.
        //
        // HeldObjectController.Drop() вызывает Transform.SetParent(null, true),
        // поэтому при деактивации иерархии Drop здесь выполнять нельзя.
        //
        // Если отключается только компонент CameraRayManager, а GameObject
        // камеры остаётся активным, обычный Drop по-прежнему выполняется.
        if (!gameObject.activeInHierarchy)
        {
            return;
        }

        if (heldObjectController != null && heldObjectController.IsHolding)
        {
            heldObjectController.Drop();
            RestorePlayerSpeed();
        }
    }
}

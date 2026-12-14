using UnityEngine;

public class PartSlot : MonoBehaviour
{
    [Header("Настройки слота")]
    public string targetPartID;

    [Header("Связь с ходовой частью")]
    public CarSuspensionSystem suspensionSystem;

    [Header("Точки для амортизатора")]
    public Transform customUpperMount;
    public Transform customLowerMount;

    [HideInInspector] public bool isOccupied;

    private CarPart attachedPart;

    private void Awake()
    {
        if (suspensionSystem == null)
        {
            suspensionSystem = GetComponentInParent<CarSuspensionSystem>();
        }
    }

    public void RegisterAttachedPart(CarPart part)
    {
        attachedPart = part;
        isOccupied = attachedPart != null;

        // После AttachToSlot деталь уже является дочерней слота,
        // поэтому отдельный FixedUpdate для постоянной синхронизации больше не нужен.
        if (attachedPart != null && !attachedPart.isSuspensionPart)
        {
            attachedPart.SyncTransformWithSlot(transform.position, transform.rotation);
        }
    }
}

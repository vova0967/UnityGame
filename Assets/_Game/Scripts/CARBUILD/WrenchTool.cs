using UnityEngine;

/// <summary>
/// Физический гаечный ключ, который можно подобрать через CameraRayManager,
/// перевести из Telekinesis в Hand и использовать на CarBolt подходящего размера.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(HandUsableItem))]
public sealed class WrenchTool : MonoBehaviour
{
    [Header("Размер ключа")]
    [Tooltip("Размер зева/головки ключа в миллиметрах. Должен точно совпадать с Required Wrench Size Mm у CarBolt.")]
    [SerializeField, Min(1)]
    private int wrenchSizeMm = 13;

    [Header("Рабочая точка")]
    [Tooltip(
        "Точка на рабочем конце ключа, которая совмещается с Wrench Target болта. " +
        "Расположите её в центре зева/накидной головки и поверните так, чтобы её оси совпадали с Wrench Target болта."
    )]
    [SerializeField]
    private Transform workPoint;

    [Header("Дальность использования")]
    [Tooltip("Максимальное расстояние от камеры до болта, на котором этим ключом можно работать.")]
    [SerializeField, Min(0.2f)]
    private float maximumUseDistance = 1.6f;

    public int WrenchSizeMm => Mathf.Max(1, wrenchSizeMm);

    public Transform WorkPoint =>
        workPoint != null
            ? workPoint
            : transform;

    public float MaximumUseDistance =>
        Mathf.Max(0.2f, maximumUseDistance);

    public bool Fits(CarBolt bolt)
    {
        return bolt != null &&
               bolt.RequiredWrenchSizeMm == WrenchSizeMm;
    }

    public void SetSizeMm(int value)
    {
        wrenchSizeMm = Mathf.Max(1, value);
    }

    public void SetWorkPoint(Transform value)
    {
        workPoint = value;
    }

#if UNITY_EDITOR
    private void Reset()
    {
        HandUsableItem handItem =
            GetComponent<HandUsableItem>();

        if (handItem != null)
        {
            handItem.ConfigureAsTool();
        }

        Transform existing =
            transform.Find("WrenchWorkPoint");

        if (existing != null)
        {
            workPoint = existing;
        }
    }

    private void OnValidate()
    {
        wrenchSizeMm =
            Mathf.Max(
                1,
                wrenchSizeMm);

        maximumUseDistance =
            Mathf.Max(
                0.2f,
                maximumUseDistance);
    }
#endif
}

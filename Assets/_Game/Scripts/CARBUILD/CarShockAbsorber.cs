using UnityEngine;

[DefaultExecutionOrder(210)]
public class CarShockAbsorber : MonoBehaviour
{
    [Header("Автоматические ссылки (Заполняются при установке)")]
    public Transform lowerMountOnArm;
    public Transform upperMountOnChassis;

    [Header("Дочерние элементы самого амортизатора")]
    public Transform shockBody;      // Корпус (нижний стакан)
    public Transform shockRod;       // Шток (верхний штырь)
    public Transform shockSpring;    // Пружина
    public Transform shockCap;       // Неподвижная крышка опоры

    [Header("Параметры длины в спокойном состоянии")]
    [Tooltip("Длина амортизатора в метрах в спокойном (полностью снятом) состоянии детали")]
    public float shockRestLength = 0.5f;

    [Header("Настройки Интенсивности Сжатия (Новое)")]
    [Tooltip("Множитель силы сжатия. Чем выше число, тем сильнее пружина и шток будут сплющиваться при сжатии подвески (попробуйте от 1.1 до 1.5)")]
    [Range(0.5f, 2.0f)] public float compressionIntensity = 1.0f;

    [Tooltip("Минимально допустимый размер пружины и штока (в процентах от оригинала). Защищает от пробития меша кузова.")]
    [Range(0.1f, 0.6f)] public float minScaleLimit = 0.3f;

    [Header("Ручная корректировка углов поворота")]
    [Tooltip("Поворот корпуса вперед/назад (в градусах)")]
    [Range(-45f, 45f)] public float bodyPitchOffset = 0f;
    [Tooltip("Поворот корпуса влево/вправо (в градусах)")]
    [Range(-45f, 45f)] public float bodyRollOffset = 0f;

    private CarPart myPartScript;
    private Vector3 initialSpringScale;
    private Vector3 initialRodScale;

    void Start()
    {
        myPartScript = GetComponent<CarPart>();
        
        if (shockSpring != null) initialSpringScale = shockSpring.localScale;
        if (shockRod != null) initialRodScale = shockRod.localScale;
    }

#if UNITY_EDITOR
    internal void PreviewAt(PartSlot slot)
    {
        lowerMountOnArm = slot.customLowerMount;
        upperMountOnChassis = slot.customUpperMount;
        Start();
        FixedUpdate();
    }
#endif

    void FixedUpdate()
    {
        if (myPartScript == null || !myPartScript.IsAttached) return;
        if (lowerMountOnArm == null || upperMountOnChassis == null) return;

        AnimateShockAbsorber();
    }

   private void AnimateShockAbsorber()
    {
        // 1. ПОЗИЦИОНИРОВАНИЕ КОРНЯ: Нижняя часть (Pivot корня) строго следует за точкой нижнего рычага
        transform.position = lowerMountOnArm.position;

        // A longitudinal reference avoids singularities when the shock is vertical.
        Vector3 targetDirection = upperMountOnChassis.position - transform.position;
        if (targetDirection.sqrMagnitude > .000001f)
        {
            var body = upperMountOnChassis.GetComponentInParent<Rigidbody>();
            Vector3 reference = body ? body.transform.right : upperMountOnChassis.right;
            Vector3 up = Vector3.ProjectOnPlane(reference, targetDirection);
            if (up.sqrMagnitude > .000001f)
                transform.rotation = Quaternion.LookRotation(targetDirection, up) *
                    Quaternion.Euler(bodyPitchOffset, bodyRollOffset, 0f);
        }
        if (myPartScript.Slot) myPartScript.Slot.AdjustPose(transform);
        // Вычисляем текущее «живое» расстояние между рычагом и кузовом в метрах
        float currentTotalDistance = Vector3.Distance(transform.position, upperMountOnChassis.position);

        // 3. НЕПОДВИЖНАЯ КРЫШКА
        if (shockCap != null)
        {
            shockCap.position = upperMountOnChassis.position;
            shockCap.rotation = upperMountOnChassis.rotation;
        }

        // 4. ДИНАМИЧЕСКОЕ ИНТЕНСИВНОЕ СЖАТИЕ ШТОКА И ПРУЖИНЫ
        if (shockRestLength > 0f)
        {
            float baseScaleFactor = currentTotalDistance / shockRestLength;
            float finalScaleFactorZ = 1.0f - ((1.0f - baseScaleFactor) * compressionIntensity);

            // Жесткий ограничитель, чтобы пружина не пробивала кузов
            finalScaleFactorZ = Mathf.Clamp(finalScaleFactorZ, minScaleLimit, 1.3f);

            if (shockSpring != null)
            {
                // Если ваша пружина вытянута по оси Z:
                shockSpring.localScale = new Vector3(initialSpringScale.x, initialSpringScale.y, initialSpringScale.z * finalScaleFactorZ);
            }

            if (shockRod != null)
            {
                // Шток сжимается синхронно по оси Z
                shockRod.localScale = new Vector3(initialRodScale.x, initialRodScale.y, initialRodScale.z * finalScaleFactorZ);
            }
        }
    }
}
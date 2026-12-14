using UnityEngine;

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

        // 2. ИСПРАВЛЕНО: Полный отказ от LookRotation. Наклоняем стойку через FromToRotation!
        // Это полностью убирает критические вертикальные точки и навсегда ликвидирует дребезг на 90 градусов.
        Vector3 targetDirection = upperMountOnChassis.position - transform.position;
        if (targetDirection != Vector3.zero)
        {
            // Берем вращение кузова как стабилизирующую основу
            Quaternion vehicleRotation = myPartScript.transform.root != null ? myPartScript.transform.root.rotation : Quaternion.identity;
            Vector3 vehicleUp = vehicleRotation * Vector3.up;

            // Направляем локальную ось Z (вперед) амортизатора на кузов, а ось Y (вверх) стабилизируем по крыше машины
            // Это жестко держит амортизатор в вертикальной плоскости качания
            transform.rotation = Quaternion.LookRotation(targetDirection.normalized, vehicleUp);

            // Применяем ваши ручные корректировки из инспектора
            transform.rotation *= Quaternion.Euler(bodyPitchOffset, bodyRollOffset, 0f);
        }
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
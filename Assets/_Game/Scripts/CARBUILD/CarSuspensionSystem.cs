using UnityEngine;

public class CarSuspensionSystem : MonoBehaviour
{
    [Header("Ссылки на детали автомобиля")]
    public Transform carChassis;       // Кузов машины (обычный Transform)
    public CarPart topArm;            //  Верхний рычаг
    public CarPart bottomArm;         // Нижний рычаг
    public CarPart wheelHub;          // Ступица колеса

    [Header("Имена дочерних точек деталей (Строго по списку!)")]
    public string point2Name = "Joint_To_Hub";      // На верхнем рычаге (Точка №2)
    public string point3Name = "Top_Mount_Point";   // На ступице (Точка №3)
    public string point5Name = "Joint_To_Hub";      // На нижнем рычаге (Точка №5)
    public string point6Name = "Bottom_Mount_Point";// На ступице (Точка №6)
    public string point7Name = "Steering_Axis";     // Ось поворота ступицы (Точка №7)

    [Header("Настройки Подвески и Гравитации")]
    [Tooltip("Максимальный ход подвески ВНИЗ (провисание колеса в метрах, например 0.4)")]
    public float maxSuspensionDrop = 0.4f;
    [Tooltip("Максимальное сжатие подвески ВВЕРХ (в метрах, например 0.15)")]
    public float maxSuspensionCompress = 0.15f;
    [Tooltip("Слои земли/дороги, на которые колесо должно опираться")]
    public LayerMask groundLayer;

    [Header("Калибровка высоты колеса")]
    [Tooltip("Радиус колеса (расстояние от Точки №7 до земли), чтобы диск не проваливался под пол")]
    public float wheelRadiusCalibration = 0.3f; 

    [Header("Рулевое управление")]
    [Range(-40f, 40f)] 
    public float steeringAngle = 0f; // Выворот колеса влево/вправо

    [Header("Ручная калибровка углов рычагов")]
    [Range(-145f, 145f)] public float topArmAngleOffset = 0f;
    [Range(-145f, 145f)] public float bottomArmAngleOffset = 0f;

    [Header("Инверсия направления движения")]
    public bool invertTopArmDelta = false;
    public bool invertBottomArmDelta = false;

    // Ссылки на дочерние точки деталей
    private Transform tPoint2; 
    private Transform tPoint3; 
    private Transform tPoint5; 
    private Transform tPoint6; 
    private Transform tPoint7; 

    // Закешированные идеальные локальные координаты деталей в момент стыковки
    private Quaternion idealHubLocalRotation;
    private Quaternion idealTopArmLocalRotation;
    private Quaternion idealBottomArmLocalRotation;

    private Vector3 idealHubLocalPosition;
    private Vector3 idealTopArmLocalPosition;
    private Vector3 idealBottomArmLocalPosition;

    [Header("Диагностика Состояния флагов")]
    public bool isHubInitialized = false;
    public bool isTopArmInitialized = false;
    public bool isBottomArmInitialized = false;

    // Смещение ступицы по вертикали (вычисляется динамически через луч)
    private float dynamicHeightOffset = 0f;

    public bool IsSuspensionFullyInitialized()
    {
        return isHubInitialized && isTopArmInitialized && isBottomArmInitialized;
    }

   public void OnPartAttachedToSlot(CarPart part)
{
    if (carChassis == null) return;

    if (part == wheelHub)
    {
        // 1. Кешируем идеальные координаты ступицы относительно кузова
        idealHubLocalRotation = Quaternion.Inverse(carChassis.rotation) * part.transform.rotation;
        idealHubLocalPosition = carChassis.InverseTransformPoint(part.transform.position);
        
        // !!! СТАРЫЙ БЛОК С ПРОВЕРКОЙ part.customWheelRadius ТУТ УДАЛЕН !!!
        // Теперь радиус вычисляется динамически каждый кадр в FixedUpdate

        isHubInitialized = true;
        
        // 2. Ищем дочерние точки на ступице
        tPoint3 = wheelHub.transform.Find(point3Name);
        tPoint6 = wheelHub.transform.Find(point6Name);
        tPoint7 = wheelHub.transform.Find(point7Name);
    }
    else if (part == topArm)
    {
        idealTopArmLocalRotation = Quaternion.Inverse(carChassis.rotation) * part.transform.rotation;
        idealTopArmLocalPosition = carChassis.InverseTransformPoint(part.transform.position);
        isTopArmInitialized = true;
        tPoint2 = topArm.transform.Find(point2Name);
    }
    else if (part == bottomArm)
    {
        idealBottomArmLocalRotation = Quaternion.Inverse(carChassis.rotation) * part.transform.rotation;
        idealBottomArmLocalPosition = carChassis.InverseTransformPoint(part.transform.position);
        isBottomArmInitialized = true;
        tPoint5 = bottomArm.transform.Find(point5Name);
    }
}

    void FixedUpdate()
{
    if (carChassis == null) return;

    if (topArm == null || !topArm.IsAttached) isTopArmInitialized = false;
    if (bottomArm == null || !bottomArm.IsAttached) isBottomArmInitialized = false;
    if (wheelHub == null || !wheelHub.IsAttached) isHubInitialized = false;

    if (!isHubInitialized || !isTopArmInitialized || !isBottomArmInitialized) return;

    // --- НОВЫЙ БЛОК: Автоматическое динамическое обновление радиуса ---
    // Ищем компонент CarPart на самой ступице и всех деталях, которые к ней прикреплены (дочерних)
    CarPart[] childParts = wheelHub.GetComponentsInChildren<CarPart>();
    float maxDetectedRadius = 0.3f; // Базовое значение по умолчанию, если ничего не нашли

    foreach (CarPart part in childParts)
    {
        // Проверяем, что деталь успешно установлена и у нее задан кастомный радиус
        if (part != null && part.IsAttached && part.customWheelRadius > 0f)
        {
            // Если у дочерней детали (покрышки) радиус больше, чем у ступицы/диска — берем его!
            if (part.customWheelRadius > maxDetectedRadius)
            {
                maxDetectedRadius = part.customWheelRadius;
            }
        }
    }
    // Перезаписываем калибровку живым максимальным значением
    wheelRadiusCalibration = maxDetectedRadius;
    // --------------------------------==================================

    if (tPoint2 == null) tPoint2 = topArm.transform.Find(point2Name);
    if (tPoint5 == null) tPoint5 = bottomArm.transform.Find(point5Name);
    if (tPoint3 == null) tPoint3 = wheelHub.transform.Find(point3Name);
    if (tPoint6 == null) tPoint6 = wheelHub.transform.Find(point6Name);
    if (tPoint7 == null) tPoint7 = wheelHub.transform.Find(point7Name);

    if (tPoint2 == null || tPoint5 == null || tPoint3 == null || tPoint6 == null || tPoint7 == null) return;

    CalculateDynamicHeightViaRaycast();
    CalculateSuspensionGeometry();
}

    private void CalculateDynamicHeightViaRaycast()
    {
        Vector3 rayStart = carChassis.TransformPoint(idealHubLocalPosition);
        Vector3 rayDirection = Vector3.down;

        RaycastHit hit;
        float rayDistance = maxSuspensionDrop + wheelRadiusCalibration;

        if (Physics.Raycast(rayStart, rayDirection, out hit, rayDistance, groundLayer, QueryTriggerInteraction.Ignore))
        {
            float distanceToGround = hit.distance;
            float targetOffset = distanceToGround - wheelRadiusCalibration;
            dynamicHeightOffset = Mathf.Clamp(targetOffset, -maxSuspensionCompress, maxSuspensionDrop);
        }
        else
        {
            dynamicHeightOffset = maxSuspensionDrop;
        }
    }

private void CalculateSuspensionGeometry()
    {
        // ------------------------------------------------------------
        // 1. СТУПИЦА (Позиционирование и Рулевое управление)
        // ------------------------------------------------------------
        Vector3 targetHubPosition = carChassis.TransformPoint(idealHubLocalPosition);
        targetHubPosition.y -= dynamicHeightOffset; 

        Vector3 currentWorldHubPos = carChassis.TransformPoint(idealHubLocalPosition);
        targetHubPosition.x = currentWorldHubPos.x;
        targetHubPosition.z = currentWorldHubPos.z;

        Vector3 hubOffset = wheelHub.transform.position - tPoint7.position;
        wheelHub.transform.position = targetHubPosition + hubOffset;

        wheelHub.transform.rotation = carChassis.rotation * idealHubLocalRotation;

        Vector3 kingpinAxis = (tPoint3.position - tPoint6.position).normalized;
        if (kingpinAxis != Vector3.zero && steeringAngle != 0f)
        {
            Quaternion steeringRotation = Quaternion.AngleAxis(steeringAngle, kingpinAxis);
            wheelHub.transform.rotation = steeringRotation * wheelHub.transform.rotation;
        }

        // ------------------------------------------------------------
        // 2. НИЖНИЙ РЫЧАГ (ИСПРАВЛЕНО: Безошибочный SignedAngle относительно кузова)
        // ------------------------------------------------------------
        Vector3 pivot4 = carChassis.TransformPoint(idealBottomArmLocalPosition);
        bottomArm.transform.position = pivot4;

        // Задаем базовое стартовое вращение рычага из слота
        Quaternion baseBottomRot = carChassis.rotation * idealBottomArmLocalRotation;
        bottomArm.transform.rotation = baseBottomRot;

        // Строим два мировых вектора: стартовое направление (в гараже) и текущее (куда ушла ступица)
        // Нам нужно узнать начальное положение точки №5 относительно Pivot №4
        Vector3 initialBottomDir = (carChassis.rotation * idealBottomArmLocalRotation) * Vector3.forward; 
        Vector3 targetBottomDir = tPoint6.position - pivot4;

        if (initialBottomDir != Vector3.zero && targetBottomDir != Vector3.zero)
        {
            // Проецируем оба вектора на поперечную плоскость кузова (ось X кузова является нормалью вращения рычага)
            Vector3 projInitial = Vector3.ProjectOnPlane(initialBottomDir, carChassis.right);
            Vector3 projTarget = Vector3.ProjectOnPlane(targetBottomDir, carChassis.right);

            // Находим чистый, стабильный угол со знаком (-180 до 180 градусов) вокруг оси вращения кузова
            float bottomAngleDelta = Vector3.SignedAngle(projInitial, projTarget, carChassis.right);

            // Применяем инверсию, если модель зеркальная
            if (invertBottomArmDelta)
            {
                bottomAngleDelta = -bottomAngleDelta;
            }

            // Добавляем ручную калибровку угла
            float finalBottomAngle = bottomAngleDelta + bottomArmAngleOffset;

            // Наклоняем рычаг строго вокруг его локальной оси X качания
            bottomArm.transform.Rotate(Vector3.right, finalBottomAngle, Space.Self);
        }

        // ------------------------------------------------------------
        // 3. ВЕРХНИЙ РЫЧАГ (ИСПРАВЛЕНО: Безошибочный SignedAngle относительно кузова)
        // ------------------------------------------------------------
        Vector3 pivot1 = carChassis.TransformPoint(idealTopArmLocalPosition);
        topArm.transform.position = pivot1;

        Quaternion baseTopRot = carChassis.rotation * idealTopArmLocalRotation;
        topArm.transform.rotation = baseTopRot;

        Vector3 initialTopDir = (carChassis.rotation * idealTopArmLocalRotation) * Vector3.forward;
        Vector3 targetTopDir = tPoint3.position - pivot1;

        if (initialTopDir != Vector3.zero && targetTopDir != Vector3.zero)
        {
            // Проецируем векторы верхнего рычага на плоскость качания
            Vector3 projInitial = Vector3.ProjectOnPlane(initialTopDir, carChassis.right);
            Vector3 projTarget = Vector3.ProjectOnPlane(targetTopDir, carChassis.right);

            // Вычисляем стабильный SignedAngle, защищенный от инверсий знака на больших углах
            float topAngleDelta = Vector3.SignedAngle(projInitial, projTarget, carChassis.right);

            if (invertTopArmDelta)
            {
                topAngleDelta = -topAngleDelta;
            }

            float finalTopAngle = topAngleDelta + topArmAngleOffset;

            // Наклоняем верхний рычаг строго вслед за точкой №3
            topArm.transform.Rotate(Vector3.right, finalTopAngle, Space.Self);
        }
    }
}
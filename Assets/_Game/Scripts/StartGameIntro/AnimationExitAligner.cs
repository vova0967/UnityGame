using UnityEngine;

public class AnimationExitAligner : MonoBehaviour
{
    [Header("Ссылки на компоненты персонажа")]
    [Tooltip("Перетащите сюда кость, которая реально поворачивается влево (Hips, Pelvis или HeadBone)")]
    public Transform turningBone;
    
    [Tooltip("Перетащите сюда дочерний визуальный 3D-объект персонажа, где висит компонент Animator")]
    public Transform childVisualModel;

    [Tooltip("Скрипт обзора мыши на камере")]
    public cameralLoock cameraLookScript;

    // Внутренние переменные для непрерывного отслеживания поворота
    private Quaternion _lastRecordedBoneRotation;
    private bool _isTracking = false;

    /// <summary>
    /// Включает режим непрерывного запоминания поворота кости. 
    /// Вызывайте этот метод в самом НАЧАЛЕ вашей кат-сцены.
    /// </summary>
    public void StartTrackingAnimationRotation()
    {
        if (turningBone != null)
        {
            _lastRecordedBoneRotation = turningBone.rotation;
            _isTracking = true;
        }
    }

    void LateUpdate()
    {
        // Каждый кадр, пока идет кат-сцена, мы запоминаем точный мировой поворот кости.
        // Метод LateUpdate вызывается ПОСЛЕ того, как Аниматор подвигал кости, поэтому здесь самые точные данные.
        if (_isTracking && turningBone != null)
        {
            // Берем только горизонтальный разворот кости (игнорируем наклоны вверх/вниз)
            Vector3 forwardDirection = turningBone.forward;
            forwardDirection.y = 0f;
            
            if (forwardDirection != Vector3.zero)
            {
                _lastRecordedBoneRotation = Quaternion.LookRotation(forwardDirection);
            }
        }
    }

    /// <summary>
    /// Вызывается строго в конце кат-сцены ДО возвращения управления.
    /// Жестко разворачивает родительский объект на основе сохраненных в процессе анимации данных.
    /// </summary>
    public void AlignPlayerToAnimationEnd()
    {
        _isTracking = false; // Выключаем слежение

        if (cameraLookScript == null)
            cameraLookScript = GetComponentInChildren<cameralLoock>();
        if (cameraLookScript == null) 
            cameraLookScript = FindAnyObjectByType<cameralLoock>();

        Animator animator = childVisualModel != null ? childVisualModel.GetComponent<Animator>() : GetComponentInChildren<Animator>();

        // 1. ВРЕМЕННО ОТКЛЮЧАЕМ АНИМАТОР, чтобы он потерял контроль над костями меша
        if (animator != null) animator.enabled = false;

        // 2. ЖЕСТКО РАЗВОРАЧИВАЕМ РОДИТЕЛЯ (playerBody) в ту сторону, которую мы успели запомнить до сброса анимации
        if (cameraLookScript != null && cameraLookScript.playerBody != null)
        {
            cameraLookScript.playerBody.rotation = _lastRecordedBoneRotation;
        }
        else
        {
            transform.rotation = _lastRecordedBoneRotation;
        }

        // 3. ВЫРАВНИВАЕМ МОДЕЛЬ И КОСТИ: Теперь, когда родитель физически развернут налево,
        // мы принудительно выпрямляем локальные координаты меша и костей, чтобы они смотрели прямо по родителю
        if (childVisualModel != null)
        {
            childVisualModel.localRotation = Quaternion.identity;
            childVisualModel.localPosition = new Vector3(0f, -1.0340004f, 0f); // Ваша высота
        }

        if (turningBone != null)
        {
            turningBone.localRotation = Quaternion.identity;
        }

        // 4. СИНХРОНИЗИРУЕМ СКРИПТ ОБЗОРА МЫШИ
        if (cameraLookScript != null)
        {
            cameraLookScript.ForceSyncRotationOnExit();
        }

        // 5. ВКЛЮЧАЕМ АНИМАТОР ОБРАТНО: Он просыпается и видит, что персонаж уже стоит идеально ровно в пространстве
        if (animator != null)
        {
            animator.enabled = true;
            animator.Update(0f); // Мгновенно обновляем кадр
        }

    }
}

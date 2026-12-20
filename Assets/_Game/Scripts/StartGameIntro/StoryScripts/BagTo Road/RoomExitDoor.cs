using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Events; // ОБЯЗАТЕЛЬНО: Пространство имен для работы с Unity Events

public class RoomExitDoor : MonoBehaviour
{
    [Header("Ссылки")]
    public BagManager bagManager;
    [Tooltip("Перетащите сюда ваше 3D-письмо со сцены")]
    public LetterPickup letterScript;

    [Header("Настройки перехода")]
    [Tooltip("Точное имя следующей сцены Unity для загрузки, если все вещи собраны")]
    public string nextSceneName = "GarageScene";

    // ====================================================================
    // НОВОЕ: Событие, которое срабатывает при попытке выйти без вещей
    // ====================================================================
    [Header("События Взаимодействия")]
    [Tooltip("Сюда можно привязать вызов диалога, который сработает, если игрок нажал E на дверь, но еще НЕ собрал все 4 вещи")]
    public UnityEvent onTryExitWithoutItems;
    // ====================================================================

    /// <summary>
    /// Вызывается из CameraRayManager при нажатии E на дверь
    /// </summary>
       public void InteractWithDoor()
    {
        // 1. БЛОКИРОВКА: Если письмо не прочитано — дверь вообще игнорирует нажатия
        if (!LetterPickup.hasBeenReadAtLeastOnce) return;

        // ====================================================================
        // НОВОЕ: Блокируем повторное срабатывание, пока прошлый диалог на экране не завершен
        // ====================================================================
        if (SubtitleManager.Instance != null && SubtitleManager.Instance.IsDisplaying)
        {
            return; 
        }
        // ====================================================================

        if (bagManager == null) return;

        // 2. ПРОВЕРКА СБОРА ВЕЩЕЙ
        if (bagManager.isBagComplete)
        {
            if (nextSceneName == "title 3" && gameObject.scene.name == "title 2")
                VillageJourney.FromIntro();
            SceneManager.LoadScene(nextSceneName);
        }
        else
        {
            // НЕ собрал вещи -> Активируем наше Unity Event событие диалога
            if (onTryExitWithoutItems != null)
            {
                onTryExitWithoutItems.Invoke();
            }
        }
    }
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class IntroCutsceneManager : MonoBehaviour
{
    [System.Serializable]
    public class CutsceneAudioCue
    {
        [Tooltip("Название звука (для удобства в инспекторе)")]
        public string cueName;
        [Tooltip("Перетащите сюда аудиофайл из папки проекта (для фоновых звуков/шумов)")]
        public AudioClip audioClip; 
        [Tooltip("Точное время в секундах от НАЧАЛА кат-сцены, когда должен прозвучать этот звук")]
        public float timeTrigger;
        [HideInInspector] public bool hasPlayed = false; 
    }

    [Header("Настройки Игрока и Обзора")]
    public TestCharecterController playerController;
    public Animator playerAnimator;
    public string introAnimStateName = "IntroAnimation";

    [Header("Настройки Экрана (UI)")]
    public CanvasGroup blackScreenCanvasGroup;
    [Tooltip("Перетащите сюда объект текста (например, Название игры), который находится внутри черного экрана. Он будет отключен после проявления вида.")]
    public GameObject introTextObject;

    [Header("Настройки Времени и Камеры")]
    [Tooltip("Продолжительность всей вашей вступительной FBX-анимации в секундах")]
    public float introAnimationDuration = 5.0f;
    [Tooltip("Время плавного появления из черного экрана на старте")]
    public float fadeInDuration = 1.5f;

    [Space(10)]
    [Header("Настройки Направления и Времени Зума")]
    [Tooltip("Время ПЛАВНОГО ПРИБЛИЖЕНИЯ камеры (FOV 60 -> 40) на старте кат-сцены")]
    public float fovZoomInDuration = 1.5f; 
    [Tooltip("Точное время в секундах от НАЧАЛА кат-сцены, когда камера ДОЛЖНА НАЧАТЬ отдаляться назад")]
    public float fovZoomOutStartTime = 3.5f;
    [Tooltip("Время, за которое камера ПЛАВНО ОТДАЛИТСЯ обратно к FOV 60 после старта отдаления")]
    public float fovZoomOutDuration = 1.0f; 

    [Space(10)]
    [Header("Финальное поведение кат-сцены")]
    [Tooltip("Включать ли РЕЗКОЕ ЗАТЕМНЕНИЕ экрана (черный экран) сразу по окончании анимации?")]
    public bool enableFinalFadeOut = true; 
    [Tooltip("Возвращать ли УПРАВЛЕНИЕ игроку (размораживать ходьбу, обзор мыши и RigBuilder) после завершения кат-сцены?")]
    public bool restoreControlOnEnd = false; 

    // ====================================================================
    // НОВОЕ: Настройка плавности возврата костей
    // ====================================================================
    [Tooltip("Время в секундах, за которое веса RigBuilder плавно вернутся в 1 после окончания кат-сцены")]
    public float rigFadeInDuration = 1.0f; 
    // ====================================================================

    [Header("Звуковые эффекты в тайминг (Фоновые)")]
    public AudioSource cutsceneAudioSource;
    public List<CutsceneAudioCue> audioCues = new List<CutsceneAudioCue>();

    private cameralLoock mouseLook;
    private RigBuilder playerRigBuilder;
    private Camera playerCamera;
    private float defaultFOV = 60f;
    private float targetFOV = 40f;

    void Start()
    {
        if (playerController != null)
        {
            mouseLook = playerController.GetComponentInChildren<cameralLoock>();
            if (mouseLook == null) mouseLook = FindAnyObjectByType<cameralLoock>();
            
            if (playerAnimator == null)
                playerAnimator = playerController.GetComponent<Animator>();
        }

        if (mouseLook != null)
        {
            playerCamera = mouseLook.GetComponent<Camera>();
            if (playerCamera == null) playerCamera = Camera.main;
            
            playerRigBuilder = playerController.GetComponent<RigBuilder>();
            if (playerRigBuilder == null) playerRigBuilder = playerController.GetComponentInChildren<RigBuilder>();
        }

        if (cutsceneAudioSource == null)
        {
            cutsceneAudioSource = GetComponent<AudioSource>();
        }

        StartCoroutine(PlayIntroCutscene());
    }

    private IEnumerator PlayIntroCutscene()
    {
        foreach (var cue in audioCues)
        {
            cue.hasPlayed = false;
        }

        if (playerController != null)
        {
            playerController.FreezeController(true);
        }

        if (blackScreenCanvasGroup != null)
        {
            blackScreenCanvasGroup.alpha = 1f;
        }

        if (introTextObject != null)
        {
            introTextObject.SetActive(true);
        }

        yield return null;

        // На старте жестко убираем веса в ноль, чтобы FBX-анимация проигрывалась без искажений
        if (playerRigBuilder != null && playerRigBuilder.layers != null)
        {
            foreach (var layer in playerRigBuilder.layers)
            {
                if (layer.rig != null) layer.rig.weight = 0f;
                layer.active = false;
            }
            playerRigBuilder.Build(); 
        }

        if (mouseLook != null)
        {
            mouseLook.followHeadRotation = true;
        }

        if (playerCamera != null)
        {
            playerCamera.fieldOfView = defaultFOV;
        }

        if (playerAnimator != null && !string.IsNullOrEmpty(introAnimStateName))
        {
            playerAnimator.Play(introAnimStateName);
        }

        float elapsed = 0f;
        bool hasDeactivatedText = false; 

        while (elapsed < introAnimationDuration)
        {
            elapsed += Time.deltaTime;

            if (cutsceneAudioSource != null && audioCues != null)
            {
                foreach (var cue in audioCues)
                {
                    if (!cue.hasPlayed && elapsed >= cue.timeTrigger)
                    {
                        if (cue.audioClip != null)
                        {
                            cutsceneAudioSource.PlayOneShot(cue.audioClip); 
                        }
                        cue.hasPlayed = true; 
                    }
                }
            }

            if (blackScreenCanvasGroup != null && elapsed <= fadeInDuration)
            {
                blackScreenCanvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / fadeInDuration);
            }

            if (!hasDeactivatedText && elapsed > fadeInDuration)
            {
                if (introTextObject != null)
                {
                    introTextObject.SetActive(false);
                }
                hasDeactivatedText = true;
            }

            if (playerCamera != null)
            {
                if (elapsed <= fovZoomInDuration)
                {
                    float t = elapsed / fovZoomInDuration;
                    float smoothT = Mathf.SmoothStep(0f, 1f, t);
                    playerCamera.fieldOfView = Mathf.Lerp(defaultFOV, targetFOV, smoothT);
                }
                else if (elapsed >= fovZoomOutStartTime)
                {
                    float elapsedZoomOut = elapsed - fovZoomOutStartTime;
                    float t = Mathf.Clamp01(elapsedZoomOut / fovZoomOutDuration);
                    float smoothT = Mathf.SmoothStep(0f, 1f, t);
                    playerCamera.fieldOfView = Mathf.Lerp(targetFOV, defaultFOV, smoothT);
                }
                else
                {
                    playerCamera.fieldOfView = targetFOV;
                }
            }

            yield return null;
        }

        if (playerCamera != null) playerCamera.fieldOfView = defaultFOV;

        // Обработка финального затемнения
        if (blackScreenCanvasGroup != null)
        {
            blackScreenCanvasGroup.alpha = enableFinalFadeOut ? 1f : 0f; 
        }

        if (restoreControlOnEnd)
        {
            if (mouseLook != null)
            {
                mouseLook.followHeadRotation = false;
                mouseLook.SyncRotationAfterFix();
            }

            // ====================================================================
            // ИСПРАВЛЕНО: ПЛАВНОЕ НАРАСТАНИЕ ВЕСОВ RIG BUILDER (ИНВЕРСНОЙ КИНЕМАТИКИ)
            // ====================================================================
            if (playerRigBuilder != null && playerRigBuilder.layers != null && playerRigBuilder.layers.Count > 0)
            {
                // Сначала принудительно пробуждаем активность слоев, чтобы Unity начала их просчитывать
                foreach (var layer in playerRigBuilder.layers)
                {
                    layer.active = true;
                    if (layer.rig != null) layer.rig.weight = 0f; // Оставляем вес пока нулевым
                }
                playerRigBuilder.Build(); // Пересобираем граф костей один раз перед интерполяцией

                // Цикл плавного нарастания веса от 0.0 до 1.0 на основе переменной rigFadeInDuration
                float rigElapsed = 0f;
                float fadeDuration = rigFadeInDuration > 0f ? rigFadeInDuration : 0.5f;

                while (rigElapsed < fadeDuration)
                {
                    rigElapsed += Time.deltaTime;
                    float t = rigElapsed / fadeDuration;
                    float smoothWeight = Mathf.SmoothStep(0f, 1f, t); // Мягкое сглаживание углов перехода

                    foreach (var layer in playerRigBuilder.layers)
                    {
                        if (layer.rig != null)
                        {
                            layer.rig.weight = smoothWeight; // Плавно увеличиваем вес IK-цепочек рук
                        }
                    }
                    yield return null; // Ждем следующий кадр
                }

                // Финальная жесткая фиксация весов в единицу
                foreach (var layer in playerRigBuilder.layers)
                {
                    if (layer.rig != null) layer.rig.weight = 1f;
                }
            }
            // ====================================================================
        // Только после того, как руки плавно легли на свои места, возвращаем управление игроку
            if (playerController != null)
            {
                playerController.FreezeController(false);
            }
        }

        }

    public void TriggerDialogueEvent(string encodedData)
    {
        DialogueEventUtility.Trigger(encodedData, cutsceneAudioSource);
    }
}

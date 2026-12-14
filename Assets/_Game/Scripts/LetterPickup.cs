using UnityEngine;
using TMPro;
using UnityEngine.Events;
using UnityEngine.Localization.Settings;

public class LetterPickup : MonoBehaviour
{
    public static bool hasBeenReadAtLeastOnce;
    public static LetterPickup CurrentReading { get; private set; }

    [Header("Настройки таблицы локализации")]
    public string tableName = "DialoguesTable";
    public string letterLocalizationKey = "story_letter_01";
    public string closeHintLocalizationKey = "ui_close_letter_hint";

    [Header("Ссылки на UI")]
    public CanvasGroup letterPanelCanvasGroup;
    public TextMeshProUGUI letterTextMesh;
    public TextMeshProUGUI closeHintTextMesh;

    [Header("Звук")]
    public AudioClip openSound;
    public AudioSource audioSource;

    [Header("Поведение")]
    public bool OneRead = true;

    [Header("События")]
    public UnityEvent onLetterClosed;

    [HideInInspector] public bool isReading;

    private CameraRayManager rayManager;

    private void Start()
    {
        rayManager = FindAnyObjectByType<CameraRayManager>();

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();

            if (audioSource == null && Camera.main != null)
            {
                audioSource = Camera.main.GetComponent<AudioSource>();
            }
        }

        SetPanelVisible(false);
    }

    public void Interact()
    {
        if (isReading)
        {
            CloseLetterSequence();
        }
        else
        {
            OpenLetter();
        }
    }

    private void OpenLetter()
    {
        // Одновременно читается только одно письмо.
        if (CurrentReading != null && CurrentReading != this)
        {
            CurrentReading.CloseLetterSequence();
        }

        isReading = true;
        CurrentReading = this;

        if (audioSource != null && openSound != null)
        {
            audioSource.PlayOneShot(openSound);
        }

        if (rayManager != null && rayManager.controller != null)
        {
            rayManager.controller.FreezeController(true);
        }

        var stringDatabase = LocalizationSettings.StringDatabase;

        if (letterTextMesh != null)
        {
            try
            {
                letterTextMesh.text = stringDatabase.GetLocalizedString(tableName, letterLocalizationKey);
            }
            catch
            {
                letterTextMesh.text = letterLocalizationKey;
            }
        }

        if (closeHintTextMesh != null)
        {
            try
            {
                closeHintTextMesh.text = stringDatabase.GetLocalizedString(tableName, closeHintLocalizationKey);
            }
            catch
            {
                closeHintTextMesh.text = closeHintLocalizationKey;
            }
        }

        SetPanelVisible(true);
    }

    private void CloseLetterSequence()
    {
        if (!isReading)
        {
            return;
        }

        isReading = false;

        if (CurrentReading == this)
        {
            CurrentReading = null;
        }

        hasBeenReadAtLeastOnce = true;
        SetPanelVisible(false);

        if (rayManager != null && rayManager.controller != null)
        {
            rayManager.controller.FreezeController(false);
        }

        onLetterClosed?.Invoke();

        if (OneRead)
        {
            enabled = false;
        }
    }

    private void SetPanelVisible(bool visible)
    {
        if (letterPanelCanvasGroup == null)
        {
            return;
        }

        letterPanelCanvasGroup.alpha = visible ? 1f : 0f;
        letterPanelCanvasGroup.blocksRaycasts = visible;
        letterPanelCanvasGroup.interactable = visible;
    }

    private void OnDisable()
    {
        if (CurrentReading == this)
        {
            if (rayManager != null && rayManager.controller != null)
            {
                rayManager.controller.FreezeController(false);
            }

            CurrentReading = null;
            isReading = false;
            SetPanelVisible(false);
        }
    }
}

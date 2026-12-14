using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

public class SubtitleManager : MonoBehaviour
{
    public static SubtitleManager Instance { get; private set; }

    public bool IsDisplaying => activeSubtitleCoroutine != null;

    [Header("UI")]
    public TextMeshProUGUI subtitleTextMesh;

    [Header("Цвет текста")]
    public Color playerTextColor = Color.white;
    public Color npcTextColor = Color.yellow;

    [Header("Локализация")]
    public string tableName = "DialoguesTable";

    private Coroutine activeSubtitleCoroutine;

    public enum SpeakerType
    {
        Player,
        NPC
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (subtitleTextMesh != null)
        {
            subtitleTextMesh.text = string.Empty;
        }
    }

    public void DisplaySubtitle(
        string localizationKey,
        SpeakerType speaker,
        float duration,
        AudioSource audioSource = null,
        AudioClip audioClip = null)
    {
        ClearSubtitles();

        activeSubtitleCoroutine = StartCoroutine(
            ShowSubtitleSequence(
                localizationKey,
                speaker,
                Mathf.Max(0f, duration),
                audioSource,
                audioClip));
    }

    private IEnumerator ShowSubtitleSequence(
        string key,
        SpeakerType speaker,
        float duration,
        AudioSource source,
        AudioClip clip)
    {
        if (subtitleTextMesh != null)
        {
            subtitleTextMesh.color =
                speaker == SpeakerType.Player
                    ? playerTextColor
                    : npcTextColor;

            subtitleTextMesh.text = "...";
        }

        if (source != null && clip != null)
        {
            source.PlayOneShot(clip);
        }

        var database =
            UnityEngine.Localization.Settings.LocalizationSettings.StringDatabase;

        AsyncOperationHandle<string> loadHandle =
            database.GetLocalizedStringAsync(tableName, key);

        yield return loadHandle;

        if (subtitleTextMesh != null)
        {
            subtitleTextMesh.text =
                loadHandle.Status == AsyncOperationStatus.Succeeded
                    ? loadHandle.Result
                    : key;
        }

        if (duration > 0f)
        {
            yield return new WaitForSeconds(duration);
        }

        if (subtitleTextMesh != null)
        {
            subtitleTextMesh.text = string.Empty;
        }

        activeSubtitleCoroutine = null;
    }

    public void ClearSubtitles()
    {
        if (activeSubtitleCoroutine != null)
        {
            StopCoroutine(activeSubtitleCoroutine);
            activeSubtitleCoroutine = null;
        }

        if (subtitleTextMesh != null)
        {
            subtitleTextMesh.text = string.Empty;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Общая обработка строк Animation Event вида:
/// Speaker|LocalizationKey|OptionalAudioResourceName.
/// Убирает дублирование одинакового кода в нескольких сценовых компонентах.
/// </summary>
public static class DialogueEventUtility
{
    private static readonly Dictionary<string, AudioClip> AudioCache =
        new Dictionary<string, AudioClip>(StringComparer.Ordinal);

    public static void Trigger(
        string encodedData,
        AudioSource audioSource,
        float fallbackDuration = 3.5f,
        float audioTail = 0.5f)
    {
        if (SubtitleManager.Instance == null ||
            string.IsNullOrWhiteSpace(encodedData))
        {
            return;
        }

        string[] parts = encodedData.Split('|');

        if (parts.Length < 2)
        {
            return;
        }

        SubtitleManager.SpeakerType speaker =
            parts[0].Trim().Equals("NPC", StringComparison.OrdinalIgnoreCase)
                ? SubtitleManager.SpeakerType.NPC
                : SubtitleManager.SpeakerType.Player;

        string localizationKey = parts[1].Trim();

        if (string.IsNullOrEmpty(localizationKey))
        {
            return;
        }

        AudioClip clip = null;

        if (parts.Length >= 3)
        {
            string clipName = parts[2].Trim();

            if (!string.IsNullOrEmpty(clipName))
            {
                clip = LoadVoiceClip(clipName);
            }
        }

        float duration = clip != null
            ? clip.length + Mathf.Max(0f, audioTail)
            : Mathf.Max(0f, fallbackDuration);

        SubtitleManager.Instance.DisplaySubtitle(
            localizationKey,
            speaker,
            duration,
            audioSource,
            clip);
    }

    private static AudioClip LoadVoiceClip(string resourceName)
    {
        if (AudioCache.TryGetValue(resourceName, out AudioClip cachedClip))
        {
            return cachedClip;
        }

        AudioClip clip = Resources.Load<AudioClip>(resourceName);
        AudioCache[resourceName] = clip;
        return clip;
    }
}

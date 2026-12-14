using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class Boombox : MonoBehaviour
{
    [Header("Список треков")]
    public List<AudioClip> playlist = new List<AudioClip>();

    private AudioSource audioSource;
    private int currentTrackIndex = 0;

    void Start()
    {
        audioSource = GetComponent<AudioSource>();
        
        // Отключаем цикличный повтор одного трека, чтобы работал плейлист
        audioSource.loop = false; 

        if (playlist.Count > 0)
        {
            PlayTrack(currentTrackIndex);
        }
        else
        {
            Debug.LogWarning("Плейлист бумбокса пуст!");
        }
    }

    void Update()
    {
        // Если трек закончился сам, включаем следующий
        if (!audioSource.isPlaying && playlist.Count > 0)
        {
            NextTrack();
        }

        // Управление для теста (Клавиши N - следующий, B - предыдущий)
        if (Input.GetKeyDown(KeyCode.N)) NextTrack();
        if (Input.GetKeyDown(KeyCode.B)) PreviousTrack();
    }

    public void PlayTrack(int index)
    {
        if (index >= 0 && index < playlist.Count)
        {
            currentTrackIndex = index;
            audioSource.clip = playlist[currentTrackIndex];
            audioSource.Play();
        }
    }

    public void NextTrack()
    {
        if (playlist.Count == 0) return;
        currentTrackIndex = (currentTrackIndex + 1) % playlist.Count;
        PlayTrack(currentTrackIndex);
    }

    public void PreviousTrack()
    {
        if (playlist.Count == 0) return;
        currentTrackIndex--;
        if (currentTrackIndex < 0) currentTrackIndex = playlist.Count - 1;
        PlayTrack(currentTrackIndex);
    }
}
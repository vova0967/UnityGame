using UnityEngine;
using UnityEngine.SceneManagement;

public class SubtitlesTimeLine : MonoBehaviour
{
    public AudioSource dialogueAudioSource;

    private void Awake()
    {
        if (dialogueAudioSource == null)
        {
            dialogueAudioSource = GetComponent<AudioSource>();
        }
    }

    public void TriggerDialogueEvent(string encodedData)
    {
        DialogueEventUtility.Trigger(encodedData, dialogueAudioSource);
    }

    public void TriggerLoadLevelEvent(int sceneIndex)
    {
        SceneManager.LoadScene(sceneIndex);
    }
}

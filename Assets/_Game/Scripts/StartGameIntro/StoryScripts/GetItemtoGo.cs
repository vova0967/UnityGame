using UnityEngine;

public class GetItemtoGo : MonoBehaviour
{
    public AudioSource dialogueAudioSource;

    public void TriggerDialogueEvent(string encodedData)
    {
        DialogueEventUtility.Trigger(encodedData, dialogueAudioSource);
    }
}

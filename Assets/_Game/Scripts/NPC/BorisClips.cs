using UnityEngine;

// Clip references use the subasset IDs from the original artist's Humanoid import.
public sealed class BorisClips : ScriptableObject
{
    public AnimationClip[] clips;
    public GameObject chair, crate;
}

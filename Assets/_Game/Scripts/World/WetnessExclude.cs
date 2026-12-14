using UnityEngine;

[DisallowMultipleComponent]
public sealed class WetnessExclude : MonoBehaviour
{
    [Tooltip("If enabled, all child Renderers/Terrains are also excluded from automatic wetness.")]
    [SerializeField] private bool includeChildren = true;

    public bool IncludeChildren => includeChildren;

    public bool Excludes(Transform candidate)
    {
        if (candidate == null)
            return false;

        if (candidate == transform)
            return true;

        return includeChildren && candidate.IsChildOf(transform);
    }
}

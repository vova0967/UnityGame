using UnityEngine;

internal static class HandMotion
{
    // Consume only this phase's part of the frame. The next phase gets any overshoot.
    public static float Step(ref float elapsed, ref float remaining, float duration)
    {
        float left = Mathf.Max(0f, duration - elapsed);
        if (remaining >= left)
        {
            remaining -= left;
            elapsed = duration;
            return 1f;
        }

        elapsed += remaining;
        remaining = 0f;
        return elapsed / duration;
    }

    // Offset in the parent's rotation frame, in metres. The measured displacement
    // already includes the whole hierarchy's scale, including nested grip points.
    public static Vector3 Offset(Transform parent, Transform point)
    {
        return Quaternion.Inverse(parent.rotation) * (point.position - parent.position);
    }
}

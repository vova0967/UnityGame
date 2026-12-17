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

    // Minimum-jerk reach. Only an actually completed phase may signal contact.
    public static float Ease(float t)
    {
        if (t >= 1f) return 1f;
        return Mathf.Min(0.999999f, t * t * t * (10f + t * (-15f + 6f * t)));
    }

    // Camera-relative bow, capped in metres. Both socket endpoints stay exact.
    public static Vector3 Arc(Vector3 start, Vector3 end, float t, Vector3 bow)
    {
        if (t <= 0f) return start;
        if (t >= 1f) return end;
        float reach = Mathf.Min(1f, (end - start).magnitude / 0.32f);
        return Vector3.Lerp(start, end, t) + bow * (4f * t * (1f - t) * reach);
    }

    // Offset in the parent's rotation frame, in metres. The measured displacement
    // already includes the whole hierarchy's scale, including nested grip points.
    public static Vector3 Offset(Transform parent, Transform point)
    {
        return Quaternion.Inverse(parent.rotation) * (point.position - parent.position);
    }
}

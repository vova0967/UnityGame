using UnityEngine;

// Only the first solid contact of a real player throw can provoke an NPC.
[DisallowMultipleComponent]
public sealed class NPCThrownObject : MonoBehaviour
{
    private Transform player;
    private Rigidbody body;
    private float expires;

    internal static void Arm(Rigidbody body, Transform source)
    {
        var marker = body.GetComponent<NPCThrownObject>();
        if (!marker) marker = body.gameObject.AddComponent<NPCThrownObject>();
        marker.body = body;
        marker.player = source;
        marker.expires = Time.time + 5f;
    }

    public void Disarm() => player = null;
    private void OnDisable() => Disarm();

    private void OnCollisionEnter(Collision collision)
    {
        if (!player || !body || body.isKinematic || Time.time > expires ||
            collision.transform.IsChildOf(player.root)) return;
        var source = player;
        Disarm();
        var npc = collision.collider.GetComponentInParent<NPCReactionController>();
        if (!npc || collision.contactCount == 0 || collision.relativeVelocity.sqrMagnitude < 1f) return;
        ContactPoint contact = collision.GetContact(0);
        Vector3 velocity = collision.relativeVelocity;
        if (Vector3.Dot(velocity, contact.normal) > 0f) velocity = -velocity;
        npc.Hit(source, contact.point, velocity, body.mass);
    }
}

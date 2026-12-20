using System.Collections.Generic;
using UnityEngine;

// A collision can involve several body panels. Count each pedestrian once per impact.
[RequireComponent(typeof(Rigidbody))]
public sealed class VehicleImpact : MonoBehaviour
{
    [SerializeField, Min(0)] float minimumKmh=4;
    [SerializeField, Min(1)] float severeKmh=55;
    Rigidbody body;
    Vector3 velocity;
    readonly Dictionary<Transform,float> struck=new Dictionary<Transform,float>();

    void Awake() { body=GetComponent<Rigidbody>(); }
    void FixedUpdate() { velocity=body.linearVelocity; }

    void OnCollisionEnter(Collision collision)
    {
        if(body.isKinematic || collision.contactCount==0)return;
        var npc=collision.collider.GetComponentInParent<NPCReactionController>();
        var player=npc ? null : collision.collider.GetComponentInParent<TestCharecterController>();
        if(!npc && !player)return;
        if(player && player.controller && !player.controller.enabled)return;
        Vector3 travel=Vector3.ProjectOnPlane(velocity,Vector3.up);
        float closing=0;
        for(int i=0;i<collision.contactCount;i++)
            closing=Mathf.Max(closing,-Vector3.Dot(travel,collision.GetContact(i).normal));
        Apply(npc ? npc.transform : player.transform,npc,travel,closing);
    }

    // CharacterController.Move can report a contact only to the pedestrian.
    internal void HitWalker(TestCharecterController player,Vector3 normal)
    {
        if(!isActiveAndEnabled || !body || body.isKinematic)return;
        Vector3 travel=Vector3.ProjectOnPlane(velocity,Vector3.up);
        Apply(player.transform,null,travel,Vector3.Dot(travel,normal));
    }

    void Apply(Transform victim,NPCReactionController npc,Vector3 travel,float closing)
    {
        if(struck.TryGetValue(victim,out float until) && Time.time<until)return;
        float kmh=closing*3.6f;
        if(kmh<minimumKmh)return;
        float fraction=Mathf.InverseLerp(minimumKmh,Mathf.Max(minimumKmh+1,severeKmh),kmh);
        float damage=Mathf.Lerp(3,100,fraction*fraction);
        struck[victim]=Time.time+1.5f;
        if(npc)npc.VehicleHit(travel.normalized,damage);
        else if(PlayerNeedsSystem.Instance)PlayerNeedsSystem.Instance.Damage(damage);
    }
}

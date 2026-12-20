using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Bone = UnityEngine.HumanBodyBones;

// Separate, metre-scale physics proxies avoid putting dynamic bodies under the
// FBX armature's non-unit scale. Only instantiated while the NPC is unconscious.
internal sealed class NPCRagdoll
{
    private sealed class Link
    {
        public Transform bone;
        public Rigidbody body;
        public Quaternion restRotation, fallenRotation;
        public Vector3 restPosition, fallenPosition;
    }

    private readonly List<Link> links = new List<Link>(12);
    private readonly Animator animator;
    private readonly Transform root;
    private readonly CapsuleCollider capsule;
    private readonly GameObject rig;
    private Rigidbody hips, head;
    private bool capsuleEnabled, agentEnabled, animatorEnabled, recovering;
    private float start;

    public static NPCRagdoll Create(Animator animator, Transform root)
    {
        if (!animator.GetBoneTransform(Bone.Hips) || !animator.GetBoneTransform(Bone.Head) ||
            !animator.GetBoneTransform(Bone.Spine)) return null;
        return new NPCRagdoll(animator, root);
    }

    private NPCRagdoll(Animator animator, Transform root)
    {
        this.animator = animator;
        this.root = root;
        capsule = root.GetComponent<CapsuleCollider>();
        rig = new GameObject("NPC ragdoll");
        rig.transform.SetParent(root, false);
        var spine = animator.GetBoneTransform(Bone.Spine);
        var skull = animator.GetBoneTransform(Bone.Head);
        var neck = animator.GetBoneTransform(Bone.Neck);
        float h = Mathf.Max(1f, Vector3.Distance(skull.position, root.position) / 0.88f);
        hips = Add(Bone.Hips, spine.position, null, 13f, h * 0.088f, 0f);
        var torso = Add(Bone.Spine, neck ? neck.position : skull.position, hips, 23f, h * 0.086f, 28f);
        head = Add(Bone.Head, skull.position + root.up * (0.10f * h), torso, 5f, h * 0.065f, 38f);
        Limb(Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot, hips, h, true);
        Limb(Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot, hips, h, true);
        Limb(Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand, torso, h, false);
        Limb(Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand, torso, h, false);
    }

    private void Limb(Bone upper, Bone lower, Bone end, Rigidbody parent, float h, bool leg)
    {
        var joint = animator.GetBoneTransform(lower);
        var extremity = animator.GetBoneTransform(end);
        if (!joint || !extremity || !animator.GetBoneTransform(upper)) return;
        var first = Add(upper, joint.position, parent, leg ? 7f : 3f,
            h * (leg ? 0.046f : 0.031f), leg ? 56f : 76f);
        Add(lower, extremity.position, first, leg ? 4f : 2f,
            h * (leg ? 0.036f : 0.025f), 12f, leg ? 1 : -1);
    }

    private Rigidbody Add(Bone id, Vector3 end, Rigidbody parent, float mass, float radius,
        float swing, int hinge = 0)
    {
        Transform bone = animator.GetBoneTransform(id);
        var proxy = new GameObject(id.ToString());
        proxy.layer = LayerMask.NameToLayer("Ignore Raycast");
        proxy.transform.SetParent(rig.transform, true);
        proxy.transform.SetPositionAndRotation(bone.position, bone.rotation);
        var shape = new GameObject("Volume");
        shape.layer = proxy.layer;
        shape.transform.SetParent(proxy.transform, false);
        shape.transform.position = (bone.position + end) * 0.5f;
        shape.transform.rotation = Quaternion.FromToRotation(Vector3.up, end - bone.position);
        var volume = shape.AddComponent<CapsuleCollider>();
        volume.radius = radius;
        volume.height = Mathf.Max(2f * radius, (end - bone.position).magnitude);
        var body = proxy.AddComponent<Rigidbody>();
        body.mass = mass;
        body.solverIterations = 12;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        if (parent)
        {
            var joint = proxy.AddComponent<CharacterJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            joint.enableProjection = true;
            Vector3 axis = Vector3.ProjectOnPlane(root.right, (end - bone.position).normalized);
            if (axis.sqrMagnitude < 0.05f) axis = root.forward;
            joint.axis = bone.InverseTransformDirection(axis.normalized);
            joint.swingAxis = bone.InverseTransformDirection((end - bone.position).normalized);
            joint.lowTwistLimit = new SoftJointLimit { limit = hinge < 0 ? -115 : hinge > 0 ? -8 : -swing };
            joint.highTwistLimit = new SoftJointLimit { limit = hinge > 0 ? 115 : hinge < 0 ? 8 : swing };
            joint.swing1Limit = joint.swing2Limit = new SoftJointLimit { limit = swing };
        }
        links.Add(new Link { body = body, bone = bone, restPosition = bone.localPosition,
            restRotation = bone.localRotation });
        return body;
    }

    public void Fall(NavMeshAgent agent, Vector3 momentum, bool vehicle = false)
    {
        capsuleEnabled = capsule && capsule.enabled;
        agentEnabled = agent.enabled;
        animatorEnabled = animator.enabled;
        if (capsule) capsule.enabled = false;
        agent.enabled = false;
        animator.enabled = false;
        if (vehicle)
        {
            float totalMass = 0;
            foreach (var link in links) totalMass += link.body.mass;
            foreach (var link in links)
                link.body.AddForce(momentum / totalMass, ForceMode.VelocityChange);
            hips.AddForce(momentum * .1f, ForceMode.Impulse);
        }
        else head.AddForce(Vector3.ClampMagnitude(momentum, 24f), ForceMode.Impulse);
    }

    public void ApplyPose()
    {
        if (!recovering)
        {
            foreach (var link in links)
                link.bone.SetPositionAndRotation(link.body.transform.position, link.body.transform.rotation);
            return;
        }
        float t = Mathf.SmoothStep(0f, 1f, (Time.time - start) / 0.8f);
        foreach (var link in links)
        {
            link.bone.localPosition = Vector3.Lerp(link.fallenPosition, link.bone.localPosition, t);
            link.bone.localRotation = Quaternion.Slerp(link.fallenRotation, link.bone.localRotation, t);
        }
    }

    public void Restore(NavMeshAgent agent, bool blend)
    {
        if (recovering) return;
        Vector3 fallen = hips.position;
        rig.SetActive(false);
        if (blend && NavMesh.SamplePosition(fallen, out NavMeshHit hit, agent.height, agent.areaMask))
            root.position = hit.position;
        foreach (var link in links)
        {
            link.fallenPosition = link.bone.localPosition;
            link.fallenRotation = link.bone.localRotation;
            link.bone.localPosition = link.restPosition;
            link.bone.localRotation = link.restRotation;
        }
        links[0].fallenPosition = links[0].bone.parent.InverseTransformPoint(fallen);
        Object.Destroy(rig);
        animator.enabled = animatorEnabled;
        if (capsule) capsule.enabled = capsuleEnabled;
        agent.enabled = agentEnabled;
        recovering = true;
        start = Time.time;
    }
}

using UnityEngine;
using Bone = UnityEngine.HumanBodyBones;

// Runs on the Animator object, after the shop's regular head-look pass.
[DefaultExecutionOrder(80), DisallowMultipleComponent]
public sealed class NPCPerformance : MonoBehaviour
{
    private NPCReactionController owner;
    private Animator animator;
    private Transform jaw, chest, head;
    private SkinnedMeshRenderer face;
    private readonly int[] slots = { -1, -1, -1, -1, -1, -1, -1, -1 };
    private readonly float[] weights = new float[8];
    private readonly float[] samples = new float[128];
    private readonly Transform[] fingers = new Transform[24];
    private readonly Quaternion[] fingerRest = new Quaternion[24];
    private Quaternion jawRest, chestRest, headRest;
    private bool posed, curled;
    private Vector2 gaze;
    private float start, end, blinkAt, mouth, guard;
    private NPCExpression expression;
    private AudioSource voice;

    internal void Bind(NPCReactionController controller, Animator rig)
    {
        owner = controller;
        animator = rig;
        blinkAt = Time.time + Random.Range(1f, 4f);
        foreach (var skin in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Mesh mesh = skin.sharedMesh;
            if (!mesh || mesh.blendShapeCount == 0) continue;
            if (face && skin.name != "man_02Mesh") continue;
            face = skin;
            for (int n = 0; n < slots.Length; n++) slots[n] = -1;
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                string key = mesh.GetBlendShapeName(i).ToLowerInvariant();
                switch (key.Substring(key.LastIndexOf('.') + 1))
                {
                    case "smile": slots[0] = i; break;
                    case "agly": case "sad": slots[1] = i; break;
                    case "sayy": case "y": slots[2] = i; break;
                    case "closeeye": case "eye": slots[3] = i; break;
                    case "scare": slots[7] = i; break;
                    case "brovuped": case "brownuo": case "brownup": case "browup": slots[4] = i; break;
                    case "left": slots[5] = i; break;
                    case "right": case "roghht": slots[6] = i; break;
                }
            }
        }
    }

    private void Start()
    {
        if (!animator || !animator.isHuman || !animator.isInitialized) return;
        jaw = animator.GetBoneTransform(Bone.Jaw);
        if (!jaw)
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                if (bone.name == "DEF-spine.006") { jaw = bone; break; }
        head = animator.GetBoneTransform(Bone.Head);
        chest = animator.GetBoneTransform(Bone.Chest) ?? animator.GetBoneTransform(Bone.Spine);
        for (int i = 0; i < fingers.Length; i++)
        {
            int first = (int)(i < 12 ? Bone.LeftIndexProximal : Bone.RightIndexProximal);
            fingers[i] = animator.GetBoneTransform((Bone)(first + i % 12));
        }
    }

    internal void Speak(NPCExpression mood, string text, AudioClip clip)
    {
        StopSpeech();
        expression = mood;
        start = Time.time;
        end = start + (clip ? clip.length : Mathf.Clamp((text?.Length ?? 0) / 15f, 1f, 7f));
        if (!clip) return;
        if (!voice)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.minDistance = 2f;
            voice.maxDistance = 15f;
        }
        voice.clip = clip;
        voice.Play();
    }

    internal void StopSpeech()
    {
        end = 0f;
        if (voice) voice.Stop();
    }

    // Remove just last frame's procedural layer before the next Animator evaluation.
    private void Update() => RestorePose();

    private void RestorePose()
    {
        if (!posed) return;
        if (jaw) jaw.localRotation = jawRest;
        if (chest) chest.localRotation = chestRest;
        if (head) head.localRotation = headRest;
        if (curled)
            for (int i = 0; i < fingers.Length; i++)
                if (fingers[i]) fingers[i].localRotation = fingerRest[i];
        posed = curled = false;
    }

    private void OnDisable()
    {
        RestorePose();
        StopSpeech();
        if (face)
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] >= 0) face.SetBlendShapeWeight(slots[i], 0f);
    }

    private void OnAnimatorIK(int layer)
    {
        if (layer != 0 || !owner || !animator.isHuman || !chest) return;
        var target = owner.Target;
        if (target)
        {
            animator.SetLookAtWeight(0.85f, 0.15f, 0.85f, 0f, 0.65f);
            animator.SetLookAtPosition(target.position);
        }
        float age = Time.time - owner.PunchTime;
        float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.29f, age)) *
                      (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.29f, 0.58f, age)));
        Vector3 chestCenter = chest.position + transform.forward * 0.32f + Vector3.up * 0.1f;
        if (guard > 0f)
        {
            Place(AvatarIKGoal.LeftHand, chestCenter - transform.right * 0.18f, guard);
            Vector3 right = chestCenter + transform.right * 0.2f;
            if (target) right = Vector3.Lerp(right, target.position - Vector3.up * 0.14f, reach);
            Place(AvatarIKGoal.RightHand, right, guard);
        }
        else if (owner.Pose == NPCActivityKind.ShopWork || owner.Pose == NPCActivityKind.Work)
        {
            float cycle = Time.time * 1.7f;
            Vector3 reachPoint = chest.position + transform.forward * 0.52f - Vector3.up * 0.26f;
            Place(AvatarIKGoal.RightHand, reachPoint + transform.right * (0.18f + 0.13f * Mathf.Sin(cycle)),
                0.65f + 0.25f * Mathf.Cos(cycle));
        }
        else if (owner.Pose == NPCActivityKind.Eat && head)
        {
            Place(AvatarIKGoal.RightHand, head.position + transform.forward * 0.18f,
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Sin(Time.time * 1.6f) * 1.5f)));
        }
    }

    private void Place(AvatarIKGoal goal, Vector3 point, float weight)
    {
        animator.SetIKPositionWeight(goal, weight);
        animator.SetIKPosition(goal, point);
    }

    private void LateUpdate()
    {
        if (!owner) return;
        bool down = owner.Reaction == NPCReaction.Unconscious;
        bool fighting = owner.Reaction == NPCReaction.Pursuit;
        bool sleeping = owner.Boris ? owner.Boris.Sleeping : owner.Pose == NPCActivityKind.Sleep;
        guard = Mathf.MoveTowards(guard, fighting && !owner.Boris ? 1f : 0f, Time.deltaTime * 6f);
        AnimateFace(sleeping || down, fighting);
        if (down || owner.Reaction == NPCReaction.Recovering || !animator.enabled) return;
        posed = true;
        if (jaw)
        {
            jawRest = jaw.localRotation;
            jaw.rotation = Quaternion.AngleAxis(13f * mouth, transform.right) * jaw.rotation;
        }
        float hit = Mathf.Clamp01((Time.time - owner.FlinchTime) / 0.55f);
        float recoil = Mathf.Sin(Mathf.PI * Mathf.Sqrt(hit)) * (1f - hit);
        if (chest)
        {
            chestRest = chest.localRotation;
            Vector3 axis = Vector3.Cross(Vector3.up, owner.FlinchDirection);
            if (recoil > 0f && axis.sqrMagnitude > 0.0001f)
                chest.rotation = Quaternion.AngleAxis(32f * recoil, axis) * chest.rotation;
        }
        if (head)
        {
            headRest = head.localRotation;
            Vector2 desired = Vector2.zero;
            Transform focus = owner.Glance;
            if (owner.Boris && owner.Target) focus = owner.Target;
            if (focus && !sleeping)
            {
                Vector3 local = owner.transform.InverseTransformDirection((focus.position - head.position).normalized);
                if (local.z > -.15f)
                    desired = new Vector2(Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg,-56,56),
                        -Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y,-1,1)) * Mathf.Rad2Deg,-24,24));
            }
            gaze = Vector2.Lerp(gaze, desired, 1f - Mathf.Exp(-8f * Time.deltaTime));
            head.rotation = Quaternion.AngleAxis(gaze.x, Vector3.up) *
                Quaternion.AngleAxis(gaze.y, owner.transform.right) * head.rotation;
            float nod = sleeping && !owner.Boris ? 28f : mouth * 2f - recoil * 14f;
            head.rotation = Quaternion.AngleAxis(nod, transform.right) * head.rotation;
        }
        if (guard > 0f)
        {
            curled = true;
            for (int i = 0; i < fingers.Length; i++)
            {
                if (!fingers[i]) continue;
                fingerRest[i] = fingers[i].localRotation;
                fingers[i].localRotation *= Quaternion.Euler(guard * (i % 3 == 2 ? 45f : 64f), 0f, 0f);
            }
        }
    }

    private void AnimateFace(bool closed, bool fighting)
    {
        float now = Time.time;
        if (now > blinkAt + 0.17f) blinkAt = now + Random.Range(2f, 5.3f);
        float blink = 1f - Mathf.Clamp01(Mathf.Abs(now - blinkAt - 0.085f) / 0.085f);
        float age = now - start;
        bool speaking = now < end && !closed;
        float syllable = 0f;
        if (speaking && voice && voice.isPlaying)
        {
            voice.GetOutputData(samples, 0);
            float energy = 0f;
            foreach (float sample in samples) energy += sample * sample;
            syllable = Mathf.Clamp01(9f * Mathf.Sqrt(energy / samples.Length));
        }
        else if (speaking)
        {
            syllable = Mathf.Clamp01(0.38f + 0.36f * Mathf.Sin(age * 26f) + 0.26f * Mathf.Sin(age * 17f));
        }
        mouth = Mathf.MoveTowards(mouth, syllable, Time.deltaTime * 10f);
        if (!face) return;
        NPCExpression mood = fighting ? NPCExpression.Angry : speaking ? expression : NPCExpression.Neutral;
        float side = mouth * Mathf.Sin(age * 5.4f);
        Blend(0, mood == NPCExpression.Friendly ? 65f : 0f);
        Blend(1, mood == NPCExpression.Angry ? 62f : mood == NPCExpression.Sad ? 75f : 0f);
        Blend(2, mouth * (34f + 30f * Mathf.Cos(age * 11f)));
        Blend(3, closed ? 100f : blink * 100f);
        Blend(4, mood == NPCExpression.Surprised ? 83f : mouth * 32f);
        Blend(5, 24f * Mathf.Max(0f, -side));
        Blend(7, mood == NPCExpression.Surprised ? 60f : 0f);
        Blend(6, 24f * Mathf.Max(0f, side));
    }

    private void Blend(int slot, float value)
    {
        if (slots[slot] < 0) return;
        float weight = slot == 3 ? value : Mathf.MoveTowards(weights[slot], value, Time.deltaTime * 310f);
        weights[slot] = weight;
        face.SetBlendShapeWeight(slots[slot], weight);
    }
}

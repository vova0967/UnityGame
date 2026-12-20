using UnityEngine;
using UnityEngine.AI;

public enum NPCProvocation { Insult, Gesture, Relief, Impact }
public enum NPCReaction { Routine, Talking, Warning, Pursuit, Unconscious, Recovering }

[DisallowMultipleComponent, RequireComponent(typeof(NPCBrainController))]
public sealed class NPCReactionController : MonoBehaviour
{
    [SerializeField] private NPCDialogueDefinition dialogue;
    [Header("Конфликт — метры и секунды")]
    [Min(1)] public int provocationsToFight = 2;
    [Min(1f)] public float calmSeconds = 60f;
    [Min(1f)] public float pursuitSeconds = 28f;
    [Min(1f)] public float pursuitRadius = 16f;
    [Min(0.5f)] public float punchRange = 1.5f;
    [Min(0f)] public float punchDamage = 8f;
    [Min(0.8f)] public float punchInterval = 1.35f;
    [Min(0f)] public float chaseSpeed = 3.8f;

    [Header("Попадание в голову")]
    [Min(0.1f)] public float heavyMassKg = 2f;
    [Min(1f)] public float knockoutJoules = 22f;
    [Min(1f)] public float unconsciousSeconds = 180f;
    [SerializeField] private NPCReaction reaction;
    [SerializeField] private int anger;

    private NPCBrainController brain;
    private NPCDoorInteractionController doors;
    private NavMeshAgent agent;
    private Animator animator;
    private NPCPerformance performance;
    private NPCRagdoll ragdoll;
    private Transform target, head;
    private Vector3 origin;
    private float normalSpeed, until, calmAt, lastOffence = -100f, nextPath, nextPunch, impactAt;
    private float lostAt, flinchUntil;
    private bool pendingPunch, doorEnabled;
    private readonly RaycastHit[] sight = new RaycastHit[16];

#if UNITY_EDITOR
    [System.NonSerialized] internal NPCDialogueDefinition previewDialogue;
    public NPCDialogueDefinition Dialogue => previewDialogue ? previewDialogue : dialogue;
#else
    public NPCDialogueDefinition Dialogue => dialogue;
#endif
    public string DisplayName => Dialogue && !string.IsNullOrEmpty(Dialogue.speaker) ? Dialogue.speaker : brain.NPCId;
    public bool Talking => reaction == NPCReaction.Talking;
    public bool CanTalk => reaction == NPCReaction.Routine && Dialogue && Dialogue.lines.Length > 0 &&
        brain.isActiveAndEnabled && !brain.CrossingDoor;
    internal NPCReaction Reaction => reaction;
    internal Transform Target => target;
    internal float PunchTime { get; private set; } = -100f;
    internal float FlinchTime { get; private set; } = -100f;
    internal Vector3 FlinchDirection { get; private set; }
    internal NPCActivityKind Pose => brain.IsAtScheduledPoint && !brain.HasActivityAnimation
        ? brain.CurrentActivity : NPCActivityKind.Idle;

    private bool Navigable => agent && agent.isActiveAndEnabled && agent.isOnNavMesh;

    internal BorisBehaviour Boris { get; private set; }
    internal Transform Glance { get; private set; }
    private NPCPlayerInteraction visitor;
    [Header("Встречи и преследование")]
    [SerializeField, Min(0)] float greetAfterSeconds = 120f;
    [SerializeField, Min(0)] float greetingDistance = 4f;
    [SerializeField, Min(0)] float lookDistance = 7f;
    [SerializeField, Min(0)] float warningSeconds = 6f;
    [SerializeField, Min(0)] float keepChasingDistance = 5f;
    [SerializeField, Min(0)] float keepChasingSeconds = 8f;
    private float scanAt, lastSeen = -10000f;
    private bool nearby;
    private static readonly string[] Greetings = { "Давно тебя не видно! Как дела?", "А, знакомые лица!", "Здорово! Как сам?" };

    private void NoticeVisitor()
    {
        if (Time.time < scanAt) return;
        scanAt = Time.time + .25f;
        if (!visitor)
        {
            visitor = FindAnyObjectByType<NPCPlayerInteraction>();
            if (!visitor) { scanAt += 2f; return; }
        }
        var eye = visitor.transform;
        float range = (eye.position - transform.position).sqrMagnitude;
        if (!visitor.Available || range > lookDistance * lookDistance || !Visible(eye) || (Boris && Boris.Resting) || Pose == NPCActivityKind.Sleep)
        {
            Glance = null;
            nearby = false;
            return;
        }
        Glance = eye;
        if (range > greetingDistance * greetingDistance) return;
        if (!nearby && Time.time - lastSeen > greetAfterSeconds && anger == 0)
        {
            string words = Boris ? Boris.Greeting : Greetings[Random.Range(0, Greetings.Length)];
            visitor.Notify(DisplayName + " — " + words);
            if (performance) performance.Speak(NPCExpression.Friendly, words, null);
        }
        nearby = true;
        lastSeen = Time.time;
    }

    private void Awake()
    {
        Boris = GetComponent<BorisBehaviour>();
        brain = GetComponent<NPCBrainController>();
        doors = GetComponent<NPCDoorInteractionController>();
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        if (animator)
        {
            performance = animator.GetComponent<NPCPerformance>();
            if (performance) performance.Bind(this, animator);
        }
    }

    private void OnEnable()
    {
        NPCQuestLog.Register(dialogue);
        if (performance) performance.enabled = true;
    }

    private void Start()
    {
        if (animator && animator.isHuman && animator.isInitialized)
            head = animator.GetBoneTransform(HumanBodyBones.Head);
    }

    private void OnDisable()
    {
        if (ragdoll != null && reaction == NPCReaction.Unconscious) Wake(false);
        ragdoll = null;
        if (reaction != NPCReaction.Routine) Resume();
        if (performance) performance.enabled = false;
        anger = 0;
    }

    private void Interrupt(NPCReaction mode, Transform player)
    {
        if (reaction == NPCReaction.Routine)
        {
            normalSpeed = agent.speed;
            brain.InterruptSchedule();
        }
        reaction = mode;
        target = player;
    }

    private void Resume()
    {
        pendingPunch = false;
        target = null;
        if (performance) performance.StopSpeech();
        agent.speed = normalSpeed;
        reaction = NPCReaction.Routine;
        brain.ResumeSchedule();
    }

    public bool BeginTalk(Transform player)
    {
        if (!CanTalk || !player) return false;
        Interrupt(NPCReaction.Talking, player);
        return true;
    }

    public void EndTalk()
    {
        if (Talking) Resume();
    }

    public bool CanContinueTalk(Transform player) =>
        player && player == target && DistanceToPlayer() <= 4.5f && Visible();

    internal void Say(NPCDialogueDefinition.Line line)
    {
        if (performance) performance.Speak(line.expression, line.text, line.voice);
    }

    private void Warn(string words, bool answeringInsult = false)
    {
        var ui = target ? target.GetComponent<NPCPlayerInteraction>() : null;
        if (ui) ui.Notify((answeringInsult ? "Вы — Эй, дубина!     " : "") + DisplayName + " — " + words);
        if (performance) performance.Speak(NPCExpression.Angry, words, null);
    }

    public void Provoke(Transform player, NPCProvocation kind)
    {
        if (!player || !isActiveAndEnabled || !brain.isActiveAndEnabled ||
            reaction == NPCReaction.Unconscious || reaction == NPCReaction.Recovering ||
            brain.CrossingDoor || Time.time - lastOffence < 0.45f) return;
        lastOffence = Time.time;
        if (reaction == NPCReaction.Pursuit)
        {
            if (target == player) until = Time.time + pursuitSeconds;
            return;
        }
        if (Time.time >= calmAt) anger = 0;
        anger++;
        calmAt = Time.time + calmSeconds;
        if (anger < provocationsToFight)
        {
            Interrupt(NPCReaction.Warning, player);
            until = Time.time + warningSeconds;
            switch (kind)
            {
                case NPCProvocation.Gesture: Warn("Руки при себе держи!"); break;
                case NPCProvocation.Relief: Warn("Ты что творишь?! Отойди!"); break;
                case NPCProvocation.Impact: Warn("Эй! Куда бросаешь?!"); break;
                default: Warn("Следи за языком, парень!", true); break;
            }
            return;
        }
        Interrupt(NPCReaction.Pursuit, player);
        Warn("Всё, хватит!", kind == NPCProvocation.Insult);
        origin = transform.position;
        until = Time.time + pursuitSeconds;
        nextPunch = Time.time + 0.45f;
        lostAt = nextPath = 0f;
        agent.speed = chaseSpeed;
    }

    internal void Hit(Transform player, Vector3 point, Vector3 velocity, float mass)
    {
        if (!isActiveAndEnabled || reaction == NPCReaction.Unconscious ||
            reaction == NPCReaction.Recovering || !brain.isActiveAndEnabled) return;
        float height = Mathf.Max(1f, agent.height);
        Vector3 center = head ? head.position + transform.up * (0.05f * height)
                              : transform.position + transform.up * (height * 0.91f);
        // The standing capsule is wider than the skull. Classify the surface
        // contact by the live head height and lateral distance from the face.
        Vector3 delta = point - center;
        if (IsKnockout(delta, height, mass, velocity.sqrMagnitude, heavyMassKg, knockoutJoules) &&
            KnockDown(velocity * mass, unconsciousSeconds, false)) return;
        FlinchTime = Time.time;
        FlinchDirection = velocity.normalized;
        flinchUntil = Time.time + 0.55f;
        pendingPunch = false;
        Provoke(player, NPCProvocation.Impact);
    }

    public float Injury { get; private set; }

    internal void VehicleHit(Vector3 direction, float damage)
    {
        if (!isActiveAndEnabled || !brain || !brain.isActiveAndEnabled ||
            reaction == NPCReaction.Unconscious || reaction == NPCReaction.Recovering) return;
        float injury = Mathf.Clamp(damage, 0, 100);
        float duration = Mathf.Lerp(4, Mathf.Max(30, unconsciousSeconds), injury / 100);
        Vector3 impulse = (direction + Vector3.up * .18f) * Mathf.Lerp(35, 310, injury / 100);
        if (KnockDown(impulse, duration, true)) Injury = injury;
    }

    private bool KnockDown(Vector3 impulse, float seconds, bool vehicle)
    {
        if (!animator || !animator.isInitialized || !animator.isHuman) return false;
        ragdoll = NPCRagdoll.Create(animator, transform);
        if (ragdoll == null) return false;
        doorEnabled = doors && doors.enabled;
        if (doorEnabled) doors.enabled = false;
        Interrupt(NPCReaction.Unconscious, null);
        pendingPunch = false;
        anger = 0;
        if (performance) performance.StopSpeech();
        ragdoll.Fall(agent, impulse, vehicle);
        until = Time.time + seconds;
        return true;
    }

    internal static bool IsKnockout(Vector3 delta, float height, float kg, float speedSquared,
        float minMass, float minEnergy)
    {
        return delta.y >= -height * 0.08f && delta.y <= height * 0.115f &&
            delta.x * delta.x + delta.z * delta.z <= height * height * 0.155f * 0.155f &&
            kg >= minMass && 0.5f * kg * speedSquared >= minEnergy;
    }

    private void Wake(bool blend)
    {
        Injury = 0;
        ragdoll.Restore(agent, blend);
        if (!blend) ragdoll = null;
        if (doorEnabled && doors) doors.enabled = true;
        reaction = NPCReaction.Recovering;
        until = Time.time + 0.85f;
    }

    private void LateUpdate()
    {
        if (ragdoll != null) ragdoll.ApplyPose();
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F7) && brain.NPCId == "shopkeeper_01")
            NPCPetrovichTest.Toggle(this);
#endif
        if (Time.deltaTime <= 0f) return;
        if (anger > 0 && Time.time >= calmAt) anger = 0;
        if (reaction == NPCReaction.Routine) { NoticeVisitor(); return; }
        Glance = null;
        if (reaction == NPCReaction.Unconscious)
        {
            if (Time.time >= until) Wake(true);
            return;
        }
        if (reaction == NPCReaction.Recovering)
        {
            if (Time.time >= until) { ragdoll = null; Resume(); }
            return;
        }
        if (brain.CrossingDoor) return;
        if (!target || !target.gameObject.activeInHierarchy ||
            (PlayerNeedsSystem.Instance && PlayerNeedsSystem.Instance.IsDead))
        {
            Resume();
            return;
        }
        if (reaction == NPCReaction.Pursuit) { Chase(); return; }
        if (Talking && !CanContinueTalk(target)) { Resume(); return; }
        FaceTarget();
        if (reaction == NPCReaction.Warning && Time.time >= until) Resume();
    }

    private float DistanceToPlayer()
    {
        Vector3 delta = target.position - transform.position;
        delta.y = 0f;
        return delta.magnitude;
    }

    private bool Visible() => Visible(target);

    private bool Visible(Transform target)
    {
        Vector3 start = head ? head.position : transform.position + Vector3.up * agent.height * 0.85f;
        Vector3 delta = target.position - start;
        int n = Physics.RaycastNonAlloc(start, delta.normalized, sight, delta.magnitude,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Transform obstacle = sight[i].collider.transform;
            if (!obstacle.IsChildOf(transform) && !obstacle.IsChildOf(target.root)) return false;
        }
        return n < sight.Length;
    }

    private bool FaceTarget()
    {
        Vector3 direction = target.position - transform.position;
        direction.y = 0;
        if (direction.sqrMagnitude < 0.001f) return true;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(direction), 320f * Time.deltaTime);
        return Vector3.Dot(transform.forward, direction.normalized) > 0.8f;
    }

    private void Chase()
    {
        float distance = DistanceToPlayer();
        bool visible = Visible();
        if (visible) lostAt = 0f;
        else if (lostAt == 0f) lostAt = Time.time;
        bool close = visible && distance <= keepChasingDistance;
        if (close) until = Mathf.Max(until, Time.time + keepChasingSeconds);
        bool boundary = (transform.position - origin).sqrMagnitude >= pursuitRadius * pursuitRadius;
        if (Time.time >= until || distance > pursuitRadius ||
            (boundary && !close) ||
            (!visible && Time.time - lostAt > 2f) || !Navigable)
        {
            anger = 0;
            Resume();
            return;
        }
        bool near = distance <= punchRange && visible &&
            Mathf.Abs(target.position.y - transform.position.y - agent.height * 0.75f) < punchRange;
        if (near || (boundary && Vector3.Distance(target.position, origin) > pursuitRadius) || pendingPunch || Time.time < flinchUntil)
        {
            agent.isStopped = true;
            bool facing = FaceTarget();
            if (pendingPunch && Time.time >= impactAt)
            {
                pendingPunch = false;
                if (near && facing && PlayerNeedsSystem.Instance)
                    PlayerNeedsSystem.Instance.Damage(punchDamage);
            }
            else if (!pendingPunch && near && facing && Time.time >= nextPunch && Time.time >= flinchUntil)
            {
                pendingPunch = true;
                PunchTime = Time.time;
                impactAt = Time.time + (Boris ? Boris.StrikeDelay : 0.29f);
                nextPunch = Time.time + punchInterval;
            }
            return;
        }
        agent.isStopped = false;
        if (Time.time < nextPath) return;
        nextPath = Time.time + 0.22f;
        if (NavMesh.SamplePosition(target.position - Vector3.up * agent.height * 0.65f,
            out NavMeshHit destination, agent.height, agent.areaMask))
            agent.SetDestination(destination.position);
    }
}

using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using AnswerOption = NPCDialogueDefinition.Answer;
using Line = NPCDialogueDefinition.Line;

[DefaultExecutionOrder(40)]
public sealed class BorisBehaviour : MonoBehaviour
{
    // Same order as the subclips in BorisClips.asset.
    enum Motion { Idle, Walk, Squat, Sit, Lie, Sleep, SitUp, Rise, SearchStart, Search, Retrieve,
        Drink, ScratchBack, ScratchBelly, ChairDown, ChairIdle, ChairUp, Guard, Right, Left, Pick, Give, Talk, Fall, Stand }
    [SerializeField] BorisClips library;
    [SerializeField] VillageJourney journey;
    [SerializeField] NPCBrainController brain;
    [SerializeField] NPCReactionController social;
    [SerializeField] NavMeshAgent agent;
    [SerializeField] CapsuleCollider capsule;
    [SerializeField] Animator rig;
    [Header("Места занятий")]
    [SerializeField] NPCActivityPoint grass, chairPoint, cratePoint;
    [Header("Случайные остановки в пути")]
    [SerializeField] Vector2 firstStopSeconds = new Vector2(4,11);
    [SerializeField] Vector2 stopIntervalSeconds = new Vector2(8,20);
    [SerializeField, Range(0,1)] float fallChance = .6f;
    [SerializeField, Range(0,1)] float napChance = .4f;
    [SerializeField] Vector2 sitSeconds = new Vector2(4,10);
    [SerializeField] Vector2 napSeconds = new Vector2(14,35);
    Transform skull;
    Vector3 standingCenter;
    float standingHeight, standingRadius;
    PlayableGraph graph;
    AnimationLayerMixerPlayable layers;
    AnimationMixerPlayable body;
    readonly AvatarMask[] masks = new AvatarMask[2];
    readonly float[] armUntil = new float[2];
    Motion current;
    int slot;
    float finish, blend, nextGesture, nextTrip, lastPunch = -1, restUntil, exchangeAt;
    bool left, paused, ground, exchanging;
    internal bool Resting => ground || current == Motion.ChairIdle;
    internal bool Sleeping => current == Motion.Sleep;
    internal float StrikeDelay => Mathf.Clamp(Clip(left ? Motion.Right : Motion.Left).length * .5f, .16f, .45f);
    internal string Greeting => journey.HasVan ? "Как там моя ласточка? Масло проверял?" :
        "О, внучок! Вот уж кого не ждал. Заходи!";
    AnimationClip Clip(Motion m) => library.clips[(int)m];

    void Start()
    {
        if (!library || library.clips == null || library.clips.Length != 25 ||
            System.Array.Exists(library.clips, c => !c) || !journey || !brain || !brain.Schedule ||
            !social || !social.Dialogue || !agent || !capsule || !grass || !chairPoint || !cratePoint ||
            !rig || !rig.avatar || !rig.avatar.isValid || !rig.avatar.isHuman)
        {
            Debug.LogError("Борис — проверьте ссылки в Inspector, Humanoid Avatar, расписание и клипы.", this);
            enabled = false;
            return;
        }
        standingCenter = capsule.center;
        standingHeight = capsule.height;
        standingRadius = capsule.radius;
        CreateGraph();
    }

    internal Line OpeningLine()
    {
        string id = journey.HasVan ? "granted" : !journey.Agreed ? "hello" :
            journey.HasBottle ? "handover" : "waiting";
        return social.Dialogue.Find(id) ?? social.Dialogue.lines[0];
    }

    static float Seconds(Vector2 range)
    {
        float min = Mathf.Max(.1f, range.x);
        return Random.Range(min, Mathf.Max(min, range.y));
    }

    internal bool Answer(AnswerOption option)
    {
        if (option.next != "deal" && option.next != "keys") return true;
        return journey.BorisDeal(option.next == "keys");
    }
    internal void Exchange()
    {
        if (!graph.IsValid()) return;
        PlayArm(1,Motion.Pick);
        exchangeAt = Time.time + Clip(Motion.Pick).length;
        exchanging = true;
    }

    void CreateGraph()
    {
        graph = PlayableGraph.Create("Борис");
        layers = AnimationLayerMixerPlayable.Create(graph, 3);
        body = AnimationMixerPlayable.Create(graph,2);
        graph.Connect(body,0,layers,0);
        layers.SetInputWeight(0,1);
        for (int i=0;i<2;i++)
        {
            var mask = masks[i] = new AvatarMask();
            for (int part=0;part<(int)AvatarMaskBodyPart.LastBodyPart;part++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)part,false);
            mask.SetHumanoidBodyPartActive(i==0 ? AvatarMaskBodyPart.LeftArm : AvatarMaskBodyPart.RightArm,true);
            mask.SetHumanoidBodyPartActive(i==0 ? AvatarMaskBodyPart.LeftFingers : AvatarMaskBodyPart.RightFingers,true);
            layers.SetLayerMaskFromAvatarMask((uint)(i+1),mask);
        }
        AnimationPlayableOutput.Create(graph,"Humanoid",rig).SetSourcePlayable(layers);
        Play(Motion.Idle);
        blend=1;
        body.SetInputWeight(slot,1);
        graph.Play();
        nextGesture=Time.time+5;
        nextTrip=Seconds(firstStopSeconds);
    }

    void Replace(Playable mixer,int index,Motion motion)
    {
        var previous=mixer.GetInput(index);
        if (previous.IsValid()) { graph.Disconnect(mixer,index); graph.DestroyPlayable(previous); }
        var clip=AnimationClipPlayable.Create(graph,Clip(motion));
        graph.Connect(clip,0,mixer,index);
    }

    void Play(Motion motion,float hold=0)
    {
        slot=1-slot;
        Replace(body,slot,motion);
        blend=0;
        current=motion;
        finish=Time.time+Mathf.Max(hold,Clip(motion).length-.06f);
    }

    void PlayArm(int arm,Motion motion)
    {
        Replace(layers,arm+1,motion);
        layers.SetInputWeight(arm+1,0);
        armUntil[arm]=Time.time+Clip(motion).length;
    }

    void Update()
    {
        if (!graph.IsValid() || Time.deltaTime<=0) return;
        if (social.Reaction == NPCReaction.Unconscious)
        {
            if (graph.IsPlaying()) graph.Stop();
            return;
        }
        if (!graph.IsPlaying()) graph.Play();
        bool routineActive=social.Reaction==NPCReaction.Routine;
        bool combat=social.Reaction==NPCReaction.Pursuit;
        bool moving=agent.isActiveAndEnabled && agent.isOnNavMesh && agent.velocity.sqrMagnitude>.02f;
        if (!routineActive)
        {
            if (ground && social.Talking)
            {
                if (current==Motion.Sleep || current==Motion.Lie) Play(Motion.SitUp);
                else if (current==Motion.Sit || current==Motion.Squat ||
                    (current==Motion.SitUp && Time.time>=finish)) Play(Motion.Rise);
                else if (current==Motion.Fall) Play(Motion.Stand);
            }
            if (!social.Talking || !ground || Time.time>=finish)
            {
                paused=ground=false;
                React(combat,moving);
            }
        }
        else TickDay(moving);

        BlendLayers(combat);
    }

    void React(bool combat,bool moving)
    {
        if (combat && lastPunch!=social.PunchTime && Time.time-social.PunchTime<.15f)
        {
            lastPunch=social.PunchTime;
            left=!left;
            Play(left ? Motion.Left : Motion.Right);
        }
        else if (!combat || (current!=Motion.Left && current!=Motion.Right) || Time.time>=finish)
        {
            Motion pose=social.Talking ? Motion.Talk : combat && !moving ? Motion.Guard :
                moving ? Motion.Walk : Motion.Idle;
            if (current!=pose || (pose==Motion.Talk && Time.time>=finish)) Play(pose);
        }
    }

    void BlendLayers(bool combat)
    {
        if (combat || ground || social.Reaction==NPCReaction.Unconscious)
        {
            armUntil[0]=armUntil[1]=0;
            exchanging=false;
        }
        if (exchanging && Time.time>=exchangeAt) { exchanging=false; PlayArm(1,Motion.Give); }
        blend=Mathf.MoveTowards(blend,1,Time.deltaTime*8);
        body.SetInputWeight(slot,blend);
        body.SetInputWeight(1-slot,1-blend);
        for(int i=0;i<2;i++)
            if(layers.GetInput(i+1).IsValid())
                layers.SetInputWeight(i+1,Mathf.MoveTowards(layers.GetInputWeight(i+1),
                    Mathf.Clamp01((armUntil[i]-Time.time)*7),Time.deltaTime*9));
    }

    void TickDay(bool moving)
    {
        bool at=brain.IsAtScheduledPoint;
        var clock=GameTimeSystem.Instance;
        bool sleep=(at || ground) && brain.CurrentPointId==grass.PointId && clock &&
            brain.Schedule.TryGetCurrentEntry(clock.CurrentDay,clock.CurrentHour,clock.CurrentMinute,out var entry) &&
            entry.Activity==NPCActivityKind.Sleep && !brain.IsWet();
        bool chair=at && brain.CurrentPointId==chairPoint.PointId;
        bool work=at && brain.CurrentPointId==cratePoint.PointId;
        if (ground)
        {
            if (Time.time<finish && current!=Motion.Sleep && current!=Motion.Sit) return;
            switch(current)
            {
                case Motion.Fall: Play(Motion.Stand);return;
                case Motion.Squat: Play(Motion.Sit);restUntil=Time.time+Seconds(sitSeconds);return;
                case Motion.Sit:
                    if(Time.time<restUntil)return;
                    Play(sleep || Random.value<napChance ? Motion.Lie : Motion.Rise);return;
                case Motion.Lie: Play(Motion.Sleep);restUntil=Time.time+Seconds(napSeconds);return;
                case Motion.Sleep: if(sleep || Time.time<restUntil)return;Play(Motion.SitUp);return;
                case Motion.SitUp: Play(Motion.Rise);return;
            }
            ground=false;
            brain.ResumeSchedule();
            return;
        }
        if (paused)
        {
            if(Time.time<finish)return;
            paused=false;
            Play(Motion.Idle);
            brain.ResumeSchedule();
            return;
        }
        if(sleep || (moving && (nextTrip-=Time.deltaTime)<=0))
        {
            nextTrip=Seconds(stopIntervalSeconds);
            brain.InterruptSchedule();
            ground=true;
            Play(!sleep && Random.value<fallChance ? Motion.Fall : Motion.Squat);
            return;
        }
        if(current==Motion.ChairDown || current==Motion.SearchStart)
        {
            if(Time.time<finish && (chair || work))return;
            Play(current==Motion.ChairDown ? Motion.ChairIdle : Motion.Search,8);
            return;
        }
        if(current==Motion.ChairIdle || current==Motion.Search)
        {
            if(Time.time<finish && (chair || work))return;
            if(chair && current==Motion.ChairIdle){Play(Motion.ChairIdle);return;}
            brain.InterruptSchedule();
            paused=true;
            Play(current==Motion.ChairIdle ? Motion.ChairUp : Motion.Retrieve);
            return;
        }
        Motion pose=moving ? Motion.Walk : chair ? Motion.ChairDown : work ? Motion.SearchStart : Motion.Idle;
        if(pose!=current)Play(pose);
        if(Time.time>=nextGesture && !exchanging && !work)
        {
            nextGesture=Time.time+Random.Range(9f,22f);
            if(Random.value<.4f)PlayArm(1,Motion.ScratchBack);
            else PlayArm(0,journey.HasVan && Random.value<.5f ? Motion.Drink : Motion.ScratchBelly);
        }
    }

    // A prone character must not block shots or interaction rays at standing height.
    void LateUpdate()
    {
        if (!capsule || !capsule.enabled || !rig || !rig.isInitialized) return;
        if (!skull) skull=rig.GetBoneTransform(HumanBodyBones.Head);
        if (!skull) return;
        Vector3 p=transform.InverseTransformPoint(skull.position);
        bool prone=ground && p.y<.56f;
        capsule.direction=prone ? 2 : 1;
        capsule.radius = prone ? standingRadius * .78f : standingRadius;
        capsule.height = prone ? standingHeight :
            Mathf.Clamp(p.y + .25f, standingRadius * 2f, standingHeight);
        float floor = standingCenter.y - standingHeight * .5f;
        capsule.center = new Vector3(standingCenter.x,
            floor + (prone ? capsule.radius + .01f : capsule.height * .5f),
            standingCenter.z + (prone ? p.z * .24f : Mathf.Clamp(p.z,-.6f,.4f)));
    }

    void OnDestroy()
    {
        if(graph.IsValid())graph.Destroy();
        foreach(var mask in masks)if(mask)Destroy(mask);
    }
}

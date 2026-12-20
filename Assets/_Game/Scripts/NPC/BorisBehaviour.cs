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
    BorisClips library;
    NPCBrainController brain;
    NPCReactionController social;
    NPCScheduleDefinition routine;
    NPCDialogueDefinition dialogue;
    VillageJourney journey;
    NavMeshAgent agent;
    Animator rig;
    CapsuleCollider capsule;
    Transform skull;
    PlayableGraph graph;
    AnimationLayerMixerPlayable layers;
    AnimationMixerPlayable body;
    readonly AvatarMask[] masks = new AvatarMask[2];
    readonly float[] armUntil = new float[2];
    readonly GameObject[] points = new GameObject[4];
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

    internal static BorisBehaviour Install(GameObject model, VillageJourney story)
    {
        var bank = Resources.Load<BorisClips>("BorisClips");
        var animator = model.GetComponentInChildren<Animator>();
        if (!bank || bank.clips.Length != 25 || System.Array.Exists(bank.clips, c => !c) ||
            !animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
        {
            Debug.LogError("Борис — проверьте Humanoid Avatar и ссылки BorisClips.", model);
            return null;
        }
        var root = new GameObject("Борис");
        root.SetActive(false);
        var home = Ground(model.transform.position, 6f);
        root.transform.SetPositionAndRotation(home, model.transform.rotation);
        model.transform.SetParent(root.transform, false);
        model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var npc = root.AddComponent<BorisBehaviour>();
        npc.library = bank;
        npc.rig = animator;
        npc.journey = story;
        var capsule = root.AddComponent<CapsuleCollider>();
        npc.capsule = capsule;
        capsule.height = 1.91f;
        capsule.radius = .31f;
        capsule.center = Vector3.up * .955f;
        npc.agent = root.AddComponent<NavMeshAgent>();
        npc.agent.speed = 1.04f;
        npc.agent.angularSpeed = 200;
        npc.agent.radius = .34f;
        npc.agent.height = 1.9f;
        npc.agent.stoppingDistance = .08f;
        npc.brain = root.AddComponent<NPCBrainController>();
        npc.social = root.AddComponent<NPCReactionController>();
        npc.social.chaseSpeed = 2.15f;
        npc.CreateDay(home);
        npc.dialogue = ScriptableObject.CreateInstance<NPCDialogueDefinition>();
        npc.dialogue.speaker = "Борис";
        npc.social.SetDialogue(npc.dialogue);
        npc.RefreshDialogue();
        root.SetActive(true);
        npc.CreateGraph();
        return npc;
    }

    static Vector3 Ground(Vector3 p, float radius)
    {
        return NavMesh.SamplePosition(p, out var hit, radius, NavMesh.AllAreas) ? hit.position : p;
    }

    void Station(int i, string id, Vector3 position, GameObject prop = null, float offset = 0)
    {
        var point = points[i] = new GameObject(id);
        point.SetActive(false);
        point.transform.position = Ground(position, 2.5f);
        point.AddComponent<NPCActivityPoint>().InitializeId(id);
        if (prop)
        {
            var obj = Instantiate(prop, point.transform);
            obj.transform.localPosition = Vector3.forward * offset;
            obj.transform.localRotation = Quaternion.identity;
            foreach (var col in obj.GetComponentsInChildren<Collider>()) col.enabled = false;
        }
        point.SetActive(true);
    }

    void At(int i, NPCActivityKind activity, int from, int to) =>
        routine.Add(NPCScheduleEntry.Daily(points[i].name, activity, from, to, points[2].name));

    void CreateDay(Vector3 home)
    {
        Station(0, "boris.gate", home);
        Station(1, "boris.box", home + new Vector3(-3,0,4), library.crate, .6f);
        Station(2, "boris.chair", home + new Vector3(-5,0,-1), library.chair, -.59f);
        Station(3, "boris.grass", home + new Vector3(-2,0,-5));
        routine = ScriptableObject.CreateInstance<NPCScheduleDefinition>();
        At(0,NPCActivityKind.Idle,6,9);
        At(1,NPCActivityKind.Work,9,11);
        At(2,NPCActivityKind.Leisure,11,13);
        At(3,NPCActivityKind.Sleep,13,15);
        At(0,NPCActivityKind.Idle,15,19);
        At(2,NPCActivityKind.Leisure,19,22);
        At(3,NPCActivityKind.Sleep,22,6);
        brain.Configure("boris", routine);
    }

    internal void RefreshDialogue()
    {
        string offer = journey.HasVan ? "Ключ в замке. Перед выездом проверь тормоза. Лебёдку твой дед ставил." :
            journey.Agreed ? "Ну что, привёз из Раздолькино, как договаривались?" :
            "Дед твой здесь каждый болтик знал. Хочешь на «Буханке» поездить? Принеси бутылку водки из Раздолькино.";
        var action = new AnswerOption { text = "А что с дорогой?", next = "road" };
        if (!journey.HasVan && (!journey.Agreed || journey.HasBottle))
            action = new AnswerOption { text = journey.Agreed ? "Отдать бутылку" : "Договорились", next = journey.Agreed ? "keys" : "deal" };
        dialogue.lines = new[] {
            new Line { id="hello", text=offer, expression=NPCExpression.Friendly, answers=new[] {
                action, new AnswerOption { text="Расскажи о деде", next="family" }, new AnswerOption { text="До встречи" } } },
            new Line { id="deal", text="В продуктовом спроси у продавщицы. Я тут буду.", expression=NPCExpression.Friendly },
            new Line { id="keys", text="Держи слово и ты. Машина твоя на время. Ключ уже в замке." },
            new Line { id="road", text="Лес повалило. Без блока на лебёдку не суйся. Сначала расчисти просеку." },
            new Line { id="family", text="Помню, зимой за мной по снегу на дрезине приехал. Сам мёрз, а тулуп мне отдал.", expression=NPCExpression.Sad }
        };
    }

    internal bool Answer(AnswerOption option)
    {
        if (option.next != "deal" && option.next != "keys") return true;
        return journey.BorisDeal(option.next == "keys");
    }
    internal void Exchange()
    {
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
        nextTrip=Random.Range(4f,11f);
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
        bool sleep=(at || ground) && brain.CurrentPointId=="boris.grass" && clock &&
            routine.TryGetCurrentEntry(clock.CurrentDay,clock.CurrentHour,clock.CurrentMinute,out var entry) &&
            entry.Activity==NPCActivityKind.Sleep && !brain.IsWet();
        bool chair=at && brain.CurrentPointId=="boris.chair";
        bool work=at && brain.CurrentPointId=="boris.box";
        if (ground)
        {
            if (Time.time<finish && current!=Motion.Sleep && current!=Motion.Sit) return;
            switch(current)
            {
                case Motion.Fall: Play(Motion.Stand);return;
                case Motion.Squat: Play(Motion.Sit);restUntil=Time.time+Random.Range(4f,10f);return;
                case Motion.Sit:
                    if(Time.time<restUntil)return;
                    Play(sleep || Random.value<.4f ? Motion.Lie : Motion.Rise);return;
                case Motion.Lie: Play(Motion.Sleep);restUntil=Time.time+Random.Range(14f,35f);return;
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
            nextTrip=Random.Range(8f,20f);
            brain.InterruptSchedule();
            ground=true;
            Play(!sleep && Random.value<.6f ? Motion.Fall : Motion.Squat);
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
        capsule.radius=prone ? .24f : .31f;
        capsule.height=prone ? 1.88f : Mathf.Clamp(p.y+.25f,.68f,1.95f);
        capsule.center=prone ? new Vector3(0,.255f,p.z*.24f) :
            new Vector3(0,capsule.height*.5f,Mathf.Clamp(p.z,-.6f,.4f));
    }

    void OnDestroy()
    {
        if(graph.IsValid())graph.Destroy();
        foreach(var mask in masks)if(mask)Destroy(mask);
        foreach(var p in points)if(p)Destroy(p);
        if(dialogue)Destroy(dialogue);
        if(routine)Destroy(routine);
    }
}

#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public sealed class HandInteractionSetupWindow : EditorWindow
{
    private const string LayerName = "Hand Interaction";
    private const string AssetFolder = "Assets/PlayerHandInteraction";
    private const string ClipFolder = AssetFolder + "/Clips";
    private const string UpperMaskPath = AssetFolder + "/UpperBodyRightHand.mask";

    [SerializeField]
    private FirstPersonHandController handController;

    [SerializeField]
    private Animator characterAnimator;

    [SerializeField]
    private AnimationClip reachClip;

    [SerializeField]
    private AnimationClip holdClip;

    [SerializeField]
    private AnimationClip releaseClip;

    [SerializeField, Range(0.05f, 0.95f)]
    private float grabNormalizedTime = 0.60f;

    [SerializeField, Range(0.60f, 1f)]
    private float reachFinishedNormalizedTime = 0.96f;

    [SerializeField, Range(0.05f, 0.95f)]
    private float releaseNormalizedTime = 0.58f;

    [SerializeField, Range(0.60f, 1f)]
    private float releaseFinishedNormalizedTime = 0.96f;

    [SerializeField, Range(0f, 1f)]
    private float previewNormalizedTime = 0.60f;

    private AnimationClip previewClip;
    private string lastStatus = string.Empty;
    private MessageType lastStatusType = MessageType.Info;

    [MenuItem("Tools/Project/Player/Hand Interaction Setup & Debug")]
    public static void Open()
    {
        HandInteractionSetupWindow window =
            GetWindow<HandInteractionSetupWindow>(
                "Hand Interaction");

        window.minSize =
            new Vector2(470f, 650f);

        window.AutoFind();
        window.Show();
    }

    private void OnEnable()
    {
        AutoFind();
    }

    private void OnDisable()
    {
        StopPreview();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField(
            "v1.8 — Single Character Hand Interaction",
            EditorStyles.boldLabel);

        EditorGUILayout.HelpBox(
            "Одна модель персонажа, один Animator. " +
            "Base Layer остаётся locomotion, а Reach/Hold/Release работают через Hand Interaction + Avatar Mask.",
            MessageType.Info);

        EditorGUILayout.Space(6f);

        DrawRigSection();
        EditorGUILayout.Space(8f);
        DrawClipsSection();
        EditorGUILayout.Space(8f);
        DrawEventsSection();
        EditorGUILayout.Space(8f);
        DrawPreviewSection();
        EditorGUILayout.Space(8f);
        DrawRuntimeDebugSection();

        if (!string.IsNullOrEmpty(lastStatus))
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(
                lastStatus,
                lastStatusType);
        }
    }

    private void DrawRigSection()
    {
        EditorGUILayout.LabelField(
            "1. Rig",
            EditorStyles.boldLabel);

        handController =
            (FirstPersonHandController)
            EditorGUILayout.ObjectField(
                "Hand Controller",
                handController,
                typeof(FirstPersonHandController),
                true);

        characterAnimator =
            (Animator)
            EditorGUILayout.ObjectField(
                "Character Animator",
                characterAnimator,
                typeof(Animator),
                true);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Auto Find"))
            {
                AutoFind();
            }

            if (GUILayout.Button("Validate"))
            {
                ValidateSetup();
            }
        }

        if (handController != null)
        {
            EditorGUILayout.ObjectField(
                "Right Hand",
                handController.RightHandBone,
                typeof(Transform),
                true);

            EditorGUILayout.ObjectField(
                "Hand Item Socket",
                handController.HandItemSocket,
                typeof(Transform),
                true);

            EditorGUILayout.ObjectField(
                "Transfer Point",
                handController.HandTransferPoint,
                typeof(Transform),
                true);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select Right Hand"))
                {
                    SelectObject(
                        handController.RightHandBone);
                }

                if (GUILayout.Button("Select Socket"))
                {
                    SelectObject(
                        handController.HandItemSocket);
                }

                if (GUILayout.Button("Select Transfer"))
                {
                    SelectObject(
                        handController.HandTransferPoint);
                }
            }

            float distance =
                GetSocketTransferDistance();

            EditorGUILayout.LabelField(
                "Socket ↔ Transfer distance",
                float.IsNaN(distance)
                    ? "n/a"
                    : distance.ToString("F4") + " m");
        }
    }

    private void DrawClipsSection()
    {
        EditorGUILayout.LabelField(
            "2. Animation Clips",
            EditorStyles.boldLabel);

        reachClip =
            (AnimationClip)
            EditorGUILayout.ObjectField(
                "Reach",
                reachClip,
                typeof(AnimationClip),
                false);

        holdClip =
            (AnimationClip)
            EditorGUILayout.ObjectField(
                "Hold",
                holdClip,
                typeof(AnimationClip),
                false);

        releaseClip =
            (AnimationClip)
            EditorGUILayout.ObjectField(
                "Release",
                releaseClip,
                typeof(AnimationClip),
                false);

        EditorGUILayout.HelpBox(
            "Если клип импортирован из FBX, кнопка ниже создаст редактируемую .anim-копию. " +
            "Исходный FBX не изменяется.",
            MessageType.None);

        if (GUILayout.Button(
            "Create Editable Copies If Needed"))
        {
            reachClip =
                EnsureEditableClip(
                    reachClip,
                    "Hand_Reach");

            holdClip =
                EnsureEditableClip(
                    holdClip,
                    "Hand_Hold");

            releaseClip =
                EnsureEditableClip(
                    releaseClip,
                    "Hand_Release");

            Repaint();
        }

        if (GUILayout.Button(
            "Build / Repair Hand Interaction Layer"))
        {
            BuildOrRepairAnimatorLayer();
        }
    }

    private void DrawEventsSection()
    {
        EditorGUILayout.LabelField(
            "3. Animation Events",
            EditorStyles.boldLabel);

        grabNormalizedTime =
            EditorGUILayout.Slider(
                "Reach: GrabItem",
                grabNormalizedTime,
                0.05f,
                0.95f);

        reachFinishedNormalizedTime =
            EditorGUILayout.Slider(
                "Reach: ReachFinished",
                reachFinishedNormalizedTime,
                0.60f,
                1f);

        releaseNormalizedTime =
            EditorGUILayout.Slider(
                "Release: ReleaseItem",
                releaseNormalizedTime,
                0.05f,
                0.95f);

        releaseFinishedNormalizedTime =
            EditorGUILayout.Slider(
                "Release: ReleaseFinished",
                releaseFinishedNormalizedTime,
                0.60f,
                1f);

        if (GUILayout.Button(
            "Install / Update Required Events"))
        {
            InstallEvents();
        }

        if (handController != null &&
            handController.UseFallbackAnimationEvents)
        {
            EditorGUILayout.HelpBox(
                "Fallback Animation Events сейчас включён на FirstPersonHandController. " +
                "После установки реальных событий лучше выключить fallback, иначе таймер может схватить/отпустить предмет раньше клипа.",
                MessageType.Warning);
        }
    }

    private void DrawPreviewSection()
    {
        EditorGUILayout.LabelField(
            "4. Edit Mode Preview",
            EditorStyles.boldLabel);

        EditorGUILayout.HelpBox(
            "Preview двигает существующий Skeleton только в редакторе. " +
            "Нажмите Stop Preview перед обычным редактированием сцены.",
            MessageType.None);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Reach"))
            {
                previewClip = reachClip;
            }

            if (GUILayout.Button("Hold"))
            {
                previewClip = holdClip;
            }

            if (GUILayout.Button("Release"))
            {
                previewClip = releaseClip;
            }
        }

        previewNormalizedTime =
            EditorGUILayout.Slider(
                "Normalized Time",
                previewNormalizedTime,
                0f,
                1f);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Preview Frame"))
            {
                PreviewCurrentFrame();
            }

            if (GUILayout.Button("Preview Grab Frame"))
            {
                previewClip = reachClip;
                previewNormalizedTime =
                    grabNormalizedTime;

                PreviewCurrentFrame();
            }

            if (GUILayout.Button("Preview Release Frame"))
            {
                previewClip = releaseClip;
                previewNormalizedTime =
                    releaseNormalizedTime;

                PreviewCurrentFrame();
            }
        }

        if (GUILayout.Button("Stop Preview"))
        {
            StopPreview();
        }

        float distance =
            GetSocketTransferDistance();

        if (!float.IsNaN(distance))
        {
            MessageType type =
                distance <= 0.03f
                    ? MessageType.Info
                    : MessageType.Warning;

            EditorGUILayout.HelpBox(
                "Текущее расстояние HandItemSocket ↔ HandTransferPoint: " +
                distance.ToString("F4") +
                " m. В кадре GrabItem желательно приблизить его к 0–0.03 м.",
                type);
        }
    }

    private void DrawRuntimeDebugSection()
    {
        EditorGUILayout.LabelField(
            "5. Play Mode Debug",
            EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(
            !Application.isPlaying ||
            handController == null))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reach"))
                {
                    handController.BeginReach(
                        HandPoseType.Generic);
                }

                if (GUILayout.Button("GrabItem"))
                {
                    handController.AnimationEventGrabItem();
                }

                if (GUILayout.Button("ReachFinished"))
                {
                    handController.AnimationEventReachFinished();
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Release"))
                {
                    handController.BeginRelease();
                }

                if (GUILayout.Button("ReleaseItem"))
                {
                    handController.AnimationEventReleaseItem();
                }

                if (GUILayout.Button("ReleaseFinished"))
                {
                    handController.AnimationEventReleaseFinished();
                }
            }

            if (GUILayout.Button("Force Hidden / Reset State"))
            {
                handController.ForceHidden();
            }
        }
    }

    private void AutoFind()
    {
        if (handController == null)
        {
            handController =
                FindAnyObjectByType<
                    FirstPersonHandController>();
        }

        if (handController != null)
        {
            handController.TryAutoResolveCharacterRig();

            characterAnimator =
                handController.CharacterAnimator;
        }

        if (characterAnimator == null)
        {
            TestCharecterController player =
                FindAnyObjectByType<
                    TestCharecterController>();

            if (player != null)
            {
                characterAnimator =
                    player.animator;
            }
        }

        Repaint();
    }

    private void ValidateSetup()
    {
        if (handController == null)
        {
            SetStatus(
                "FirstPersonHandController не найден.",
                MessageType.Error);
            return;
        }

        if (characterAnimator == null)
        {
            SetStatus(
                "Animator полной модели персонажа не найден.",
                MessageType.Error);
            return;
        }

        if (handController.RightHandBone == null)
        {
            SetStatus(
                "RightHandBone не назначен.",
                MessageType.Error);
            return;
        }

        if (handController.HandItemSocket == null)
        {
            SetStatus(
                "HandItemSocket не найден.",
                MessageType.Error);
            return;
        }

        if (handController.HandItemSocket.parent !=
            handController.RightHandBone)
        {
            SetStatus(
                "HandItemSocket не является дочерним настоящей RightHand.",
                MessageType.Error);
            return;
        }

        if (handController.HandTransferPoint == null)
        {
            SetStatus(
                "HandTransferPoint не найден.",
                MessageType.Error);
            return;
        }

        AnimatorController controller =
            GetAnimatorController();

        if (controller == null)
        {
            SetStatus(
                "Animator использует не обычный AnimatorController. Автоматическая настройка слоя недоступна.",
                MessageType.Warning);
            return;
        }

        int layerIndex =
            FindLayerIndex(
                controller,
                LayerName);

        if (layerIndex < 0)
        {
            SetStatus(
                "Слой Hand Interaction отсутствует.",
                MessageType.Warning);
            return;
        }

        AnimatorControllerLayer layer =
            controller.layers[layerIndex];

        if (layer.avatarMask == null)
        {
            SetStatus(
                "У Hand Interaction не назначен Avatar Mask.",
                MessageType.Warning);
            return;
        }

        string missing =
            GetMissingMotionSummary(
                layer.stateMachine);

        if (!string.IsNullOrEmpty(
                missing))
        {
            SetStatus(
                "Rig и слой найдены. Не назначены Motion: " +
                missing,
                MessageType.Warning);
            return;
        }

        string eventProblem =
            GetMissingEventsSummary();

        if (!string.IsNullOrEmpty(
                eventProblem))
        {
            SetStatus(
                "Клипы назначены, но не хватает Animation Events: " +
                eventProblem,
                MessageType.Warning);
            return;
        }

        SetStatus(
            "v1.8: Rig, Layer, Avatar Mask, Motion и Animation Events настроены.",
            MessageType.Info);
    }

    private void BuildOrRepairAnimatorLayer()
    {
        if (characterAnimator == null)
        {
            SetStatus(
                "Сначала назначьте Character Animator.",
                MessageType.Error);
            return;
        }

        if (reachClip == null ||
            holdClip == null ||
            releaseClip == null)
        {
            SetStatus(
                "Назначьте Reach, Hold и Release clips.",
                MessageType.Error);
            return;
        }

        AnimatorController controller =
            GetAnimatorController();

        if (controller == null)
        {
            SetStatus(
                "Runtime Animator Controller не является AnimatorController.",
                MessageType.Error);
            return;
        }

        EnsureParameter(
            controller,
            "Reach",
            AnimatorControllerParameterType.Trigger);

        EnsureParameter(
            controller,
            "Release",
            AnimatorControllerParameterType.Trigger);

        EnsureParameter(
            controller,
            "HandPose",
            AnimatorControllerParameterType.Int);

        int layerIndex =
            FindLayerIndex(
                controller,
                LayerName);

        if (layerIndex < 0)
        {
            controller.AddLayer(
                LayerName);

            layerIndex =
                FindLayerIndex(
                    controller,
                    LayerName);
        }

        AnimatorControllerLayer layer =
            controller.layers[layerIndex];

        layer.defaultWeight = 1f;
        layer.blendingMode =
            AnimatorLayerBlendingMode.Override;

        AvatarMask mask =
            AssetDatabase.LoadAssetAtPath<
                AvatarMask>(
                    UpperMaskPath);

        if (mask != null)
        {
            layer.avatarMask = mask;
        }

        ConfigureStateMachine(
            layer.stateMachine);

        AnimatorControllerLayer[] layers =
            controller.layers;

        layers[layerIndex] = layer;
        controller.layers = layers;

        EditorUtility.SetDirty(
            controller);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        SetStatus(
            "Hand Interaction Layer собран. Base Layer не изменялся.",
            MessageType.Info);
    }

    private void ConfigureStateMachine(
        AnimatorStateMachine machine)
    {
        AnimatorState empty =
            GetOrCreateState(
                machine,
                "Empty",
                new Vector3(100f, 100f, 0f));

        AnimatorState reach =
            GetOrCreateState(
                machine,
                "Reach",
                new Vector3(300f, 100f, 0f));

        AnimatorState hold =
            GetOrCreateState(
                machine,
                "Hold",
                new Vector3(500f, 100f, 0f));

        AnimatorState release =
            GetOrCreateState(
                machine,
                "Release",
                new Vector3(500f, 260f, 0f));

        reach.motion = reachClip;
        hold.motion = holdClip;
        release.motion = releaseClip;

        machine.defaultState = empty;

        RemoveTransitionsBetween(
            empty,
            reach);

        RemoveTransitionsBetween(
            reach,
            hold);

        RemoveTransitionsBetween(
            hold,
            release);

        RemoveTransitionsBetween(
            release,
            empty);

        AnimatorStateTransition toReach =
            empty.AddTransition(
                reach);

        toReach.hasExitTime = false;
        toReach.duration = 0.05f;
        toReach.AddCondition(
            AnimatorConditionMode.If,
            0f,
            "Reach");

        AnimatorStateTransition toHold =
            reach.AddTransition(
                hold);

        toHold.hasExitTime = true;
        toHold.exitTime = 0.98f;
        toHold.duration = 0.04f;

        AnimatorStateTransition toRelease =
            hold.AddTransition(
                release);

        toRelease.hasExitTime = false;
        toRelease.duration = 0.05f;
        toRelease.AddCondition(
            AnimatorConditionMode.If,
            0f,
            "Release");

        AnimatorStateTransition toEmpty =
            release.AddTransition(
                empty);

        toEmpty.hasExitTime = true;
        toEmpty.exitTime = 0.98f;
        toEmpty.duration = 0.04f;

        SetHoldLoop(
            holdClip);
    }

    private void InstallEvents()
    {
        if (reachClip == null ||
            releaseClip == null)
        {
            SetStatus(
                "Для событий нужны Reach и Release clips.",
                MessageType.Error);
            return;
        }

        if (!IsEditableStandaloneClip(
                reachClip) ||
            !IsEditableStandaloneClip(
                releaseClip))
        {
            SetStatus(
                "Reach/Release должны быть .anim assets. " +
                "Сначала нажмите Create Editable Copies If Needed.",
                MessageType.Warning);
            return;
        }

        SetRequiredEvents(
            reachClip,
            new[]
            {
                new RequiredEvent(
                    "GrabItem",
                    grabNormalizedTime),
                new RequiredEvent(
                    "ReachFinished",
                    reachFinishedNormalizedTime)
            });

        SetRequiredEvents(
            releaseClip,
            new[]
            {
                new RequiredEvent(
                    "ReleaseItem",
                    releaseNormalizedTime),
                new RequiredEvent(
                    "ReleaseFinished",
                    releaseFinishedNormalizedTime)
            });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        SetStatus(
            "Animation Events установлены/обновлены.",
            MessageType.Info);
    }

    private AnimationClip EnsureEditableClip(
        AnimationClip source,
        string desiredName)
    {
        if (source == null)
        {
            return null;
        }

        if (IsEditableStandaloneClip(
                source))
        {
            return source;
        }

        EnsureFolder(
            AssetFolder);

        EnsureFolder(
            ClipFolder);

        AnimationClip copy =
            Instantiate(
                source);

        copy.name =
            desiredName;

        string path =
            AssetDatabase.GenerateUniqueAssetPath(
                ClipFolder +
                "/" +
                desiredName +
                ".anim");

        AssetDatabase.CreateAsset(
            copy,
            path);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        SetStatus(
            "Создана редактируемая копия: " +
            path,
            MessageType.Info);

        return copy;
    }

    private static bool IsEditableStandaloneClip(
        AnimationClip clip)
    {
        if (clip == null)
        {
            return false;
        }

        string path =
            AssetDatabase.GetAssetPath(
                clip);

        return string.Equals(
            Path.GetExtension(path),
            ".anim",
            StringComparison.OrdinalIgnoreCase);
    }

    private void SetRequiredEvents(
        AnimationClip clip,
        RequiredEvent[] required)
    {
        AnimationEvent[] oldEvents =
            AnimationUtility.GetAnimationEvents(
                clip);

        var result =
            new System.Collections.Generic.List<
                AnimationEvent>();

        for (int i = 0;
             i < oldEvents.Length;
             i++)
        {
            bool isManaged =
                IsManagedEvent(
                    oldEvents[i].functionName);

            if (!isManaged)
            {
                result.Add(
                    oldEvents[i]);
            }
        }

        float length =
            Mathf.Max(
                0.01f,
                clip.length);

        for (int i = 0;
             i < required.Length;
             i++)
        {
            AnimationEvent evt =
                new AnimationEvent();

            evt.functionName =
                required[i].functionName;

            evt.time =
                Mathf.Clamp01(
                    required[i].normalizedTime) *
                length;

            result.Add(
                evt);
        }

        AnimationUtility.SetAnimationEvents(
            clip,
            result.ToArray());

        EditorUtility.SetDirty(
            clip);
    }

    private static bool IsManagedEvent(
        string functionName)
    {
        return
            functionName == "GrabItem" ||
            functionName == "ReachFinished" ||
            functionName == "ReleaseItem" ||
            functionName == "ReleaseFinished";
    }

    private void PreviewCurrentFrame()
    {
        if (Application.isPlaying)
        {
            SetStatus(
                "Edit Mode Preview недоступен во время Play Mode.",
                MessageType.Warning);
            return;
        }

        if (characterAnimator == null ||
            previewClip == null)
        {
            SetStatus(
                "Нужны Character Animator и выбранный preview clip.",
                MessageType.Warning);
            return;
        }

        StopPreview();

        AnimationMode.StartAnimationMode();

        AnimationMode.BeginSampling();

        AnimationMode.SampleAnimationClip(
            characterAnimator.gameObject,
            previewClip,
            Mathf.Clamp01(
                previewNormalizedTime) *
            Mathf.Max(
                0.01f,
                previewClip.length));

        AnimationMode.EndSampling();

        SceneView.RepaintAll();
        Repaint();

        float distance =
            GetSocketTransferDistance();

        SetStatus(
            float.IsNaN(distance)
                ? "Кадр показан."
                : "Кадр показан. Socket ↔ Transfer = " +
                  distance.ToString("F4") +
                  " m.",
            float.IsNaN(distance) ||
            distance <= 0.03f
                ? MessageType.Info
                : MessageType.Warning);
    }

    private static void StopPreview()
    {
        if (AnimationMode.InAnimationMode())
        {
            AnimationMode.StopAnimationMode();
            SceneView.RepaintAll();
        }
    }

    private float GetSocketTransferDistance()
    {
        if (handController == null ||
            handController.HandItemSocket == null ||
            handController.HandTransferPoint == null)
        {
            return float.NaN;
        }

        return Vector3.Distance(
            handController.HandItemSocket.position,
            handController.HandTransferPoint.position);
    }

    private string GetMissingMotionSummary(
        AnimatorStateMachine machine)
    {
        string result = string.Empty;

        AppendMissingMotion(
            ref result,
            FindState(
                machine,
                "Reach"));

        AppendMissingMotion(
            ref result,
            FindState(
                machine,
                "Hold"));

        AppendMissingMotion(
            ref result,
            FindState(
                machine,
                "Release"));

        return result;
    }

    private static void AppendMissingMotion(
        ref string result,
        AnimatorState state)
    {
        if (state != null &&
            state.motion != null)
        {
            return;
        }

        if (!string.IsNullOrEmpty(
                result))
        {
            result += ", ";
        }

        result +=
            state == null
                ? "missing state"
                : state.name;
    }

    private string GetMissingEventsSummary()
    {
        string result = string.Empty;

        CheckEvent(
            reachClip,
            "GrabItem",
            ref result);

        CheckEvent(
            reachClip,
            "ReachFinished",
            ref result);

        CheckEvent(
            releaseClip,
            "ReleaseItem",
            ref result);

        CheckEvent(
            releaseClip,
            "ReleaseFinished",
            ref result);

        return result;
    }

    private static void CheckEvent(
        AnimationClip clip,
        string functionName,
        ref string result)
    {
        if (clip == null)
        {
            if (!string.IsNullOrEmpty(result))
            {
                result += ", ";
            }

            result +=
                functionName +
                " (clip missing)";

            return;
        }

        AnimationEvent[] events =
            AnimationUtility.GetAnimationEvents(
                clip);

        for (int i = 0;
             i < events.Length;
             i++)
        {
            if (events[i].functionName ==
                functionName)
            {
                return;
            }
        }

        if (!string.IsNullOrEmpty(result))
        {
            result += ", ";
        }

        result +=
            functionName;
    }

    private AnimatorController GetAnimatorController()
    {
        if (characterAnimator == null)
        {
            return null;
        }

        return characterAnimator
            .runtimeAnimatorController
            as AnimatorController;
    }

    private static int FindLayerIndex(
        AnimatorController controller,
        string name)
    {
        AnimatorControllerLayer[] layers =
            controller.layers;

        for (int i = 0;
             i < layers.Length;
             i++)
        {
            if (layers[i].name ==
                name)
            {
                return i;
            }
        }

        return -1;
    }

    private static void EnsureParameter(
        AnimatorController controller,
        string name,
        AnimatorControllerParameterType type)
    {
        AnimatorControllerParameter[] parameters =
            controller.parameters;

        for (int i = 0;
             i < parameters.Length;
             i++)
        {
            if (parameters[i].name ==
                name)
            {
                if (parameters[i].type !=
                    type)
                {
                    Debug.LogWarning(
                        "[Hand v1.8] Animator parameter '" +
                        name +
                        "' уже существует, но имеет другой тип.");
                }

                return;
            }
        }

        controller.AddParameter(
            name,
            type);
    }

    private static AnimatorState GetOrCreateState(
        AnimatorStateMachine machine,
        string stateName,
        Vector3 position)
    {
        AnimatorState existing =
            FindState(
                machine,
                stateName);

        if (existing != null)
        {
            return existing;
        }

        return machine.AddState(
            stateName,
            position);
    }

    private static AnimatorState FindState(
        AnimatorStateMachine machine,
        string stateName)
    {
        ChildAnimatorState[] states =
            machine.states;

        for (int i = 0;
             i < states.Length;
             i++)
        {
            if (states[i].state != null &&
                states[i].state.name ==
                stateName)
            {
                return states[i].state;
            }
        }

        return null;
    }

    private static void RemoveTransitionsBetween(
        AnimatorState from,
        AnimatorState to)
    {
        AnimatorStateTransition[] transitions =
            from.transitions;

        for (int i =
                transitions.Length - 1;
             i >= 0;
             i--)
        {
            if (transitions[i].destinationState ==
                to)
            {
                from.RemoveTransition(
                    transitions[i]);
            }
        }
    }

    private static void SetHoldLoop(
        AnimationClip clip)
    {
        if (clip == null ||
            !IsEditableStandaloneClip(
                clip))
        {
            return;
        }

        AnimationClipSettings settings =
            AnimationUtility.GetAnimationClipSettings(
                clip);

        settings.loopTime = true;

        AnimationUtility.SetAnimationClipSettings(
            clip,
            settings);

        EditorUtility.SetDirty(
            clip);
    }

    private static void EnsureFolder(
        string path)
    {
        if (AssetDatabase.IsValidFolder(
                path))
        {
            return;
        }

        string parent =
            Path.GetDirectoryName(
                path);

        string folder =
            Path.GetFileName(
                path);

        if (string.IsNullOrEmpty(
                parent))
        {
            return;
        }

        parent =
            parent.Replace(
                "\\",
                "/");

        EnsureFolder(
            parent);

        AssetDatabase.CreateFolder(
            parent,
            folder);
    }

    private static void SelectObject(
        UnityEngine.Object obj)
    {
        if (obj == null)
        {
            return;
        }

        Selection.activeObject =
            obj;

        EditorGUIUtility.PingObject(
            obj);
    }

    private void SetStatus(
        string message,
        MessageType type)
    {
        lastStatus = message;
        lastStatusType = type;

        Repaint();
    }

    private readonly struct RequiredEvent
    {
        public readonly string functionName;
        public readonly float normalizedTime;

        public RequiredEvent(
            string functionName,
            float normalizedTime)
        {
            this.functionName =
                functionName;

            this.normalizedTime =
                normalizedTime;
        }
    }
}
#endif

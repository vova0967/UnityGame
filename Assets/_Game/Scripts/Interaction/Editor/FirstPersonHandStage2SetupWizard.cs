#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class FirstPersonHandStage2SetupWizard
{
    private const string InteractionLayerName =
        "Hand Interaction";

    private const string AssetFolder =
        "Assets/PlayerHandInteraction";

    private const string UpperBodyMaskPath =
        AssetFolder +
        "/UpperBodyRightHand.mask";

    private const string RightArmMaskPath =
        AssetFolder +
        "/RightArmOnly.mask";

    [MenuItem(
        "Tools/Project/Player/Migrate Hand System To Single Character Avatar")]
    public static void MigrateToSingleCharacterAvatar()
    {
        TestCharecterController player =
            Object.FindAnyObjectByType<
                TestCharecterController>();

        if (player == null)
        {
            Debug.LogError(
                "[Hand v1.7.1] TestCharecterController не найден.");
            return;
        }

        Animator animator =
            player.animator;

        if (animator == null)
        {
            animator =
                player.GetComponentInChildren<
                    Animator>(true);
        }

        if (animator == null)
        {
            Debug.LogError(
                "[Hand v1.7.1] Animator полной модели персонажа не найден.",
                player);
            return;
        }

        CameraRayManager rayManager =
            Object.FindAnyObjectByType<
                CameraRayManager>();

        Camera camera =
            rayManager != null
                ? rayManager.GetComponent<Camera>()
                : Camera.main;

        if (camera == null)
        {
            camera =
                Object.FindAnyObjectByType<
                    Camera>();
        }

        if (camera == null)
        {
            Debug.LogError(
                "[Hand v1.7.1] Камера игрока не найдена.");
            return;
        }

        FirstPersonHandController handController =
            camera.GetComponent<
                FirstPersonHandController>();

        if (handController == null)
        {
            handController =
                Undo.AddComponent<
                    FirstPersonHandController>(
                        camera.gameObject);
        }

        Transform rightHand =
            null;

        if (animator.isHuman)
        {
            rightHand =
                animator.GetBoneTransform(
                    HumanBodyBones.RightHand);
        }
        else
        {
            rightHand =
                handController.RightHandBone;
        }

        handController.ConfigureCharacterRig(
            animator,
            rightHand);

        handController.BindSocketToRightHand();

        FirstPersonHandAnimationEvents events =
            animator.GetComponent<
                FirstPersonHandAnimationEvents>();

        if (events == null)
        {
            events =
                Undo.AddComponent<
                    FirstPersonHandAnimationEvents>(
                        animator.gameObject);
        }

        events.Configure(
            handController);

        if (rayManager != null)
        {
            Undo.RecordObject(
                rayManager,
                "Migrate Hand System");

            rayManager.firstPersonHandController =
                handController;

            EditorUtility.SetDirty(
                rayManager);
        }

        EditorUtility.SetDirty(
            handController);

        EditorUtility.SetDirty(
            events);

        CleanLegacyFirstPersonHandsRoot(
            camera.transform);

        AvatarMask upperMask =
            CreateOrUpdateAvatarMask(
                UpperBodyMaskPath,
                true);

        CreateOrUpdateAvatarMask(
            RightArmMaskPath,
            false);

        SetupAnimatorController(
            animator,
            upperMask);

        Selection.activeGameObject =
            animator.gameObject;

        if (!animator.isHuman)
        {
            Debug.LogWarning(
                "[Hand v1.7.1] Персонаж использует Generic Animator. " +
                "Назначьте Right Hand Bone вручную в FirstPersonHandController " +
                "и нажмите Bind Socket To Character Right Hand.",
                animator);
        }
        else if (rightHand == null)
        {
            Debug.LogError(
                "[Hand v1.7.1] Humanoid Avatar не вернул RightHand. " +
                "Проверьте Rig/Avatar модели.",
                animator);
        }
        else
        {
            Debug.Log(
                "[Hand v1.7.1] Миграция завершена. " +
                "Используется один Animator полной модели персонажа. " +
                "Слой Hand Interaction и Avatar Mask подготовлены.",
                animator);
        }
    }

    [MenuItem(
        "Tools/Project/Player/Rebuild Hand Avatar Masks")]
    public static void RebuildMasks()
    {
        CreateOrUpdateAvatarMask(
            UpperBodyMaskPath,
            true);

        CreateOrUpdateAvatarMask(
            RightArmMaskPath,
            false);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(
            "[Hand v1.7.1] Avatar Masks обновлены.");
    }

    private static void CleanLegacyFirstPersonHandsRoot(
        Transform camera)
    {
        if (camera == null)
        {
            return;
        }

        Transform legacyRoot =
            camera.Find(
                "FirstPersonHandsRoot");

        if (legacyRoot == null)
        {
            return;
        }

        if (legacyRoot.childCount == 0)
        {
            Undo.DestroyObjectImmediate(
                legacyRoot.gameObject);

            return;
        }

        Debug.LogWarning(
            "[Hand v1.7.1] Старый FirstPersonHandsRoot не удалён автоматически, " +
            "потому что внутри него остались объекты. " +
            "После проверки перенесите нужные объекты и удалите root вручную.",
            legacyRoot);
    }

    private static AvatarMask CreateOrUpdateAvatarMask(
        string path,
        bool includeBody)
    {
        EnsureAssetFolder();

        AvatarMask mask =
            AssetDatabase.LoadAssetAtPath<
                AvatarMask>(path);

        if (mask == null)
        {
            mask =
                new AvatarMask();

            AssetDatabase.CreateAsset(
                mask,
                path);
        }

        for (int i = 0;
             i < (int)AvatarMaskBodyPart.LastBodyPart;
             i++)
        {
            mask.SetHumanoidBodyPartActive(
                (AvatarMaskBodyPart)i,
                false);
        }

        if (includeBody)
        {
            mask.SetHumanoidBodyPartActive(
                AvatarMaskBodyPart.Body,
                true);
        }

        mask.SetHumanoidBodyPartActive(
            AvatarMaskBodyPart.RightArm,
            true);

        mask.SetHumanoidBodyPartActive(
            AvatarMaskBodyPart.RightFingers,
            true);

        EditorUtility.SetDirty(
            mask);

        return mask;
    }

    private static void EnsureAssetFolder()
    {
        if (AssetDatabase.IsValidFolder(
                AssetFolder))
        {
            return;
        }

        AssetDatabase.CreateFolder(
            "Assets",
            "PlayerHandInteraction");
    }

    private static void SetupAnimatorController(
        Animator animator,
        AvatarMask upperMask)
    {
        AnimatorController controller =
            animator.runtimeAnimatorController
                as AnimatorController;

        if (controller == null)
        {
            Debug.LogWarning(
                "[Hand v1.7.1] Runtime Animator Controller не является обычным AnimatorController. " +
                "Маски созданы, но Hand Interaction Layer нужно добавить вручную.",
                animator);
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
                InteractionLayerName);

        if (layerIndex < 0)
        {
            controller.AddLayer(
                InteractionLayerName);

            layerIndex =
                FindLayerIndex(
                    controller,
                    InteractionLayerName);
        }

        AnimatorControllerLayer layer =
            controller.layers[layerIndex];

        layer.defaultWeight =
            1f;

        layer.blendingMode =
            AnimatorLayerBlendingMode.Override;

        layer.avatarMask =
            upperMask;

        EnsureBasicStates(
            layer.stateMachine);

        AnimatorControllerLayer[] layers =
            controller.layers;

        layers[layerIndex] =
            layer;

        controller.layers =
            layers;

        EditorUtility.SetDirty(
            controller);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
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
                return;
            }
        }

        controller.AddParameter(
            name,
            type);
    }

    private static int FindLayerIndex(
        AnimatorController controller,
        string layerName)
    {
        AnimatorControllerLayer[] layers =
            controller.layers;

        for (int i = 0;
             i < layers.Length;
             i++)
        {
            if (layers[i].name ==
                layerName)
            {
                return i;
            }
        }

        return -1;
    }

    private static void EnsureBasicStates(
        AnimatorStateMachine machine)
    {
        if (machine == null ||
            machine.states.Length > 0)
        {
            return;
        }

        AnimatorState empty =
            machine.AddState(
                "Empty");

        AnimatorState reach =
            machine.AddState(
                "Reach");

        AnimatorState hold =
            machine.AddState(
                "Hold");

        AnimatorState release =
            machine.AddState(
                "Release");

        machine.defaultState =
            empty;

        AnimatorStateTransition toReach =
            empty.AddTransition(
                reach);

        toReach.hasExitTime =
            false;

        toReach.duration =
            0.05f;

        toReach.AddCondition(
            AnimatorConditionMode.If,
            0f,
            "Reach");

        AnimatorStateTransition toHold =
            reach.AddTransition(
                hold);

        toHold.hasExitTime =
            true;

        toHold.exitTime =
            0.95f;

        toHold.duration =
            0.05f;

        AnimatorStateTransition toRelease =
            hold.AddTransition(
                release);

        toRelease.hasExitTime =
            false;

        toRelease.duration =
            0.05f;

        toRelease.AddCondition(
            AnimatorConditionMode.If,
            0f,
            "Release");

        AnimatorStateTransition toEmpty =
            release.AddTransition(
                empty);

        toEmpty.hasExitTime =
            true;

        toEmpty.exitTime =
            0.95f;

        toEmpty.duration =
            0.05f;
    }
}
#endif

#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.SceneManagement;

public static class PlayerHandIKSetupWizard
{
    private const string HandRigName =
        "RightHandInteractionRig";

    private const string ConstraintObjectName =
        "RightArmIK";

    private const string IKTargetName =
        "RightHandIKTarget";

    private const string ElbowHintName =
        "RightElbowHint";

    private const string HoldTargetName =
        "HandHoldTarget";

    private const string DrinkUseTargetName =
        "DrinkUseTarget";

    private const string FoodUseTargetName =
        "FoodUseTarget";

    [MenuItem(
        "Tools/Project/Player/Setup Right Hand IK For Current Scene")]
    public static void SetupCurrentScene()
    {
        Scene activeScene =
            SceneManager.GetActiveScene();

        TestCharecterController player =
            Object.FindAnyObjectByType<
                TestCharecterController>();

        if (player == null)
        {
            Debug.LogError(
                "[Hand IK] TestCharecterController не найден в активной сцене.");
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
                "[Hand IK] Animator основной модели персонажа не найден.",
                player);
            return;
        }

        if (!animator.isHuman)
        {
            Debug.LogError(
                "[Hand IK] Текущая модель должна использовать Humanoid Avatar. " +
                "В предоставленном Player.fbx используется Humanoid, поэтому проверьте ссылку Animator/Avatar.",
                animator);
            return;
        }

        Transform upperArm =
            animator.GetBoneTransform(
                HumanBodyBones.RightUpperArm);

        Transform lowerArm =
            animator.GetBoneTransform(
                HumanBodyBones.RightLowerArm);

        Transform handBone =
            animator.GetBoneTransform(
                HumanBodyBones.RightHand);

        if (upperArm == null ||
            lowerArm == null ||
            handBone == null)
        {
            Debug.LogError(
                "[Hand IK] Не удалось получить RightUpperArm / RightLowerArm / RightHand из Humanoid Avatar.",
                animator);
            return;
        }

        RigBuilder rigBuilder =
            animator.GetComponent<
                RigBuilder>();

        if (rigBuilder == null)
        {
            Debug.LogError(
                "[Hand IK] На основной модели нет RigBuilder. " +
                "В title 3 он должен находиться на PlayerModel.",
                animator);
            return;
        }

        CameraRayManager cameraRay =
            Object.FindAnyObjectByType<
                CameraRayManager>();

        Camera camera =
            cameraRay != null
                ? cameraRay.GetComponent<
                    Camera>()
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
                "[Hand IK] Камера игрока не найдена.");
            return;
        }

        FirstPersonHandController handController =
            camera.GetComponent<
                FirstPersonHandController>();

        if (handController == null)
        {
            Debug.LogError(
                "[Hand IK] FirstPersonHandController не найден на игровой камере. " +
                "Сначала установите предыдущий этап.",
                camera);
            return;
        }

        handController.TryAutoResolveCharacterRig();
        handController.BindSocketToRightHand();

        Transform handSocket =
            handController.HandItemSocket;

        Transform transferPoint =
            handController.HandTransferPoint;

        if (handSocket == null ||
            transferPoint == null)
        {
            Debug.LogError(
                "[Hand IK] Не найдены HandItemSocket или HandTransferPoint.",
                handController);
            return;
        }

        Transform rigParent =
            ResolveExistingRigParent(
                rigBuilder,
                animator.transform);

        GameObject handRigObject =
            FindOrCreateChild(
                rigParent,
                HandRigName);

        Rig handRig =
            handRigObject.GetComponent<
                Rig>();

        if (handRig == null)
        {
            handRig =
                Undo.AddComponent<Rig>(
                    handRigObject);
        }

        handRig.weight = 0f;

        GameObject constraintObject =
            FindOrCreateChild(
                handRigObject.transform,
                ConstraintObjectName);

        TwoBoneIKConstraint constraint =
            constraintObject.GetComponent<
                TwoBoneIKConstraint>();

        if (constraint == null)
        {
            constraint =
                Undo.AddComponent<
                    TwoBoneIKConstraint>(
                        constraintObject);
        }

        // RightHandIKTarget должен находиться вне MainCamera.
        // MainCamera меняет position в LateUpdate по HeadBone; если IK target
        // является её дочерним объектом, target смещается уже после
        // вычисления RigBuilder и рука начинает догонять его на кадр позже.
        GameObject ikTargetObject =
            FindExistingIKTarget(
                camera.transform,
                handRigObject.transform);

        if (ikTargetObject == null)
        {
            ikTargetObject =
                FindOrCreateChild(
                    handRigObject.transform,
                    IKTargetName);
        }
        else if (ikTargetObject.transform.parent !=
                 handRigObject.transform)
        {
            Undo.SetTransformParent(
                ikTargetObject.transform,
                handRigObject.transform,
                "Move Right Hand IK Target Outside Camera");

            ikTargetObject.transform.SetPositionAndRotation(
                handBone.position,
                handBone.rotation);
        }

        Transform ikTarget =
            ikTargetObject.transform;

        ikTarget.SetPositionAndRotation(
            handBone.position,
            handBone.rotation);

        GameObject holdTargetObject =
            FindOrCreateChild(
                camera.transform,
                HoldTargetName);

        Transform holdTarget =
            holdTargetObject.transform;

        // Если точка создаётся впервые, берём за основу уже реально
        // настроенный пользователем HandTransferPoint из title 3:
        // чуть ниже и ближе к камере, не меняя сторону по X.
        if (WasJustCreated(
                holdTargetObject))
        {
            holdTarget.localPosition =
                transferPoint.localPosition +
                new Vector3(
                    0f,
                    -0.08f,
                    -0.18f);

            holdTarget.localRotation =
                transferPoint.localRotation;
        }

        GameObject drinkUseTargetObject =
            FindOrCreateChild(
                camera.transform,
                DrinkUseTargetName);

        Transform drinkUseTarget =
            drinkUseTargetObject.transform;

        if (WasJustCreated(
                drinkUseTargetObject))
        {
            drinkUseTarget.localPosition =
                new Vector3(
                    holdTarget.localPosition.x * 0.25f,
                    holdTarget.localPosition.y + 0.14f,
                    Mathf.Max(
                        0.16f,
                        holdTarget.localPosition.z - 0.16f));

            drinkUseTarget.localRotation =
                holdTarget.localRotation;
        }

        GameObject foodUseTargetObject =
            FindOrCreateChild(
                camera.transform,
                FoodUseTargetName);

        Transform foodUseTarget =
            foodUseTargetObject.transform;

        if (WasJustCreated(
                foodUseTargetObject))
        {
            foodUseTarget.localPosition =
                new Vector3(
                    holdTarget.localPosition.x * 0.30f,
                    holdTarget.localPosition.y + 0.11f,
                    Mathf.Max(
                        0.18f,
                        holdTarget.localPosition.z - 0.12f));

            foodUseTarget.localRotation =
                holdTarget.localRotation;
        }

        GameObject hintObject =
            FindOrCreateChild(
                handRigObject.transform,
                ElbowHintName);

        Transform elbowHint =
            hintObject.transform;

        if (WasJustCreated(
                hintObject))
        {
            PlaceHintFromCurrentArm(
                upperArm,
                lowerArm,
                handBone,
                elbowHint);
        }

        Undo.RecordObject(
            constraint,
            "Configure Right Arm IK");

        constraint.weight = 1f;

        constraint.data.root =
            upperArm;

        constraint.data.mid =
            lowerArm;

        constraint.data.tip =
            handBone;

        constraint.data.target =
            ikTarget;

        constraint.data.hint =
            elbowHint;

        constraint.data.targetPositionWeight =
            1f;

        constraint.data.targetRotationWeight =
            1f;

        constraint.data.hintWeight =
            1f;

        constraint.data.maintainTargetPositionOffset =
            false;

        constraint.data.maintainTargetRotationOffset =
            false;

        EnsureRigLayerIsLast(
            rigBuilder,
            handRig);

        PlayerHandIKController ikController =
            camera.GetComponent<
                PlayerHandIKController>();

        if (ikController == null)
        {
            ikController =
                Undo.AddComponent<
                    PlayerHandIKController>(
                        camera.gameObject);
        }

        ikController.Configure(
            handController,
            handRig,
            constraint,
            upperArm,
            lowerArm,
            handBone,
            handSocket,
            ikTarget,
            elbowHint,
            transferPoint,
            holdTarget);

        PlayerHandItemUseIKController useController =
            camera.GetComponent<
                PlayerHandItemUseIKController>();

        if (useController == null)
        {
            useController =
                Undo.AddComponent<
                    PlayerHandItemUseIKController>(
                        camera.gameObject);
        }

        useController.Configure(
            ikController,
            drinkUseTarget,
            foodUseTarget);

        EditorUtility.SetDirty(
            useController);

        TryDisableBodyInHandMask(
            animator);

        EditorUtility.SetDirty(
            handRig);

        EditorUtility.SetDirty(
            constraint);

        EditorUtility.SetDirty(
            rigBuilder);

        EditorUtility.SetDirty(
            ikController);

        EditorSceneManager.MarkSceneDirty(
            activeScene);

        Selection.activeGameObject =
            handRigObject;

        Debug.Log(
            "[Hand IK] Настройка завершена для сцены '" +
            activeScene.name +
            "'.\n" +
            "RigBuilder order: существующий body/spine Rig -> RightHandInteractionRig.\n" +
            "HandTransferPoint сохранён. Создан отдельный HandHoldTarget.",
            handRigObject);
    }

    [MenuItem(
        "Tools/Project/Player/Validate Right Hand IK")]
    public static void ValidateCurrentScene()
    {
        PlayerHandIKController controller =
            Object.FindAnyObjectByType<
                PlayerHandIKController>();

        if (controller == null)
        {
            Debug.LogError(
                "[Hand IK] PlayerHandIKController не найден. Запустите Setup.");
            return;
        }

        if (!controller.IsConfigured)
        {
            Debug.LogError(
                "[Hand IK] Контроллер найден, но не все ссылки назначены.",
                controller);
            return;
        }

        RigBuilder rigBuilder =
            controller
                .HandInteractionRig
                .GetComponentInParent<
                    RigBuilder>();

        if (rigBuilder == null)
        {
            // В текущем проекте RigBuilder находится не обязательно
            // в прямом родителе Rig, поэтому ищем через Animator.
            TestCharecterController player =
                Object.FindAnyObjectByType<
                    TestCharecterController>();

            Animator animator =
                player != null
                    ? player.animator
                    : null;

            if (animator != null)
            {
                rigBuilder =
                    animator.GetComponent<
                        RigBuilder>();
            }
        }

        int handLayerIndex =
            FindRigLayerIndex(
                rigBuilder,
                controller.HandInteractionRig);

        int totalLayers =
            rigBuilder != null &&
            rigBuilder.layers != null
                ? rigBuilder.layers.Count
                : 0;

        if (handLayerIndex < 0)
        {
            Debug.LogError(
                "[Hand IK] RightHandInteractionRig отсутствует в RigBuilder Layers.",
                controller);
            return;
        }

        if (handLayerIndex !=
            totalLayers - 1)
        {
            Debug.LogError(
                "[Hand IK] RightHandInteractionRig должен быть ПОСЛЕДНИМ Rig Layer. " +
                "Сейчас индекс " +
                handLayerIndex +
                " из " +
                totalLayers +
                ".",
                controller);
            return;
        }

        Debug.Log(
            "[Hand IK] Проверка OK. Hand Rig стоит последним после существующего body/spine rig. " +
            "TwoBoneIK будет корректировать руку уже после наклона корпуса.",
            controller);
    }

    private static Transform ResolveExistingRigParent(
        RigBuilder rigBuilder,
        Transform fallback)
    {
        if (rigBuilder.layers != null &&
            rigBuilder.layers.Count > 0 &&
            rigBuilder.layers[0] != null &&
            rigBuilder.layers[0].rig != null)
        {
            return rigBuilder.layers[0].rig.transform;
        }

        return fallback;
    }

    private static GameObject FindExistingIKTarget(
        Transform cameraRoot,
        Transform handRigRoot)
    {
        Transform underRig =
            FindDeepChild(
                handRigRoot,
                IKTargetName);

        if (underRig != null)
        {
            return underRig.gameObject;
        }

        Transform underCamera =
            FindDeepChild(
                cameraRoot,
                IKTargetName);

        if (underCamera != null)
        {
            return underCamera.gameObject;
        }

        return null;
    }

    private static GameObject FindOrCreateChild(
        Transform parent,
        string objectName)
    {
        Transform existing =
            FindDeepChild(
                parent,
                objectName);

        if (existing != null)
        {
            MarkExisting(
                existing.gameObject);

            return existing.gameObject;
        }

        GameObject go =
            new GameObject(
                objectName);

        Undo.RegisterCreatedObjectUndo(
            go,
            "Create " + objectName);

        go.transform.SetParent(
            parent,
            false);

        MarkCreated(
            go);

        return go;
    }

    private static readonly HashSet<GameObject>
        createdThisRun =
            new HashSet<GameObject>();

    private static void MarkCreated(
        GameObject go)
    {
        if (go != null)
        {
            createdThisRun.Add(
                go);
        }
    }

    private static void MarkExisting(
        GameObject go)
    {
        if (go != null)
        {
            createdThisRun.Remove(
                go);
        }
    }

    private static bool WasJustCreated(
        GameObject go)
    {
        return go != null &&
               createdThisRun.Contains(
                   go);
    }

    private static void PlaceHintFromCurrentArm(
        Transform upperArm,
        Transform lowerArm,
        Transform hand,
        Transform hint)
    {
        Vector3 root =
            upperArm.position;

        Vector3 mid =
            lowerArm.position;

        Vector3 tip =
            hand.position;

        Vector3 rootToTip =
            tip - root;

        Vector3 projection =
            root;

        if (rootToTip.sqrMagnitude >
            0.000001f)
        {
            projection =
                root +
                Vector3.Project(
                    mid - root,
                    rootToTip);
        }

        Vector3 bendDirection =
            mid -
            projection;

        if (bendDirection.sqrMagnitude <
            0.000001f)
        {
            bendDirection =
                Vector3.Cross(
                    rootToTip.normalized,
                    upperArm.up);
        }

        if (bendDirection.sqrMagnitude <
            0.000001f)
        {
            bendDirection =
                upperArm.right;
        }

        float armLength =
            Vector3.Distance(
                root,
                mid) +
            Vector3.Distance(
                mid,
                tip);

        hint.position =
            mid +
            bendDirection.normalized *
            Mathf.Max(
                0.15f,
                armLength * 0.55f);

        hint.rotation =
            lowerArm.rotation;
    }

    private static void EnsureRigLayerIsLast(
        RigBuilder rigBuilder,
        Rig handRig)
    {
        Undo.RecordObject(
            rigBuilder,
            "Add Right Hand Rig Layer");

        List<RigLayer> layers =
            rigBuilder.layers;

        if (layers == null)
        {
            layers =
                new List<RigLayer>();
        }

        for (int i =
                layers.Count - 1;
             i >= 0;
             i--)
        {
            RigLayer layer =
                layers[i];

            if (layer != null &&
                layer.rig ==
                handRig)
            {
                layers.RemoveAt(
                    i);
            }
        }

        layers.Add(
            new RigLayer(
                handRig,
                true));

        rigBuilder.layers =
            layers;
    }

    private static int FindRigLayerIndex(
        RigBuilder rigBuilder,
        Rig rig)
    {
        if (rigBuilder == null ||
            rigBuilder.layers == null)
        {
            return -1;
        }

        for (int i = 0;
             i < rigBuilder.layers.Count;
             i++)
        {
            RigLayer layer =
                rigBuilder.layers[i];

            if (layer != null &&
                layer.rig ==
                rig)
            {
                return i;
            }
        }

        return -1;
    }

    private static void TryDisableBodyInHandMask(
        Animator animator)
    {
        if (animator == null)
        {
            return;
        }

        UnityEditor.Animations.AnimatorController controller =
            animator.runtimeAnimatorController
                as UnityEditor.Animations.AnimatorController;

        if (controller == null)
        {
            return;
        }

        UnityEditor.Animations.AnimatorControllerLayer[] layers =
            controller.layers;

        for (int i = 0;
             i < layers.Length;
             i++)
        {
            if (layers[i].name !=
                "Hand Interaction")
            {
                continue;
            }

            AvatarMask mask =
                layers[i].avatarMask;

            if (mask == null)
            {
                return;
            }

            Undo.RecordObject(
                mask,
                "Update Hand Avatar Mask");

            mask.SetHumanoidBodyPartActive(
                AvatarMaskBodyPart.Body,
                false);

            mask.SetHumanoidBodyPartActive(
                AvatarMaskBodyPart.RightArm,
                true);

            mask.SetHumanoidBodyPartActive(
                AvatarMaskBodyPart.RightFingers,
                true);

            EditorUtility.SetDirty(
                mask);

            Debug.Log(
                "[Hand IK] В Hand Interaction Avatar Mask отключён Body, " +
                "поскольку корпусом уже управляет существующий spineMove/MultiAim Rig.");

            return;
        }
    }

    private static Transform FindDeepChild(
        Transform root,
        string targetName)
    {
        if (root == null)
        {
            return null;
        }

        for (int i = 0;
             i < root.childCount;
             i++)
        {
            Transform child =
                root.GetChild(i);

            if (child.name ==
                targetName)
            {
                return child;
            }

            Transform nested =
                FindDeepChild(
                    child,
                    targetName);

            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }
}
#endif

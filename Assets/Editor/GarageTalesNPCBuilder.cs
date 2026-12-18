#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

internal sealed class GarageTalesNPCBuilder : EditorWindow
{
    [SerializeField] private string npcId = "neighbour_01";
    [SerializeField] private GameObject model;
    [SerializeField] private RuntimeAnimatorController controller;
    [SerializeField] private NPCScheduleDefinition schedule;
    [SerializeField] private NPCDialogueDefinition dialogue;
    [SerializeField] private Transform start;
    [SerializeField] private float height = 2.81f;
    private Vector2 scroll;
    private string report;

    [MenuItem("Tools/Garage Tales/NPC/Конструктор")]
    private static void Open() => GetWindow<GarageTalesNPCBuilder>("Конструктор NPC");

    private void OnEnable()
    {
        if (!model) model = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Game/Models/Characters/NPC/petrovich/man_02.fbx");
        if (!controller) controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
            "Assets/_Game/Animations/Characters/NPC/petrovich/Man_02.controller");
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Персонаж", EditorStyles.boldLabel);
        npcId = EditorGUILayout.TextField("Уникальный ID", npcId);
        model = (GameObject)EditorGUILayout.ObjectField("Модель Humanoid", model, typeof(GameObject), false);
        controller = (RuntimeAnimatorController)EditorGUILayout.ObjectField("Animator Controller",
            controller, typeof(RuntimeAnimatorController), false);
        start = (Transform)EditorGUILayout.ObjectField("Место появления", start, typeof(Transform), true);
        height = EditorGUILayout.Slider("Высота капсулы", height, 1f, 3.5f);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Занятия и общение", EditorStyles.boldLabel);
        schedule = (NPCScheduleDefinition)EditorGUILayout.ObjectField("Расписание",
            schedule, typeof(NPCScheduleDefinition), false);
        dialogue = (NPCDialogueDefinition)EditorGUILayout.ObjectField("Диалог",
            dialogue, typeof(NPCDialogueDefinition), false);
        EditorGUILayout.HelpBox("Создайте расписание и диалог через Assets → Create → Game → NPC. " +
            "У каждой точки в сцене должен быть NPCActivityPoint с таким же Point Id, как в расписании. " +
            "Для взмахов рук включите IK Pass у базового слоя Animator.", MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Проверить и создать NPC")) Build();
        }
        if (!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report, MessageType.Info);
        EditorGUILayout.EndScrollView();
    }

    private void Build()
    {
        report = null;
        npcId = npcId.Trim();
        if (!model || !controller || !start || !start.gameObject.scene.IsValid() ||
            !schedule || schedule.EntryCount == 0 || npcId.Length == 0)
        {
            report = "Нужны ID, модель, контроллер, Transform в сцене и заполненное расписание.";
            return;
        }
        var rig = model.GetComponentInChildren<Animator>();
        if (!rig || !rig.avatar || !rig.avatar.isValid || !rig.avatar.isHuman ||
            PrefabUtility.GetPrefabAssetType(model) == PrefabAssetType.NotAPrefab ||
            model.GetComponentInChildren<NPCBrainController>(true))
        {
            report = "Выберите FBX или префаб модели с валидным Humanoid Avatar без готового NPCBrainController.";
            return;
        }
        foreach (var other in Object.FindObjectsByType<NPCBrainController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (other.NPCId == npcId) { report = "Этот ID уже занят."; return; }
        if (dialogue && dialogue.lines.Length == 0) { report = "В выбранном диалоге нет реплик."; return; }
        var points = Object.FindObjectsByType<NPCActivityPoint>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var entry in schedule.Entries)
        {
            if (entry == null) continue;
            foreach (var id in new[] { entry.TargetPointId, entry.RainPointId })
                if (!string.IsNullOrWhiteSpace(id) && !System.Array.Exists(points, p => p.enabled && p.PointId == id))
                {
                    report = "В сцене нет активной точки " + id;
                    return;
                }
        }
        if (!NavMesh.SamplePosition(start.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            report = "В пределах трёх метров от места появления нет NavMesh.";
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        var root = new GameObject("NPC_" + npcId);
        if (root.scene != start.gameObject.scene)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, start.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(root, "Создать NPC");
        root.transform.SetPositionAndRotation(hit.position, Quaternion.Euler(0f, start.eulerAngles.y, 0f));
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        Undo.RegisterCreatedObjectUndo(instance, "Модель NPC");
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        var animator = instance.GetComponentInChildren<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        if (!animator.GetComponent<NPCHeadLookIK>()) Undo.AddComponent<NPCHeadLookIK>(animator.gameObject);

        var agent = Undo.AddComponent<NavMeshAgent>(root);
        agent.height = height;
        agent.radius = height * 0.12f;
        agent.speed = 1.5f;
        var capsule = Undo.AddComponent<CapsuleCollider>(root);
        capsule.height = height;
        capsule.radius = height * 0.105f;
        capsule.center = Vector3.up * (height * 0.5f);
        var brain = new SerializedObject(Undo.AddComponent<NPCBrainController>(root));
        brain.FindProperty("npcId").stringValue = npcId;
        brain.FindProperty("schedule").objectReferenceValue = schedule;
        brain.ApplyModifiedProperties();
        Undo.AddComponent<NPCAnimatorBridge>(root);
        Undo.AddComponent<NPCDoorInteractionController>(root);
        Undo.AddComponent<NPCWanderController>(root);
        var social = new SerializedObject(Undo.AddComponent<NPCReactionController>(root));
        social.FindProperty("dialogue").objectReferenceValue = dialogue;
        social.ApplyModifiedProperties();
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = root;
        report = "Создан " + root.name + ". Проверьте капсулу и сохраните сцену. Ctrl+Z отменяет создание.";
    }
}
#endif

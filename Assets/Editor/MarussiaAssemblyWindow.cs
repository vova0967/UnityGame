using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Item = MarussiaAssemblyBench.Item;

public sealed class MarussiaAssemblyWindow : EditorWindow
{
    private const string Title = "Assets/_Game/START GAME/title 3.unity";
    private const string Draft = "Assets/_Game/Marussia Workshop.unity";
    private const string Menu = "Tools/Garage Tales/Редактор сборки Marussia";
    private static readonly string[] ToolsMm = MarussiaAssemblyLayout.Sizes.Select(mm =>
        mm == 1 ? "Отвёртка" : mm + " мм").ToArray();

    [SerializeField] private MarussiaAssemblyBench bench;
    [SerializeField] private int current, bolt = -1;
    private Vector2 list, details;
    private string filter = "", dependency = "", notice;
    private bool error;

    [MenuItem(Menu)]
    private static void ShowWindow()
    {
        var window = GetWindow<MarussiaAssemblyWindow>("Сборка Marussia");
        window.minSize = new Vector2(390, 470);
        window.FindBench();
        window.Show();
    }

    private SceneView litView;

    private void OnInspectorUpdate()
    {
        if (Ready && !Application.isPlaying) Repaint();
    }

    private void OnEnable()
    {
        Undo.undoRedoPerformed += Repaint;
        EditorSceneManager.activeSceneChangedInEditMode += SceneChanged;
        SceneView.duringSceneGui += DrawMarker;
        FindBench();
    }

    private void OnDisable()
    {
        RestoreLighting();
        Undo.undoRedoPerformed -= Repaint;
        EditorSceneManager.activeSceneChangedInEditMode -= SceneChanged;
        SceneView.duringSceneGui -= DrawMarker;
    }

    private void SceneChanged(Scene from, Scene to) => FindBench();

    private void RestoreLighting()
    {
        if (litView != null) litView.sceneLighting = true;
        litView = null;
    }

    private void FindBench()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;
        bench = scene.GetRootGameObjects().Select(r => r.GetComponent<MarussiaAssemblyBench>()).FirstOrDefault(b => b);
        if (!bench) RestoreLighting();
        else if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.sceneLighting && litView == null)
        {
            litView = SceneView.lastActiveSceneView;
            litView.sceneLighting = false;
        }
        current = Mathf.Clamp(current, 0, Mathf.Max(0, (bench ? bench.items?.Length ?? 0 : 0) - 1));
        bolt = -1;
        Repaint();
    }

    private bool Ready => bench && bench.profile && bench.items != null && current >= 0 && current < bench.items.Length;

    private void OnSelectionChange()
    {
        if (!Ready || Selection.transforms.Length != 1) return;
        for (var t = Selection.activeTransform; t && t != bench.transform; t = t.parent)
        {
            for (int i = 0; i < bench.items.Length; i++)
            {
                var item = bench.items[i];
                int index = Array.IndexOf(item.heads, t);
                if (item.handle != t && index < 0) continue;
                if (current != i) details = Vector2.zero;
                current = i;
                bolt = index;
                if (Selection.activeTransform != t) Selection.activeTransform = t;
                Repaint();
                return;
            }
        }
    }

    private void DrawMarker(SceneView view)
    {
        if (!Ready || EditorApplication.isPlayingOrWillChangePlaymode || Event.current.type != EventType.Repaint) return;
        var item = bench.items[current];
        if (!item.handle || item.selfScrew) return;
        var color = Handles.color;
        for (int i = 0; i < item.heads.Length; i++)
        {
            var head = item.heads[i];
            if (!head) continue;
            Handles.color = i == bolt ? Color.yellow : Color.cyan;
            float diameter = item.data.bolts[i].mm == 1 ? 9f : item.data.bolts[i].mm;
            Handles.DrawWireDisc(head.position, head.up, diameter * .000625f);
            if (i == bolt)
            {
                Handles.DrawLine(head.position, head.position + head.up * Mathf.Max(.02f, item.data.bolts[i].travelMm * .001f));
                Handles.Label(head.position + head.up * .023f, "№ " + (i + 1));
            }
        }
        Handles.color = color;
    }

    private void OnGUI()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("Выйдите из Play Mode, чтобы редактировать машину.", MessageType.Info);
            return;
        }
        if (!Ready)
        {
            EditorGUILayout.HelpBox("Стенд использует копию CAR из title 3. Первый запуск сохранит отдельную сцену с собранной машиной.", MessageType.Info);
            if (GUILayout.Button(File.Exists(Draft) ? "Открыть стенд" : "Создать стенд из title 3", GUILayout.Height(32)))
                Run(() => Open(false));
            Status();
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Записать в игру", GUILayout.Height(27))) Run(Publish);
            if (GUILayout.Button("Проверить", GUILayout.Height(27))) Run(() =>
            {
                var checkedParts = bench.Capture();
                Message($"Проверено деталей {checkedParts.Length}, креплений {checkedParts.Sum(x => x.bolts.Length)}.");
            });
            if (GUILayout.Button("К title 3", GUILayout.Height(27))) Run(() =>
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Title);
            });
        }
        if (!Ready) return;
        Status();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Всё")) ShowModel(false, false);
            if (GUILayout.Button("Без кузова")) ShowModel(true, false);
            if (GUILayout.Button("Только узел")) ShowModel(true, true);
            if (GUILayout.Button("В кадр"))
            {
                Select(current, bolt);
                SceneView.lastActiveSceneView?.FrameSelected();
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Детали · " + bench.items.Length, GUILayout.Width(100));
            filter = EditorGUILayout.TextField(filter, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("×", GUILayout.Width(24))) filter = "";
        }

        list = EditorGUILayout.BeginScrollView(list, GUILayout.Height(Mathf.Clamp(position.height * .24f, 100, 230)));
        for (int i = 0; i < bench.items.Length; i++)
        {
            var entry = bench.items[i];
            if (!Match(entry, filter)) continue;
            if (GUILayout.Button(entry.label + "    ·    " + entry.data.bolts.Length + " крепл.",
                i == current ? EditorStyles.boldLabel : EditorStyles.label)) Select(i);
        }
        EditorGUILayout.EndScrollView();

        var item = bench.items[current];
        if (!item.handle) { EditorGUILayout.HelpBox("Удалена деталь. Отмените удаление через Ctrl+Z.", MessageType.Error); return; }
        details = EditorGUILayout.BeginScrollView(details);
        EditorGUILayout.LabelField(item.label, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Гнездо", item.data.socket);
        EditorGUILayout.LabelField("Основание", item.owner == bench.transform ? "Кузов" : item.owner ? item.owner.name : "Удалено");
        if (GUILayout.Button("Выбрать деталь · W / E")) Select(current);
        var data = item.data;
        DrawTransform(item.handle, item.origin, item.basis);
        float mass = EditorGUILayout.DelayedFloatField("Масса, кг", data.mass);
        if (mass != data.mass) Change(() => data.mass = mass);
        float low = EditorGUILayout.DelayedFloatField("Состояние от, %", data.minCondition * 100f);
        float high = EditorGUILayout.DelayedFloatField("До, %", data.maxCondition * 100f);
        if (low != data.minCondition * 100f || high != data.maxCondition * 100f)
            Change(() => { data.minCondition = low / 100f; data.maxCondition = high / 100f; });
        if (!string.IsNullOrEmpty(data.source))
        {
            var options = MarussiaAssemblyLayout.Sources;
            int source = EditorGUILayout.Popup("Место выдачи", Array.IndexOf(options, data.source), options);
            if (source >= 0 && options[source] != data.source) Change(() => data.source = options[source]);
            if (data.source == "Магазин")
            {
                int price = EditorGUILayout.DelayedIntField("Цена, руб.", data.price);
                if (price != data.price) Change(() => data.price = price);
            }
        }
        if (item.selfScrew)
        {
            float speed = EditorGUILayout.DelayedFloatField("Скорость резьбы", data.screwSpeed);
            float travel = EditorGUILayout.DelayedFloatField("Ход в локальных ед.", data.screwTravel);
            float degrees = EditorGUILayout.DelayedFloatField("Поворот, °", data.screwDegrees);
            if (speed != data.screwSpeed || travel != data.screwTravel || degrees != data.screwDegrees)
                Change(() => { data.screwSpeed = speed; data.screwTravel = travel; data.screwDegrees = degrees; });
        }
        Dependencies(item);
        Fasteners(item);
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Ctrl+S сохраняет черновик сцены. «Записать в игру» обновляет профиль Marussia. Порядок крепежа сохраняется для старых сохранений.", MessageType.Info);
        if (GUILayout.Button("Пересобрать из профиля с копией черновика…") &&
            EditorUtility.DisplayDialog("Пересобрать стенд?", "Текущий черновик сохранится отдельной копией. Новый стенд получит настройки из игрового профиля.", "Пересобрать", "Отмена"))
            Run(() => Open(true));
        EditorGUILayout.EndScrollView();
    }

    private static bool Match(Item item, string text) =>
        item.label.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ||
        item.data.id.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

    private void Dependencies(Item item)
    {
        var e = item.data;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Сначала установить", EditorStyles.boldLabel);
        bool tight = EditorGUILayout.ToggleLeft("Требовать затяжки этих деталей", e.tight);
        if (tight != e.tight) Change(() => e.tight = tight);
        foreach (string key in e.requires)
        {
            int i = Array.FindIndex(bench.items, x => x.data.id == key);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(i < 0 ? key : bench.items[i].label) && i >= 0) Select(i);
                if (GUILayout.Button("Убрать", GUILayout.Width(76)))
                    Change(() => e.requires = e.requires.Where(k => k != key).ToArray());
            }
        }
        dependency = EditorGUILayout.TextField("Поиск зависимости", dependency);
        if (dependency.Length == 0) return;
        foreach (var other in bench.items.Where(x => x != item && Match(x, dependency) &&
            !e.requires.Contains(x.data.id)).Take(6))
            if (GUILayout.Button("+ " + other.label))
            {
                Change(() => e.requires = e.requires.Concat(new[] { other.data.id }).ToArray());
                dependency = "";
                break;
            }
    }

    private void Fasteners(Item item)
    {
        if (item.heads.Length == 0) return;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(item.selfScrew ? "Инструмент" : "Крепёж · затянутое положение", EditorStyles.boldLabel);
        int pick = GUILayout.SelectionGrid(item.selfScrew ? 0 : bolt,
            Enumerable.Range(1, item.heads.Length).Select(x => x.ToString()).ToArray(), Mathf.Min(8, item.heads.Length));
        if (item.selfScrew) pick = 0;
        else if (pick != bolt && pick >= 0) Select(current, pick);
        if (pick < 0 || pick >= item.heads.Length) return;
        var b = item.data.bolts[pick];
        int mm = EditorGUILayout.IntPopup("Инструмент", b.mm, ToolsMm, MarussiaAssemblyLayout.Sizes);
        float step = EditorGUILayout.DelayedFloatField("Шаг затяжки, %", b.step);
        float travel = b.travelMm;
        if (!item.selfScrew && item.heads[pick])
        {
            travel = EditorGUILayout.DelayedFloatField("Ход наружу, мм", b.travelMm);
            DrawTransform(item.heads[pick], item.seats[pick], item.orientations[pick]);
        }
        if (mm != b.mm && !item.selfScrew && item.heads[pick])
        {
            var head = item.heads[pick];
            var mesh = head.GetComponentInChildren<MeshFilter>();
            var model = Resources.Load<GameObject>("Marussia81");
            var template = model ? model.transform.Find(mm == 1 ? "Cross" : "Hex") : null;
            if (mesh && template && template.TryGetComponent(out MeshFilter source))
            {
                Undo.RecordObject(mesh, "Головка крепежа");
                Undo.RecordObject(mesh.transform, "Размер крепежа");
                mesh.sharedMesh = source.sharedMesh;
                float ratio = (mm == 1 ? 13f : mm) / (b.mm == 1 ? 13f : b.mm);
                mesh.transform.localScale *= ratio;
            }
        }
        if (mm != b.mm || step != b.step || travel != b.travelMm)
            Change(() => { b.mm = mm; b.step = step; b.travelMm = travel; });
    }

    private static void DrawTransform(Transform t, Vector3 origin, Quaternion basis)
    {
        EditorGUI.BeginChangeCheck();
        var xyz = EditorGUILayout.Vector3Field("Положение относительно основания, мм", t.localPosition * 1000f);
        var angles = EditorGUILayout.Vector3Field("Поворот, °", t.localEulerAngles);
        bool changed = EditorGUI.EndChangeCheck();
        bool restore = GUILayout.Button("Вернуть заводское положение");
        if (!changed && !restore) return;
        Undo.RecordObject(t, "Положение в сборке");
        t.localPosition = restore ? origin : xyz * .001f;
        t.localRotation = restore ? basis : Quaternion.Euler(angles);
    }

    private void Change(Action action)
    {
        Undo.RecordObject(bench, "Настройки сборки");
        action();
        EditorUtility.SetDirty(bench);
        EditorSceneManager.MarkSceneDirty(bench.gameObject.scene);
        notice = null;
    }

    private void Select(int index, int fastener = -1)
    {
        if (current != index) { details = Vector2.zero; dependency = ""; }
        current = index;
        bolt = fastener;
        var item = bench.items[index];
        Selection.activeTransform = bolt < 0 ? item.handle : item.heads[bolt];
        SceneView.RepaintAll();
    }

    private void ShowModel(bool hideBody, bool isolate)
    {
        var visibility = SceneVisibilityManager.instance;
        visibility.Show(bench.gameObject, true);
        if (hideBody && bench.body) visibility.Hide(bench.body.gameObject, true);
        if (isolate)
        {
            var part = bench.items[current].handle;
            if (!part) return;
            var others = bench.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => !r.transform.IsChildOf(part)).Select(r => r.gameObject).ToArray();
            visibility.Hide(others, false);
        }
        SceneView.RepaintAll();
    }

    private void Publish()
    {
        var entries = bench.Capture();
        if (bench.revision != bench.ProfileRevision())
            throw new InvalidOperationException("Профиль изменился вне стенда. Пересоберите стенд из профиля или верните прежний профиль.");
        var scene = bench.gameObject.scene;
        if (!AssetDatabase.IsOpenForEdit(bench.profile)) throw new IOException("Профиль недоступен для записи.");
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Не удалось сохранить черновик.");
        Undo.RegisterCompleteObjectUndo(bench.profile, "Записать сборку Marussia");
        bench.profile.entries = entries;
        EditorUtility.SetDirty(bench.profile);
        AssetDatabase.SaveAssetIfDirty(bench.profile);
        Undo.RecordObject(bench, "Версия сборки");
        bench.revision = bench.ProfileRevision();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Профиль записан. Сохраните сцену повторно.");
        Message($"Профиль записан · {entries.Length} деталей. Изменения действуют со следующего запуска title 3.");
    }

    private void Open(bool rebuild)
    {
        if (rebuild)
        {
            var scene = bench.gameObject.scene;
            var backup = AssetDatabase.GenerateUniqueAssetPath("Assets/_Game/Marussia Workshop Backup.unity");
            if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new IOException("Копия не сохранена.");
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (rebuild || !File.Exists(Draft))
        {
            var source = EditorSceneManager.OpenScene(Title);
            var car = source.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MarussiaGarage>(true)).Single();
            var stage = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (!SceneManager.SetActiveScene(stage)) throw new InvalidOperationException("Стенд недоступен.");
                var scratch = Instantiate(car);
                try
                {
                    if (scratch.gameObject.scene != stage) SceneManager.MoveGameObjectToScene(scratch.gameObject, stage);
                    scratch.transform.position = Vector3.zero;
                    scratch.BuildEditorBench();
                }
                finally { DestroyImmediate(scratch.gameObject); }
                if (!EditorSceneManager.SaveScene(stage, Draft)) throw new IOException("Не удалось сохранить стенд.");
            }
            finally { EditorSceneManager.CloseScene(stage, true); }
        }
        EditorSceneManager.OpenScene(Draft);
        FindBench();
        if (!Ready) throw new InvalidOperationException("В сцене не найден стенд Marussia.");
        ShowModel(false, false);
        Select(0);
        SceneView.lastActiveSceneView?.LookAt(new Vector3(0, .2f, -2.5f), Quaternion.Euler(19, 145, 0), 3.3f);
        Message("Выберите деталь на машине или в списке. W — перемещение, E — поворот.");
    }

    private void Status()
    {
        if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, error ? MessageType.Error : MessageType.Info);
    }

    private void Message(string message) { notice = message; error = false; Repaint(); }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) { error = true; notice = ex.Message; Debug.LogException(ex); }
    }
}

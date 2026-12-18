#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Play Mode only. Sample specific points of the test week without fast-forwarding
// the world or modifying the shop's actual operating hours.
[DisallowMultipleComponent]
public sealed class NPCPetrovichTest : MonoBehaviour
{
    private const string Menu = "Tools/Garage Tales/NPC/Тест Петровича";
    private const string SchedulePath = "Assets/_Game/Data/NPC_Shelude/NPCSchedule_Petrovich_Test.asset";
    private const string DialoguePath = "Assets/_Game/Data/Dialogues/Dialogue_Petrovich_Test.asset";
    private const float Dwell = 15f;
    private static readonly (int day, int hour, bool rain)[] Stops =
    {
        (1, 8, false), (1, 12, false), (1, 18, false), (1, 18, true),
        (1, 23, false), (7, 8, false), (7, 10, false)
    };

    private NPCBrainController brain;
    private NPCReactionController actor;
    private NPCScheduleDefinition schedule;
    private NPCDialogueDefinition dialogue;
    private int index;
    private float remaining;
    private bool hold;
    private GUIStyle label;

    [MenuItem(Menu, true)]
    private static bool Available() => Application.isPlaying;

    [MenuItem(Menu)]
    private static void ToggleFromMenu()
    {
        foreach (var npc in Object.FindObjectsByType<NPCBrainController>(FindObjectsSortMode.None))
        {
            if (npc.NPCId != "shopkeeper_01" || !npc.TryGetComponent(out NPCReactionController social)) continue;
            Toggle(social);
            return;
        }
        Debug.LogWarning("Тест Петровича — откройте title 3 и проверьте NPC_Shopkeeper.");
    }

    internal static void Toggle(NPCReactionController social)
    {
        if (!Application.isPlaying) return;
        if (social.TryGetComponent(out NPCPetrovichTest active))
        {
            Destroy(active);
            return;
        }
        var routine = AssetDatabase.LoadAssetAtPath<NPCScheduleDefinition>(SchedulePath);
        var speech = AssetDatabase.LoadAssetAtPath<NPCDialogueDefinition>(DialoguePath);
        if (!routine || !speech || speech.lines.Length == 0 || speech.visits.Length == 0)
        {
            Debug.LogError("Не найдены тестовое расписание или реплики Петровича.", social);
            return;
        }
        foreach (var stop in Stops)
        {
            if (!routine.TryGetCurrentEntry(stop.day, stop.hour, 0, out var entry) ||
                !NPCActivityPoint.HasRegisteredPoint(stop.rain ? entry.RainPointId : entry.TargetPointId))
            {
                Debug.LogError($"Проверьте тестовую запись и точку для дня {stop.day}, {stop.hour:00}:00.", social);
                return;
            }
        }

        social.EndTalk();
        var test = social.gameObject.AddComponent<NPCPetrovichTest>();
        test.actor = social;
        test.brain = social.GetComponent<NPCBrainController>();
        test.schedule = routine;
        test.dialogue = speech;
        social.previewDialogue = speech;
        NPCQuestLog.Register(speech);
        test.ResetErrand();
        test.SelectStop(0);
    }

    private void ResetErrand()
    {
        foreach (var visit in dialogue.visits)
            NPCQuestLog.SetStage(visit.questId, 0);
    }

    private void OnDisable()
    {
        if (actor)
        {
            actor.previewDialogue = null;
            actor.EndTalk();
        }
        if (dialogue) ResetErrand();
        if (brain) brain.PreviewActivity(null, false);
    }

    private void SelectStop(int next)
    {
        index = next % Stops.Length;
        var stop = Stops[index];
        schedule.TryGetCurrentEntry(stop.day, stop.hour, 0, out var entry);
        remaining = Dwell;
        brain.PreviewActivity(entry, stop.rain);
    }

    private void Update()
    {
        if (!brain || !actor || !actor.isActiveAndEnabled || !dialogue || !schedule)
        {
            Destroy(this);
            return;
        }
        if (Time.deltaTime <= 0f) return;
        if (Input.GetKeyDown(KeyCode.F10)) hold = !hold;
        if (Input.GetKeyDown(KeyCode.F9))
        {
            SelectStop(index + 1);
            return;
        }
        if (hold || !brain.IsAtScheduledPoint || brain.CrossingDoor) return;
        remaining -= Time.deltaTime;
        if (remaining <= 0f) SelectStop(index + 1);
    }

    private string Bearing()
    {
        var view = Camera.main;
        if (!view) return "Петрович";
        Vector3 origin = view.transform.position;
        Vector3 goal = transform.position;
        string name = "Петрович";
        var errand = dialogue.visits[0];
        if (NPCQuestLog.Stage(errand.questId) == errand.stage &&
            NPCActivityPoint.TryFindClosest(errand.pointId, origin, out var square))
        {
            name = "Площадь";
            goal = square.Position;
        }
        Vector3 delta = Vector3.ProjectOnPlane(goal - origin, Vector3.up);
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
        float degrees = Vector3.SignedAngle(forward, delta, Vector3.up);
        string turn = Mathf.Abs(degrees) < 10f ? "впереди" :
            $"{(degrees < 0 ? "левее" : "правее")} на {Mathf.Abs(degrees):0}°";
        return $"{name} · {delta.magnitude:0} м · {turn}";
    }

    private void OnGUI()
    {
        if (!brain || !actor || !dialogue || Event.current.type != EventType.Repaint) return;
        if (label == null)
        {
            label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15 };
            label.normal.textColor = Color.white;
        }
        var stop = Stops[index];
        string status = brain.State == NPCBrainState.Reacting ? "реакция" :
            brain.State == NPCBrainState.WaitingForPoint ? "ожидает точку" :
            !brain.IsAtScheduledPoint ? "в пути" : hold ? "пауза" : $"{Mathf.CeilToInt(remaining)} с";
        string activity = stop.rain ? "Дождь · укрытие дома" : brain.CurrentScheduleEntryName;
        string text = $"Тест · {(stop.day == 1 ? "Пн" : "Вс")} {stop.hour:00}:00    {activity} · {status}\n" +
            Bearing() + "\nY  разговор     F9  дальше     F10  " + (hold ? "продолжить" : "пауза") + "     F7  выход";
        var rect = new Rect((Screen.width - 480f) * 0.5f, 12, 480f, 68f);
        Color old = GUI.color;
        GUI.color = new Color(0.035f, 0.045f, 0.06f, 0.88f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
        GUI.Label(rect, text, label);
    }
}
#endif

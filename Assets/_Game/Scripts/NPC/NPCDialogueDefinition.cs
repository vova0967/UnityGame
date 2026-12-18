using System;
using System.Collections.Generic;
using UnityEngine;

public enum NPCExpression { Neutral, Friendly, Sad, Surprised, Angry }

[CreateAssetMenu(menuName = "Game/NPC/Dialogue", fileName = "Dialogue_")]
public sealed class NPCDialogueDefinition : ScriptableObject
{
    [Serializable]
    public class Answer
    {
        public string text;
        [Tooltip("Пусто — завершить беседу.")]
        public string next;
        public string questId;
        [Tooltip("-1 — без условия. 0 — задание ещё не принято.")]
        public int requiredStage = -1;
        [Tooltip("-1 — оставить этап без изменений.")]
        public int setStage = -1;

        public bool Available => requiredStage < 0 || string.IsNullOrEmpty(questId) ||
            NPCQuestLog.Stage(questId) == requiredStage;
    }

    [Serializable]
    public class Line
    {
        public string id;
        [TextArea(2, 5)] public string text;
        public NPCExpression expression;
        public AudioClip voice;
        public Answer[] answers = Array.Empty<Answer>();
    }

    [Serializable]
    public class Visit
    {
        public string questId;
        public int stage = 1;
        public string pointId;
        [Min(0.5f)] public float radius = 4f;
        public int nextStage = 2;
        public string objective;
        public string returnObjective;
    }

    public string speaker;
    public Line[] lines = Array.Empty<Line>();
    public Visit[] visits = Array.Empty<Visit>();

    public Line Find(string id)
    {
        if (!string.IsNullOrEmpty(id))
            foreach (var line in lines)
                if (line != null && line.id == id) return line;
        return null;
    }
}

// Session state is shared by all speakers. Never store progress on the asset.
public static class NPCQuestLog
{
    static readonly Dictionary<string, int> stages = new Dictionary<string, int>();
    static readonly List<NPCDialogueDefinition.Visit> visits = new List<NPCDialogueDefinition.Visit>();
    public static event Action<string, int> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        stages.Clear();
        visits.Clear();
        Changed = null;
    }

    public static int Stage(string id) => !string.IsNullOrEmpty(id) && stages.TryGetValue(id, out int n) ? n : 0;

    public static void SetStage(string id, int stage)
    {
        if (string.IsNullOrWhiteSpace(id) || stage < 0 || Stage(id) == stage) return;
        stages[id] = stage;
        Changed?.Invoke(id, stage);
    }

    internal static void Register(NPCDialogueDefinition definition)
    {
        if (!definition) return;
        foreach (var visit in definition.visits)
            if (visit != null && !visits.Contains(visit)) visits.Add(visit);
    }

    internal static string CheckVisits(Vector3 player)
    {
        string hint = null;
        foreach (var v in visits)
        {
            int stage = Stage(v.questId);
            if (stage == v.stage && NPCActivityPoint.TryFindClosest(v.pointId, player, out var point) &&
                (point.Position - player).sqrMagnitude <= v.radius * v.radius)
            {
                SetStage(v.questId, v.nextStage);
                stage = Stage(v.questId);
            }
            if (stage == v.stage) hint = hint ?? v.objective;
            else if (stage == v.nextStage) hint = hint ?? v.returnObjective;
        }
        return hint;
    }
}

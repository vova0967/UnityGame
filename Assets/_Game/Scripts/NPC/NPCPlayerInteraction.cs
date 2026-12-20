using UnityEngine;

// Keyboard dialogue keeps mouse look, navigation and the checkout controls intact.
[DisallowMultipleComponent]
public sealed class NPCPlayerInteraction : MonoBehaviour
{
    public KeyCode talk = KeyCode.Y;
    public KeyCode insult = KeyCode.K;
    public KeyCode relieve = KeyCode.U;

    private CameraRayManager ray;
    private cameralLoock look;
    private TestCharecterController motor;
    private NPCReactionController focused, speaker;
    private NPCDialogueDefinition.Line line;
    private readonly NPCDialogueDefinition.Answer[] choices = new NPCDialogueDefinition.Answer[9];
    private int count, first;
    private float nextRelief, nextCheck, messageUntil;
    private string objective, message;
    private GUIStyle body, accent;
    private Transform reliefEffect;
    private string answersText, titleText;

    private void Awake()
    {
        ray = GetComponent<CameraRayManager>();
        look = GetComponent<cameralLoock>();
        motor = GetComponentInParent<TestCharecterController>();
        if (motor) reliefEffect = motor.transform.Find("PeeEffect");
    }

    internal bool Available => CanAct && !speaker;
    private bool CanAct => motor && motor.isActiveAndEnabled && ray && ray.isActiveAndEnabled &&
        !ray.HasBusyHands && !LetterPickup.CurrentReading && (!look || (!look.isLocked && !look.followHeadRotation)) &&
        (!PlayerNeedsSystem.Instance || !PlayerNeedsSystem.Instance.IsDead);

    private NPCReactionController Target(float range)
    {
        if (!Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return null;
        var target = hit.collider.GetComponentInParent<NPCReactionController>();
        return target && target.isActiveAndEnabled ? target : null;
    }

    public void Gesture()
    {
        if (CanAct) Provoke(Target(6f), NPCProvocation.Gesture);
    }

    private void Provoke(NPCReactionController target, NPCProvocation kind)
    {
        if (!target) return;
        Close();
        target.Provoke(transform, kind);
    }

    private void ReliefEffect(bool active)
    {
        if (reliefEffect && reliefEffect.gameObject.activeSelf != active)
            reliefEffect.gameObject.SetActive(active);
    }

    private void OnDisable()
    {
        ReliefEffect(false);
        Close();
    }

    private void Close()
    {
        if (speaker) speaker.EndTalk();
        speaker = null;
        line = null;
    }

    private void Show(NPCDialogueDefinition.Line next, int offset = 0)
    {
        if (next == null) { Close(); return; }
        if (next != line) speaker.Say(next);
        line = next;
        first = offset;
        count = 0;
        int available = 0;
        foreach (var answer in line.answers)
        {
            if (answer == null || !answer.Available || available++ < first) continue;
            if (count < choices.Length) choices[count] = answer;
            count++;
        }
        answersText = line.text + "\n";
        for (int i = 0; i < Mathf.Min(count, choices.Length); i++)
            answersText += "\n" + (i + 1) + "   " + choices[i].text;
        titleText = speaker.DisplayName + "      Y — закончить" +
            (first > 0 || count > choices.Length ? "      ← →  ответы" : "");
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) { ReliefEffect(false); return; }
        if (!CanAct) { focused = null; ReliefEffect(false); Close(); return; }
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.2f;
            objective = NPCQuestLog.CheckVisits(motor.transform.position);
        }
        focused = Target(3.6f);
        var needs = PlayerNeedsSystem.Instance;
        bool relieving = Input.GetKey(relieve) && needs && needs.NaturalNeed > 0f;
        ReliefEffect(relieving);
        if (Input.GetKeyDown(relieve) && needs && !relieving) Notify("Сейчас не хочется.");
        if (Input.GetKeyDown(insult))
        {
            Notify("Вы — Эй, дубина!");
            Provoke(Target(7f), NPCProvocation.Insult);
            return;
        }
        if (relieving)
        {
            needs.UseToilet(9f * Time.deltaTime);
            if (Time.time >= nextRelief)
            {
                nextRelief = Time.time + 1.2f;
                // The counter may shield an NPC even when their head is visible.
                var npc = Target(2.8f);
                if (npc && (!reliefEffect ||
                    (Physics.Raycast(motor.transform.position, motor.transform.forward, out var hit,
                        2.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                     hit.collider.GetComponentInParent<NPCReactionController>() == npc)))
                    Provoke(npc, NPCProvocation.Relief);
            }
        }
        if (line != null)
        {
            if (!speaker || !speaker.Talking ||
                Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(talk))
            {
                Close();
                return;
            }
            if (Input.GetKeyDown(KeyCode.RightArrow) && count > choices.Length)
                Show(line, first + choices.Length);
            if (Input.GetKeyDown(KeyCode.LeftArrow) && first > 0)
                Show(line, first - choices.Length);
            for (int i = 0; i < Mathf.Min(count, choices.Length); i++)
            {
                if (!Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) continue;
                var answer = choices[i];
                if (!answer.Available) { Show(line); return; }
                if (speaker.Boris && !speaker.Boris.Answer(answer)) { Close(); return; }
                NPCQuestLog.SetStage(answer.questId, answer.setStage);
                if (speaker && speaker.Talking) Show(speaker.Dialogue.Find(answer.next));
                return;
            }
            return;
        }
        if (focused && Input.GetKeyDown(talk) && focused.BeginTalk(transform))
        {
            speaker = focused;
            Show(speaker.Boris ? speaker.Boris.OpeningLine() : speaker.Dialogue.lines[0]);
        }
    }

    internal void Notify(string text)
    {
        message = text;
        messageUntil = Time.time + 2.5f;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Time.timeScale <= 0f || !CanAct) return;
        if (body == null)
        {
            body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, richText = false };
            body.normal.textColor = Color.white;
            accent = new GUIStyle(body) { fontStyle = FontStyle.Bold };
            accent.normal.textColor = new Color(1f, 0.81f, 0.46f);
        }
        if (!string.IsNullOrEmpty(objective))
            GUI.Label(new Rect(Screen.width - 370, 34, 350, 80), objective, accent);
        float width = Mathf.Min(740, Screen.width - 48);
        if (line != null && speaker && speaker.Talking)
        {
            Panel(titleText, answersText, width);
        }
        else if (Time.time < messageUntil) Panel(message, null, width);
        else if (focused && focused.CanTalk)
            Panel(focused.DisplayName + "     Y — поговорить     K — оскорбить", null, width);
    }

    private void Panel(string title, string text, float width)
    {
        float h = text == null ? 40 : 54 + body.CalcHeight(new GUIContent(text), width - 36);
        float x = (Screen.width - width) * 0.5f;
        float y = Screen.height - h - 55;
        Color saved = GUI.color;
        GUI.color = new Color(0.045f, 0.05f, 0.06f, 0.94f);
        GUI.DrawTexture(new Rect(x, y, width, h), Texture2D.whiteTexture);
        GUI.color = saved;
        GUI.Label(new Rect(x + 18, y + 7, width - 36, 28), title, accent);
        if (text != null) GUI.Label(new Rect(x + 18, y + 38, width - 36, h - 38), text, body);
    }
}

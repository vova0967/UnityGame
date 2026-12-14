#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ConsumableState))]
public sealed class ConsumableStateEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        ConsumableState state =
            (ConsumableState)target;

        PlayerNeedAction needAction =
            state.GetComponent<PlayerNeedAction>();

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField(
            "Проверка настройки",
            EditorStyles.boldLabel);

        if (needAction == null)
        {
            EditorGUILayout.HelpBox(
                "На объекте отсутствует PlayerNeedAction.",
                MessageType.Error);
        }
        else
        {
            SerializedObject needSerialized =
                new SerializedObject(needAction);

            SerializedProperty oneShot =
                needSerialized.FindProperty("oneShot");

            SerializedProperty destroyAfterUse =
                needSerialized.FindProperty(
                    "destroyObjectAfterUse");

            SerializedProperty disableAfterUse =
                needSerialized.FindProperty(
                    "disableObjectAfterUse");

            SerializedProperty cooldown =
                needSerialized.FindProperty(
                    "cooldownSeconds");

            if (oneShot != null &&
                oneShot.boolValue)
            {
                EditorGUILayout.HelpBox(
                    "PlayerNeedAction -> One Shot включён. " +
                    "Для многопорционного предмета его нужно выключить.",
                    MessageType.Warning);
            }

            if (destroyAfterUse != null &&
                destroyAfterUse.boolValue)
            {
                EditorGUILayout.HelpBox(
                    "PlayerNeedAction -> Destroy Object After Use включён. " +
                    "Для порционного предмета выключите его, иначе предмет исчезнет после первой порции.",
                    MessageType.Warning);
            }

            if (disableAfterUse != null &&
                disableAfterUse.boolValue)
            {
                EditorGUILayout.HelpBox(
                    "PlayerNeedAction -> Disable Object After Use включён. " +
                    "Для порционного предмета выключите его.",
                    MessageType.Warning);
            }

            if (cooldown != null)
            {
                EditorGUILayout.HelpBox(
                    "Интервал между укусами/глотками задаётся существующим " +
                    "PlayerNeedAction -> Cooldown Seconds. Сейчас: " +
                    cooldown.floatValue.ToString("0.##") +
                    " сек.",
                    MessageType.Info);
            }
        }

        EditorGUILayout.Space(8f);

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.IntField(
                "Current Portions",
                state.CurrentPortions);

            EditorGUILayout.IntField(
                "Max Portions Runtime",
                state.MaxPortions);

            EditorGUILayout.Slider(
                "Fill",
                state.Fill01,
                0f,
                1f);

            EditorGUILayout.Toggle(
                "Empty",
                state.IsEmpty);
        }

        if (!Application.isPlaying)
            return;

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField(
            "Runtime Test",
            EditorStyles.boldLabel);

        if (GUILayout.Button(
            "Consume One Portion"))
        {
            state.TryConsume();
        }

        if (GUILayout.Button("Refill"))
        {
            state.Refill();
        }
    }
}
#endif

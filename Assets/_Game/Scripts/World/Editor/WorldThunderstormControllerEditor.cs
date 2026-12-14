#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WorldThunderstormController))]
public sealed class WorldThunderstormControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        WorldThunderstormController thunder =
            (WorldThunderstormController)target;

        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField(
            "Runtime Thunderstorm",
            EditorStyles.boldLabel
        );

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "Enter Play Mode to use the lightning test buttons.",
                MessageType.Info
            );
            return;
        }

        EditorGUILayout.LabelField(
            "Storm Activity",
            thunder.StormActivity01.ToString("0.00")
        );

        EditorGUILayout.LabelField(
            "Active",
            thunder.IsStormActive ? "YES" : "NO"
        );

        EditorGUILayout.LabelField(
            "Next Strike",
            thunder.SecondsUntilNextStrike >= 0f
                ? thunder.SecondsUntilNextStrike.ToString("0.0") + " s"
                : "not scheduled"
        );

        EditorGUILayout.LabelField(
            "Last Strike",
            thunder.LastStrikeKind.ToString()
        );

        EditorGUILayout.LabelField(
            "Last Distance",
            thunder.LastStrikeDistance.ToString("0") + " m"
        );

        EditorGUILayout.Space(6f);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Test Cloud Flash"))
            thunder.TriggerCloudFlash();

        if (GUILayout.Button("Test Distant Bolt"))
            thunder.TriggerDistantBolt();

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Test Close Strike"))
            thunder.TriggerCloseStrike();

        if (GUILayout.Button("Random Strike"))
            thunder.TriggerRandomStrike();

        EditorGUILayout.EndHorizontal();
    }
}
#endif

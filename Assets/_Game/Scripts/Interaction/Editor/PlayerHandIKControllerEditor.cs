#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerHandIKController))]
public sealed class PlayerHandIKControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        PlayerHandIKController controller =
            (PlayerHandIKController)target;

        EditorGUILayout.Space(8f);

        if (!controller.IsConfigured)
        {
            EditorGUILayout.HelpBox(
                "IK настроен не полностью. Запустите:\n" +
                "Tools → Project → Player → Setup Right Hand IK For Current Scene",
                MessageType.Error);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "IK настроен. RightHandInteractionRig должен быть последним Rig Layer " +
                "после существующего spineMove rig.",
                MessageType.Info);
        }

        EditorGUILayout.Space(4f);

        if (GUILayout.Button(
            "Select Hand Hold Target"))
        {
            Select(
                controller.HandHoldTarget);
        }

        if (GUILayout.Button(
            "Select Hand Transfer Point"))
        {
            Select(
                controller.HandTransferPoint);
        }

        if (GUILayout.Button(
            "Select IK Target"))
        {
            Select(
                controller.RightHandIKTarget);
        }

        if (GUILayout.Button(
            "Select Elbow Hint"))
        {
            Select(
                controller.RightElbowHint);
        }

        PlayerHandItemUseIKController useController =
            controller.GetComponent<
                PlayerHandItemUseIKController>();

        if (useController != null)
        {
            if (GUILayout.Button(
                "Select Drink Use Target"))
            {
                Select(
                    useController.DrinkUseTarget);
            }

            if (GUILayout.Button(
                "Select Food Use Target"))
            {
                Select(
                    useController.FoodUseTarget);
            }
        }

        EditorGUILayout.Space(4f);

        if (Application.isPlaying)
        {
            if (GUILayout.Button(
                "Debug: Snap IK To Transfer"))
            {
                controller.DebugSnapToTransfer();
            }

            if (GUILayout.Button(
                "Debug: Snap IK To Hold"))
            {
                controller.DebugSnapToHold();
            }

            if (GUILayout.Button(
                "Debug: Reset IK"))
            {
                controller.ResetIKImmediate();
            }
        }
    }

    private static void Select(
        Object obj)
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
}
#endif

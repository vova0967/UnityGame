#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FirstPersonHandController))]
public sealed class FirstPersonHandControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        FirstPersonHandController controller =
            (FirstPersonHandController)target;

        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField(
            "Single Character Avatar Check",
            EditorStyles.boldLabel);

        if (controller.CharacterAnimator == null)
        {
            EditorGUILayout.HelpBox(
                "Animator полной модели персонажа не назначен. " +
                "Запустите Migrate Hand System To Single Character Avatar.",
                MessageType.Error);
        }

        if (controller.RightHandBone == null)
        {
            EditorGUILayout.HelpBox(
                "RightHandBone не назначен. Для Humanoid определяется автоматически. " +
                "Для Generic назначьте настоящую кость кисти вручную.",
                MessageType.Warning);
        }

        if (controller.HandItemSocket == null)
        {
            EditorGUILayout.HelpBox(
                "HandItemSocket отсутствует.",
                MessageType.Error);
        }
        else if (controller.RightHandBone != null &&
                 controller.HandItemSocket.parent !=
                    controller.RightHandBone)
        {
            EditorGUILayout.HelpBox(
                "HandItemSocket не является дочерним настоящей RightHand.",
                MessageType.Warning);
        }

        if (controller.HandTransferPoint == null)
        {
            EditorGUILayout.HelpBox(
                "HandTransferPoint отсутствует.",
                MessageType.Error);
        }

        if (controller.CharacterAnimator != null)
        {
            int layerIndex =
                controller.InteractionLayerIndex;

            if (layerIndex < 0)
            {
                EditorGUILayout.HelpBox(
                    "В Animator нет слоя Hand Interaction.",
                    MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "Hand Interaction Layer найден.",
                    MessageType.Info);
            }
        }

        if (controller.UseFallbackAnimationEvents)
        {
            EditorGUILayout.HelpBox(
                "Fallback Animation Events включён. Для финальных Reach/Release clips " +
                "рекомендуется использовать реальные Animation Events и выключить fallback.",
                MessageType.Warning);
        }

        EditorGUILayout.Space(6f);

        if (GUILayout.Button(
            "Open Hand Interaction Setup & Debug"))
        {
            HandInteractionSetupWindow.Open();
        }

        if (GUILayout.Button(
            "Auto Resolve Character Animator / Right Hand"))
        {
            Undo.RecordObject(
                controller,
                "Resolve Character Hand Rig");

            controller.TryAutoResolveCharacterRig();

            EditorUtility.SetDirty(
                controller);
        }

        if (GUILayout.Button(
            "Bind Socket To Character Right Hand"))
        {
            Undo.RecordObject(
                controller,
                "Bind Hand Socket");

            controller.BindSocketToRightHand();

            EditorUtility.SetDirty(
                controller);
        }

        if (Application.isPlaying)
        {
            EditorGUILayout.Space(8f);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.EnumPopup(
                    "Runtime State",
                    controller.State);
            }
        }
    }
}
#endif

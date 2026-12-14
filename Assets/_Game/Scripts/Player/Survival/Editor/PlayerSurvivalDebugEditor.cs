#if UNITY_EDITOR
using Game.Player.Survival;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerAlcoholSystem))]
public sealed class PlayerSurvivalDebugEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        PlayerAlcoholSystem alcohol =
            (PlayerAlcoholSystem)target;

        GameObject owner =
            alcohol.gameObject;

        PlayerAddictionSystem addiction =
            owner.GetComponent<PlayerAddictionSystem>();

        PlayerHangoverSystem hangover =
            owner.GetComponent<PlayerHangoverSystem>();

        PlayerAlcoholCameraEffect cameraEffect =
            owner.GetComponent<PlayerAlcoholCameraEffect>();

        PlayerAlcoholMovementEffect movementEffect =
            owner.GetComponent<PlayerAlcoholMovementEffect>();

        PlayerNeedsSystem needs =
            PlayerNeedsSystem.Instance;

        if (needs == null)
        {
            needs =
                Object.FindAnyObjectByType<PlayerNeedsSystem>();
        }

        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField(
            "Player Survival Runtime",
            EditorStyles.boldLabel);

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "Тестовые кнопки доступны в Play Mode.",
                MessageType.Info);
            return;
        }

        if (GUILayout.Button("Drink Alcohol +15"))
            alcohol.Drink(15f);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Level 15"))
            alcohol.SetAlcoholLevel(15f);

        if (GUILayout.Button("Level 40"))
            alcohol.SetAlcoholLevel(40f);

        if (GUILayout.Button("Level 70"))
            alcohol.SetAlcoholLevel(70f);

        if (GUILayout.Button("Level 95"))
            alcohol.SetAlcoholLevel(95f);

        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Clear Alcohol Level"))
            alcohol.SetAlcoholLevel(0f);

        if (addiction != null)
        {
            EditorGUILayout.Space(6f);

            if (GUILayout.Button("Smoke 1 Cigarette"))
                addiction.RegisterNicotineUse(1f);
        }

        if (hangover != null)
        {
            EditorGUILayout.Space(6f);

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Start Hangover 60"))
                hangover.Begin(60f);

            if (GUILayout.Button("Clear Hangover"))
                hangover.RelieveWithAlcohol();

            EditorGUILayout.EndHorizontal();
        }

        if (movementEffect != null)
        {
            EditorGUILayout.Space(6f);

            if (GUILayout.Button("Force Movement Stagger"))
                movementEffect.ForceStagger(1f);
        }

        EditorGUILayout.Space(10f);

        using (new EditorGUI.DisabledScope(true))
        {
            if (needs != null)
            {
                EditorGUILayout.FloatField(
                    "Needs / Stress",
                    needs.Stress);

                EditorGUILayout.FloatField(
                    "Needs / Thirst",
                    needs.Thirst);

                EditorGUILayout.FloatField(
                    "Needs / Fatigue",
                    needs.Fatigue);
            }

            EditorGUILayout.FloatField(
                "Alcohol Level",
                alcohol.AlcoholLevel);

            EditorGUILayout.FloatField(
                "Hangover Potential",
                alcohol.HangoverPotential);

            if (addiction != null)
            {
                EditorGUILayout.FloatField(
                    "Nicotine Dependence",
                    addiction.NicotineDependence);

                EditorGUILayout.FloatField(
                    "Smoking Frequency",
                    addiction.SmokingFrequency);

                EditorGUILayout.FloatField(
                    "Alcohol Dependence",
                    addiction.AlcoholDependence);

                EditorGUILayout.FloatField(
                    "Alcohol Frequency",
                    addiction.AlcoholFrequency);

                EditorGUILayout.FloatField(
                    "Nicotine Withdrawal",
                    addiction.NicotineWithdrawal);

                EditorGUILayout.FloatField(
                    "Alcohol Withdrawal",
                    addiction.AlcoholWithdrawal);
            }

            if (hangover != null)
            {
                EditorGUILayout.FloatField(
                    "Hangover Severity",
                    hangover.Severity);
            }

            if (cameraEffect != null)
            {
                EditorGUILayout.FloatField(
                    "Alcohol Visual Strength",
                    cameraEffect.CurrentStrength);
            }

            if (movementEffect != null)
            {
                EditorGUILayout.Toggle(
                    "Movement Staggering",
                    movementEffect.IsStaggering);

                EditorGUILayout.FloatField(
                    "Movement Alcohol Strength",
                    movementEffect.CurrentAlcoholStrength);

                EditorGUILayout.FloatField(
                    "Movement Side",
                    movementEffect.CurrentSide);
            }
        }
    }
}
#endif

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WeatherAudioController))]
public sealed class WeatherAudioControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        WeatherAudioController controller =
            (WeatherAudioController)target;

        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField(
            "Runtime",
            EditorStyles.boldLabel
        );

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.EnumPopup(
                "Applied Weather",
                controller.AppliedWeather
            );

            EditorGUILayout.Toggle(
                "Preview Mode",
                controller.PreviewMode
            );

            EditorGUILayout.Slider(
                "Nature Volume",
                controller.NatureVolume,
                0f,
                1f
            );

            EditorGUILayout.Slider(
                "Wind Volume",
                controller.WindVolume,
                0f,
                1f
            );

            EditorGUILayout.Slider(
                "Rain Volume",
                controller.RainVolume,
                0f,
                1f
            );
        }

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField(
            "Play Mode Preview",
            EditorStyles.boldLabel
        );

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            DrawWeatherButtons(
                controller
            );

            EditorGUILayout.Space(4f);

            if (GUILayout.Button(
                "Return To Live Weather"
            ))
            {
                controller.ReturnToLiveWeather();
            }

            if (GUILayout.Button(
                "Reselect Clips For Current Weather"
            ))
            {
                controller.RefreshCurrentWeather();
            }
        }

        EditorGUILayout.Space(8f);

        EditorGUILayout.HelpBox(
            "Nature, Wind and Rain are three independent looping layers. " +
            "Thunder remains controlled by WorldThunderstormController. " +
            "Each layer crossfades between two internal AudioSources, so changing weather does not hard-cut the previous loop.",
            MessageType.Info
        );
    }

    private static void DrawWeatherButtons(
        WeatherAudioController controller)
    {
        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Clear"))
            controller.Preview(WeatherType.Clear);

        if (GUILayout.Button("Cloudy"))
            controller.Preview(WeatherType.Cloudy);

        if (GUILayout.Button("Rain"))
            controller.Preview(WeatherType.Rain);

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Heavy Rain"))
            controller.Preview(WeatherType.HeavyRain);

        if (GUILayout.Button("Storm"))
            controller.Preview(WeatherType.Storm);

        if (GUILayout.Button("Fog"))
            controller.Preview(WeatherType.Fog);

        EditorGUILayout.EndHorizontal();
    }
}
#endif

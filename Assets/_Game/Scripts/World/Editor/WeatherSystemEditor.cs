#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WeatherSystem))]
public sealed class WeatherSystemEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField(
            "Weather Test",
            EditorStyles.boldLabel
        );

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox(
                "Enter Play Mode to test weather transitions.",
                MessageType.Info
            );
            return;
        }

        WeatherSystem weather =
            (WeatherSystem)target;

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Clear"))
            weather.SetWeather(WeatherType.Clear);

        if (GUILayout.Button("Cloudy"))
            weather.SetWeather(WeatherType.Cloudy);

        if (GUILayout.Button("Rain"))
            weather.SetWeather(WeatherType.Rain);

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Heavy Rain"))
            weather.SetWeather(WeatherType.HeavyRain);

        if (GUILayout.Button("Storm"))
            weather.SetWeather(WeatherType.Storm);

        if (GUILayout.Button("Fog"))
            weather.SetWeather(WeatherType.Fog);

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);

        EditorGUILayout.LabelField(
            "Current",
            weather.CurrentWeather.ToString()
        );

        EditorGUILayout.LabelField(
            "Target",
            weather.TargetWeather.ToString()
        );

        EditorGUILayout.LabelField(
            "Transition",
            weather.Transition01.ToString("0.00")
        );
    }
}
#endif

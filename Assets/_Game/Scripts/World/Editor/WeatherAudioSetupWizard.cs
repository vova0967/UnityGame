#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class WeatherAudioSetupWizard
{
    [MenuItem("Tools/Project/World/Setup Weather Audio")]
    public static void SetupWeatherAudio()
    {
        WeatherSystem weatherSystem =
            Object.FindFirstObjectByType<WeatherSystem>(
                FindObjectsInactive.Include
            );

        GameObject host =
            FindWorldSimulation();

        if (host == null &&
            weatherSystem != null)
        {
            host = weatherSystem.gameObject;
        }

        if (host == null)
        {
            host =
                new GameObject(
                    "WorldSimulation"
                );

            Undo.RegisterCreatedObjectUndo(
                host,
                "Create WorldSimulation"
            );
        }

        WeatherAudioController controller =
            host.GetComponent<WeatherAudioController>();

        if (controller == null)
        {
            controller =
                Undo.AddComponent<WeatherAudioController>(
                    host
                );
        }

        controller.Configure(
            weatherSystem
        );

        EditorUtility.SetDirty(
            controller
        );

        Selection.activeGameObject =
            host;

        Debug.Log(
            "[Weather Audio] Setup complete. " +
            "Assign Nature / Wind / Rain clips in WorldSimulation -> WeatherAudioController."
        );
    }

    private static GameObject FindWorldSimulation()
    {
        GameObject direct =
            GameObject.Find(
                "WorldSimulation"
            );

        if (direct != null)
            return direct;

        WeatherAudioController existing =
            Object.FindFirstObjectByType<WeatherAudioController>(
                FindObjectsInactive.Include
            );

        return existing != null
            ? existing.gameObject
            : null;
    }
}
#endif

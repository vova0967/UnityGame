#if UNITY_EDITOR
using System.Collections.Generic;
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

        Undo.RecordObject(controller, "Bind weather loops");
        int layerIndex = 0;
        foreach (var layer in controller.Layers)
        {
            string name = new[] { "Nature", "Wind", "Rain" }[layerIndex++];
            var clips = layer.UniqueClips();
            var sources = new List<AudioSource>(layer.loopSources ?? System.Array.Empty<AudioSource>());
            for (int i = 0; i < clips.Count; i++)
            {
                if (i >= sources.Count) sources.Add(null);
                if (sources[i] == null)
                {
                    var child = new GameObject($"Weather_{name}_{i + 1}");
                    Undo.RegisterCreatedObjectUndo(child, "Add weather loop");
                    Undo.SetTransformParent(child.transform, host.transform, "Parent weather loop");
                    child.transform.localPosition = Vector3.zero;
                    sources[i] = Undo.AddComponent<AudioSource>(child);
                }
                var source = sources[i];
                Undo.RecordObject(source, "Configure weather loop");
                source.playOnAwake = false;
                source.loop = true;
                source.volume = 0f;
                source.spatialBlend = 0f;
                source.outputAudioMixerGroup = layer.output;
                source.clip = clips[i];
            }
            layer.loopSources = sources.ToArray();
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
            "After adding clips in WorldSimulation -> WeatherAudioController, run Setup Weather Audio again."
        );
    }

    private const string PrepareMenu = "Tools/Garage Tales/Prepare weather audio";

    [MenuItem(PrepareMenu, true)]
    private static bool CanPrepare() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(PrepareMenu)]
    private static void PrepareWeatherAudio()
    {
        // Audio and its importer metadata are local to the artist's checkout.
        // Collect paths before reimport, as the imported clip objects may change.
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var paths = new HashSet<string>();
        int missing = 0;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var controller in root.GetComponentsInChildren<WeatherAudioController>(true))
        foreach (var layer in controller.Layers)
        {
            if (layer?.states == null) continue;
            foreach (var state in layer.states)
            {
                if (state?.clips == null) continue;
                foreach (var clip in state.clips)
                {
                    string path = clip != null ? AssetDatabase.GetAssetPath(clip) : null;
                    if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/")) missing++;
                    else paths.Add(path);
                }
            }
        }
        if (paths.Count == 0)
        {
            Debug.LogWarning("Garage Tales — откройте title 3 и проверьте ссылки на звуки в WorldSimulation.");
            return;
        }

        int changed = 0, ready = 0;
        foreach (string path in paths)
        {
            if (!(AssetImporter.GetAtPath(path) is AudioImporter importer)) continue;
            var defaults = importer.defaultSampleSettings;
            bool dirty = !importer.loadInBackground;
            if (PrepareSettings(ref defaults))
            {
                importer.defaultSampleSettings = defaults;
                dirty = true;
            }
            const string desktop = "Standalone";
            if (importer.ContainsSampleSettingsOverride(desktop))
            {
                var settings = importer.GetOverrideSampleSettings(desktop);
                if (PrepareSettings(ref settings))
                {
                    if (!importer.SetOverrideSampleSettings(desktop, settings))
                    {
                        Debug.LogWarning("Garage Tales — не удалось настроить Standalone для " + path);
                        continue;
                    }
                    dirty = true;
                }
            }
            if (dirty)
            {
                importer.loadInBackground = true;
                importer.SaveAndReimport();
                changed++;
            }
            ready++;
        }
        Debug.Log($"Garage Tales — подготовлено записей погоды {ready}/{paths.Count}, " +
                  $"переимпортировано {changed}, отсутствующих ссылок {missing}.");
    }

    private static bool PrepareSettings(ref AudioImporterSampleSettings settings)
    {
        // Keep the artist's codec, sample rate and quality. Preload compressed
        // data once instead of decoding entire long loops on the main thread.
        if (settings.loadType == AudioClipLoadType.CompressedInMemory && settings.preloadAudioData)
            return false;
        settings.loadType = AudioClipLoadType.CompressedInMemory;
        settings.preloadAudioData = true;
        return true;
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

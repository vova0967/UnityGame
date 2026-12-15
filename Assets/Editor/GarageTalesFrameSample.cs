#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

// Editor-only. Measure consecutive Game camera frames, including editor overhead.
internal static class GarageTalesFrameSample
{
    private const string Menu = "Tools/Garage Tales/Measure FPS (15 s)";
    private static readonly List<double> Frames = new List<double>(4096);
    private static int lastFrame;
    private static Scene sampledScene;
    private static double warmupEnd;
    private static double previous;
    private static double elapsed;
    private static bool running;
    private static readonly List<(string name, ProfilerRecorder recorder)> Counters =
        new List<(string, ProfilerRecorder)>();
    private static readonly HashSet<string> Markers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "RenderShadowMaps", "ProcessShadows", "ScreenSpaceShadows",
        "SsrTracing", "SsrReprojection", "SsrAccumulate", "UpdateReflectionProbeAtlas",
        "VolumeVoxelization", "VolumetricLighting", "VolumetricLightingFiltering",
        "VolumetricClouds", "VolumetricCloudsTrace", "OpaqueAtmosphericScattering",
        "GarageTales.Precipitation", "GarageTales.WetnessMaterials",
        "VFX.Update", "VFX.ProcessCamera", "VFXManager.Update", "VFXManager.ProcessCamera"
    };

    [MenuItem(Menu, true)]
    private static bool Available() => EditorApplication.isPlaying && !EditorApplication.isPaused && !running;

    [MenuItem(Menu)]
    private static void Start()
    {
        if (!Available()) return;
        running = true;
        lastFrame = -1;
        sampledScene = SceneManager.GetActiveScene();
        PrepareCounters();
        warmupEnd = Time.realtimeSinceStartupAsDouble + 2.0;
        previous = elapsed = 0.0;
        Frames.Clear();
        RenderPipelineManager.endCameraRendering += Sample;
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.pauseStateChanged += OnPause;
        SceneManager.activeSceneChanged += OnSceneChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        Debug.Log("Garage Tales — оставьте окно Game открытым. Прогрев 2 с, затем замер 15 с.");
    }

    private static void Sample(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game || lastFrame == Time.frameCount)
            return;
        lastFrame = Time.frameCount;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < warmupEnd) return;
        if (previous == 0.0)
        {
            foreach (var counter in Counters) counter.recorder.Start();
        }
        else if (now > previous)
        {
            double seconds = now - previous;
            elapsed += seconds;
            Frames.Add(seconds * 1000.0);
        }
        previous = now;
        if (elapsed < 15.0) return;

        string report;
        try { report = ReadCounters(); }
        finally { Stop(); }
        Frames.Sort();
        double p95 = Frames[(int)Math.Ceiling(Frames.Count * 0.95) - 1];
        Debug.Log($"Garage Tales — {SceneManager.GetActiveScene().name} | {Frames.Count} кадров " +
                  $"за {elapsed:F2} с | {Frames.Count / elapsed:F1} FPS | " +
                  $"средний кадр {elapsed * 1000.0 / Frames.Count:F2} мс | P95 {p95:F2} мс\n" +
                  $"{camera.pixelWidth}×{camera.pixelHeight} | {QualitySettings.names[QualitySettings.GetQualityLevel()]} | " +
                  $"погода в конце замера {WeatherSystem.Instance?.TargetWeather}\n" +
                  $"{DescribeEnvironment()}\n{report}");
    }

    private static string DescribeEnvironment()
    {
        var result = new StringBuilder($"Игровое время {GameTimeSystem.Instance?.GetFormattedTime()}");
        var profile = WorldEnvironmentController.Instance?.RuntimeProfile;
        if (profile != null)
        {
            if (profile.TryGet(out HDShadowSettings shadows) && shadows.active)
                result.Append($" | тени в профиле {shadows.cascadeShadowSplitCount.value} каск., {shadows.maxShadowDistance.value:F0} м");
            if (profile.TryGet(out VolumetricClouds clouds) && clouds.active && clouds.enable.value)
                result.Append($" | шаги облаков {clouds.numPrimarySteps.value}/{clouds.numLightSteps.value}");
        }

        if (!LocalizationSettings.HasSettings)
            return result.Append(" | нет настроек локализации").ToString();

        var locale = LocalizationSettings.SelectedLocaleAsync;
        if (!locale.IsValid() || !locale.IsDone)
            return result.Append(" | язык ещё не загружен").ToString();
        return result.Append(" | язык ").Append(locale.Result != null ? locale.Result.Identifier.Code : "не выбран").ToString();
    }

    private static void PrepareCounters()
    {
        // Discover the markers once, outside the sampling window. HDRP and the
        // graphics backend determine which CPU and GPU timings are available.
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        foreach (var handle in handles)
        {
            if (!handle.Valid) continue;
            var description = ProfilerRecorderHandle.GetDescription(handle);
            if (description.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
            string name = description.Name;
            if (!Markers.Contains(name)) continue;
            AddCounter(handle, "CPU " + name, ProfilerRecorderOptions.Default);
            if ((description.Flags & MarkerFlags.SampleGPU) != 0)
                AddCounter(handle, "GPU " + name, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.GpuRecorder);
        }
    }

    private static void AddCounter(ProfilerRecorderHandle handle, string name, ProfilerRecorderOptions options)
    {
        var recorder = new ProfilerRecorder(handle, 4096, options);
        if (recorder.Valid) Counters.Add((name, recorder));
    }

    private static string ReadCounters()
    {
        var report = new StringBuilder("Profiler — среднее по кадрам с данными, все камеры. Вложенные маркеры не складывать.");
        bool gpu = false;
        foreach (var counter in Counters)
        {
            counter.recorder.Stop();
            if (counter.recorder.Count == 0) continue;
            double totalNs = 0;
            int samples = 0;
            foreach (var sample in counter.recorder.ToArray())
            {
                if (sample.Value <= 0) continue;
                totalNs += sample.Value;
                samples++;
            }
            if (samples == 0) continue;
            gpu |= counter.name.StartsWith("GPU ", StringComparison.Ordinal);
            report.AppendLine().Append($"{counter.name}  {totalNs / samples / 1e6:F3} мс  ({samples} кадр.)");
        }
        if (!gpu) report.AppendLine().Append("Нет замеров GPU. Проверьте поддержку GPU Usage в Unity Profiler.");
        return report.ToString();
    }

    private static void OnPlayMode(PlayModeStateChange mode)
    {
        if (mode == PlayModeStateChange.ExitingPlayMode) Cancel();
    }

    private static void OnPause(PauseState state)
    {
        if (state == PauseState.Paused) Cancel();
    }

    private static void OnSceneChanged(Scene before, Scene after)
    {
        if (after != sampledScene) Cancel();
    }

    private static void Cancel()
    {
        Stop();
        Debug.Log("Garage Tales — замер прерван из-за паузы, смены сцены или выхода из Play Mode.");
    }

    private static void Stop()
    {
        RenderPipelineManager.endCameraRendering -= Sample;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.pauseStateChanged -= OnPause;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
        foreach (var counter in Counters) counter.recorder.Dispose();
        Counters.Clear();
        running = false;
    }
}
#endif

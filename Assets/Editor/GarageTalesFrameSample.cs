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
    private static readonly ViewStats Steady = new ViewStats();
    private static readonly ViewStats Turning = new ViewStats();
    private static Camera sampledCamera;
    private static Vector3 previousForward;
    private static int lastFrame;
    private static int cameraStartFrame;
    private static double cameraStart;
    private static float cameraLodBias;
    private static int previousCollections;
    private static int slowFrames, slowWithGc, timedSlowFrames;
    private static double slowBeforeCamera, slowInCamera;
    private static Scene sampledScene;
    private static double warmupEnd;
    private static double previous;
    private static double elapsed;
    private static bool running;
    private static readonly List<(string name, ProfilerRecorder recorder, bool spikesOnly)> Counters =
        new List<(string, ProfilerRecorder, bool)>();
    private static readonly HashSet<string> Markers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CullResultsCull", "GBuffer", "ForwardOpaque", "ForwardTransparent", "DeferredDepthPrepass",
        "RenderSkyToCubemap", "UpdateSkyEnvironmentConvolution", "TemporalAntialiasing",
        "Gfx.WaitForPresentOnGfxThread", "WaitForTargetFPS", "GC.Collect", "Shader.CreateGPUProgram",
        "BehaviourUpdate", "CameraRayManager.Update()", "PlayerLoop", "EditorLoop",
        "Gfx.WaitForGfxCommandsFromMainThread", "Gfx.PresentFrame", "GC.CollectIncremental",
        "RenderShadowMaps", "ProcessShadows", "ScreenSpaceShadows",
        "SsrTracing", "SsrReprojection", "SsrAccumulate", "UpdateReflectionProbeAtlas",
        "VolumeVoxelization", "VolumetricLighting", "VolumetricLightingFiltering",
        "VolumetricClouds", "VolumetricCloudsTrace", "OpaqueAtmosphericScattering",
        "GarageTales.Precipitation", "GarageTales.WetnessMaterials",
        "VFX.Update", "VFX.ProcessCamera", "VFXManager.Update", "VFXManager.ProcessCamera"
    };
    // Include extra CPU stages only when they account for a noticeable delay.
    private static readonly HashSet<string> SpikeMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "TimeUpdate", "WaitForLastPresentationAndUpdateTime", "EarlyUpdate", "FixedUpdate",
        "PreUpdate", "Update", "PreLateUpdate", "PostLateUpdate", "Physics.Simulate",
        "Shader.Parse", "Loading.ReadObject", "Application.Integrate Assets in Background"
    };

    // UnityStats describes the editor's last render. GPU markers may arrive several
    // frames later, so report those separately rather than matching by array index.
    private sealed class ViewStats
    {
        private readonly List<double> times = new List<double>(4096);
        private double totalMs;
        private long draws, triangles, casters;
        private int slow;

        public void Clear()
        {
            times.Clear();
            totalMs = 0;
            slow = 0;
            draws = triangles = casters = 0;
        }

        public void Add(double milliseconds)
        {
            times.Add(milliseconds);
            totalMs += milliseconds;
            if (milliseconds >= 50) slow++;
            draws += UnityStats.drawCalls;
            triangles += UnityStats.triangles;
            casters += UnityStats.shadowCasters;
        }

        public string Describe(string label)
        {
            int n = times.Count;
            if (n < 30) return $"{label} — мало данных ({n} кадров)";
            times.Sort();
            return $"{label} — {n} кадров | {1000 * n / totalMs:F1} FPS | P95 {Percentile(times, 0.95):F2} мс" +
                   $" | от 50 мс {slow} | вызовов отрисовки {draws / n} | треугольников {triangles / n} | объектов с тенями {casters / n}";
        }
    }

    private static double Percentile(List<double> sorted, double fraction) =>
        sorted[(int)Math.Ceiling(sorted.Count * fraction) - 1];

    [MenuItem(Menu, true)]
    private static bool Available() => EditorApplication.isPlaying && !EditorApplication.isPaused && !running;

    [MenuItem(Menu)]
    private static void Start()
    {
        if (!Available()) return;
        running = true;
        lastFrame = -1;
        cameraStartFrame = -1;
        cameraLodBias = 0;
        slowFrames = slowWithGc = timedSlowFrames = 0;
        slowBeforeCamera = slowInCamera = 0;
        sampledScene = SceneManager.GetActiveScene();
        sampledCamera = Camera.main;
        PrepareCounters();
        warmupEnd = Time.realtimeSinceStartupAsDouble + 2.0;
        previous = elapsed = 0.0;
        Frames.Clear();
        Steady.Clear();
        Turning.Clear();
        RenderPipelineManager.beginCameraRendering += BeginCamera;
        RenderPipelineManager.endCameraRendering += Sample;
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.pauseStateChanged += OnPause;
        SceneManager.activeSceneChanged += OnSceneChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        Debug.Log("Garage Tales — прогрев 2 с. В окне Game стойте на месте, 5 с смотрите прямо, " +
                  "5 с поворачивайте камеру влево и вправо, затем 5 с снова смотрите прямо.");
    }

    private static void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game || lastFrame == Time.frameCount)
            return;
        if (sampledCamera == null || !sampledCamera.isActiveAndEnabled)
        {
            sampledCamera = camera;
            previous = 0.0;
        }
        if (camera != sampledCamera) return;
        cameraStart = Time.realtimeSinceStartupAsDouble;
        cameraStartFrame = Time.frameCount;
        // HDRP temporarily applies the camera's LOD bias before invoking this callback.
        cameraLodBias = QualitySettings.lodBias;
    }

    private static void Sample(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera != sampledCamera || lastFrame == Time.frameCount)
            return;
        lastFrame = Time.frameCount;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < warmupEnd) return;
        int collections = GC.CollectionCount(0);
        if (GC.MaxGeneration > 0) collections += GC.CollectionCount(GC.MaxGeneration);
        Vector3 forward = camera.transform.forward;
        if (previous == 0.0)
        {
            if (Frames.Count == 0)
                foreach (var counter in Counters) counter.recorder.Start();
        }
        else if (now > previous)
        {
            double seconds = now - previous;
            elapsed += seconds;
            Frames.Add(seconds * 1000.0);
            if (seconds >= 0.05)
            {
                slowFrames++;
                if (collections != previousCollections) slowWithGc++;
                if (cameraStartFrame == lastFrame && cameraStart >= previous && cameraStart <= now)
                {
                    timedSlowFrames++;
                    slowBeforeCamera += cameraStart - previous;
                    slowInCamera += now - cameraStart;
                }
            }
            // Exclude slow drift from both groups, but keep it in the overall FPS.
            double degreesPerSecond = Vector3.Angle(previousForward, forward) / seconds;
            if (degreesPerSecond >= 10.0) Turning.Add(seconds * 1000.0);
            else if (degreesPerSecond <= 2.0) Steady.Add(seconds * 1000.0);
        }
        previousForward = forward;
        previousCollections = collections;
        previous = now;
        if (elapsed < 15.0) return;

        string report;
        try { report = ReadCounters(); }
        finally { Stop(); }
        Frames.Sort();
        Debug.Log($"Garage Tales — {SceneManager.GetActiveScene().name} | {Frames.Count} кадров " +
                  $"за {elapsed:F2} с | {Frames.Count / elapsed:F1} FPS | " +
                  $"средний кадр {elapsed * 1000.0 / Frames.Count:F2} мс | P95 {Percentile(Frames, 0.95):F2} мс " +
                  $"| P99 {Percentile(Frames, 0.99):F2} мс\n" +
                  $"{Steady.Describe("Без поворота")}\n{Turning.Describe("Поворот")}\n" +
                  $"{DescribeSlowFrames()}\n" +
                  $"{SystemInfo.graphicsDeviceName} | {SystemInfo.graphicsDeviceType} | видеопамять {SystemInfo.graphicsMemorySize} МБ " +
                  $"| память текстур Unity {Texture.currentTextureMemory / (1024 * 1024)} МиБ | LOD Bias {cameraLodBias:F2}\n" +
                  $"{camera.pixelWidth}×{camera.pixelHeight} | {QualitySettings.names[QualitySettings.GetQualityLevel()]} | " +
                  $"погода в конце замера {WeatherSystem.Instance?.TargetWeather}\n" +
                  $"{DescribeEnvironment()}\n{report}");
    }

    private static string DescribeSlowFrames()
    {
        string line = $"От 50 мс — {slowFrames} кадров, из них с GC {slowWithGc}";
        if (timedSlowFrames == 0) return line;
        // Wall-clock intervals, including stalls. These are not GPU timestamps.
        return line + $" | среднее по {timedSlowFrames} кадр. с учётом ожидания" +
               $" — до начала отрисовки камеры {slowBeforeCamera * 1000 / timedSlowFrames:F2} мс" +
               $", внутри отрисовки {slowInCamera * 1000 / timedSlowFrames:F2} мс";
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
            if (profile.TryGet(out PhysicallyBasedSky sky) && sky.active)
                result.Append($" | освещение неба {sky.updateMode.value} ({sky.updatePeriod.value:F2} с)");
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
            if (SpikeMarkers.Contains(name))
            {
                AddCounter(handle, "CPU " + name, ProfilerRecorderOptions.Default, spikesOnly: true);
                continue;
            }
            if (!Markers.Contains(name)) continue;
            AddCounter(handle, "CPU " + name, ProfilerRecorderOptions.Default);
            if ((description.Flags & MarkerFlags.SampleGPU) != 0)
                AddCounter(handle, "GPU " + name, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.GpuRecorder);
        }
    }

    private static void AddCounter(ProfilerRecorderHandle handle, string name, ProfilerRecorderOptions options,
        bool spikesOnly = false)
    {
        var recorder = new ProfilerRecorder(handle, 4096, options);
        if (recorder.Valid) Counters.Add((name, recorder, spikesOnly));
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
            long peakNs = 0;
            int samples = 0, overBudget = 0;
            foreach (var sample in counter.recorder.ToArray())
            {
                if (sample.Value <= 0) continue;
                totalNs += sample.Value;
                peakNs = Math.Max(peakNs, sample.Value);
                if (sample.Value > 1000000000L / 60) overBudget++;
                samples++;
            }
            if (samples == 0) continue;
            if (counter.spikesOnly && peakNs < 5000000) continue;
            gpu |= counter.name.StartsWith("GPU ", StringComparison.Ordinal);
            report.AppendLine().Append($"{counter.name}  {totalNs / samples / 1e6:F3} мс  ({samples} кадр.)");
            if (peakNs >= 1000000) report.Append($"  макс. {peakNs / 1e6:F2} мс");
            if (overBudget > 0) report.Append($"  свыше 1/60 с — {overBudget} кадр.");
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
        RenderPipelineManager.beginCameraRendering -= BeginCamera;
        RenderPipelineManager.endCameraRendering -= Sample;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.pauseStateChanged -= OnPause;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
        foreach (var counter in Counters) counter.recorder.Dispose();
        Counters.Clear();
        sampledCamera = null;
        running = false;
    }
}
#endif

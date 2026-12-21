#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif
using UnityEngine.Localization.Settings;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

// Editor-only. Measure consecutive Game camera frames, including editor overhead.
internal static class GarageTalesFrameSample
{
    private const string Menu = "Tools/Garage Tales/Measure FPS (15 s)";
    private const string RainMenu = "Tools/Garage Tales/Start rain and measure FPS (15 s)";
    private static bool measuringRain;
    private static double rainStart, peakBeforeRain, rainPeak, rainPeakAt, wetnessAtPeak;
    private static int rainStalls;
    private const string CompareMenu = "Tools/Garage Tales/Sharp turns - compare texture quality";
    private const string ToggleMenu = "Tools/Garage Tales/Toggle texture quality (title 3)";
    private static readonly List<double> Frames = new List<double>(4096);
    private static readonly ViewStats Steady = new ViewStats();
    private static readonly ViewStats Turning = new ViewStats();
    private static readonly ViewStats Sharp = new ViewStats();
    private const string SharpLabel = "От 180°/с и следующий кадр";
    private static bool previousSharp;
    private static bool comparing, windowDone, reducedTextures, restoreAutoLimit;
    private static string baseline;
    private static double lastSampleTime, totalAngle;
    private static double inputEnd, contextStart, untilInputEnd, inputToContext, contextToCamera;
    private static int inputFrame, contextFrame, splitCount;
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
        "GarageTales.WetnessTerrain", "GarageTales.WetnessSlots", "GarageTales.WeatherAudio",
        "GarageTales.RainStart", "GarageTales.SplashStart",
        "VFX.Update", "VFX.ProcessCamera", "VFXManager.Update", "VFXManager.ProcessCamera"
    };
    // Include extra CPU stages only when they account for a noticeable delay.
    private static readonly HashSet<string> SpikeMarkers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "TimeUpdate", "WaitForLastPresentationAndUpdateTime", "EarlyUpdate", "FixedUpdate",
        "PreUpdate", "Update", "PreLateUpdate", "PostLateUpdate", "Physics.Simulate",
        "Terrain.Update", "Terrain.Render", "Terrain.UpdateBasemap", "AudioSource.Play",
        "AudioClip.LoadAudioData", "Gfx.WaitForRenderThread", "Gfx.WaitForPresent",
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
            if (n < 30) return $"{label} — мало данных ({n} кадров), от 50 мс {slow}";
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
    private static void Start() => StartSample(false);

    [MenuItem(RainMenu, true)]
    private static bool CanMeasureRain() => Available() && WeatherSystem.Instance != null;

    [MenuItem(RainMenu)]
    private static void StartRainSample()
    {
        if (!CanMeasureRain()) return;
        if (!DryWeather())
        {
            Debug.Log("Garage Tales — дождитесь ясной или облачной погоды без перехода.");
            return;
        }
        measuringRain = true;
        rainStart = -1;
        peakBeforeRain = rainPeak = rainPeakAt = wetnessAtPeak = 0;
        rainStalls = 0;
        StartSample(false);
        EditorApplication.update += TriggerRain;
    }

    private static bool DryWeather()
    {
        var weather = WeatherSystem.Instance;
        return weather != null && !weather.IsTransitioning &&
            (weather.TargetWeather == WeatherType.Clear || weather.TargetWeather == WeatherType.Cloudy);
    }

    // Keep the weather change outside render callbacks and inside the recording.
    private static void TriggerRain()
    {
        if (elapsed < 1.0) return;
        EditorApplication.update -= TriggerRain;
        if (!DryWeather()) { Cancel(); return; }
        rainStart = elapsed;
        WeatherSystem.Instance.SetWeather(WeatherType.Rain);
        if (WeatherSystem.Instance.TargetWeather != WeatherType.Rain) Cancel();
    }

    private static void RecordRainFrame(double ms)
    {
        if (rainStart < 0)
        {
            peakBeforeRain = Math.Max(peakBeforeRain, ms);
            return;
        }
        if (ms >= 50) rainStalls++;
        if (ms <= rainPeak) return;
        rainPeak = ms;
        rainPeakAt = elapsed - rainStart;
        wetnessAtPeak = WorldWetnessController.Instance?.CurrentWetness ?? 0f;
    }

    private static string DescribeRain()
    {
        if (!measuringRain) return "";
        if (rainStart < 0 || rainPeak == 0) return "Переход к дождю не попал в замер.\n";
        return $"Дождь — до включения макс. {peakBeforeRain:F2} мс, после {rainPeak:F2} мс " +
            $"(конец кадра через {rainPeakAt:F2} с, намокание {wetnessAtPeak:P0}), кадров от 50 мс {rainStalls}\n";
    }

    [MenuItem(ToggleMenu, true)]
    private static bool CanToggle() => Available() && Title3TextureQuality.IsActive &&
                                      QualitySettings.globalTextureMipmapLimit <= 1;

    [MenuItem(ToggleMenu)]
    private static void ToggleTextures()
    {
        if (!CanToggle()) return;
        bool full = QualitySettings.globalTextureMipmapLimit == 1;
        QualitySettings.globalTextureMipmapLimit = full ? 0 : 1;
        Debug.Log(full ? "Garage Tales — полное разрешение текстур (mip 0)." :
                         "Garage Tales — половинное разрешение текстур (mip 1).");
    }

    [MenuItem(CompareMenu, true)]
    private static bool CanCompare() => Available() && (QualitySettings.globalTextureMipmapLimit == 0 || CanToggle());

    [MenuItem(CompareMenu)]
    private static void CompareTurns()
    {
        if (CanCompare()) StartSample(true);
    }

    private static void StartSample(bool compare)
    {
        if (!Available()) return;
        // The comparison always starts at full resolution, even on a 4 GB GPU.
        restoreAutoLimit = compare && Title3TextureQuality.IsActive && QualitySettings.globalTextureMipmapLimit == 1;
        if (restoreAutoLimit) QualitySettings.globalTextureMipmapLimit = 0;
        running = true;
        comparing = compare;
        sampledScene = SceneManager.GetActiveScene();
        sampledCamera = Camera.main;
        if (!comparing) PrepareCounters();
        ResetWindow();
#if ENABLE_INPUT_SYSTEM
        InputSystem.onAfterUpdate += AfterInput;
#endif
        RenderPipelineManager.beginContextRendering += BeginContext;
        RenderPipelineManager.beginCameraRendering += BeginCamera;
        RenderPipelineManager.endCameraRendering += Sample;
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.pauseStateChanged += OnPause;
        SceneManager.activeSceneChanged += OnSceneChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        if (comparing)
        {
            EditorApplication.update += AdvanceComparison;
            Debug.Log("Garage Tales — два замера по 10 с с прогревом. Стойте на месте и повторяйте одинаковые " +
                      "резкие повороты до конца сравнения. Между замерами возможна пауза при смене качества текстур.");
        }
        else if (measuringRain)
            Debug.Log("Garage Tales — стойте под открытым небом. После прогрева и 1 с замера включится дождь.");
        else
            Debug.Log("Garage Tales — прогрев 2 с. В окне Game стойте на месте, 5 с смотрите прямо, " +
                      "5 с поворачивайте камеру влево и вправо, затем 5 с снова смотрите прямо.");
    }

    private static void ResetWindow()
    {
        windowDone = false;
        previousSharp = false;
        totalAngle = untilInputEnd = inputToContext = contextToCamera = 0;
        inputFrame = contextFrame = -1;
        inputEnd = 0;
        splitCount = 0;
        lastFrame = -1;
        cameraStartFrame = -1;
        cameraLodBias = 0;
        slowFrames = slowWithGc = timedSlowFrames = 0;
        slowBeforeCamera = slowInCamera = 0;
        lastSampleTime = Time.realtimeSinceStartupAsDouble;
        warmupEnd = lastSampleTime + (comparing ? 3.0 : 2.0);
        previous = elapsed = 0.0;
        Frames.Clear();
        Steady.Clear();
        Turning.Clear();
        Sharp.Clear();
    }

#if ENABLE_INPUT_SYSTEM
    // Filter out editor, fixed-step and before-render input updates.
    private static void AfterInput()
    {
        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        inputFrame = Time.frameCount;
        inputEnd = Time.realtimeSinceStartupAsDouble;
    }
#endif

    private static void BeginContext(ScriptableRenderContext context, List<Camera> cameras)
    {
        if (sampledCamera == null || !cameras.Contains(sampledCamera)) return;
        contextFrame = Time.frameCount;
        contextStart = Time.realtimeSinceStartupAsDouble;
    }

    private static void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game || lastFrame == Time.frameCount)
            return;
        if (sampledCamera == null || !sampledCamera.isActiveAndEnabled)
        {
            sampledCamera = camera;
            previous = 0.0;
            previousSharp = false;
        }
        if (camera != sampledCamera) return;
        cameraStart = Time.realtimeSinceStartupAsDouble;
        cameraStartFrame = Time.frameCount;
        // HDRP temporarily applies the camera's LOD bias before invoking this callback.
        cameraLodBias = QualitySettings.lodBias;
    }

    private static void Sample(ScriptableRenderContext context, Camera camera)
    {
        if (windowDone || camera == null || camera != sampledCamera || lastFrame == Time.frameCount)
            return;
        lastFrame = Time.frameCount;
        double now = Time.realtimeSinceStartupAsDouble;
        lastSampleTime = now;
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
            if (measuringRain) RecordRainFrame(seconds * 1000.0);
            if (seconds >= 0.05)
            {
                slowFrames++;
                if (collections != previousCollections) slowWithGc++;
                if (cameraStartFrame == lastFrame && cameraStart >= previous && cameraStart <= now)
                {
                    timedSlowFrames++;
                    slowBeforeCamera += cameraStart - previous;
                    slowInCamera += now - cameraStart;
                    if (inputFrame == lastFrame && contextFrame == lastFrame &&
                        previous <= inputEnd && inputEnd <= contextStart && contextStart <= cameraStart)
                    {
                        splitCount++;
                        untilInputEnd += inputEnd - previous;
                        inputToContext += contextStart - inputEnd;
                        contextToCamera += cameraStart - contextStart;
                    }
                }
            }
            // Exclude slow drift from both groups, but keep it in the overall FPS.
            double angle = Vector3.Angle(previousForward, forward);
            totalAngle += angle;
            double degreesPerSecond = angle / seconds;
            // A stall lengthens the denominator and can mask the turn that preceded it.
            bool sharp = degreesPerSecond >= 180.0;
            if (sharp || previousSharp) Sharp.Add(seconds * 1000.0);
            previousSharp = sharp;
            if (degreesPerSecond >= 10.0) Turning.Add(seconds * 1000.0);
            else if (degreesPerSecond <= 2.0) Steady.Add(seconds * 1000.0);
        }
        previousForward = forward;
        previousCollections = collections;
        previous = now;
        if (comparing)
        {
            windowDone = elapsed >= 10.0;
            return;
        }
        if (elapsed < 15.0) return;

        string report;
        try { report = DescribeRain() + ReadCounters(); }
        finally { Stop(); }
        Frames.Sort();
        Debug.Log($"Garage Tales — {SceneManager.GetActiveScene().name} | {Frames.Count} кадров " +
                  $"за {elapsed:F2} с | {Frames.Count / elapsed:F1} FPS | " +
                  $"средний кадр {elapsed * 1000.0 / Frames.Count:F2} мс | P95 {Percentile(Frames, 0.95):F2} мс " +
                  $"| P99 {Percentile(Frames, 0.99):F2} мс\n" +
                  $"{Steady.Describe("Без поворота")}\n{Turning.Describe("Поворот")}\n" +
                  $"{Sharp.Describe(SharpLabel)}\n{DescribeSlowFrames()}\n" +
                  $"{SystemInfo.graphicsDeviceName} | {SystemInfo.graphicsDeviceType} | видеопамять {SystemInfo.graphicsMemorySize} МБ " +
                  $"| память текстур Unity {Texture.currentTextureMemory / (1024 * 1024)} МиБ " +
                  $"| mip {QualitySettings.globalTextureMipmapLimit} | LOD Bias {cameraLodBias:F2}\n" +
                  $"{camera.pixelWidth}×{camera.pixelHeight} | {QualitySettings.names[QualitySettings.GetQualityLevel()]} | " +
                  $"погода в конце замера {WeatherSystem.Instance?.TargetWeather}\n" +
                  $"{DescribeEnvironment()}\n{report}");
    }

    private static string DescribeSlowFrames()
    {
        string line = $"От 50 мс — {slowFrames} кадров, из них с GC {slowWithGc}";
        if (timedSlowFrames == 0) return line;
        // Wall-clock intervals, including stalls. These are not GPU timestamps.
        line += $" | среднее по {timedSlowFrames} кадр. с учётом ожидания" +
               $" — до начала отрисовки камеры {slowBeforeCamera * 1000 / timedSlowFrames:F2} мс" +
               $", внутри отрисовки {slowInCamera * 1000 / timedSlowFrames:F2} мс";
        if (splitCount == 0) return line;
        return line + $"\nДо отрисовки ({splitCount} кадр.) — до конца обработки ввода {untilInputEnd * 1000 / splitCount:F2} мс" +
               $", от ввода до HDRP {inputToContext * 1000 / splitCount:F2} мс" +
               $", от входа в HDRP до камеры {contextToCamera * 1000 / splitCount:F2} мс";
    }

    // Changing the mip limit can synchronously re-upload textures. Keep it outside
    // rendering callbacks and exclude both the change and warm-up from the report.
    private static void AdvanceComparison()
    {
        if (Time.realtimeSinceStartupAsDouble - lastSampleTime > 5.0 ||
            QualitySettings.globalTextureMipmapLimit != (reducedTextures ? 1 : 0))
        {
            Cancel();
            return;
        }
        if (!windowDone) return;

        try
        {
            Frames.Sort();
            string result = $"{(reducedTextures ? "B — половина разрешения" : "A — исходное качество")} | " +
                            $"{Texture.currentTextureMemory / (1024 * 1024)} МиБ текстур | поворот суммарно {totalAngle:F0}° | " +
                            $"{Frames.Count / elapsed:F1} FPS | P99 {Percentile(Frames, 0.99):F2} мс\n" +
                            $"{Turning.Describe("Поворот")}\n{Sharp.Describe(SharpLabel)}\n{DescribeSlowFrames()}";
            if (!reducedTextures)
            {
                baseline = result;
                reducedTextures = true;
                QualitySettings.globalTextureMipmapLimit = 1;
                ResetWindow();
                return;
            }
            string report = $"Garage Tales — {sampledScene.name} | резкие повороты\n{baseline}\n{result}";
            Stop();
            Debug.Log(report);
        }
        catch
        {
            Stop();
            throw;
        }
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
        Debug.Log("Garage Tales — замер прерван. Проверьте Game View, Play Mode и качество текстур.");
    }

    private static void Stop()
    {
        EditorApplication.update -= TriggerRain;
        measuringRain = false;
        EditorApplication.update -= AdvanceComparison;
#if ENABLE_INPUT_SYSTEM
        InputSystem.onAfterUpdate -= AfterInput;
#endif
        RenderPipelineManager.beginContextRendering -= BeginContext;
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
        baseline = null;
        comparing = false;
        // Scene exit or script reload may already have released the automatic limit.
        if (restoreAutoLimit && Title3TextureQuality.IsActive && QualitySettings.globalTextureMipmapLimit == 0)
            QualitySettings.globalTextureMipmapLimit = 1;
        else if (!restoreAutoLimit && reducedTextures && QualitySettings.globalTextureMipmapLimit == 1)
            QualitySettings.globalTextureMipmapLimit = 0;
        restoreAutoLimit = reducedTextures = false;
    }
}
#endif

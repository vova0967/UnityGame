#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Editor-only. Measure consecutive Game camera frames, including editor overhead.
internal static class GarageTalesFrameSample
{
    private const string Menu = "Tools/Garage Tales/Measure FPS (15 s)";
    private static readonly List<double> Frames = new List<double>(4096);
    private static int lastFrame;
    private static int sceneHandle;
    private static double warmupEnd;
    private static double previous;
    private static double elapsed;
    private static bool running;

    [MenuItem(Menu, true)]
    private static bool Available() => EditorApplication.isPlaying && !EditorApplication.isPaused && !running;

    [MenuItem(Menu)]
    private static void Start()
    {
        if (!Available()) return;
        running = true;
        lastFrame = -1;
        sceneHandle = SceneManager.GetActiveScene().handle;
        warmupEnd = Time.realtimeSinceStartupAsDouble + 2.0;
        previous = elapsed = 0.0;
        Frames.Clear();
        RenderPipelineManager.endCameraRendering += Sample;
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.pauseStateChanged += OnPause;
        SceneManager.activeSceneChanged += OnSceneChanged;
        Debug.Log("Garage Tales — оставьте окно Game открытым. Прогрев 2 с, затем замер 15 с.");
    }

    private static void Sample(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.Game || lastFrame == Time.frameCount)
            return;
        lastFrame = Time.frameCount;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < warmupEnd) return;
        if (previous > 0.0 && now > previous)
        {
            double seconds = now - previous;
            elapsed += seconds;
            Frames.Add(seconds * 1000.0);
        }
        previous = now;
        if (elapsed < 15.0) return;

        Stop();
        Frames.Sort();
        double p95 = Frames[(int)Math.Ceiling(Frames.Count * 0.95) - 1];
        Debug.Log($"Garage Tales — {SceneManager.GetActiveScene().name} | {Frames.Count} кадров " +
                  $"за {elapsed:F2} с | {Frames.Count / elapsed:F1} FPS | " +
                  $"средний кадр {elapsed * 1000.0 / Frames.Count:F2} мс | P95 {p95:F2} мс");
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
        if (after.handle != sceneHandle) Cancel();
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
        running = false;
    }
}
#endif

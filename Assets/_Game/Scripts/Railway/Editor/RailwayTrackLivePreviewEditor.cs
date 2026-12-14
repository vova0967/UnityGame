#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Rebuilds changed rail meshes after inspector edits or moving child control points.
/// Polling is deliberately throttled and runs only in edit mode, not Play Mode.
/// </summary>
[InitializeOnLoad]
internal static class RailwayTrackLivePreviewEditor
{
    private sealed class TrackState
    {
        public bool Initialized;
        public int Signature;
        public double LastBuild;
        public bool WasDisabled;
    }

    private static readonly Dictionary<RailwayTrackGenerator, TrackState> tracked =
        new Dictionary<RailwayTrackGenerator, TrackState>();
    private static readonly List<RailwayTrackGenerator> stale = new List<RailwayTrackGenerator>();

    private const double ScanInterval = 1.5;
    private const double PollInterval = 0.14;
    private const double MinBuildInterval = 0.25;
    private static double nextPoll;
    private static double nextScan;
    private static bool scanRequired = true;

    static RailwayTrackLivePreviewEditor()
    {
        EditorApplication.update += Update;
        EditorApplication.hierarchyChanged += InvalidateScan;
        EditorSceneManager.sceneOpened += (_, __) => InvalidateScan();
        Undo.undoRedoPerformed += InvalidateScan;
    }

    private static void InvalidateScan()
    {
        scanRequired = true;
        nextPoll = 0.0;
    }

    private static void Refresh()
    {
        scanRequired = false;
        nextScan = EditorApplication.timeSinceStartup + ScanInterval;
        stale.Clear();
        foreach (KeyValuePair<RailwayTrackGenerator, TrackState> pair in tracked)
            stale.Add(pair.Key);

        // Includes inactive scene objects while excluding prefab assets and unloaded scenes.
        RailwayTrackGenerator[] all = Resources.FindObjectsOfTypeAll<RailwayTrackGenerator>();
        foreach (RailwayTrackGenerator generator in all)
        {
            if (generator == null || EditorUtility.IsPersistent(generator) ||
                !generator.gameObject.scene.IsValid() || !generator.gameObject.scene.isLoaded)
                continue;

            if (!tracked.ContainsKey(generator))
                tracked.Add(generator, new TrackState());
            stale.Remove(generator);
        }
        foreach (RailwayTrackGenerator old in stale)
            tracked.Remove(old);
        stale.Clear();
    }

    private static void Update()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;

        double now = EditorApplication.timeSinceStartup;
        if (now < nextPoll)
            return;
        nextPoll = now + PollInterval;

        if (scanRequired || now >= nextScan)
            Refresh();

        foreach (KeyValuePair<RailwayTrackGenerator, TrackState> item in tracked)
        {
            RailwayTrackGenerator generator = item.Key;
            TrackState state = item.Value;
            if (generator == null || !generator.isActiveAndEnabled ||
                !generator.gameObject.scene.IsValid() || !generator.gameObject.scene.isLoaded)
                continue;

            if (!generator.AutoRebuildInEditor)
            {
                state.WasDisabled = true;
                continue;
            }

            RailwaySpline spline = generator.Spline;
            if (spline == null)
                continue;

            int signature = generator.EditorBuildSignature;
            bool missingMesh = !generator.HasGeneratedTrack && spline.TotalLength > 0.1f;
            // Turning auto preview back on must apply all edits made in manual mode.
            bool forcedRebuild = state.WasDisabled && spline.TotalLength > 0.1f;
            state.WasDisabled = false;
            if (!state.Initialized)
            {
                state.Initialized = true;
                state.Signature = signature;
                if (!missingMesh && !forcedRebuild)
                    continue;
            }
            else if (state.Signature == signature && !missingMesh && !forcedRebuild)
            {
                continue;
            }

            if (now - state.LastBuild < MinBuildInterval)
                continue;

            try
            {
                // Rebuilding recreates only the generator's _GeneratedRailway children.
                generator.RebuildTrack();
                state.Signature = signature;
                state.LastBuild = now;
                EditorUtility.SetDirty(generator);
                if (generator.gameObject.scene.IsValid())
                    EditorSceneManager.MarkSceneDirty(generator.gameObject.scene);
                SceneView.RepaintAll();
            }
            catch (Exception exception)
            {
                state.Signature = signature;
                state.LastBuild = now;
                Debug.LogException(exception, generator);
            }
        }
    }
}
#endif

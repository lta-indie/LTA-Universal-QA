using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LTA.UniversalQA
{
    internal sealed class PerformanceWindow : EditorWindow
    {
        [SerializeField] string folder, sampleId, baselineId;
        [SerializeField] double maxP95Ms, maxPeakMiB;
        Vector2 scroll;
        PerformanceReport[] samples = Array.Empty<PerformanceReport>();
        string[] labels = Array.Empty<string>();
        int ignored;
        string readError;

        string DefaultDirectory => Path.GetFullPath(Path.Combine(TestBridge.Output, "performance"));
        string DirectoryPath => string.IsNullOrEmpty(folder) ? DefaultDirectory : folder;

        internal static void Open() => GetWindow<PerformanceWindow>("Performance Samples");

        void OnEnable()
        {
            minSize = new Vector2(410, 270);
            TestBridge.HistoryChanged += Refresh;
            Refresh();
        }

        void OnDisable() => TestBridge.HistoryChanged -= Refresh;

        void Refresh()
        {
            var found = new List<PerformanceReport>();
            ignored = 0;
            readError = null;
            if (Directory.Exists(DirectoryPath))
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json"))
                    {
                        try { found.Add(PerformanceReport.Read(path)); }
                        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
                        { ignored++; }
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { readError = error.Message; }
            }
            samples = found.OrderByDescending(report => report.Captured).ThenBy(report => report.sampleId, StringComparer.Ordinal).ToArray();
            labels = Array.ConvertAll(samples, DisplayName);
            Repaint();
        }

        static string DisplayName(PerformanceReport sample) =>
            $"{sample.Captured.ToLocalTime():yyyy-MM-dd HH:mm:ss} · {sample.scenario} · {sample.graphicsBackend}";

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) Refresh();
                if (GUILayout.Button("Choose folder…", EditorStyles.toolbarButton))
                {
                    var chosen = EditorUtility.OpenFolderPanel("Choose a performance samples folder", DirectoryPath, "");
                    if (!string.IsNullOrEmpty(chosen)) { folder = chosen; Refresh(); }
                }
                if (!string.IsNullOrEmpty(folder) && GUILayout.Button("Use project samples", EditorStyles.toolbarButton))
                { folder = null; Refresh(); }
            }

            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            EditorGUILayout.LabelField(DirectoryPath, EditorStyles.wordWrappedMiniLabel);
            if (!string.IsNullOrEmpty(readError)) EditorGUILayout.HelpBox(readError, MessageType.Warning);
            if (ignored > 0) EditorGUILayout.HelpBox($"{ignored} performance report(s) could not be validated.", MessageType.Warning);
            if (samples.Length == 0)
            {
                EditorGUILayout.HelpBox("No saved performance captures. Run the performance PlayMode fixture or choose its samples folder.",
                    MessageType.Info);
                return;
            }

            var index = Mathf.Max(0, Array.FindIndex(samples, report => report.sampleId == sampleId));
            var current = samples[EditorGUILayout.Popup("Capture", index, labels)];
            sampleId = current.sampleId;
            var candidates = samples.Where(report => report != current && current.IsComparableTo(report)).ToArray();
            var options = new[] { "None" }.Concat(candidates.Select(DisplayName)).ToArray();
            var baselineIndex = Array.FindIndex(candidates, report => report.sampleId == baselineId) + 1;
            var selected = EditorGUILayout.Popup("Compare with", baselineIndex, options);
            var baseline = selected > 0 ? candidates[selected - 1] : null;
            baselineId = baseline?.sampleId;
            if (candidates.Length == 0) EditorGUILayout.LabelField("No other capture matches this configuration.", EditorStyles.wordWrappedMiniLabel);

            var mode = current.batchMode ? "batch" : "interactive";
            EditorGUILayout.LabelField($"{current.platform} · {current.environment} · {mode} · Unity {current.unityVersion} · {current.graphicsBackend} · {current.colorSpace} · Quality {current.qualityLevel}",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"{current.screenWidth} × {current.screenHeight} · vSync {current.vSyncCount} · Target frame rate {current.targetFrameRate} · {current.frames} frames after {current.warmupFrames} warm-up frames",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"{current.operatingSystem} · {current.processor} · {current.graphicsDevice}", EditorStyles.wordWrappedLabel);
            if (!string.IsNullOrEmpty(current.sourceRevision))
                EditorGUILayout.LabelField(current.sourceRevision, EditorStyles.wordWrappedMiniLabel);

            DrawMetric("Mean frame time", current.meanFrameMilliseconds, baseline?.meanFrameMilliseconds, "ms");
            DrawMetric("P95 frame time", current.p95FrameMilliseconds, baseline?.p95FrameMilliseconds, "ms");
            DrawMetric("Worst frame time", current.worstFrameMilliseconds, baseline?.worstFrameMilliseconds, "ms");
            double? baselinePeak = baseline?.CompleteMemory == true && current.CompleteMemory ? baseline.PeakMiB : null;
            DrawMetric("Peak Unity used memory", current.memoryCounterAvailable ? current.PeakMiB : null, baselinePeak, "MiB");
            if (!current.CompleteMemory || baseline?.CompleteMemory == false)
                EditorGUILayout.LabelField($"Memory readings · {current.MemoryFrames}/{current.frames} frames for this capture" +
                    (baseline == null ? "" : $" · {baseline.MemoryFrames}/{baseline.frames} for comparison"), EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Budgets for this capture (0 disables a limit)", EditorStyles.wordWrappedLabel);
            maxP95Ms = EditorGUILayout.DoubleField("Max p95 (ms)", maxP95Ms);
            maxPeakMiB = EditorGUILayout.DoubleField("Max peak (MiB)", maxPeakMiB);
            var status = current.BudgetStatus(maxP95Ms, maxPeakMiB);
            EditorGUILayout.LabelField("Budget status", status, EditorStyles.boldLabel);
            if (status == "BLOCKED")
                EditorGUILayout.HelpBox("Budget evaluation requires nonnegative finite limits and complete memory readings for a memory budget.", MessageType.Warning);
            if (GUILayout.Button("Reveal capture JSON")) EditorUtility.RevealInFinder(Path.Combine(DirectoryPath, current.sampleId + ".json"));
        }

        static void DrawMetric(string label, double? current, double? baseline, string unit)
        {
            var value = current.HasValue ? $"{current.Value:N3} {unit}" : "Unavailable";
            if (current.HasValue && baseline.HasValue)
                value += $" · Baseline {baseline.Value:N3} · Δ {current.Value - baseline.Value:+0.000;-0.000;0.000} {unit}";
            EditorGUILayout.LabelField(label + " · " + value, EditorStyles.wordWrappedLabel);
        }
    }
}

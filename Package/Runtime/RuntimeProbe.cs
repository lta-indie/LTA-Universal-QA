using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace LTA.UniversalQA
{
    public interface IQaService
    {
        bool SandboxOnly { get; }
        void ResetFixture();
    }

    public interface IQaLifecycle
    {
        void PauseChanged(bool paused);
        void FocusChanged(bool focused);
    }

    [Serializable]
    public sealed class RuntimeEvidence
    {
        public string environment;
        public int frames;
        public double meanFrameMilliseconds;
        public double worstFrameMilliseconds;
        public long peakUsedBytes;
        public bool memoryCounterAvailable;
        public int schemaVersion;
        public string sampleId, scenario, capturedAt, sourceRevision;
        public string unityVersion, platform, operatingSystem, processor, graphicsDevice, graphicsBackend, colorSpace, qualityLevel;
        public bool batchMode;
        public int screenWidth, screenHeight, vSyncCount, targetFrameRate, warmupFrames;
        public double p95FrameMilliseconds;
        public double[] frameMilliseconds;
        public long[] usedMemoryBytes;
    }

    public static class RuntimeProbe
    {
        public const string Category = "LTA.Performance";

        public static ScreenObservation ObserveScreen() => new()
        {
            environment = Application.isEditor ? "unity-editor-play-mode" : "qa-player",
            platform = Application.platform.ToString(),
            width = Screen.width, height = Screen.height, safeArea = Screen.safeArea, cutouts = Screen.cutouts,
            orientation = Screen.orientation.ToString(), windowMode = Screen.fullScreenMode.ToString(),
            displayCount = Display.displays.Length, focused = Application.isFocused,
        };

        public static IEnumerator Sample(int frames, RuntimeEvidence evidence, Action<int> exercise = null) =>
            Sample(frames, evidence, exercise, 0);

        public static IEnumerator Sample(int frames, RuntimeEvidence evidence, Action<int> exercise, int warmupFrames)
        {
            if (frames < 1) throw new ArgumentOutOfRangeException(nameof(frames));
            if (warmupFrames < 0) throw new ArgumentOutOfRangeException(nameof(warmupFrames));
            if (evidence == null) throw new ArgumentNullException(nameof(evidence));
            evidence.schemaVersion = 0;
            var timings = new double[frames];
            var memoryValues = new long[frames];
            for (var index = 0; index < warmupFrames; index++) yield return null;

            evidence.environment = Application.isEditor ? "unity-editor-play-mode" : "qa-player";
            evidence.unityVersion = Application.unityVersion;
            evidence.platform = Application.platform.ToString();
            evidence.operatingSystem = SystemInfo.operatingSystem;
            evidence.processor = SystemInfo.processorType;
            evidence.graphicsDevice = SystemInfo.graphicsDeviceName;
            evidence.graphicsBackend = SystemInfo.graphicsDeviceType.ToString();
            evidence.colorSpace = QualitySettings.activeColorSpace.ToString();
            evidence.qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()];
            evidence.batchMode = Application.isBatchMode;
            evidence.vSyncCount = QualitySettings.vSyncCount;
            evidence.targetFrameRate = Application.targetFrameRate;
            evidence.screenWidth = Screen.width;
            evidence.screenHeight = Screen.height;
            evidence.warmupFrames = warmupFrames;
            evidence.frames = frames;
            using var memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            double total = 0, worst = 0;
            long peak = 0;
            for (var i = 0; i < frames; i++)
            {
                exercise?.Invoke(i);
                yield return null;
                var ms = Time.unscaledDeltaTime * 1000d;
                timings[i] = ms;
                total += ms;
                worst = Math.Max(worst, ms);
                // Zero represents a missing counter reading for this frame.
                var used = memory.Valid ? Math.Max(0, memory.LastValue) : 0;
                memoryValues[i] = used;
                peak = Math.Max(peak, used);
            }

            var sorted = (double[])timings.Clone();
            Array.Sort(sorted);
            evidence.frameMilliseconds = timings;
            evidence.usedMemoryBytes = memoryValues;
            evidence.meanFrameMilliseconds = total / frames;
            evidence.p95FrameMilliseconds = sorted[(int)((95L * frames + 99) / 100 - 1)];
            evidence.worstFrameMilliseconds = worst;
            evidence.peakUsedBytes = peak;
            evidence.memoryCounterAvailable = peak > 0;
            evidence.capturedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            evidence.sourceRevision = Environment.GetEnvironmentVariable("LTA_QA_SOURCE_REVISION");
            evidence.schemaVersion = 1;
        }

        public static string SaveEvidence(string output, string scenario, RuntimeEvidence evidence)
        {
            if (string.IsNullOrWhiteSpace(scenario)) throw new ArgumentException("Specify the scenario being measured.", nameof(scenario));
            if (evidence == null || evidence.schemaVersion != 1 || !(evidence.meanFrameMilliseconds > 0))
                throw new ArgumentException("Complete a frame sample before saving it.", nameof(evidence));

            var directory = Path.Combine(output, "performance");
            Directory.CreateDirectory(directory);
            evidence.scenario = scenario;
            evidence.sampleId = Guid.NewGuid().ToString("N");
            var contents = JsonUtility.ToJson(evidence, true);
            var archive = Path.Combine(directory, evidence.sampleId + ".json");
            Publish(archive, contents);
            Publish(Path.Combine(output, "runtime-sample.json"), contents);
            return archive;
        }

        static void Publish(string path, string contents)
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, contents);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { File.Delete(temporary); }
        }

        public static void SimulateLifecycle(IQaLifecycle target, bool enteringBackground)
        {
            if (enteringBackground) { target.FocusChanged(false); target.PauseChanged(true); }
            else { target.PauseChanged(false); target.FocusChanged(true); }
        }
    }

    [Serializable]
    public sealed class ScreenObservation
    {
        public string environment, platform, orientation, windowMode;
        public int width, height, displayCount;
        public Rect safeArea;
        public Rect[] cutouts;
        public bool focused;
    }
}

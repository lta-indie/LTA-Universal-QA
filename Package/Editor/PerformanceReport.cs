using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LTA.UniversalQA
{
    // This reader remains available when the QA runtime assembly is disabled.
    [Serializable]
    internal sealed class PerformanceReport
    {
        internal const double BytesPerMiB = 1024 * 1024;
        public int schemaVersion;
        public string sampleId, scenario, capturedAt, sourceRevision, environment;
        public string unityVersion, platform, operatingSystem, processor, graphicsDevice, graphicsBackend, colorSpace, qualityLevel;
        public bool batchMode, memoryCounterAvailable;
        public int frames, screenWidth, screenHeight, vSyncCount, targetFrameRate, warmupFrames;
        public double meanFrameMilliseconds, p95FrameMilliseconds, worstFrameMilliseconds;
        public long peakUsedBytes;
        public double[] frameMilliseconds;
        public long[] usedMemoryBytes;

        internal DateTimeOffset Captured { get; private set; }
        internal int MemoryFrames { get; private set; }
        internal bool CompleteMemory => MemoryFrames == frames;
        internal double PeakMiB => peakUsedBytes / BytesPerMiB;

        internal static PerformanceReport Read(string path)
        {
            var report = JsonUtility.FromJson<PerformanceReport>(File.ReadAllText(path));
            if (report == null || !report.MatchesCapture(Path.GetFileNameWithoutExtension(path)))
                throw new InvalidDataException("Invalid performance capture or mismatched frame statistics.");
            return report;
        }

        bool MatchesCapture(string name)
        {
            if (schemaVersion != 1 || !Guid.TryParseExact(name, "N", out _) || sampleId != name ||
                string.IsNullOrWhiteSpace(scenario) || environment is not ("unity-editor-play-mode" or "qa-player") ||
                string.IsNullOrWhiteSpace(unityVersion) || string.IsNullOrWhiteSpace(platform) || string.IsNullOrWhiteSpace(graphicsBackend) ||
                string.IsNullOrWhiteSpace(colorSpace) || string.IsNullOrWhiteSpace(qualityLevel) ||
                frames < 1 || warmupFrames < 0 || screenWidth < 0 || screenHeight < 0 ||
                !DateTimeOffset.TryParseExact(capturedAt, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                frameMilliseconds?.Length != frames || usedMemoryBytes?.Length != frames ||
                frameMilliseconds.Any(value => !ValidLimit(value)) || usedMemoryBytes.Any(value => value < 0)) return false;

            var sorted = (double[])frameMilliseconds.Clone();
            Array.Sort(sorted);
            var mean = frameMilliseconds.Average();
            var p95 = sorted[(int)((95L * frames + 99) / 100 - 1)];
            var peak = usedMemoryBytes.Max();
            if (!(mean > 0) || !EqualMeasurement(mean, meanFrameMilliseconds) || !EqualMeasurement(p95, p95FrameMilliseconds) ||
                !EqualMeasurement(sorted[frames - 1], worstFrameMilliseconds) || peak != peakUsedBytes ||
                memoryCounterAvailable != (peak > 0)) return false;

            Captured = date;
            MemoryFrames = usedMemoryBytes.Count(value => value > 0);
            meanFrameMilliseconds = mean;
            p95FrameMilliseconds = p95;
            worstFrameMilliseconds = sorted[frames - 1];
            return true;
        }

        static bool ValidLimit(double value) => value >= 0 && !double.IsInfinity(value);

        static bool EqualMeasurement(double expected, double reported) => ValidLimit(expected) && ValidLimit(reported) &&
            Math.Abs(expected - reported) <= 1e-9 * Math.Max(1, expected);

        internal bool IsComparableTo(PerformanceReport other) => other != null && scenario == other.scenario &&
            !string.IsNullOrWhiteSpace(operatingSystem) && !string.IsNullOrWhiteSpace(processor) && !string.IsNullOrWhiteSpace(graphicsDevice) &&
            environment == other.environment && unityVersion == other.unityVersion && platform == other.platform && operatingSystem == other.operatingSystem &&
            processor == other.processor && graphicsDevice == other.graphicsDevice && graphicsBackend == other.graphicsBackend &&
            colorSpace == other.colorSpace && qualityLevel == other.qualityLevel && batchMode == other.batchMode && screenWidth == other.screenWidth &&
            screenHeight == other.screenHeight && vSyncCount == other.vSyncCount && targetFrameRate == other.targetFrameRate &&
            warmupFrames == other.warmupFrames && frames == other.frames;

        internal string BudgetStatus(double maxP95Ms, double maxPeakMiB)
        {
            if (!ValidLimit(maxP95Ms) || !ValidLimit(maxPeakMiB)) return "BLOCKED";
            if (maxP95Ms == 0 && maxPeakMiB == 0) return "NOT_RUN";
            if ((maxP95Ms > 0 && p95FrameMilliseconds > maxP95Ms) || (maxPeakMiB > 0 && PeakMiB > maxPeakMiB)) return "FAIL";
            if (maxPeakMiB > 0 && !CompleteMemory) return "BLOCKED";
            return "PASS";
        }
    }
}

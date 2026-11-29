using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LTA.UniversalQA
{
    public sealed class PerformanceReportTests
    {
        string path;

        [TearDown]
        public void RemoveReport()
        {
            if (path != null) File.Delete(path);
        }

        [Test]
        public void ReadsVerifiedPercentileAndEvaluatesExplicitBudgets()
        {
            var report = Read(Capture());
            Assert.That(report.p95FrameMilliseconds, Is.EqualTo(19));
            Assert.That(report.worstFrameMilliseconds, Is.EqualTo(50));
            Assert.That(report.BudgetStatus(0, 0), Is.EqualTo("NOT_RUN"));
            Assert.That(report.BudgetStatus(19, 120), Is.EqualTo("PASS"));
            Assert.That(report.BudgetStatus(18, 120), Is.EqualTo("FAIL"));
            Assert.That(report.BudgetStatus(0, 119), Is.EqualTo("FAIL"));
            Assert.That(report.BudgetStatus(double.NaN, 0), Is.EqualTo("BLOCKED"));
        }

        [Test]
        public void ReadRejectsSummaryChangesAndZeroOnlyFrames()
        {
            var report = Capture();
            report.p95FrameMilliseconds = 10;
            Assert.Throws<InvalidDataException>(() => Read(report));
            Array.Clear(report.frameMilliseconds, 0, report.frames);
            report.p95FrameMilliseconds = report.meanFrameMilliseconds = report.worstFrameMilliseconds = 0;
            Assert.Throws<InvalidDataException>(() => Read(report));
        }

        [Test]
        public void MissingMemoryCannotPassAMemoryBudget()
        {
            var report = Capture();
            report.usedMemoryBytes[0] = 0;
            var partial = Read(report);
            Assert.That(partial.MemoryFrames, Is.EqualTo(19));
            Assert.That(partial.BudgetStatus(20, 121), Is.EqualTo("BLOCKED"));
            Assert.That(partial.BudgetStatus(20, 0), Is.EqualTo("PASS"));
            Assert.That(partial.BudgetStatus(0, 119), Is.EqualTo("FAIL"));
            Array.Clear(report.usedMemoryBytes, 0, report.frames);
            report.peakUsedBytes = 0;
            report.memoryCounterAvailable = false;
            var unavailable = Read(report);
            Assert.That(unavailable.MemoryFrames, Is.Zero);
            Assert.That(unavailable.BudgetStatus(0, 120), Is.EqualTo("BLOCKED"));
        }

        [Test]
        public void ComparisonRequiresTheSameWorkloadAndExecutionConfiguration()
        {
            var capture = Capture();
            var baseline = Capture();
            baseline.sourceRevision = "different-revision";
            Assert.That(capture.IsComparableTo(baseline), Is.True);
            baseline.graphicsBackend = "Null";
            Assert.That(capture.IsComparableTo(baseline), Is.False);
            baseline.graphicsBackend = capture.graphicsBackend;
            baseline.batchMode = false;
            Assert.That(capture.IsComparableTo(baseline), Is.False);
            baseline.batchMode = capture.batchMode;
            baseline.qualityLevel = "Other";
            Assert.That(capture.IsComparableTo(baseline), Is.False);
            baseline.qualityLevel = capture.qualityLevel;
            baseline.scenario = "different-workload";
            Assert.That(capture.IsComparableTo(baseline), Is.False);
        }

        PerformanceReport Read(PerformanceReport report)
        {
            path = Path.Combine("Library", report.sampleId + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(report));
            return PerformanceReport.Read(path);
        }

        static PerformanceReport Capture()
        {
            var frames = Enumerable.Range(1, 19).Select(value => (double)value).Append(50).ToArray();
            const long peak = 120 * 1024 * 1024;
            return new PerformanceReport
            {
                schemaVersion = 1, sampleId = Guid.NewGuid().ToString("N"), scenario = "qa-test", batchMode = true,
                capturedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                environment = "unity-editor-play-mode", unityVersion = "6000.3.21f1", platform = "WindowsEditor",
                operatingSystem = "Windows", processor = "QA CPU", graphicsDevice = "QA GPU", graphicsBackend = "Direct3D11",
                colorSpace = "Gamma", qualityLevel = "High", screenWidth = 640, screenHeight = 480, warmupFrames = 3,
                frames = frames.Length, frameMilliseconds = frames, meanFrameMilliseconds = frames.Average(),
                p95FrameMilliseconds = 19, worstFrameMilliseconds = 50,
                usedMemoryBytes = Enumerable.Repeat(peak, frames.Length).ToArray(), peakUsedBytes = peak, memoryCounterAvailable = true
            };
        }
    }
}

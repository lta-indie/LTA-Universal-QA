using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LTA.UniversalQA
{
    public sealed class TestRunHistoryTests
    {
        string output;

        [SetUp]
        public void CreateRunDirectory()
        {
            output = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "lta-run-history-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(output);
        }

        [TearDown]
        public void DeleteRunDirectory()
        {
            if (output.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(output).StartsWith("lta-run-history-", StringComparison.Ordinal) && Directory.Exists(output))
                Directory.Delete(output, true);
        }

        [Test]
        public void ArchivesDistinctRunsAndKeepsTheLatestReport()
        {
            var first = Record("PASS", -1);
            var second = Record("FAIL", 0);
            second.failures.Add("Test example: intentional failure");
            TestRunHistory.Save(output, first, path => WriteXml(path, first));
            TestRunHistory.Save(output, second, path => WriteXml(path, second));
            var runs = TestRunHistory.Read(output, out var ignored);
            Assert.That(ignored, Is.Zero);
            Assert.That(runs.Select(run => run.runId), Is.EqualTo(new[] { second.runId, first.runId }));
            Assert.That(runs[0].failures, Is.EqualTo(second.failures));
            var latest = JsonUtility.FromJson<TestRunRecord>(File.ReadAllText(Path.Combine(output, "test-results.json")));
            Assert.That(latest.runId, Is.EqualTo(second.runId));
            Assert.That(File.Exists(Path.Combine(TestRunHistory.RunPath(output, first.runId), "results.xml")), Is.True);
        }

        [Test]
        public void DoesNotShowAnArchiveWithChangedNUnitEvidence()
        {
            var report = Record("PASS", 0);
            TestRunHistory.Save(output, report, path => WriteXml(path, report));
            var raw = Path.Combine(TestRunHistory.RunPath(output, report.runId), "results.xml");
            File.AppendAllText(raw, "changed");
            Assert.That(TestRunHistory.Read(output, out var ignored), Is.Empty);
            Assert.That(ignored, Is.EqualTo(1));
        }

        [Test]
        public void DoesNotShowAnEditedVerdictWithTheOriginalFailingNUnitResults()
        {
            var report = Record("FAIL", 0);
            TestRunHistory.Save(output, report, path => WriteXml(path, report));
            var summary = Path.Combine(TestRunHistory.RunPath(output, report.runId), "report.json");
            report.status = "PASS";
            File.WriteAllText(summary, JsonUtility.ToJson(report));
            Assert.That(TestRunHistory.Read(output, out var ignored), Is.Empty);
            Assert.That(ignored, Is.EqualTo(1));
        }

        [Test]
        public void RetainsFrameworkStartupErrorsWithoutInventingNUnitResults()
        {
            var report = Record("BLOCKED", 0);
            report.error = "Fixture startup failed.";
            TestRunHistory.Save(output, report, null);
            var runs = TestRunHistory.Read(output, out var ignored);
            Assert.That(ignored, Is.Zero);
            Assert.That(runs.Single().error, Is.EqualTo(report.error));
            Assert.That(File.Exists(Path.Combine(TestRunHistory.RunPath(output, report.runId), "results.xml")), Is.False);
        }

        [Test]
        public void RetainsConfirmedCancellationWithoutNUnitResults()
        {
            var report = Record("CANCELLED", 0);
            report.frameworkRunId = Guid.NewGuid().ToString();
            report.startedAt = report.timestamp;
            report.cancelRequestedAt = report.timestamp;
            TestRunHistory.Save(output, report, null);
            var saved = TestRunHistory.Read(output, out var ignored).Single();
            Assert.That(ignored, Is.Zero);
            Assert.That(saved.status, Is.EqualTo("CANCELLED"));
            Assert.That(saved.frameworkRunId, Is.EqualTo(report.frameworkRunId));
            Assert.That(File.Exists(Path.Combine(TestRunHistory.RunPath(output, report.runId), "results.xml")), Is.False);
        }

        [Test]
        public void RejectsCancellationWithoutItsFrameworkRequest()
        {
            var report = Record("CANCELLED", 0);
            Assert.Throws<ArgumentException>(() => TestRunHistory.Save(output, report, null));
            Assert.That(TestRunHistory.Read(output, out _), Is.Empty);
        }

        [Test]
        public void FailedArchiveWriteLeavesThePreviousLatestReportAvailable()
        {
            var previous = Record("PASS", -1);
            TestRunHistory.Save(output, previous, path => WriteXml(path, previous));
            Assert.Throws<IOException>(() => TestRunHistory.Save(output, Record("PASS", 0), _ => { }));
            Assert.That(TestRunHistory.Read(output, out var ignored).Single().runId, Is.EqualTo(previous.runId));
            Assert.That(ignored, Is.Zero);
            Assert.That(Directory.GetDirectories(TestRunHistory.DirectoryPath(output), ".pending-*"), Is.Empty);
            var latest = JsonUtility.FromJson<TestRunRecord>(File.ReadAllText(Path.Combine(output, "test-results.json")));
            Assert.That(latest.runId, Is.EqualTo(previous.runId));
        }

        static TestRunRecord Record(string status, int minute) => new()
        {
            runId = Guid.NewGuid().ToString("N"),
            timestamp = DateTimeOffset.UtcNow.AddMinutes(minute).ToString("O", CultureInfo.InvariantCulture),
            status = status,
            testMode = "EditMode",
            passed = status == "PASS" ? 1 : 0,
            failed = status == "FAIL" ? 1 : 0,
        };

        static void WriteXml(string path, TestRunRecord record)
        {
            var result = record.status == "FAIL" ? "Failed" : "Passed";
            File.WriteAllText(path, $"<test-run result=\"{result}\" passed=\"{record.passed}\" failed=\"{record.failed}\" skipped=\"0\" inconclusive=\"0\"/>");
        }
    }
}

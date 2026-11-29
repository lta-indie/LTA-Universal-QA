using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Xml;
using UnityEngine;

[assembly: InternalsVisibleTo("LTA.UniversalQA.EditMode.Tests")]

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class TestRunRecord
    {
        public int schemaVersion = 1;
        public string runId, testMode, startedAt, timestamp, status, error;
        public string unityVersion, hostOs, buildTarget, sourceRevision;
        public string evidenceKind = "unity-editor";
        public string resultsSha256;
        public string frameworkRunId, category, cancelRequestedAt, workflowCaseId;
        public int passed, failed, skipped, inconclusive;
        public double durationSeconds;
        public List<string> failures = new();
        public List<string> failedTestNames = new();
    }

    internal static class TestRunHistory
    {
        internal static string DirectoryPath(string output) => Path.GetFullPath(Path.Combine(output, "test-runs"));
        internal static string RunPath(string output, string id)
        {
            if (!Guid.TryParseExact(id, "N", out _))
                throw new ArgumentException("Invalid Unity test run ID.", nameof(id));
            return Path.Combine(DirectoryPath(output), id);
        }

        internal static void Save(string output, TestRunRecord report, Action<string> writeResults)
        {
            var run = RunPath(output, report.runId);
            Directory.CreateDirectory(DirectoryPath(output));
            var staging = Path.Combine(DirectoryPath(output), ".pending-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var xml = Path.Combine(staging, "results.xml");
            var json = Path.Combine(staging, "report.json");
            try
            {
                if (writeResults != null)
                {
                    writeResults(xml);
                    if (!File.Exists(xml) || new FileInfo(xml).Length == 0)
                        throw new IOException("Unity did not save NUnit results for the run.");
                    report.resultsSha256 = Digest(xml);
                    if (!MatchesResult(report, xml))
                        throw new IOException("The NUnit result does not match the test run summary.");
                }
                else if (!HasSummaryEvidence(report))
                {
                    throw new ArgumentException("A test run needs NUnit results, a startup error, or a confirmed cancellation.");
                }
                var contents = JsonUtility.ToJson(report, true);
                File.WriteAllText(json, contents);
                Directory.Move(staging, run);
                ReportFile.Write(Path.GetFullPath(Path.Combine(output, "test-results.json")), contents);
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    File.Delete(xml);
                    File.Delete(json);
                    Directory.Delete(staging);
                }
            }
        }

        internal static TestRunRecord[] Read(string output, out int ignored)
        {
            ignored = 0;
            var directory = DirectoryPath(output);
            if (!Directory.Exists(directory)) return Array.Empty<TestRunRecord>();
            var runs = new List<(DateTimeOffset finished, TestRunRecord record)>();
            foreach (var run in Directory.EnumerateDirectories(directory))
            {
                var id = Path.GetFileName(run);
                if (!Guid.TryParseExact(id, "N", out _)) continue;
                try
                {
                    var record = JsonUtility.FromJson<TestRunRecord>(File.ReadAllText(Path.Combine(run, "report.json")));
                    if (record == null || record.runId != id || record.schemaVersion != 1 ||
                        record.evidenceKind != "unity-editor" ||
                        !DateTimeOffset.TryParseExact(record.timestamp, "O", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out var finished) || !HasEvidence(record, run))
                    {
                        ignored++;
                        continue;
                    }
                    runs.Add((finished, record));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or XmlException)
                {
                    ignored++;
                }
            }
            return runs.OrderByDescending(run => run.finished).ThenBy(run => run.record.runId, StringComparer.Ordinal)
                .Select(run => run.record).ToArray();
        }

        static bool HasEvidence(TestRunRecord record, string run)
        {
            var xml = Path.Combine(run, "results.xml");
            if (record.status is "BLOCKED" or "CANCELLED")
                return !File.Exists(xml) && HasSummaryEvidence(record);
            return (record.status is "PASS" or "FAIL" or "INCOMPLETE" or "NOT_RUN") &&
                   !string.IsNullOrEmpty(record.resultsSha256) && File.Exists(xml) &&
                   new FileInfo(xml).Length > 0 && record.resultsSha256 == Digest(xml) && MatchesResult(record, xml);
        }

        static bool HasSummaryEvidence(TestRunRecord record)
        {
            if (!string.IsNullOrEmpty(record.resultsSha256)) return false;
            if (record.status == "BLOCKED") return !string.IsNullOrWhiteSpace(record.error);
            return record.status == "CANCELLED" && Guid.TryParse(record.frameworkRunId, out _) &&
                   IsTimestamp(record.cancelRequestedAt) && IsTimestamp(record.startedAt) &&
                   record.passed == 0 && record.failed == 0 && record.skipped == 0 && record.inconclusive == 0 &&
                   (record.failures == null || record.failures.Count == 0);
        }

        static bool IsTimestamp(string value) => DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _);

        internal static string ResultStatus(int passed, int failed, int skipped, int inconclusive, string outcome)
        {
            if (failed > 0 || (outcome?.StartsWith("Failed", StringComparison.Ordinal) ?? false)) return "FAIL";
            if (passed == 0) return "NOT_RUN";
            return skipped + inconclusive > 0 ? "INCOMPLETE" : "PASS";
        }

        static bool MatchesResult(TestRunRecord record, string xml)
        {
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            if (reader.MoveToContent() != XmlNodeType.Element || reader.Name != "test-run") return false;
            var result = reader.GetAttribute("result");
            if (string.IsNullOrEmpty(result) ||
                reader.GetAttribute("passed") != record.passed.ToString(CultureInfo.InvariantCulture) ||
                reader.GetAttribute("failed") != record.failed.ToString(CultureInfo.InvariantCulture) ||
                reader.GetAttribute("skipped") != record.skipped.ToString(CultureInfo.InvariantCulture) ||
                reader.GetAttribute("inconclusive") != record.inconclusive.ToString(CultureInfo.InvariantCulture) ||
                record.status != ResultStatus(record.passed, record.failed, record.skipped, record.inconclusive, result))
                return false;
            while (reader.Read()) { }
            return true;
        }

        static string Digest(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}

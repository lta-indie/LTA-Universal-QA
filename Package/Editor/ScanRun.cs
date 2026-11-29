using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LTA.UniversalQA
{
    internal static class ScanRun
    {
        internal static ScanReport Execute(string operation, Func<ScanReport> scan)
        {
            var started = Now();
            var id = Guid.NewGuid().ToString("N");
            ScanReport report;
            try
            {
                report = scan() ?? throw new InvalidOperationException("The scan returned no report.");
                report.executionStatus = report.findings.Any(item => item.code is "SCAN_ERROR" or "UNREADABLE_ASSET")
                    ? "INCOMPLETE" : "COMPLETED";
                report.executionError = null;
            }
            catch (Exception error)
            {
                report = new ScanReport { kind = "scan", executionStatus = "BLOCKED", executionError = error.Message };
            }
            report.runId = id;
            report.operation = operation;
            report.startedAt = started;
            report.finishedAt = Now();
            return report;
        }

        internal static void Save(string output, ScanReport report)
        {
            var archive = ArchivePath(output, report.runId);
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            var contents = JsonUtility.ToJson(report, true);
            ReportFile.Write(archive, contents);
            ReportFile.Write(Path.GetFullPath(Path.Combine(output, "latest-scan.json")), contents);
        }

        internal static string ArchivePath(string output, string runId)
        {
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid scan run ID.", nameof(runId));
            return Path.GetFullPath(Path.Combine(output, "scan-runs", runId + ".json"));
        }

        static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    }
}

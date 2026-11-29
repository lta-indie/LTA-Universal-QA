using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LTA.UniversalQA
{
    public sealed class ScanRunTests
    {
        string output;

        [SetUp]
        public void SetUp()
        {
            output = Path.GetFullPath(Path.Combine("Library", "scan-run-test-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(output);
        }

        [TearDown]
        public void TearDown()
        {
            var archive = Path.Combine(output, "scan-runs");
            if (Directory.Exists(archive))
            {
                foreach (var file in Directory.GetFiles(archive)) File.Delete(file);
                Directory.Delete(archive);
            }
            foreach (var file in Directory.GetFiles(output)) File.Delete(file);
            Directory.Delete(output);
        }

        [Test]
        public void FiltersFindingsWithoutChangingTheReportOrItsTargets()
        {
            var target = new FindingTarget { assetGuid = new string('a', 32) };
            var overflow = new Finding("UI_OVERFLOW", "Root/Offscreen Button", "Landscape", target);
            var report = new ScanReport { findings =
            {
                overflow,
                new Finding("UI_OVERFLOW", "Root/Menu", "Landscape"),
                new Finding("UI_OVERLAP", "Root/Offscreen Button", "Landscape"),
                new Finding("BROKEN_REFERENCE", "Root/Offscreen Button", "image.sprite"),
                new Finding("CANVAS_DISCOVERED", "Root", "Canvas"),
                new Finding("CUSTOM_CODE", "Root", "Custom finding"),
            } };
            var filtered = FindingFilter.Apply(report.findings, FindingSeverity.Warning, "UI_OVERFLOW", "  offSCREEN button  ");
            Assert.That(filtered.Single(), Is.SameAs(overflow));
            Assert.That(filtered[0].target, Is.SameAs(target));
            Assert.That(FindingFilter.Apply(report.findings, FindingSeverity.Error, null, "IMAGE.SPRITE").Single().code,
                Is.EqualTo("BROKEN_REFERENCE"));
            Assert.That(FindingFilter.Apply(report.findings, FindingSeverity.Info, null, null).Single().code, Is.EqualTo("CANVAS_DISCOVERED"));
            Assert.That(FindingFilter.Apply(report.findings, FindingSeverity.Other, null, null).Single().code, Is.EqualTo("CUSTOM_CODE"));
            Assert.That(FindingFilter.Codes(report.findings), Has.Length.EqualTo(5));
            Assert.That(report.findings, Has.Count.EqualTo(6));
        }

        [Test]
        public void FailedScanBecomesLatestWithoutReusingFindingsFromThePreviousRun()
        {
            var first = ScanRun.Execute("Scan selected hierarchy", () => new ScanReport { kind = "hierarchy", assets = 1,
                findings = { new Finding("CANVAS_DISCOVERED", "Previous canvas", "Canvas") } });
            ScanRun.Save(output, first);
            var original = File.ReadAllText(ScanRun.ArchivePath(output, first.runId));

            var blocked = ScanRun.Execute("Validate custom viewport", () => throw new FormatException("Invalid viewport width."));
            ScanRun.Save(output, blocked);
            Assert.That(blocked.runId, Is.Not.EqualTo(first.runId));
            Assert.That(first.executionStatus, Is.EqualTo("COMPLETED"));
            Assert.That(blocked.executionStatus, Is.EqualTo("BLOCKED"));
            Assert.That(blocked.executionError, Is.EqualTo("Invalid viewport width."));
            Assert.That(blocked.findings, Is.Empty);
            var latest = File.ReadAllText(Path.Combine(output, "latest-scan.json"));
            Assert.That(latest, Is.EqualTo(File.ReadAllText(ScanRun.ArchivePath(output, blocked.runId))));
            Assert.That(JsonUtility.FromJson<ScanReport>(latest).operation, Is.EqualTo("Validate custom viewport"));
            Assert.That(File.ReadAllText(ScanRun.ArchivePath(output, first.runId)), Is.EqualTo(original));
        }

        [Test]
        public void AnAssetScanErrorMakesTheReportIncompleteAndRetainsOtherFindings()
        {
            var report = ScanRun.Execute("Scan scenes and prefabs", () => new ScanReport { kind = "project", assets = 2,
                findings =
                {
                    new Finding("SCAN_ERROR", "Assets/Unavailable.unity", "Cannot open the scene."),
                    new Finding("CANVAS_DISCOVERED", "Assets/Available.unity::Canvas", "UI canvas"),
                } });
            Assert.That(report.executionStatus, Is.EqualTo("INCOMPLETE"));
            Assert.That(report.findings, Has.Count.EqualTo(2));
        }

        [Test]
        public void FailedArchiveWritePreservesTheLastSavedReport()
        {
            var latest = Path.Combine(output, "latest-scan.json");
            File.WriteAllText(latest, "Previous report");
            File.WriteAllText(Path.Combine(output, "scan-runs"), "Blocked archive directory");
            var report = ScanRun.Execute("Project scan", () => new ScanReport { kind = "project", assets = 1 });
            Assert.Throws<IOException>(() => ScanRun.Save(output, report));
            Assert.That(File.ReadAllText(latest), Is.EqualTo("Previous report"));
        }
    }
}

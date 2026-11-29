using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using static LTA.UniversalQA.QaWorkflowPlan;

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class QaWorkflowCase
    {
        public string id = Guid.NewGuid().ToString("N");
        public string module, path, sourcePath, assembly, status = "PENDING", detail, started, testReportId;
        public string buildId, artifactSha256;
        public string[] testNames;
        public double seconds;
        public int executed;
        public List<Finding> findings = new();

        internal QaWorkflowCase Retest() => new()
        {
            module = module, path = path, sourcePath = sourcePath, assembly = assembly,
            testNames = testNames?.Length > 0 ? testNames : null
        };
    }

    [Serializable]
    internal sealed class QaWorkflowRun
    {
        public int schemaVersion = 1;
        public string id = Guid.NewGuid().ToString("N");
        public string action, parentRunId, status = "RUNNING", started, finished, readinessDecision;
        public QaProjectConfiguration project;
        public DeviceViewport[] profiles;
        public List<QaWorkflowCase> cases = new();
        public List<UiRepairResult> repairs = new();
        public bool pauseRequested;
    }

    [InitializeOnLoad]
    internal static class QaWorkflow
    {
        static readonly string Folder = Path.GetFullPath(Path.Combine(TestBridge.Output, "workflow"));
        static readonly string Latest = Path.Combine(Folder, "latest.json");
        const string SessionKey = "LTA.UniversalQA.Workflow";
        internal static QaWorkflowRun Current { get; private set; }
        internal static string Error { get; private set; }
        internal static bool Busy => Current?.status == "RUNNING";
        internal static event Action Changed;
        static int next;
        static double lastSaved;

        static QaWorkflow()
        {
            try
            {
                if (File.Exists(Latest)) Current = JsonUtility.FromJson<QaWorkflowRun>(File.ReadAllText(Latest));
                if (Current != null) Current.repairs ??= new();
                if (Busy && SessionState.GetString(SessionKey, "") != Current.id)
                {
                    foreach (var item in Current.cases.Where(item => item.status == "RUNNING"))
                        Complete(item, "CANCELLED", "Editor session ended before completion.");
                    Pause();
                }
            }
            catch (Exception exception)
            {
                Current = null;
                Error = exception.Message;
            }
            EditorApplication.update += Tick;
            TestBridge.WorkflowRunFinished += TestFinished;
        }

        internal static QaWorkflowRun Start(string action, QaProjectSettings settings, string artifact = null)
        {
            if (Busy || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Wait for the current workflow or Play Mode to finish.");
            if (!settings.initialized) throw new InvalidOperationException("Complete the setup wizard first.");
            var project = Detect();
            var run = new QaWorkflowRun
            {
                action = action, started = Now(), project = project, profiles = settings.SelectedProfiles()
            };
            if (action is "Run Full QA" or "Scan Only")
            {
                AddAssets(run, SceneScan, project.assetPaths.Where(IsScene));
                AddAssets(run, PrefabScan, project.assetPaths.Where(path => !IsScene(path)));
                Add(run, Sdk);
                Add(run, Native);
            }
            if (action is "Run Full QA" or "Test Selected Devices")
            {
                if (run.profiles.Length == 0)
                    AddUnavailable(run, Device, "NOT_CONFIGURED", "Select at least one viewport profile.");
                else
                    AddAssets(run, Device, project.assetPaths);
            }
            if (action == "Run Full QA")
            {
                if (string.IsNullOrWhiteSpace(settings.editAssembly) ||
                    (settings.editAssembly == QaProjectSettings.PackageEditAssembly && !project.packageTestsEnabled))
                    AddUnavailable(run, Edit, "NOT_CONFIGURED", "Enable package testables or choose a project EditMode test assembly in Setup.");
                else
                    Add(run, Edit, assembly: settings.editAssembly.Trim());

                var scene = string.IsNullOrEmpty(settings.adapterSceneGuid) ? null :
                    AssetDatabase.GUIDToAssetPath(settings.adapterSceneGuid);
                if (settings.enablePlayMode && !string.IsNullOrWhiteSpace(settings.playAssembly) && !string.IsNullOrEmpty(scene))
                    Add(run, Play, scene, settings.playAssembly.Trim());
                else
                    AddUnavailable(run, Play, "NOT_CONFIGURED", "Choose an ad-disabled QA scene and register its PlayMode test assembly in Game Adapter Wizard.");
                AddUnavailable(run, "Physical device and service runtime", "MANUAL_REQUIRED", "Run device, vendor SDK, and store sandbox scenarios separately.");
            }
            if (action == "Validate Production Readiness")
            {
                run.readinessDecision = "BLOCKED";
                if (project.buildScenes.Length == 0)
                    AddUnavailable(run, Production, "NOT_CONFIGURED", "Enable a scene in the current build profile.");
                else Add(run, Production);
                if (string.IsNullOrEmpty(artifact))
                    AddUnavailable(run, Artifact, "NOT_CONFIGURED", "Select a built output with a matching local receipt.");
                else Add(run, Artifact, artifact);
                AddUnavailable(run, ReleaseEvidence, "MANUAL_REQUIRED",
                    "Approve candidate-bound device, signing, SDK, and store evidence through the release workflow.");
            }
            Begin(run);
            return run;
        }

        internal static bool CanRetest => Current?.cases.Any(IsFailed) == true;
        internal static bool CanRetry => Current?.cases.Any(IsRetryable) == true;
        static bool IsFailed(QaWorkflowCase item) => item.status is "FAIL" or "REVIEW_REQUIRED";
        static bool IsRetryable(QaWorkflowCase item) => item.status is "BLOCKED" or "INCOMPLETE" or "NOT_RUN";

        internal static void Repeat(bool failed)
        {
            if (Current == null || Busy || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var cases = Current.cases.Where(failed ? IsFailed : IsRetryable).Select(item => item.Retest()).ToList();
            if (cases.Count == 0) return;
            foreach (var item in cases.Where(item => item.module is PrefabScan or Device))
            {
                var repair = Current.repairs.LastOrDefault(value => value.proposal.source == item.path &&
                    value.status == "CANDIDATE_FOR_REVIEW" && File.Exists(value.candidate));
                if (repair == null) continue;
                item.sourcePath = item.path;
                item.path = repair.candidate;
            }
            Begin(new QaWorkflowRun
            {
                action = failed ? "Retest Failed Cases" : "Retry Incomplete Modules", parentRunId = Current.id,
                started = Now(), project = Detect(), profiles = Current.profiles, cases = cases
            });
        }

        internal static void RecordRepair(UiRepairResult repair)
        {
            if (Current == null || Busy) return;
            Current.repairs.Add(repair);
            Save();
        }

        static void Add(QaWorkflowRun run, string module, string path = null, string assembly = null) =>
            run.cases.Add(new QaWorkflowCase { module = module, path = path, assembly = assembly });

        static void AddUnavailable(QaWorkflowRun run, string module, string status, string detail) =>
            run.cases.Add(new QaWorkflowCase { module = module, status = status, detail = detail });

        static void AddAssets(QaWorkflowRun run, string module, IEnumerable<string> paths)
        {
            var count = run.cases.Count;
            foreach (var path in paths) Add(run, module, path);
            if (run.cases.Count == count) AddUnavailable(run, module, "NOT_APPLICABLE", "No matching project assets.");
        }

        static void Begin(QaWorkflowRun run)
        {
            if (run.cases.Count == 0) throw new ArgumentException("No modules were scheduled.");
            Current = run;
            next = 0;
            SessionState.SetString(SessionKey, run.id);
            Save();
        }

        internal static void Cancel()
        {
            if (!Busy) return;
            Current.pauseRequested = true;
            if (Current.cases.Any(item => item.id == TestBridge.ActiveRun?.workflowCaseId))
                TestBridge.CancelActiveRun();
            Save();
        }

        internal static void Resume()
        {
            if (Current?.status != "PAUSED" || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var detected = Detect();
            if (detected.target != Current.project.target || detected.profile != Current.project.profile ||
                detected.unity != Current.project.unity || detected.revision != Current.project.revision ||
                !detected.assetPaths.SequenceEqual(Current.project.assetPaths))
                throw new InvalidOperationException("The build configuration or asset list changed. Start a new run.");
            foreach (var item in Current.cases.Where(item => item.status == "CANCELLED"))
            {
                item.status = "PENDING";
                item.detail = null;
            }
            Current.status = "RUNNING";
            Current.pauseRequested = false;
            next = 0;
            SessionState.SetString(SessionKey, Current.id);
            Save();
        }

        static void Tick()
        {
            if (!Busy || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            try
            {
                if (next >= Current.cases.Count)
                {
                    Finish();
                    return;
                }
                var item = Current.cases[next];
                if (item.status == "RUNNING")
                {
                    if (TestBridge.ActiveRun?.workflowCaseId == item.id) return;
                    var records = TestRunHistory.Read(TestBridge.Output, out _);
                    var result = records.FirstOrDefault(record => record.workflowCaseId == item.id);
                    if (result != null) TestFinished(result);
                    else Complete(item, "BLOCKED", "Unity ended the test run without a verified result.");
                }
                if (Current.pauseRequested)
                {
                    Pause();
                    return;
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (TestBridge.ActiveRun != null || TestRunnerProgress.IsRunActive?.Invoke() == true) return;
                while (next < Current.cases.Count && Current.cases[next].status != "PENDING") next++;
                if (next == Current.cases.Count)
                {
                    Finish();
                    return;
                }
                item = Current.cases[next];
                Execute(item);
                if (item.status != "RUNNING") next++;
                if (EditorApplication.timeSinceStartup - lastSaved > 1 || item.status == "RUNNING") Save();
                else Changed?.Invoke();
            }
            catch (Exception exception)
            {
                Error = exception.Message;
                Current.status = "INTERRUPTED";
                Changed?.Invoke();
                Debug.LogWarning("LTA QA workflow stopped. " + exception.Message);
            }
        }

        static void Execute(QaWorkflowCase item)
        {
            item.started = Now();
            item.status = "RUNNING";
            try
            {
                if (item.module is Edit or Play)
                {
                    TestBridge.RunWorkflow(item.module == Edit ? TestMode.EditMode : TestMode.PlayMode,
                        item.assembly, item.testNames, item.id, item.module == Play ? item.path : null);
                    return;
                }
                if (item.module == Device && Current.action == "Run Full QA" &&
                    Current.cases.FirstOrDefault(scan => scan.path == item.path && (scan.module is SceneScan or PrefabScan)) is { } source &&
                    !source.findings.Any(finding => finding.code == "CANVAS_DISCOVERED"))
                {
                    Complete(item, source.status == "INCOMPLETE" ? "INCOMPLETE" : "NOT_APPLICABLE",
                        "The static scan did not discover a uGUI Canvas.");
                    return;
                }
                var scan = ScanRun.Execute(item.module, () => Scan(item));
                item.findings = scan.findings;
                item.executed = scan.assets;
                item.buildId = scan.buildId;
                item.artifactSha256 = scan.artifactSha256;
                var status = scan.executionStatus switch
                {
                    "BLOCKED" => "BLOCKED",
                    "INCOMPLETE" => "INCOMPLETE",
                    _ when item.module == Artifact && scan.findings.Count != 0 => "BLOCKED",
                    _ when scan.findings.Any(f => FindingFilter.Severity(f.code) == FindingSeverity.Error) => "FAIL",
                    _ when scan.findings.Any(f => FindingFilter.Severity(f.code) == FindingSeverity.Warning) => "REVIEW_REQUIRED",
                    _ when scan.assets == 0 => "NOT_APPLICABLE",
                    _ => "PASS"
                };
                Complete(item, status, scan.executionError ?? scan.kind);
            }
            catch (Exception exception) { Complete(item, "BLOCKED", exception.Message); }
        }

        static ScanReport Scan(QaWorkflowCase item) => item.module switch
        {
            SceneScan or PrefabScan => Diagnostics.Asset(item.path),
            Sdk => SdkInventory.All(),
            Native => ScanNative(),
            Device => Diagnostics.AssetViewports(item.path, Current.profiles),
            Production => ReleaseValidation.Inputs(EditorUserBuildSettings.selectedBuildTargetGroup),
            Artifact => ReleaseBuild.Verify(item.path, EditorUserBuildSettings.activeBuildTarget, ReleaseBuild.SourceRevision),
            _ => throw new ArgumentOutOfRangeException(nameof(item.module))
        };

        static void TestFinished(TestRunRecord report)
        {
            if (!Busy) return;
            var item = Current.cases.FirstOrDefault(candidate => candidate.id == report.workflowCaseId && candidate.status == "RUNNING");
            if (item == null) return;
            item.testReportId = report.runId;
            item.executed = report.passed + report.failed + report.inconclusive;
            item.testNames = report.failedTestNames?.ToArray();
            item.findings = report.failures.Select(message => new Finding("UNITY_TEST_FAILURE", item.assembly, message)).ToList();
            Complete(item, report.status,
                report.error ?? $"{report.passed} passed, {report.failed} failed, {report.skipped} skipped, {report.inconclusive} inconclusive.");
            Save();
        }

        static void Complete(QaWorkflowCase item, string status, string detail)
        {
            item.status = status;
            item.detail = detail;
            if (DateTimeOffset.TryParse(item.started, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var start))
                item.seconds = Math.Max(0, (DateTimeOffset.UtcNow - start).TotalSeconds);
        }

        static void Pause()
        {
            Current.status = "PAUSED";
            Current.pauseRequested = false;
            Save();
        }

        static void Finish()
        {
            Current.finished = Now();
            Current.status = "COMPLETED";
            SessionState.EraseString(SessionKey);
            Save();
        }

        static void Save()
        {
            Directory.CreateDirectory(Folder);
            ReportFile.Write(Latest, JsonUtility.ToJson(Current, true));
            if (!Busy) ReportFile.Write(Path.Combine(Folder, Current.id + ".json"), JsonUtility.ToJson(Current, true));
            lastSaved = EditorApplication.timeSinceStartup;
            Error = null;
            Changed?.Invoke();
        }

        internal static string Summarize(IEnumerable<QaWorkflowCase> items)
        {
            var statuses = items.Select(item => item.status).Distinct().ToArray();
            if (statuses.Length == 0) return "NOT_RUN";
            if (statuses.Length == 1) return statuses[0];
            if (statuses.Contains("RUNNING") || statuses.Contains("PENDING")) return "IN_PROGRESS";
            if (statuses.Contains("FAIL")) return "FAIL";
            if (statuses.Any(status => status is "BLOCKED" or "INCOMPLETE" or "NOT_RUN" or "CANCELLED")) return "INCOMPLETE";
            if (statuses.Contains("REVIEW_REQUIRED")) return "REVIEW_REQUIRED";
            return statuses.All(status => status is "PASS" or "NOT_APPLICABLE") ? "PASS" : "MIXED";
        }

        internal static string Export(string directory)
        {
            if (Current == null) throw new InvalidOperationException("Run QA before exporting.");
            var folder = Path.Combine(directory, "LtaQa-" + Current.id);
            Directory.CreateDirectory(folder);
            ReportFile.Write(Path.Combine(folder, "report.json"), JsonUtility.ToJson(Current, true));
            var markdown = new StringBuilder($"# LTA QA · {Current.action}\n\n");
            markdown.AppendLine($"{Current.project.product} · Unity {Current.project.unity} · {Current.project.target} · {Current.status}");
            if (!string.IsNullOrEmpty(Current.readinessDecision)) markdown.AppendLine($"\nProduction decision **{Current.readinessDecision}**");
            markdown.AppendLine("\n| Module | Status | Cases | Executed checks | Seconds |\n|---|---|---:|---:|---:|");
            foreach (var module in Current.cases.GroupBy(item => item.module))
                markdown.AppendLine($"| {module.Key} | {Summarize(module)} | {module.Count()} | {module.Sum(item => item.executed)} | {module.Sum(item => item.seconds):F1} |");
            ReportFile.Write(Path.Combine(folder, "report.md"), markdown.ToString());
            var records = TestRunHistory.Read(TestBridge.Output, out _);
            foreach (var item in Current.cases.Where(item => !string.IsNullOrEmpty(item.testReportId)))
            {
                var record = records.FirstOrDefault(value => value.runId == item.testReportId);
                if (record?.resultsSha256 == null) continue;
                var source = Path.Combine(TestRunHistory.RunPath(TestBridge.Output, record.runId), "results.xml");
                var destination = Path.Combine(folder, record.runId + ".xml");
                if (!File.Exists(destination)) File.Copy(source, destination);
            }
            return folder;
        }

        static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    }
}

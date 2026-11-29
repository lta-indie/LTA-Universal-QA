using System;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace LTA.UniversalQA
{
    [InitializeOnLoad]
    public static class TestBridge
    {
        public const string Output = "Library/LtaUniversalQA";
        internal static event Action HistoryChanged;
        internal static event Action ActiveRunChanged;
        internal static event Action<TestRunRecord> WorkflowRunFinished;
        internal static string HistoryError { get; private set; }
        internal static ActiveTestRun ActiveRun { get; private set; }
        internal static bool TracksProgress { get; }
        const string ActiveRunKey = "LTA.UniversalQA.ActiveTestRun";
        const string AdapterSceneKey = "LTA.UniversalQA.GameAdapterScenePath";
        static readonly TestRunnerApi Runner;

        static TestBridge()
        {
            Runner = ScriptableObject.CreateInstance<TestRunnerApi>();
            Runner.RegisterCallbacks(new Callback());
            TracksProgress = TestRunnerProgress.TrySubscribe(OnProgress);
            if (!TracksProgress)
            {
                SessionState.EraseString(ActiveRunKey);
                SessionState.EraseString(AdapterSceneKey);
            }
            var saved = SessionState.GetString(ActiveRunKey, "");
            if (saved.Length > 0) ActiveRun = JsonUtility.FromJson<ActiveTestRun>(saved);
        }

        public static void Run(TestMode mode, string category = null)
        {
            Start(new Filter
            {
                testMode = mode,
                categoryNames = category == null ? null : new[] { category }
            }, null, null);
        }

        internal static void DiscoverAssemblies(TestMode mode, Action<string[]> receive) =>
            Runner.RetrieveTestList(mode, list => receive(list.Children.Where(item => item.IsTestAssembly)
                .Select(item => item.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? item.Name[..^4] : item.Name)
                .Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray()));

        internal static void RunWorkflow(TestMode mode, string assembly, string[] testNames, string caseId, string adapterScene)
        {
            if (!TracksProgress || TestRunnerProgress.IsRunActive == null)
                throw new InvalidOperationException("This Test Framework version cannot track a workflow run.");
            if (ActiveRun != null || TestRunnerProgress.IsRunActive())
                throw new InvalidOperationException("Another Unity test run is active.");
            if (!Start(new Filter { testMode = mode, assemblyNames = new[] { assembly }, testNames = testNames }, caseId, adapterScene))
                throw new InvalidOperationException("Unity Test Framework did not return a run ID.");
        }

        static bool Start(Filter filter, string workflowCaseId, string adapterScene)
        {
            if (ActiveRun != null) return false;
            var guid = Runner.Execute(new ExecutionSettings(filter));
            if (!TracksProgress || string.IsNullOrEmpty(guid)) return false;
            ActiveRun = new ActiveTestRun
            {
                guid = guid, mode = filter.testMode.ToString(), category = filter.categoryNames?[0],
                startedAt = Now(), workflowCaseId = workflowCaseId
            };
            SaveActiveRun();
            if (!string.IsNullOrEmpty(adapterScene)) SessionState.SetString(AdapterSceneKey, adapterScene);
            ActiveRunChanged?.Invoke();
            return true;
        }

        internal static bool CancelActiveRun()
        {
            var run = ActiveRun;
            if (run == null || run.CancelRequested || !TestRunnerApi.CancelTestRun(run.guid)) return false;
            run.cancelRequestedAt = Now();
            SaveActiveRun();
            ActiveRunChanged?.Invoke();
            return true;
        }

        static void OnProgress(string guid, bool finished, float progress, string stage, string step)
        {
            var run = ActiveRun;
            if (run == null || run.guid != guid) return;
            if (finished)
            {
                ActiveRun = null;
                SessionState.EraseString(ActiveRunKey);
                SessionState.EraseString(AdapterSceneKey);
                if (run.CancelRequested)
                {
                    var report = Record(run.mode);
                    report.status = "CANCELLED";
                    report.frameworkRunId = run.guid;
                    report.category = run.category;
                    report.startedAt = run.startedAt;
                    report.cancelRequestedAt = run.cancelRequestedAt;
                    report.workflowCaseId = run.workflowCaseId;
                    report.durationSeconds = Math.Max(0, (DateTimeOffset.Parse(report.timestamp, CultureInfo.InvariantCulture) -
                        DateTimeOffset.Parse(run.startedAt, CultureInfo.InvariantCulture)).TotalSeconds);
                    Publish(report, null);
                }
            }
            else
            {
                if (run.Progress == progress && run.Stage == stage && run.Step == step) return;
                run.Progress = progress;
                run.Stage = stage;
                run.Step = step;
            }
            ActiveRunChanged?.Invoke();
        }

        static void SaveActiveRun() => SessionState.SetString(ActiveRunKey, JsonUtility.ToJson(ActiveRun));

        static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        static TestRunRecord Record(string mode) => new()
        {
            runId = Guid.NewGuid().ToString("N"),
            testMode = mode,
            timestamp = Now(),
            unityVersion = Application.unityVersion,
            hostOs = SystemInfo.operatingSystem,
            buildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
            sourceRevision = ReleaseBuild.SourceRevision,
        };

        static void Publish(TestRunRecord record, Action<string> writeResults)
        {
            try
            {
                TestRunHistory.Save(Output, record, writeResults);
                HistoryError = null;
            }
            catch (Exception error)
            {
                HistoryError = "Could not save the Unity test run. " + error.Message;
                Debug.LogWarning(HistoryError);
            }
            HistoryChanged?.Invoke();
            if (!string.IsNullOrEmpty(record.workflowCaseId))
            {
                if (!string.IsNullOrEmpty(HistoryError))
                {
                    record.status = "BLOCKED";
                    record.error = HistoryError;
                }
                WorkflowRunFinished?.Invoke(record);
            }
        }

        sealed class Callback : IErrorCallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                var report = Record(result.Test?.TestMode.ToString() ?? "Unknown");
                var tracked = ActiveRun;
                if (tracked != null && report.testMode == tracked.mode)
                {
                    if (tracked.CancelRequested) return;
                    report.workflowCaseId = tracked.workflowCaseId;
                    report.frameworkRunId = tracked.guid;
                    report.category = tracked.category;
                }
                report.passed = result.PassCount;
                report.failed = result.FailCount;
                report.skipped = result.SkipCount;
                report.inconclusive = result.InconclusiveCount;
                report.status = TestRunHistory.ResultStatus(report.passed, report.failed, report.skipped,
                    report.inconclusive, result.ResultState);
                report.startedAt = result.StartTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                report.durationSeconds = result.Duration;
                CollectFailures(result, report);
                Publish(report, path => TestRunnerApi.SaveResultToFile(result, path));
            }

            public void OnError(string message)
            {
                var tracked = ActiveRun;
                var report = Record(tracked?.mode ?? "Unknown");
                report.status = "BLOCKED";
                report.workflowCaseId = tracked?.workflowCaseId;
                report.frameworkRunId = tracked?.guid;
                report.error = string.IsNullOrWhiteSpace(message) ? "Unity Test Framework reported a startup error." : message;
                Publish(report, null);
            }

            static void CollectFailures(ITestResultAdaptor result, TestRunRecord report)
            {
                if (!result.HasChildren && result.TestStatus == TestStatus.Failed)
                {
                    report.failures.Add(result.FullName + ": " + result.Message);
                    report.failedTestNames.Add(result.FullName);
                }
                foreach (var child in result.Children) CollectFailures(child, report);
            }
        }

    }
}

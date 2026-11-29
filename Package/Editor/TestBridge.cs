using System;
using System.Collections.Generic;
using System.Globalization;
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
        internal static string HistoryError { get; private set; }
        internal static ActiveTestRun ActiveRun { get; private set; }
        internal static bool TracksProgress { get; }
        const string ActiveRunKey = "LTA.UniversalQA.ActiveTestRun";
        static readonly TestRunnerApi Runner;

        static TestBridge()
        {
            Runner = ScriptableObject.CreateInstance<TestRunnerApi>();
            Runner.RegisterCallbacks(new Callback());
            TracksProgress = TestRunnerProgress.TrySubscribe(OnProgress);
            if (!TracksProgress) SessionState.EraseString(ActiveRunKey);
            var saved = SessionState.GetString(ActiveRunKey, "");
            if (saved.Length > 0) ActiveRun = JsonUtility.FromJson<ActiveTestRun>(saved);
        }

        public static void Run(TestMode mode, string category = null)
        {
            if (ActiveRun != null) return;
            var guid = Runner.Execute(new ExecutionSettings(new Filter
            {
                testMode = mode,
                categoryNames = category == null ? null : new[] { category }
            }));
            if (!TracksProgress || string.IsNullOrEmpty(guid)) return;
            ActiveRun = new ActiveTestRun { guid = guid, mode = mode.ToString(), category = category, startedAt = Now() };
            SaveActiveRun();
            ActiveRunChanged?.Invoke();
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
                if (run.CancelRequested)
                {
                    var report = Record(run.mode);
                    report.status = "CANCELLED";
                    report.frameworkRunId = run.guid;
                    report.category = run.category;
                    report.startedAt = run.startedAt;
                    report.cancelRequestedAt = run.cancelRequestedAt;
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
        }

        sealed class Callback : IErrorCallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                var report = Record(result.Test?.TestMode.ToString() ?? "Unknown");
                report.passed = result.PassCount;
                report.failed = result.FailCount;
                report.skipped = result.SkipCount;
                report.inconclusive = result.InconclusiveCount;
                report.status = TestRunHistory.ResultStatus(report.passed, report.failed, report.skipped,
                    report.inconclusive, result.ResultState);
                report.startedAt = result.StartTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                report.durationSeconds = result.Duration;
                CollectFailures(result, report.failures);
                Publish(report, path => TestRunnerApi.SaveResultToFile(result, path));
            }

            public void OnError(string message)
            {
                var report = Record("Unknown");
                report.status = "BLOCKED";
                report.error = string.IsNullOrWhiteSpace(message) ? "Unity Test Framework reported a startup error." : message;
                Publish(report, null);
            }

            static void CollectFailures(ITestResultAdaptor result, List<string> failures)
            {
                if (!result.HasChildren && result.TestStatus == TestStatus.Failed)
                    failures.Add(result.FullName + ": " + result.Message);
                foreach (var child in result.Children) CollectFailures(child, failures);
            }
        }

    }
}

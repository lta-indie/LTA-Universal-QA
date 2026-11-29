using System;
using System.Reflection;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine.Events;

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class ActiveTestRun
    {
        public string guid, mode, category, startedAt, cancelRequestedAt, workflowCaseId;
        internal bool CancelRequested => !string.IsNullOrEmpty(cancelRequestedAt);
        internal float Progress { get; set; }
        internal string Stage { get; set; }
        internal string Step { get; set; }
    }

    internal sealed class TestRunnerProgress
    {
        internal static readonly Func<bool> IsRunActive = (Func<bool>)typeof(TestRunnerApi)
            .GetMethod("IsRunActive", BindingFlags.Static | BindingFlags.NonPublic)?.CreateDelegate(typeof(Func<bool>));

        readonly FieldInfo runGuid, hasFinished, progress, currentStage, currentStep;
        readonly Action<string, bool, float, string, string> notify;

        TestRunnerProgress(Type payload, Action<string, bool, float, string, string> notify)
        {
            this.notify = notify;
            runGuid = payload.GetField("RunGuid");
            hasFinished = payload.GetField("HasFinished");
            progress = payload.GetField("Progress");
            currentStage = payload.GetField("CurrentStageName");
            currentStep = payload.GetField("CurrentStepName");
        }

        // Test Framework 1.6 exposes global public callbacks, but only this event carries the run GUID.
        internal static bool TrySubscribe(Action<string, bool, float, string, string> notify)
        {
            var field = typeof(TestRunnerApi).GetField("runProgressChanged", BindingFlags.Static | BindingFlags.NonPublic);
            var source = field?.GetValue(null);
            var eventBase = field?.FieldType.BaseType;
            if (source == null || eventBase == null || !eventBase.IsGenericType ||
                eventBase.GetGenericTypeDefinition() != typeof(UnityEvent<>)) return false;

            var payload = eventBase.GetGenericArguments()[0];
            var adapter = new TestRunnerProgress(payload, notify);
            if (adapter.runGuid?.FieldType != typeof(string) || adapter.hasFinished?.FieldType != typeof(bool) ||
                adapter.progress?.FieldType != typeof(float) || adapter.currentStage?.FieldType != typeof(string) ||
                adapter.currentStep?.FieldType != typeof(string)) return false;

            var actionType = typeof(UnityAction<>).MakeGenericType(payload);
            var method = typeof(TestRunnerProgress).GetMethod(nameof(Forward), BindingFlags.Instance | BindingFlags.NonPublic);
            var listener = Delegate.CreateDelegate(actionType, adapter, method, false);
            var addListener = eventBase.GetMethod(nameof(UnityEvent<object>.AddListener), new[] { actionType });
            if (listener == null || addListener == null) return false;
            addListener.Invoke(source, new object[] { listener });
            return true;
        }

        void Forward(object payload) => notify((string)runGuid.GetValue(payload), (bool)hasFinished.GetValue(payload),
            (float)progress.GetValue(payload), (string)currentStage.GetValue(payload), (string)currentStep.GetValue(payload));
    }
}

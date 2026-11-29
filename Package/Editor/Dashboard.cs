using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.Profiling;

namespace LTA.UniversalQA
{
    public sealed class Dashboard : EditorWindow
    {
        const string ApplePath = "Packages/com.lta.universal-qa/DeviceProfiles/apple-devices.json";
        const int FindingsPerPage = 50;
        static readonly string[] TestStatuses = { "All", "PASS", "FAIL", "INCOMPLETE", "NOT_RUN", "BLOCKED", "CANCELLED" };
        static readonly string[] TestModes = { "All", "EditMode", "PlayMode", "Unknown" };
        [Serializable] sealed class AppleCatalog { public AppleDevice[] devices; }
        [Serializable] sealed class AppleDevice { public string name, family; public string[] identifiers; }
        DeviceViewport[] profiles = Array.Empty<DeviceViewport>();
        AppleDevice[] apple = Array.Empty<AppleDevice>();
        string deviceFilter = "";
        bool showDevices;
        int index;
        Vector2 scroll;
        ScanReport report;
        [SerializeField] FindingSeverity findingSeverity;
        [SerializeField] string findingCode, findingQuery;
        string[] findingCodes = Array.Empty<string>();
        Finding[] visibleFindings = Array.Empty<Finding>();
        int findingPage;
        string scanSaveError;
        string notice = "";
        string width = "1280", height = "720", hinge = "0";
        string left = "0", top = "0", right = "0", bottom = "0";
        [SerializeField] bool showTestHistory = true;
        [SerializeField] int testStatusFilter, testModeFilter;
        [SerializeField] string selectedTestRun;
        TestRunRecord[] testRuns = Array.Empty<TestRunRecord>();
        int ignoredTestRuns;
        string historyReadError;

        [MenuItem("Tools/LTA Universal QA/Dashboard")]
        public static void Open() => GetWindow<Dashboard>("LTA Universal QA");

        internal static void ReviewWorkflow(ScanReport results)
        {
            var window = GetWindow<Dashboard>("LTA Universal QA");
            window.report = results;
            window.findingCodes = FindingFilter.Codes(results.findings);
            window.findingCode = "";
            window.findingQuery = "";
            window.findingSeverity = FindingSeverity.All;
            window.findingPage = 0;
            window.scanSaveError = null;
            window.RefreshFindings();
            window.scroll.y = 100000;
            window.Repaint();
        }

        void OnEnable()
        {
            profiles = QaWorkflowPlan.Profiles();
            var hardware = AssetDatabase.LoadAssetAtPath<TextAsset>(ApplePath);
            if (hardware) apple = JsonUtility.FromJson<AppleCatalog>(hardware.text).devices;
            TestBridge.HistoryChanged += RefreshTestHistory;
            TestBridge.ActiveRunChanged += Repaint;
            RefreshTestHistory();
        }

        void OnDisable()
        {
            TestBridge.HistoryChanged -= RefreshTestHistory;
            TestBridge.ActiveRunChanged -= Repaint;
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (GUILayout.Button("Open One-Click QA Workflow")) QaWorkflowWindow.Open();
            EditorGUILayout.LabelField("Project and assets", EditorStyles.boldLabel);
            if (GUILayout.Button("Scan scenes and prefabs")) Execute("Scan scenes and prefabs", Diagnostics.Project);
            if (GUILayout.Button("Audit Ads SDK inventory")) Execute("Audit Ads SDK inventory", SdkInventory.Ads);
            if (GUILayout.Button("Audit installed SDKs")) Execute("Audit installed SDKs", SdkInventory.All);
            using (new EditorGUI.DisabledScope(Selection.activeObject is not SceneAsset))
                if (GUILayout.Button("Scan selected scene")) Execute("Scan selected scene", () => Diagnostics.Scene(AssetDatabase.GetAssetPath(Selection.activeObject)));
            using (new EditorGUI.DisabledScope(!Selection.activeGameObject))
                if (GUILayout.Button("Scan selected hierarchy")) Execute("Scan selected hierarchy", () =>
                {
                    var result = new ScanReport { kind = "selected-hierarchy", assets = 1 };
                    Diagnostics.Inspect(Selection.activeGameObject, Selection.activeGameObject.name, result.findings);
                    return result;
                });

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Device catalog and viewport simulation", EditorStyles.boldLabel);
            if (GUILayout.Button("Open device registry")) DeviceRegistryWindow.Open();
            showDevices = EditorGUILayout.Foldout(showDevices, $"Apple device catalog ({apple.Length} entries)", true);
            if (showDevices)
            {
                deviceFilter = EditorGUILayout.TextField("Filter model or identifier", deviceFilter);
                var found = apple.Where(entry => (entry.name + " " + string.Join(" ", entry.identifiers))
                    .IndexOf(deviceFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                foreach (var entry in found.Take(25))
                    EditorGUILayout.LabelField(entry.name, string.Join(", ", entry.identifiers));
                EditorGUILayout.LabelField($"{found.Length} matches · showing up to 25 · catalog identification only");
            }
            var canvas = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<Canvas>() : null;
            if (profiles.Length > 0)
            {
                index = EditorGUILayout.Popup(index, Array.ConvertAll(profiles, item => item.name));
                EditorGUILayout.LabelField($"{profiles[index].width} × {profiles[index].height} · {profiles[index].coverage}");
                using (new EditorGUI.DisabledScope(!canvas))
                {
                    if (GUILayout.Button("Validate selected canvas on profile"))
                        Execute("Validate selected canvas on profile", () => Diagnostics.Viewport((RectTransform)canvas.transform, profiles[index]));
                    if (GUILayout.Button("Validate selected canvas on all profiles")) Execute("Validate selected canvas on all profiles", () =>
                    {
                        var result = new ScanReport { kind = "simulated-editor-viewport-matrix" };
                        foreach (var profile in profiles)
                        {
                            var scan = Diagnostics.Viewport((RectTransform)canvas.transform, profile);
                            result.assets += scan.assets;
                            foreach (var item in scan.findings)
                            {
                                item.location = profile.name + " / " + item.location;
                                result.findings.Add(item);
                            }
                        }
                        return result;
                    });
                }
            }
            width = EditorGUILayout.TextField("Width", width);
            height = EditorGUILayout.TextField("Height", height);
            left = EditorGUILayout.TextField("Safe left", left);
            top = EditorGUILayout.TextField("Safe top", top);
            right = EditorGUILayout.TextField("Safe right", right);
            bottom = EditorGUILayout.TextField("Safe bottom", bottom);
            hinge = EditorGUILayout.TextField("Centered vertical hinge width", hinge);
            using (new EditorGUI.DisabledScope(!canvas))
                if (GUILayout.Button("Validate selected canvas on custom viewport")) Execute("Validate selected canvas on custom viewport", () =>
                {
                    var w = int.Parse(width); var h = int.Parse(height); var split = int.Parse(hinge);
                    var l = int.Parse(left); var t = int.Parse(top); var r = int.Parse(right); var b = int.Parse(bottom);
                    if (w < 1 || h < 1 || split < 0 || split >= w || l < 0 || t < 0 || r < 0 || b < 0 || l + r >= w || t + b >= h)
                        throw new ArgumentException("Viewport, hinge and safe area must leave positive drawing space.");
                    return Diagnostics.Viewport((RectTransform)canvas.transform, new DeviceViewport
                    {
                        name = "Custom", width = w, height = h, left = l, top = t, right = r, bottom = b,
                        hinges = split == 0 ? Array.Empty<ViewportHinge>() : new[] {
                            new ViewportHinge { name = "Centered hinge", x = (w - split) / 2, width = split, height = h }
                        }
                    });
                });

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Gameplay, performance and reports", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(TestBridge.ActiveRun != null))
            {
                if (GUILayout.Button("Run Unity EditMode tests")) TestBridge.Run(TestMode.EditMode);
                if (GUILayout.Button("Run Unity PlayMode tests")) TestBridge.Run(TestMode.PlayMode);
                if (GUILayout.Button("Run visual regression PlayMode suite")) TestBridge.Run(TestMode.PlayMode, "LTA.Visual");
                if (GUILayout.Button("Run performance PlayMode fixture")) TestBridge.Run(TestMode.PlayMode, "LTA.Performance");
                if (GUILayout.Button("Run input PlayMode fixtures")) TestBridge.Run(TestMode.PlayMode, "LTA.Input");
                if (GUILayout.Button("Run ad callback policy fixtures")) TestBridge.Run(TestMode.PlayMode, "LTA.Ads");
            }
            DrawActiveTestRun();
            DrawTestHistory();
            if (GUILayout.Button("View visual regression screenshots")) VisualReportWindow.Open();
            if (GUILayout.Button("Preview UI repair")) UiRepairWindow.Open();
            if (GUILayout.Button("View performance samples")) PerformanceWindow.Open();
            if (GUILayout.Button("Read Unity memory counters"))
                notice = $"Editor process · allocated {Profiler.GetTotalAllocatedMemoryLong():N0} bytes · reserved {Profiler.GetTotalReservedMemoryLong():N0} bytes";
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                if (GUILayout.Button("Capture current Game view"))
                {
                    Directory.CreateDirectory(TestBridge.Output);
                    var file = TestBridge.Output + "/game-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".png";
                    ScreenCapture.CaptureScreenshot(file);
                    notice = "Screenshot queued at " + file;
                }
            if (GUILayout.Button("Open latest test report"))
            {
                var file = TestBridge.Output + "/test-results.json";
                if (File.Exists(file)) EditorUtility.RevealInFinder(Path.GetFullPath(file));
                else notice = "NOT_RUN · No result has been recorded.";
            }
            if (GUILayout.Button("Open latest runtime sample"))
            {
                var file = TestBridge.Output + "/runtime-sample.json";
                if (File.Exists(file)) EditorUtility.RevealInFinder(Path.GetFullPath(file));
                else notice = "NOT_RUN · Run the package PlayMode suite with LTA_QA_RUNTIME enabled.";
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Production build and release checks", EditorStyles.boldLabel);
            if (GUILayout.Button("Check enabled build inputs"))
                Execute("Check enabled build inputs", () => ReleaseValidation.Inputs(EditorUserBuildSettings.selectedBuildTargetGroup));
            if (GUILayout.Button("Inspect built archive"))
            {
                var file = EditorUtility.OpenFilePanel("Select player archive", "", "");
                if (file.Length > 0) Execute("Inspect built archive", () => ReleaseValidation.Artifact(file));
            }
            if (GUILayout.Button("Inspect player output folder"))
            {
                var path = EditorUtility.OpenFolderPanel("Select player output", "", "");
                if (path.Length > 0) Execute("Inspect player output folder", () => ReleaseValidation.Artifact(path));
            }
            if (GUILayout.Button("Verify recorded Windows build isolation"))
            {
                var path = EditorUtility.OpenFolderPanel("Select player output", "", "");
                if (path.Length > 0) Execute("Verify recorded Windows build isolation",
                    () => ReleaseBuild.Verify(path, EditorUserBuildSettings.activeBuildTarget, ReleaseBuild.SourceRevision));
            }
            if (GUILayout.Button("Verify recorded Android build isolation"))
            {
                var path = EditorUtility.OpenFilePanel("Select APK or AAB", "", "");
                if (path.Length > 0) Execute("Verify recorded Android build isolation",
                    () => ReleaseBuild.Verify(path, EditorUserBuildSettings.activeBuildTarget, ReleaseBuild.SourceRevision));
            }
            if (notice.Length > 0) EditorGUILayout.HelpBox(notice, MessageType.Info);
            if (report != null) DrawScanResult();
            EditorGUILayout.EndScrollView();
        }

        void DrawFinding(Finding item)
        {
            EditorGUILayout.LabelField($"{FindingFilter.Severity(item.code)} · {item.code} · {item.location}\n{item.detail}",
                EditorStyles.wordWrappedLabel);
            if (item.target == null) return;
            using var actions = new EditorGUILayout.HorizontalScope();
            if (FindingNavigation.HasObject(item.target) && GUILayout.Button("Select GameObject", GUILayout.ExpandWidth(false)))
                NavigateFinding(() => FindingNavigation.SelectObject(item.target));
            if (FindingNavigation.HasAsset(item.target) && GUILayout.Button("Select asset", GUILayout.ExpandWidth(false)))
                NavigateFinding(() => FindingNavigation.SelectAsset(item.target));
        }

        void DrawScanResult()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(report.operation, EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Scan execution {report.executionStatus} · {report.kind} · {report.assets} inspected",
                EditorStyles.wordWrappedLabel);
            if (report.executionStatus == "BLOCKED")
                EditorGUILayout.HelpBox(report.executionError, MessageType.Error);
            else if (report.executionStatus == "INCOMPLETE")
                EditorGUILayout.HelpBox("Some assets could not be scanned. Check the error findings.", MessageType.Warning);
            if (!string.IsNullOrEmpty(scanSaveError))
                EditorGUILayout.HelpBox(scanSaveError, MessageType.Warning);
            if (!string.IsNullOrEmpty(report.runId))
                RevealEvidence("Reveal scan JSON", ScanRun.ArchivePath(TestBridge.Output, report.runId));
            if (report.findings.Count == 0)
            {
                if (report.executionStatus != "BLOCKED") EditorGUILayout.LabelField("No findings in this report.");
                return;
            }

            EditorGUI.BeginChangeCheck();
            findingSeverity = (FindingSeverity)EditorGUILayout.EnumPopup("Severity", findingSeverity);
            var index = Mathf.Max(0, Array.IndexOf(findingCodes, findingCode));
            var selected = EditorGUILayout.Popup("Code", index, findingCodes);
            findingCode = selected > 0 ? findingCodes[selected] : null;
            findingQuery = EditorGUILayout.TextField("Search findings", findingQuery ?? "");
            if (EditorGUI.EndChangeCheck()) RefreshFindings();

            EditorGUILayout.LabelField($"{visibleFindings.Length} of {report.findings.Count} findings match");
            if (visibleFindings.Length == 0)
            {
                EditorGUILayout.LabelField("No findings match these filters.");
                return;
            }

            var pages = (visibleFindings.Length - 1) / FindingsPerPage + 1;
            if (pages > 1)
            {
                using var navigation = new EditorGUILayout.HorizontalScope();
                using (new EditorGUI.DisabledScope(findingPage == 0))
                    if (GUILayout.Button("Previous")) findingPage--;
                GUILayout.Label($"Page {findingPage + 1} of {pages}");
                using (new EditorGUI.DisabledScope(findingPage == pages - 1))
                    if (GUILayout.Button("Next")) findingPage++;
            }
            foreach (var item in visibleFindings.Skip(findingPage * FindingsPerPage).Take(FindingsPerPage)) DrawFinding(item);
        }

        void RefreshFindings()
        {
            visibleFindings = FindingFilter.Apply(report.findings, findingSeverity, findingCode, findingQuery);
            findingPage = 0;
        }

        void NavigateFinding(Func<string> select)
        {
            try { notice = select() ?? ""; }
            catch (Exception error) { notice = error.Message; }
        }

        void DrawActiveTestRun()
        {
            if (!TestBridge.TracksProgress)
            {
                EditorGUILayout.HelpBox("Use Unity Test Runner to view progress or cancel tests with this Test Framework version.",
                    MessageType.Info);
                return;
            }
            var run = TestBridge.ActiveRun;
            if (run == null) return;

            var label = string.IsNullOrEmpty(run.category) ? run.mode : $"{run.mode} ({run.category})";
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            var state = run.CancelRequested ? "Cancelling…" : string.IsNullOrEmpty(run.Stage) ? "Preparing tests…" : run.Stage;
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), Mathf.Clamp01(run.Progress), state);
            if (!run.CancelRequested && !string.IsNullOrWhiteSpace(run.Step))
                EditorGUILayout.LabelField(run.Step, EditorStyles.wordWrappedLabel);
            using (new EditorGUI.DisabledScope(run.CancelRequested))
            {
                if (GUILayout.Button("Cancel current test run")) TestBridge.CancelActiveRun();
            }
        }

        void RefreshTestHistory()
        {
            try
            {
                testRuns = TestRunHistory.Read(TestBridge.Output, out ignoredTestRuns);
                historyReadError = null;
            }
            catch (Exception error)
            {
                testRuns = Array.Empty<TestRunRecord>();
                ignoredTestRuns = 0;
                historyReadError = error.Message;
            }
            Repaint();
        }

        void DrawTestHistory()
        {
            showTestHistory = EditorGUILayout.Foldout(showTestHistory, $"Test run history ({testRuns.Length})", true);
            if (!showTestHistory) return;
            if (GUILayout.Button("Refresh test history")) RefreshTestHistory();
            if (!string.IsNullOrEmpty(TestBridge.HistoryError))
                EditorGUILayout.HelpBox(TestBridge.HistoryError, MessageType.Warning);
            if (!string.IsNullOrEmpty(historyReadError))
                EditorGUILayout.HelpBox(historyReadError, MessageType.Warning);
            if (ignoredTestRuns > 0)
                EditorGUILayout.HelpBox($"{ignoredTestRuns} saved run(s) have missing or invalid evidence.", MessageType.Warning);
            if (testRuns.Length == 0)
            {
                EditorGUILayout.LabelField("No saved test runs.");
                return;
            }
            testStatusFilter = EditorGUILayout.Popup("Result", testStatusFilter, TestStatuses);
            testModeFilter = EditorGUILayout.Popup("Mode", testModeFilter, TestModes);
            var runs = testRuns.Where(run =>
                (testStatusFilter == 0 || run.status == TestStatuses[testStatusFilter]) &&
                (testModeFilter == 0 || run.testMode == TestModes[testModeFilter])).ToArray();
            if (runs.Length == 0)
            {
                EditorGUILayout.LabelField("No test runs match these filters.");
                return;
            }
            var index = Mathf.Max(0, Array.FindIndex(runs, run => run.runId == selectedTestRun));
            var options = Array.ConvertAll(runs, run =>
                $"{DateTimeOffset.Parse(run.timestamp).ToLocalTime():yyyy-MM-dd HH:mm:ss} · {run.testMode} · {run.status}");
            var selected = runs[EditorGUILayout.Popup("Run", index, options)];
            selectedTestRun = selected.runId;
            if (selected.status == "CANCELLED")
                EditorGUILayout.HelpBox("Unity finished cleaning up this cancelled run. See the run JSON for cancellation details.",
                    MessageType.Info);
            else
                EditorGUILayout.LabelField($"{selected.passed} passed · {selected.failed} failed · {selected.skipped} skipped · {selected.inconclusive} inconclusive",
                    EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"Unity {selected.unityVersion} · {selected.buildTarget}", EditorStyles.wordWrappedLabel);
            if (!string.IsNullOrEmpty(selected.error))
                EditorGUILayout.HelpBox(selected.error, MessageType.Warning);
            foreach (var failure in selected.failures ?? Enumerable.Empty<string>())
                EditorGUILayout.LabelField(failure, EditorStyles.wordWrappedLabel);

            var folder = TestRunHistory.RunPath(TestBridge.Output, selected.runId);
            RevealEvidence("Reveal run JSON", Path.Combine(folder, "report.json"));
            RevealEvidence("Reveal NUnit XML", Path.Combine(folder, "results.xml"));
        }

        static void RevealEvidence(string label, string file)
        {
            using (new EditorGUI.DisabledScope(!File.Exists(file)))
                if (GUILayout.Button(label)) EditorUtility.RevealInFinder(file);
        }

        internal void Execute(string operation, Func<ScanReport> action)
        {
            report = ScanRun.Execute(operation, action);
            findingCodes = new[] { "All codes" }.Concat(FindingFilter.Codes(report.findings)).ToArray();
            if (Array.IndexOf(findingCodes, findingCode) < 1) findingCode = null;
            RefreshFindings();
            notice = "";
            scanSaveError = null;
            try
            {
                ScanRun.Save(TestBridge.Output, report);
            }
            catch (Exception error) { scanSaveError = "Could not save the scan report. " + error.Message; }
        }
    }
}

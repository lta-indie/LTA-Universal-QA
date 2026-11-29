using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.UI;
using static LTA.UniversalQA.QaWorkflowPlan;

namespace LTA.UniversalQA
{
    internal sealed class QaWorkflowWindow : EditorWindow
    {
        QaProjectConfiguration project;
        QaProjectSettings settings;
        string notice, artifact;
        string[] editAssemblies = Array.Empty<string>(), playAssemblies = Array.Empty<string>();
        bool showSetup, showDevices, showAdapter;
        Vector2 scroll;

        [MenuItem("Tools/LTA/Universal QA Framework")]
        internal static void Open() => GetWindow<QaWorkflowWindow>("Universal QA");

        void OnEnable()
        {
            QaWorkflow.Changed += Repaint;
            Run(() =>
            {
                settings = QaProjectSettings.Load();
                project = Detect();
                showSetup = !settings.initialized;
                settings.devices ??= Array.Empty<string>();
                if (!settings.initialized && settings.devices.Length == 0)
                    settings.devices = Profiles().Where(profile =>
                        profile.name is "Android phone portrait" or "Android handheld landscape").Select(profile => profile.name).ToArray();
            });
        }

        void OnDisable() => QaWorkflow.Changed -= Repaint;

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("LTA Universal QA", EditorStyles.boldLabel);
            if (project != null)
                EditorGUILayout.LabelField($"{project.product} · Unity {project.unity} · {project.target} · {project.profile}", EditorStyles.wordWrappedLabel);
            if (!string.IsNullOrEmpty(notice ?? QaWorkflow.Error))
                EditorGUILayout.HelpBox(notice ?? QaWorkflow.Error, MessageType.Info);
            if (settings == null)
            {
                EditorGUILayout.EndScrollView();
                return;
            }
            using (new EditorGUI.DisabledScope(QaWorkflow.Busy || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                showSetup = EditorGUILayout.Foldout(showSetup, "Setup Wizard", true);
                if (showSetup) DrawSetup();
                showAdapter = EditorGUILayout.Foldout(showAdapter, "Game Adapter Wizard", true);
                if (showAdapter) DrawAdapter();
                using (new EditorGUI.DisabledScope(!settings.initialized))
                {
                    DrawDevicePicker();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        WorkflowButton("Run Full QA");
                        WorkflowButton("Scan Only");
                        WorkflowButton("Test Selected Devices");
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Review Issues")) Run(Review);
                        if (GUILayout.Button("Preview Fixes")) Run(Preview);
                        if (GUILayout.Button("Apply Approved Fixes")) Run(UiRepairWindow.ApplyReviewed);
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(!QaWorkflow.CanRetest))
                            if (GUILayout.Button("Retest Failed Cases")) Run(() => QaWorkflow.Repeat(true));
                        using (new EditorGUI.DisabledScope(!QaWorkflow.CanRetry))
                            if (GUILayout.Button("Retry Incomplete Modules")) Run(() => QaWorkflow.Repeat(false));
                        if (GUILayout.Button("Export Reports")) Run(Export);
                    }
                    DrawProduction();
                }
            }
            DrawProgress();
            EditorGUILayout.EndScrollView();
        }

        void DrawSetup()
        {
            if (project == null) return;
            EditorGUILayout.LabelField($"{project.scenes} scenes · {project.prefabs} prefabs · {project.packages.Length} packages · {project.pluginImporters} native importers");
            EditorGUILayout.LabelField($"{project.backend} · {project.orientation} · {project.colorSpace} · {project.buildScenes.Length} enabled build scenes");
            EditorGUILayout.LabelField("Static modules", "Scene, prefab, UI, SDK and native inventory");
            settings.editAssembly = AssemblyPicker("EditMode test assembly", settings.editAssembly, editAssemblies);
            if (GUILayout.Button("Find EditMode test assemblies")) Run(() => FindTests(TestMode.EditMode));
            if (!project.packageTestsEnabled && settings.editAssembly == QaProjectSettings.PackageEditAssembly)
                EditorGUILayout.HelpBox("Package tests need com.lta.universal-qa in the manifest's testables list. Static modules are ready now.", MessageType.Info);
            if (GUILayout.Button(settings.initialized ? "Save Setup and Refresh Detection" : "Initialize Project"))
                Run(() => { settings.Initialize(); project = Detect(); showSetup = false; });
        }

        void DrawDevicePicker()
        {
            showDevices = EditorGUILayout.Foldout(showDevices, $"Viewport profiles ({settings.devices.Length} selected)", true);
            if (!showDevices) return;
            EditorGUILayout.HelpBox("Viewport profiles run uGUI layout simulation in the Editor.", MessageType.Info);
            using var check = new EditorGUI.ChangeCheckScope();
            var chosen = Profiles().Where(profile =>
                EditorGUILayout.ToggleLeft($"{profile.name} · {profile.width} × {profile.height}", settings.devices.Contains(profile.name)))
                .Select(profile => profile.name).ToArray();
            if (check.changed) Run(() => { settings.devices = chosen; settings.Save(); });
        }

        void DrawAdapter()
        {
            EditorGUILayout.HelpBox("Select an isolated QA scene and a PlayMode test assembly for runtime UI or gameplay. QA runtime code can read QaGameAdapterContext.ScenePath and use IQaScreenScenario for rendered UI checks.", MessageType.Info);
            var path = string.IsNullOrEmpty(settings.adapterSceneGuid) ? null : AssetDatabase.GUIDToAssetPath(settings.adapterSceneGuid);
            var scene = path == null ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            var selected = (SceneAsset)EditorGUILayout.ObjectField("QA scenario scene", scene, typeof(SceneAsset), false);
            if (scene != selected) settings.adapterSceneGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(selected));
            settings.playAssembly = AssemblyPicker("PlayMode test assembly", settings.playAssembly, playAssemblies);
            if (GUILayout.Button("Find PlayMode test assemblies")) Run(() => FindTests(TestMode.PlayMode));
            settings.enablePlayMode = EditorGUILayout.ToggleLeft("Enable PlayMode for ad-disabled, sandbox-only QA scenarios", settings.enablePlayMode);
            if (GUILayout.Button("Save Game Adapter")) Run(() =>
            {
                if (settings.enablePlayMode && (!selected || string.IsNullOrWhiteSpace(settings.playAssembly)))
                    throw new InvalidOperationException("Provide a QA scene and test assembly.");
                settings.Save();
                notice = "Game adapter settings saved.";
            });
        }

        static string AssemblyPicker(string label, string current, string[] assemblies)
        {
            if (assemblies.Length == 0) return EditorGUILayout.TextField(label, current ?? "");
            var options = new[] { current ?? "" }.Concat(assemblies).Distinct().ToArray();
            return options[EditorGUILayout.Popup(label, 0, options)];
        }

        void FindTests(TestMode mode)
        {
            TestBridge.DiscoverAssemblies(mode, names =>
            {
                if (!this) return;
                if (mode == TestMode.EditMode) editAssemblies = names;
                else playAssemblies = names;
                notice = names.Length == 0 ? $"No {mode} test assembly discovered." : $"Discovered {names.Length} {mode} test assemblies.";
                Repaint();
            });
        }

        void WorkflowButton(string label)
        {
            if (GUILayout.Button(label)) Run(() => QaWorkflow.Start(label, settings));
        }

        void DrawProduction()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select Build Folder"))
                    artifact = EditorUtility.OpenFolderPanel("Select a built Windows player", "", "");
                if (GUILayout.Button("Select APK or AAB"))
                    artifact = EditorUtility.OpenFilePanelWithFilters("Select a built Android player", "", new[] { "Android player", "apk,aab" });
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(artifact)))
                    if (GUILayout.Button("Clear Build")) artifact = null;
            }
            if (!string.IsNullOrEmpty(artifact)) EditorGUILayout.LabelField(artifact, EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("Validate Production Readiness"))
                Run(() => QaWorkflow.Start("Validate Production Readiness", settings, artifact));
        }

        void DrawProgress()
        {
            var run = QaWorkflow.Current;
            if (run == null) return;
            var done = run.cases.Count(item => item.status is not ("PENDING" or "RUNNING"));
            var duration = (DateTimeOffset.Parse(run.finished ?? DateTimeOffset.UtcNow.ToString("O")) - DateTimeOffset.Parse(run.started)).TotalSeconds;
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), (float)done / run.cases.Count,
                $"{run.action} · {run.status} · {done}/{run.cases.Count} · {duration:F1}s");
            if (QaWorkflow.Busy)
            {
                if (GUILayout.Button(run.pauseRequested ? "Cancelling…" : "Cancel") && !run.pauseRequested) Run(QaWorkflow.Cancel);
                if (TestBridge.ActiveRun is { } test)
                    EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), test.Progress, $"{test.Stage} · {test.Step}");
                Repaint();
            }
            if (run.status == "PAUSED" && GUILayout.Button("Resume")) Run(QaWorkflow.Resume);
            if (run.action == "Validate Production Readiness")
                EditorGUILayout.HelpBox($"{run.readinessDecision} · Approve candidate-bound evidence in the release workflow.", MessageType.Info);
            foreach (var module in run.cases.GroupBy(item => item.module))
            {
                EditorGUILayout.LabelField(module.Key, $"{QaWorkflow.Summarize(module)} · {module.Sum(item => item.executed)} checks · {module.Sum(item => item.seconds):F1}s");
                var detail = module.FirstOrDefault(item => item.status is "BLOCKED" or "MANUAL_REQUIRED" or "NOT_CONFIGURED" or "RUNNING");
                if (detail?.detail != null) EditorGUILayout.LabelField(detail.detail, EditorStyles.wordWrappedLabel);
            }
        }

        static void Review()
        {
            var run = QaWorkflow.Current ?? throw new InvalidOperationException("Run QA before reviewing issues.");
            Dashboard.ReviewWorkflow(new ScanReport
            {
                kind = "one-click-workflow", operation = run.action, executionStatus = run.status,
                assets = run.cases.Sum(item => item.executed), startedAt = run.started, finishedAt = run.finished,
                findings = run.cases.SelectMany(item => item.findings).Where(finding => FindingFilter.Severity(finding.code) != FindingSeverity.Info).ToList()
            });
        }

        static void Preview()
        {
            var suggested = QaWorkflow.Current?.cases
                .Where(item => item.module == PrefabScan && item.findings.Any(finding => finding.code == "UI_SCALER_INVALID_REFERENCE"))
                .Select(item => AssetDatabase.LoadAssetAtPath<GameObject>(item.path))
                .FirstOrDefault(prefab => prefab && PrefabUiRepair.HasInvalidResolution(prefab.GetComponent<CanvasScaler>()));
            UiRepairWindow.Open(suggested);
        }

        static void Export()
        {
            var folder = EditorUtility.OpenFolderPanel("Export QA reports", "", "");
            if (!string.IsNullOrEmpty(folder)) EditorUtility.RevealInFinder(QaWorkflow.Export(folder));
        }

        void Run(Action operation)
        {
            notice = null;
            try { operation(); }
            catch (Exception error) { notice = error.Message; }
        }
    }
}

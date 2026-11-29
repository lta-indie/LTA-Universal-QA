// Copy into an Editor assembly named LTA.UniversalQA.Sandbox.EditMode.Tests in a disposable UPM project.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA
{
    [InitializeOnLoad]
    public static class OneClickSmoke
    {
        static int stage;
        static double deadline;
        static QaProjectSettings settings;
        static bool miniHero;
        static string output;
        static string repairSource, repairCandidate;
        const string AdapterProofKey = "LTA.UniversalQA.AdapterSmokeScene";

        static OneClickSmoke()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(AdapterProofKey, "")))
                EditorApplication.update += CheckAdapter;
        }

        public static void RunAdapter()
        {
            try
            {
                Require(QaWorkflowPlan.Detect().product == "clean", "Run the adapter fixture only in the clean QA project.");
                var path = "Assets/LtaQaAdapter-" + Guid.NewGuid().ToString("N") + ".unity";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var canvas = new GameObject("Runtime QA Canvas", typeof(RectTransform), typeof(Canvas));
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvas, scene);
                Require(EditorSceneManager.SaveScene(scene, path), "Could not save the QA fixture scene.");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                settings = QaProjectSettings.Load();
                settings.enablePlayMode = true;
                settings.playAssembly = "LTA.UniversalQA.Workflow.PlayMode.Proof";
                settings.adapterSceneGuid = AssetDatabase.AssetPathToGUID(path);
                settings.Initialize();
                QaWorkflow.Start("Run Full QA", settings);
                SessionState.SetString(AdapterProofKey, path);
                EditorApplication.update += CheckAdapter;
            }
            catch (Exception error) { Exit(error); }
        }

        static void CheckAdapter()
        {
            if (QaWorkflow.Busy || EditorApplication.isPlayingOrWillChangePlaymode) return;
            try
            {
                var run = QaWorkflow.Current;
                Require(run?.status == "COMPLETED", "Adapter workflow did not complete.");
                var play = run.cases.Single(item => item.module == QaWorkflowPlan.Play);
                Require(play.status == "PASS" && play.executed == 1, $"Adapter PlayMode {play.status} · {play.detail}");
                var folder = QaWorkflow.Export(Path.GetFullPath("Library/LtaUniversalQA/smoke-export"));
                Require(Directory.GetFiles(folder, "*.xml").Length == 2, "Expected both EditMode and PlayMode NUnit XML.");
                Debug.Log("LTA adapter PlayMode smoke passed. " + folder);
                Exit(null);
            }
            catch (Exception error) { Exit(error); }
        }

        public static void Run()
        {
            try
            {
                var project = QaWorkflowPlan.Detect();
                miniHero = project.product == "Mini Hero Adventure";
                Require(project.packageTestsEnabled, "The UPM project must enable package testables.");
                Require(!project.runtimeDefine, "This workflow proof runs without a QA player define.");
                if (miniHero)
                {
                    Require(project.scenes > 0 && project.prefabs > 0, "Mini Hero scene and prefab discovery failed.");
                    Require(project.assetPaths.Any(path => path.EndsWith("/Playing.unity")), "Mini Hero gameplay scene was absent.");
                }
                Require(EditorApplication.ExecuteMenuItem("Tools/LTA/Universal QA Framework"), "The menu did not open.");
                settings = QaProjectSettings.Load();
                settings.devices = new[] { "Android phone portrait" };
                settings.Initialize();
                Require(QaProjectSettings.Load().initialized, "Project settings did not persist.");
                output = Path.GetFullPath("Library/LtaUniversalQA/smoke-export");
                deadline = EditorApplication.timeSinceStartup + 900;
                QaWorkflow.Start("Scan Only", settings);
                QaWorkflow.Cancel();
                EditorApplication.update += Check;
            }
            catch (Exception error) { Exit(error); }
        }

        static void Check()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Workflow timed out.");
                if (QaWorkflow.Busy) return;
                var run = QaWorkflow.Current;
                if (stage == 0)
                {
                    Require(run.status == "PAUSED", "Cancel did not pause the pending scan.");
                    Require(run.cases.Where(item => item.status == "PENDING").All(item => item.executed == 0),
                        "Unexecuted cases recorded evidence.");
                    stage++;
                    QaWorkflow.Resume();
                    return;
                }
                Require(run.status == "COMPLETED", run.status + " · " + QaWorkflow.Error);
                if (stage == 1)
                {
                    Require(run.cases.Any(item => item.module == QaWorkflowPlan.Sdk && item.executed > 0),
                        "SDK inventory did not execute.");
                    if (miniHero)
                    {
                        Require(run.cases.Any(item => item.path?.EndsWith("/Playing.unity") == true && item.executed > 0),
                            "The Mini Hero gameplay scene was not scanned.");
                        Require(run.cases.Any(item => item.findings.Any(finding => finding.code == "CANVAS_DISCOVERED")),
                            "Mini Hero Canvas discovery failed.");
                    }
                    QaWorkflow.Export(output);
                    stage++;
                    QaWorkflow.Start("Run Full QA", settings);
                    return;
                }
                if (stage == 2)
                {
                    var tests = run.cases.Single(item => item.module == QaWorkflowPlan.Edit);
                    Require(tests.status == "PASS" && tests.executed > 0, $"EditMode {tests.status} · {tests.detail}");
                    Require(run.cases.Any(item => item.module == QaWorkflowPlan.Play && item.status == "NOT_CONFIGURED"),
                        "Unconfigured runtime tests received a result.");
                    if (miniHero)
                        Require(run.cases.Any(item => item.module == QaWorkflowPlan.Device && item.executed > 0),
                            "Mini Hero viewport simulation did not execute.");
                    var folder = QaWorkflow.Export(output);
                    Require(File.Exists(Path.Combine(folder, "report.json")) && File.Exists(Path.Combine(folder, "report.md")) &&
                        Directory.GetFiles(folder, "*.xml").Length == 1, "The full report or verified NUnit export is missing.");
                    Debug.Log("LTA full workflow report " + folder);
                    if (miniHero) StartProduction();
                    else
                    {
                        CreateRepairFixture();
                        stage = 3;
                        QaWorkflow.Start("Scan Only", settings);
                    }
                    return;
                }
                if (stage == 3)
                {
                    var item = run.cases.Single(value => value.path == repairSource);
                    Require(item.status == "REVIEW_REQUIRED", "The deliberately broken Canvas Scaler did not require review.");
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(repairSource);
                    var proposal = PrefabUiRepair.Propose(prefab, new Vector2(720, 1280));
                    var result = PrefabUiRepair.CreateCandidate(proposal, repairCandidate, Path.Combine(output, "repair-" + run.id));
                    Require(result.status == "CANDIDATE_FOR_REVIEW", result.error);
                    QaWorkflow.RecordRepair(result);
                    stage = 4;
                    QaWorkflow.Repeat(true);
                    return;
                }
                if (stage == 4)
                {
                    var item = run.cases.Single();
                    Require(item.sourcePath == repairSource && item.path == repairCandidate && item.status == "PASS",
                        "Retest did not verify the approved candidate.");
                    QaWorkflow.Export(output);
                    StartProduction();
                    return;
                }
                Require(run.cases.Any(item => item.module == QaWorkflowPlan.Artifact && item.status == "NOT_CONFIGURED") &&
                    run.cases.Any(item => item.module == QaWorkflowPlan.ReleaseEvidence && item.status == "MANUAL_REQUIRED"),
                    "Production validation did not preserve missing-evidence states.");
                Require(run.readinessDecision == "BLOCKED", "Production readiness approved missing evidence.");
                QaWorkflow.Export(output);
                Debug.Log($"LTA One-Click QA smoke passed for {run.project.product}.");
                Exit(null);
            }
            catch (Exception error) { Exit(error); }
        }

        static void CreateRepairFixture()
        {
            var parent = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "LtaQaSmoke-" + Guid.NewGuid().ToString("N")));
            repairSource = parent + "/Fixture.prefab";
            repairCandidate = parent + "/Candidate.prefab";
            var canvas = new GameObject("QA fixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            try
            {
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(-720, 1280);
                PrefabUtility.SaveAsPrefabAsset(canvas, repairSource);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        static void StartProduction()
        {
            stage = 5;
            QaWorkflow.Start("Validate Production Readiness", settings);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static void Exit(Exception error)
        {
            EditorApplication.update -= Check;
            EditorApplication.update -= CheckAdapter;
            var scene = SessionState.GetString(AdapterProofKey, "");
            if (!string.IsNullOrEmpty(scene))
            {
                SessionState.EraseString(AdapterProofKey);
                AssetDatabase.DeleteAsset(scene);
                var saved = QaProjectSettings.Load();
                saved.enablePlayMode = false;
                saved.playAssembly = saved.adapterSceneGuid = null;
                saved.Save();
            }
            if (!string.IsNullOrEmpty(repairSource))
                AssetDatabase.DeleteAsset(Path.GetDirectoryName(repairSource).Replace('\\', '/'));
            if (error != null) Debug.LogException(error);
            EditorApplication.Exit(error == null ? 0 : 1);
        }
    }
}

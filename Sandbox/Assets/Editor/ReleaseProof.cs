using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LTA.UniversalQA.Sandbox
{
    public static class ReleaseProof
    {
        const string Clean = "Assets/ReleaseProof.unity";
        const string Defects = "Assets/LTAQAFixtures/LayoutDefects.unity";
        const string SettingsSnapshot = "Library/LtaUniversalQA/release-proof-settings.json";

        [Serializable] sealed class SceneState { public string path; public bool enabled; }
        [Serializable] sealed class SettingsState { public SceneState[] scenes; public string defines; }

        public static void Prepare()
        {
            // Use the Sandbox's actual enabled scene list to verify that release inputs reject its fixture.
            var defects = ReleaseValidation.Inputs(BuildTargetGroup.Standalone);
            if (!defects.findings.Exists(f => f.code == "QA_BUILD_INPUT") ||
                !defects.findings.Exists(f => f.code == "QA_DEFINE"))
                throw new InvalidOperationException("Release validation failed to detect the sandbox fixture.");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "rejected-inputs.json"), JsonUtility.ToJson(defects, true));

            if (!File.Exists(Clean) || File.Exists(SettingsSnapshot))
                throw new IOException("The clean fixture must exist and no previous restore can be pending.");
            var settings = new SettingsState
            {
                defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone),
                scenes = EditorBuildSettings.scenes.Select(scene => new SceneState { path = scene.path, enabled = scene.enabled }).ToArray()
            };
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsSnapshot));
            File.WriteAllText(SettingsSnapshot, JsonUtility.ToJson(settings, true));
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Clean, true) };
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, "");
            AssetDatabase.SaveAssets();
        }

        public static void Build()
        {
            var player = Path.Combine(Output, "player");
            BuildClean(BuildTarget.StandaloneWindows64, Path.Combine(player, "SandboxProof.exe"));
            AssertVerified(BuildTarget.StandaloneWindows64, player, "windows");

            var change = Path.Combine(player, "added-after-build-" + Guid.NewGuid().ToString("N") + ".txt");
            using (var file = new FileStream(change, FileMode.CreateNew)) file.WriteByte(1);
            try
            {
                var rejected = ReleaseBuild.Verify(player, BuildTarget.StandaloneWindows64, ReleaseBuild.SourceRevision);
                if (!rejected.findings.Exists(f => f.code == "BUILD_HASH_MISMATCH"))
                    throw new InvalidOperationException("Monitoring missed a change to the recorded Windows artifact.");
                SaveReport("windows-tamper", rejected);
            }
            finally { File.Delete(change); }
        }

        public static void RejectFixture()
        {
            Reject(BuildTarget.StandaloneWindows64, Defects, "QA_BUILD_INPUT", BuildOptions.Development, Array.Empty<string>());
            Reject(BuildTarget.StandaloneWindows64, Clean, "QA_DEFINE", BuildOptions.None, new[] { "LTA_QA_RUNTIME" });
            RejectResource(BuildTarget.StandaloneWindows64);
        }

        public static void ConfigureAndroidIl2Cpp()
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, "");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.lta.universalqa.sandbox");
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            AssetDatabase.SaveAssets();
        }

        public static void ConfigureAndroidIl2CppWithX64()
        {
            ConfigureAndroidIl2Cpp();
            PlayerSettings.Android.targetArchitectures |= AndroidArchitecture.X86_64;
            AssetDatabase.SaveAssets();
        }

        public static void BuildAndroidIl2Cpp()
        {
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                throw new InvalidOperationException("Run ConfigureAndroidIl2Cpp first in a disposable Sandbox copy.");
            Reject(BuildTarget.Android, Defects, "QA_BUILD_INPUT", BuildOptions.Development, Array.Empty<string>());
            Reject(BuildTarget.Android, Clean, "QA_DEFINE", BuildOptions.None, new[] { "LTA_QA_RUNTIME" });
            RejectResource(BuildTarget.Android);
            var apk = Path.Combine(Output, "android", "SandboxProof.apk");
            BuildClean(BuildTarget.Android, apk);
            AssertVerified(BuildTarget.Android, apk, "android");
        }

        public static void BuildAndroidAppBundle()
        {
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                throw new InvalidOperationException("Configure Android IL2CPP in a disposable Sandbox copy first.");
            var wasBundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                EditorUserBuildSettings.buildAppBundle = true;
                var bundle = Path.Combine(Output, "android", "SandboxProof.aab");
                BuildClean(BuildTarget.Android, bundle);
                AssertVerified(BuildTarget.Android, bundle, "android-bundle");
            }
            finally { EditorUserBuildSettings.buildAppBundle = wasBundle; }
        }

        public static void BuildAndroidEmulatorSmoke()
        {
            WithAndroidDisplayScene("Assets/AndroidSmokeProof.unity", null, scene =>
            {
                var apk = Path.Combine(Output, "android", "SandboxEmulatorSmoke.apk");
                BuildClean(BuildTarget.Android, apk, scene);
                AssertVerified(BuildTarget.Android, apk, "android-emulator-smoke");
            });
        }

        public static void BuildAndroidUpgradeProofs()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android ||
                PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP ||
                (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.X86_64) == 0 ||
                PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != "com.lta.universalqa.sandbox" ||
                PlayerSettings.Android.useCustomKeystore || EditorUserBuildSettings.buildAppBundle ||
                EditorUserBuildSettings.exportAsGoogleAndroidProject)
                throw new InvalidOperationException("Configure the Android IL2CPP x86_64 Sandbox APK in a disposable copy first.");

            var originalVersion = PlayerSettings.bundleVersion;
            var originalCode = PlayerSettings.Android.bundleVersionCode;
            try
            {
                WithAndroidDisplayScene("Assets/AndroidUpgradeProof.unity",
                    label => label.gameObject.AddComponent<AndroidUpgradeProof>(), scene =>
                    {
                        for (var version = 1; version <= 2; version++)
                        {
                            PlayerSettings.bundleVersion = version + ".0.0";
                            PlayerSettings.Android.bundleVersionCode = version;
                            var apk = Path.Combine(Output, "android", "SandboxUpgradeV" + version + ".apk");
                            BuildClean(BuildTarget.Android, apk, scene);
                            AssertVerified(BuildTarget.Android, apk, "android-upgrade-v" + version);
                        }
                    });
            }
            finally
            {
                PlayerSettings.bundleVersion = originalVersion;
                PlayerSettings.Android.bundleVersionCode = originalCode;
                AssetDatabase.SaveAssets();
            }
        }

        static void WithAndroidDisplayScene(string scenePath, Action<Text> configure, Action<string> build)
        {
            var previous = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(previous.path))
            {
                if (previous.isDirty && !Application.isBatchMode) throw new InvalidOperationException("Use a disposable copy with no unsaved scene changes.");
                previous = EditorSceneManager.OpenScene(Clean, OpenSceneMode.Single);
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var camera = new GameObject("Smoke camera", typeof(Camera)).GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(17, 28, 54, 255);
                var canvas = new GameObject("Smoke canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var panel = new GameObject("Smoke panel", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                panel.transform.SetParent(canvas.transform, false);
                panel.color = new Color32(36, 116, 147, 255);
                panel.rectTransform.anchorMin = new Vector2(.11f, .35f);
                panel.rectTransform.anchorMax = new Vector2(.89f, .65f);
                panel.rectTransform.offsetMin = panel.rectTransform.offsetMax = Vector2.zero;

                var label = new GameObject("Fixture name", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(panel.transform, false);
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.text = "LTA QA Sandbox";
                label.color = Color.white;
                label.alignment = TextAnchor.MiddleCenter;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 12;
                label.resizeTextMaxSize = 72;
                label.rectTransform.anchorMin = new Vector2(.08f, .2f);
                label.rectTransform.anchorMax = new Vector2(.92f, .8f);
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                configure?.Invoke(label);
                if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new IOException("Unable to save the Sandbox display fixture.");
                build(scenePath);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        public static void BuildIosIl2CppExport()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.lta.universalqa.sandbox");
            Reject(BuildTarget.iOS, Defects, "QA_BUILD_INPUT", BuildOptions.Development, Array.Empty<string>());
            Reject(BuildTarget.iOS, Clean, "QA_DEFINE", BuildOptions.None, new[] { "LTA_QA_RUNTIME" });
            RejectResource(BuildTarget.iOS);
            var path = Path.Combine(Output, "ios-export");
            BuildClean(BuildTarget.iOS, path);
            if (!File.Exists(Path.Combine(path, "Unity-iPhone.xcodeproj", "project.pbxproj")))
                throw new IOException("Unity did not produce an Xcode project.");
            var report = ReleaseValidation.Artifact(path);
            report.kind = "iOS project export · APP_ARCHIVE_NOT_TESTED";
            SaveReport("ios-export", report);
            if (report.findings.Count != 0) throw new InvalidOperationException("iOS export contains QA markers.");
        }

        static void Reject(BuildTarget target, string scene, string expected, BuildOptions flags, string[] defines)
        {
            var observed = false;
            void Log(string message, string stack, LogType type) => observed |= message.Contains(expected);
            var entry = target switch { BuildTarget.Android => "Rejected.apk", BuildTarget.iOS => "Rejected", _ => "Rejected.exe" };
            var path = Path.Combine(Output, "negative-" + target + "-" + expected, entry);
            Application.logMessageReceived += Log;
            try
            {
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target = target, scenes = new[] { scene }, locationPathName = path,
                    options = BuildOptions.StrictMode | flags, extraScriptingDefines = defines
                });
                if (result.summary.result == BuildResult.Succeeded)
                    throw new InvalidOperationException("Negative build unexpectedly succeeded: " + expected);
            }
            catch (BuildFailedException error) when (error.Message.Contains(expected)) { observed = true; }
            finally { Application.logMessageReceived -= Log; }
            var unexpectedOutput = target == BuildTarget.iOS
                ? File.Exists(Path.Combine(path, "Unity-iPhone.xcodeproj", "project.pbxproj")) : File.Exists(path);
            if (!observed || unexpectedOutput)
                throw new InvalidOperationException("Expected QA rejection did not occur: " + expected);
            Debug.Log("Confirmed QA rejection for " + target + " / " + expected);
        }

        static void RejectResource(BuildTarget target)
        {
            var name = "LTAQAFixtures" + Guid.NewGuid().ToString("N");
            var root = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            AssetDatabase.CreateFolder(root, "Resources");
            var path = root + "/Resources/Canary.txt";
            try
            {
                File.WriteAllText(path, "Sandbox QA resource canary");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                Reject(target, Clean, "QA_AUTO_INCLUDED", BuildOptions.None, Array.Empty<string>());
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }

        static void BuildClean(BuildTarget target, string path, string scene = Clean)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                target = target, targetGroup = BuildPipeline.GetBuildTargetGroup(target), scenes = new[] { scene },
                locationPathName = path, options = BuildOptions.DetailedBuildReport | BuildOptions.StrictMode
            });
            if (result.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Player build failed: " + result.summary.result);
        }

        static void AssertVerified(BuildTarget target, string path, string label)
        {
            var artifact = ReleaseBuild.Verify(path, target, ReleaseBuild.SourceRevision);
            SaveReport(label + "-artifact", artifact);
            if (artifact.findings.Count > 0 || artifact.assets == 0)
                throw new InvalidOperationException("Recorded artifact failed isolation checks. See " + label + "-artifact.json.");
            var stale = ReleaseBuild.Verify(path, target, new string('a', 40));
            if (!stale.findings.Exists(f => f.code == "BUILD_IDENTITY_MISMATCH"))
                throw new InvalidOperationException("Stale source revision was accepted.");
            SaveReport(label + "-stale-revision", stale);
        }

        static void SaveReport(string name, ScanReport report) =>
            File.WriteAllText(Path.Combine(Output, name + ".json"), JsonUtility.ToJson(report, true));

        public static void Restore()
        {
            if (!File.Exists(SettingsSnapshot)) return;
            var saved = JsonUtility.FromJson<SettingsState>(File.ReadAllText(SettingsSnapshot));
            EditorBuildSettings.scenes = saved.scenes.Select(scene => new EditorBuildSettingsScene(scene.path, scene.enabled)).ToArray();
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, saved.defines);
            AssetDatabase.SaveAssets();
            File.Delete(SettingsSnapshot);
        }

        static string Output => Path.GetFullPath("../out/sandbox/release-proof");
    }
}

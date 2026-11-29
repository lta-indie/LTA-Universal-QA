using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LTA.UniversalQA
{
    public sealed class ReleaseValidation : BuildPlayerProcessor, IFilterBuildAssemblies, IPostprocessBuildWithReport
    {
        const string QaDefine = "LTA_QA_RUNTIME";

        static bool IsQaPlayer(BuildOptions options) => (options & BuildOptions.Development) != 0 &&
            Environment.GetEnvironmentVariable("LTA_QA_BUILD_PURPOSE") == "qa";

        public static ScanReport Inputs(BuildTargetGroup group)
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var sceneList = profile ? profile.GetScenesForBuild() : EditorBuildSettings.scenes;
            var scenes = sceneList.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            return Inputs(NamedBuildTarget.FromBuildTargetGroup(group), scenes, profile ? profile.scriptingDefines : Array.Empty<string>());
        }

        internal static ScanReport Inputs(NamedBuildTarget target, string[] scenes, string[] extraDefines)
        {
            var report = new ScanReport { kind = "production-build-inputs" };
            if (PlayerSettings.GetScriptingDefineSymbols(target).Split(';').Concat(extraDefines ?? Array.Empty<string>())
                .Any(symbol => symbol.Trim() == QaDefine))
                report.findings.Add(new Finding("QA_DEFINE", target.TargetName, "Disable LTA_QA_RUNTIME outside an explicit QA development player."));
            foreach (var file in AssetDatabase.GetDependencies(scenes.Where(scene => !string.IsNullOrEmpty(scene)).ToArray(), true))
            {
                report.assets++;
                if (IsQaPath(file))
                    report.findings.Add(new Finding("QA_BUILD_INPUT", file, "A build scene or one of its dependencies contains a QA marker.",
                        FindingTarget.ForAsset(file)));
            }
            foreach (var file in AssetDatabase.GetAllAssetPaths().Where(p =>
                (p.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 p.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase)) && IsQaPath(p)))
                report.findings.Add(new Finding("QA_AUTO_INCLUDED", file, "Unity may automatically include this QA asset.", FindingTarget.ForAsset(file)));
            return report;
        }

        public static ScanReport Artifact(string path)
        {
            var report = new ScanReport { kind = "build-artifact" };
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                    AddArtifactPath(report, Path.GetRelativePath(path, file));
            }
            else if (File.Exists(path) && new[] { ".zip", ".ipa", ".apk", ".aab" }.Contains(Path.GetExtension(path).ToLowerInvariant()))
            {
                using var archive = ZipFile.OpenRead(path);
                foreach (var member in archive.Entries)
                    if (member.Name.Length > 0) AddArtifactPath(report, member.FullName);
            }
            else
                report.findings.Add(new Finding("ARTIFACT_UNSUPPORTED", path, "Choose a player output folder or archive."));
            if (report.assets == 0 && report.findings.Count == 0)
                report.findings.Add(new Finding("EMPTY_ARTIFACT", path, "No files found in the player output."));
            return report;
        }

        static void AddArtifactPath(ScanReport report, string path)
        {
            report.assets++;
            if (IsQaPath(path)) report.findings.Add(new Finding("QA_ARTIFACT_MEMBER", path, "QA marker in built output."));
        }

        public static bool IsQaPath(string path) => path.Replace('\\', '/').Split('/').Any(segment =>
            segment.Equals("com.lta.universal-qa", StringComparison.OrdinalIgnoreCase) ||
            segment.StartsWith("LTA.UniversalQA", StringComparison.OrdinalIgnoreCase) ||
            segment.StartsWith("LTAQAFixtures", StringComparison.OrdinalIgnoreCase) ||
            segment.StartsWith("StoreKitTest", StringComparison.OrdinalIgnoreCase) ||
            segment.StartsWith("LTAQAMock", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals("nunit.framework.dll", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals("UnityEngine.TestRunner.dll", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals("UnityEditor.TestRunner.dll", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals("Python", StringComparison.OrdinalIgnoreCase) ||
            segment.EndsWith(".xctest", StringComparison.OrdinalIgnoreCase) ||
            segment.EndsWith(".xctestrun", StringComparison.OrdinalIgnoreCase) ||
            segment.EndsWith(".storekit", StringComparison.OrdinalIgnoreCase));

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            ReleaseBuild.Invalidate(options.target, options.locationPathName);
            if (IsQaPlayer(options.options)) return;
            var scenes = options.scenes;
            if (scenes == null || scenes.Length == 0)
                scenes = new[] { SceneManager.GetActiveScene().path };
            var group = BuildPipeline.GetBuildTargetGroup(options.target);
            var target = group == BuildTargetGroup.Standalone && options.subtarget == (int)StandaloneBuildSubtarget.Server
                ? NamedBuildTarget.Server : NamedBuildTarget.FromBuildTargetGroup(group);
            var profile = BuildProfile.GetActiveBuildProfile();
            var defines = (options.extraScriptingDefines ?? Array.Empty<string>())
                .Concat(profile ? profile.scriptingDefines ?? Array.Empty<string>() : Array.Empty<string>()).ToArray();
            var report = Inputs(target, scenes, defines);
            if ((options.options & BuildOptions.IncludeTestAssemblies) != 0)
                report.findings.Add(new Finding("QA_TEST_ASSEMBLIES", options.target.ToString(), "Test assemblies require an explicit QA development player."));
            if (report.findings.Count > 0)
                throw new BuildFailedException("LTA Universal QA blocked the release: " +
                    string.Join(", ", report.findings.Select(f => f.code + " " + f.location)));
        }

        public string[] OnFilterAssemblies(BuildOptions options, string[] assemblies)
        {
            if (!IsQaPlayer(options))
            {
                var leaks = assemblies.Where(path => IsQaPath(Path.GetFileName(path))).Distinct().ToArray();
                if (leaks.Length > 0)
                    throw new BuildFailedException("LTA Universal QA found player QA assemblies: " + string.Join(", ", leaks));
            }
            return assemblies;
        }

        public void OnPostprocessBuild(BuildReport build)
        {
            if (IsQaPlayer(build.summary.options)) return;
            var leaks = build.packedAssets.SelectMany(bundle => bundle.contents)
                .Select(item => item.sourceAssetPath).Where(path => !string.IsNullOrEmpty(path) && IsQaPath(path)).Distinct();
            var paths = string.Join(", ", leaks);
            if (paths.Length > 0) throw new BuildFailedException("LTA Universal QA found packed QA assets: " + paths);
            if ((build.summary.options & BuildOptions.Development) == 0)
                ReleaseBuild.Record(build);
        }
    }
}

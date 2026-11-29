using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class QaProjectSettings
    {
        internal const string PackageId = "com.lta.universal-qa";
        internal const string PackageEditAssembly = "LTA.UniversalQA.EditMode.Tests";
        const string FileName = "ProjectSettings/LtaUniversalQA.json";
        public bool initialized, enablePlayMode;
        public string editAssembly = PackageEditAssembly;
        public string playAssembly, adapterSceneGuid;
        public string[] devices = Array.Empty<string>();

        internal static QaProjectSettings Load() => File.Exists(FileName)
            ? JsonUtility.FromJson<QaProjectSettings>(File.ReadAllText(FileName)) ?? new()
            : new();

        internal void Save() => ReportFile.Write(Path.GetFullPath(FileName), JsonUtility.ToJson(this, true));

        internal DeviceViewport[] SelectedProfiles() =>
            QaWorkflowPlan.Profiles().Where(profile => devices?.Contains(profile.name) == true).ToArray();

        internal void Initialize()
        {
            initialized = true;
            Save();
        }
    }

    [Serializable]
    internal sealed class QaProjectConfiguration
    {
        public string product, version, unity, target, profile, backend, orientation, colorSpace, revision;
        public bool runtimeDefine, packageTestsEnabled;
        public string[] buildScenes, assetPaths, packages;
        public int scenes, prefabs, pluginImporters;
    }

    internal static class QaWorkflowPlan
    {
        [Serializable] sealed class Catalog { public DeviceViewport[] profiles; }
        [Serializable] sealed class Manifest { public string[] testables; }
        static readonly string[] NativeExtensions = { ".aar", ".jar", ".so", ".a", ".framework", ".xcframework", ".bundle", ".dylib" };
        internal const string SceneScan = "Scenes";
        internal const string PrefabScan = "Prefabs";
        internal const string Sdk = "SDK inventory";
        internal const string Native = "Native plugin inventory";
        internal const string Device = "Device viewport simulation";
        internal const string Edit = "Unity EditMode";
        internal const string Play = "Game adapter PlayMode";
        internal const string Production = "Production build inputs";
        internal const string Artifact = "Build isolation receipt";
        internal const string ReleaseEvidence = "Release evidence review";

        internal static DeviceViewport[] Profiles()
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.lta.universal-qa/DeviceProfiles/viewports.json");
            return data ? JsonUtility.FromJson<Catalog>(data.text)?.profiles ?? Array.Empty<DeviceViewport>() : Array.Empty<DeviceViewport>();
        }

        internal static QaProjectConfiguration Detect()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var target = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
            var defines = PlayerSettings.GetScriptingDefineSymbols(target).Split(';')
                .Concat(profile ? profile.scriptingDefines ?? Array.Empty<string>() : Array.Empty<string>());
            var files = Diagnostics.ProjectAssets();
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText("Packages/manifest.json"));
            return new QaProjectConfiguration
            {
                product = PlayerSettings.productName, version = PlayerSettings.bundleVersion, unity = Application.unityVersion,
                target = EditorUserBuildSettings.activeBuildTarget.ToString(), profile = profile ? profile.name : "Default",
                backend = PlayerSettings.GetScriptingBackend(target).ToString(),
                orientation = PlayerSettings.defaultInterfaceOrientation.ToString(), colorSpace = QualitySettings.activeColorSpace.ToString(),
                revision = ReleaseBuild.SourceRevision,
                runtimeDefine = defines.Any(symbol => symbol.Trim() == "LTA_QA_RUNTIME"),
                packageTestsEnabled = manifest?.testables?.Contains(QaProjectSettings.PackageId) == true,
                buildScenes = (profile ? profile.GetScenesForBuild() : EditorBuildSettings.scenes)
                    .Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                assetPaths = files, scenes = files.Count(IsScene), prefabs = files.Count(path => !IsScene(path)),
                packages = PackageInfo.GetAllRegisteredPackages().Select(package => package.name + "@" + package.version)
                    .OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                pluginImporters = NativeImporters().Count()
            };
        }

        internal static bool IsScene(string path) => path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);

        static PluginImporter[] NativeImporters() => PluginImporter.GetAllImporters().Where(importer =>
            importer.isNativePlugin || NativeExtensions.Contains(Path.GetExtension(importer.assetPath).ToLowerInvariant())).ToArray();

        internal static ScanReport ScanNative()
        {
            var result = new ScanReport { kind = "native-plugin-import-settings" };
            var target = EditorUserBuildSettings.activeBuildTarget;
            var importers = NativeImporters();
            foreach (var importer in importers.OrderBy(item => item.assetPath, StringComparer.Ordinal))
            {
                result.assets++;
                var path = importer.assetPath;
                result.findings.Add(new Finding("NATIVE_PLUGIN_DECLARED", path,
                    $"Importer · Editor {importer.GetCompatibleWithEditor()} · {target} {importer.GetCompatibleWithPlatform(target)}",
                    FindingTarget.ForAsset(path)));
            }
            var known = importers.Select(item => item.assetPath).ToHashSet(StringComparer.Ordinal);
            foreach (var path in AssetDatabase.GetAllAssetPaths().Where(path =>
                (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
                NativeExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) && !known.Contains(path)))
            {
                result.assets++;
                result.findings.Add(new Finding("NATIVE_PLUGIN_DECLARED", path,
                    "Archive or bundle asset · importer compatibility unavailable", FindingTarget.ForAsset(path)));
            }
            return result;
        }
    }
}

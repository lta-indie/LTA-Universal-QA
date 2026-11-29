using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LTA.UniversalQA
{
    public static class ReleaseBuild
    {
        const string RevisionVariable = "LTA_QA_SOURCE_REVISION";
        static string Receipts => Path.GetFullPath(Path.Combine(TestBridge.Output, "builds"));
        public static string SourceRevision => Environment.GetEnvironmentVariable(RevisionVariable) ?? "";

        [Serializable]
        sealed class Receipt
        {
            public int version = 1;
            public string artifact, entryPoint, sha256, buildId, revision, target, profile, scriptingBackend, unityVersion;
            public string buildOptions, subtarget;
        }

        static bool ValidRevision(string revision) => Regex.IsMatch(revision ?? "", @"\A(?:[a-f0-9]{40}|[a-f0-9]{64}|sha256:[a-f0-9]{64})\z")
            && revision.Substring(revision.LastIndexOf(':') + 1).Any(c => c != '0');

        static string ProjectProfile()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            return profile ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(profile)) : "platform-settings";
        }

        static string Root(BuildTarget target, string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return null;
            if (target == BuildTarget.StandaloneWindows64) return Path.GetDirectoryName(Path.GetFullPath(output));
            var extension = Path.GetExtension(output).ToLowerInvariant();
            return target == BuildTarget.Android && (extension == ".apk" || extension == ".aab") ? Path.GetFullPath(output) : null;
        }

        static string ReceiptPath(string artifact)
        {
            var key = Application.platform == RuntimePlatform.WindowsEditor ? artifact.ToUpperInvariant() : artifact;
            return Path.Combine(Receipts, Digest(Encoding.UTF8.GetBytes(key)) + ".json");
        }

        internal static void Invalidate(BuildTarget target, string output)
        {
            var artifact = Root(target, output);
            if (artifact == null) return;
            var receipt = ReceiptPath(artifact);
            if (File.Exists(receipt)) File.Delete(receipt);
        }

        internal static void Record(BuildReport build)
        {
            var summary = build.summary;
            var artifact = Root(summary.platform, summary.outputPath);
            var revision = SourceRevision;
            var buildId = summary.guid.ToString();
            if (artifact == null || !ValidRevision(revision) || !Guid.TryParseExact(buildId, "N", out var guid) || guid == Guid.Empty ||
                summary.totalErrors != 0 || summary.result is BuildResult.Failed or BuildResult.Cancelled) return;
            if (Directory.Exists(artifact) && Path.GetRelativePath(artifact, Receipts).Split(Path.DirectorySeparatorChar)[0] != "..")
            {
                Debug.LogWarning("LTA Universal QA requires a dedicated player output directory outside the receipt store.");
                return;
            }

            try
            {
                var entryPoint = Path.GetFileName(summary.outputPath);
                var manifest = new Receipt
                {
                    artifact = artifact, entryPoint = entryPoint, target = summary.platform.ToString(),
                    sha256 = Fingerprint(artifact, summary.platform, entryPoint), buildId = buildId, revision = revision,
                    profile = ProjectProfile(), buildOptions = summary.options.ToString(),
                    subtarget = summary.platform == BuildTarget.StandaloneWindows64
                        ? summary.GetSubtarget<StandaloneBuildSubtarget>().ToString() : "player",
                    scriptingBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.FromBuildTargetGroup(summary.platformGroup)).ToString(),
                    unityVersion = Application.unityVersion
                };
                Directory.CreateDirectory(Receipts);
                var path = ReceiptPath(artifact);
                var incoming = path + "." + buildId + ".tmp";
                File.WriteAllText(incoming, JsonUtility.ToJson(manifest, true));
                File.Move(incoming, path);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Debug.LogWarning("LTA Universal QA could not record build isolation evidence: " + error.Message);
            }
        }

        public static ScanReport Verify(string path, BuildTarget target, string expectedRevision)
        {
            var artifact = Path.GetFullPath(path);
            if (artifact.Length > Path.GetPathRoot(artifact).Length)
                artifact = artifact.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var report = new ScanReport { kind = "Unity build isolation · BLOCKED" };
            var file = ReceiptPath(artifact);
            if (!File.Exists(file))
            {
                report.findings.Add(new Finding("BUILD_RECEIPT_MISSING", artifact, "Build this exact output in this Unity project to generate a local receipt."));
                return report;
            }
            try
            {
                var receipt = JsonUtility.FromJson<Receipt>(File.ReadAllText(file));
                if (receipt == null || receipt.version != 1 || !Guid.TryParseExact(receipt.buildId, "N", out var guid) || guid == Guid.Empty ||
                    !string.Equals(receipt.artifact, artifact, Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                    receipt.target != target.ToString() || receipt.profile != ProjectProfile() ||
                    !ValidRevision(expectedRevision) || receipt.revision != expectedRevision)
                {
                    report.findings.Add(new Finding("BUILD_IDENTITY_MISMATCH", artifact, "Build receipt must match this artifact, target, active profile and expected source revision."));
                    return report;
                }
                var digest = Fingerprint(artifact, target, receipt.entryPoint);
                if (receipt.sha256 != digest)
                {
                    report.findings.Add(new Finding("BUILD_HASH_MISMATCH", artifact, "Artifact contents differ from the recorded build."));
                    return report;
                }
                report = ReleaseValidation.Artifact(artifact);
                report.buildId = receipt.buildId;
                report.artifactSha256 = digest;
                report.kind = report.findings.Count == 0 ? "Unity build isolation · PASS" : "Unity build isolation · BLOCKED";
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                report.findings.Add(new Finding("BUILD_ARTIFACT_INVALID", artifact, error.Message));
            }
            return report;
        }

        static string Fingerprint(string path, BuildTarget target, string entryPoint)
        {
            if (target == BuildTarget.Android)
            {
                RejectLink(path);
                using var stream = File.OpenRead(path);
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, true))
                    CheckAndroid(archive, Path.GetExtension(path).Equals(".aab", StringComparison.OrdinalIgnoreCase));
                stream.Position = 0;
                using var sha = SHA256.Create();
                return Hex(sha.ComputeHash(stream));
            }
            if (target != BuildTarget.StandaloneWindows64 || !Directory.Exists(path) || string.IsNullOrEmpty(entryPoint) ||
                entryPoint != Path.GetFileName(entryPoint) || !entryPoint.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Expected a supported Unity Windows x64 player or Android package.");
            var data = Path.GetFileNameWithoutExtension(entryPoint) + "_Data";
            if (!WindowsExecutable(Path.Combine(path, entryPoint)) || !WindowsExecutable(Path.Combine(path, "UnityPlayer.dll")) ||
                !File.Exists(Path.Combine(path, data, "globalgamemanagers")))
                throw new IOException("Windows x64 player executable, UnityPlayer and player data are required.");

            using var sha256 = SHA256.Create();
            using var tree = new MemoryStream();
            using var writer = new BinaryWriter(tree, new UTF8Encoding(false), true);
            foreach (var file in Files(path).OrderBy(file => Path.GetRelativePath(path, file), StringComparer.Ordinal))
            {
                writer.Write(Path.GetRelativePath(path, file).Replace('\\', '/'));
                using var stream = File.OpenRead(file);
                writer.Write(sha256.ComputeHash(stream));
            }
            writer.Flush();
            tree.Position = 0;
            return Hex(sha256.ComputeHash(tree));
        }

        static void CheckAndroid(ZipArchive archive, bool bundle)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
                if (!names.Add(entry.FullName) || entry.FullName.StartsWith("/") || entry.FullName.Contains('\\') || entry.FullName.Split('/').Contains(".."))
                    throw new IOException("Invalid or duplicate Android package assembly path.");
            var manifest = archive.GetEntry(bundle ? "base/manifest/AndroidManifest.xml" : "AndroidManifest.xml");
            var libraryPrefix = bundle ? "base/lib/arm64-v8a/" : "lib/arm64-v8a/";
            if (manifest == null || manifest.Length == 0 || !Arm64Elf(archive.GetEntry(libraryPrefix + "libunity.so")) ||
                !Arm64Elf(archive.GetEntry(libraryPrefix + "libil2cpp.so")))
                throw new IOException("Android package requires a manifest and ARM64 ELF Unity and IL2CPP libraries.");
        }

        static bool Arm64Elf(ZipArchiveEntry entry)
        {
            if (entry == null || entry.Length < 64) return false;
            using var stream = entry.Open();
            using var reader = new BinaryReader(stream);
            var header = reader.ReadBytes(20);
            return header.Length == 20 && header[0] == 0x7f && header[1] == 'E' && header[2] == 'L' && header[3] == 'F' &&
                header[4] == 2 && header[5] == 1 && header[18] == 183 && header[19] == 0;
        }

        static bool WindowsExecutable(string path)
        {
            if (!File.Exists(path)) return false;
            RejectLink(path);
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 64 || reader.ReadUInt16() != 0x5a4d) return false;
            stream.Position = 60;
            var offset = reader.ReadInt32();
            if (offset < 64 || offset > stream.Length - 6) return false;
            stream.Position = offset;
            return reader.ReadUInt32() == 0x4550 && reader.ReadUInt16() == 0x8664;
        }

        static IEnumerable<string> Files(string root)
        {
            RejectLink(root);
            foreach (var path in Directory.EnumerateFileSystemEntries(root))
            {
                RejectLink(path);
                if (Directory.Exists(path))
                {
                    foreach (var file in Files(path)) yield return file;
                }
                else yield return path;
            }
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Artifact paths cannot contain symbolic links or reparse points: " + path);
        }

        static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(bytes));
        }

        static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
}

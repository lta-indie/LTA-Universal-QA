using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA
{
    [Serializable]
    internal sealed class UiRepairProposal
    {
        public string source, sourceSha256;
        public Vector2 before, after;
    }

    [Serializable]
    internal sealed class UiRepairResult
    {
        public UiRepairProposal proposal;
        public string candidate, candidateSha256, status, error;
        public string renderedValidation = "NOT_VERIFIED";
        public int checkedViewports;
    }

    internal static class PrefabUiRepair
    {
        internal static UiRepairProposal Propose(GameObject prefab, Vector2 resolution)
        {
            var path = AssetDatabase.GetAssetPath(prefab);
            if (!IsProjectPrefab(path) || AssetDatabase.LoadAssetAtPath<GameObject>(path) != prefab)
                throw new ArgumentException("Choose the root of a prefab under Assets.");
            var scaler = prefab.GetComponent<CanvasScaler>();
            if (!HasInvalidResolution(scaler))
                throw new InvalidOperationException("The prefab needs a Scale With Screen Size Canvas Scaler with an invalid reference resolution.");
            if (!Positive(resolution)) throw new ArgumentException("Enter a positive and finite reference resolution.");
            return new UiRepairProposal { source = path, sourceSha256 = Hash(path), before = scaler.referenceResolution, after = resolution };
        }

        internal static UiRepairResult CreateCandidate(UiRepairProposal proposal, string candidate, string evidence,
            Action<GameObject> validateAdditional = null)
        {
            if (!IsProjectPrefab(candidate) || File.Exists(candidate) || File.Exists(candidate + ".meta") ||
                !AssetDatabase.IsValidFolder(Path.GetDirectoryName(candidate)?.Replace('\\', '/')))
                throw new ArgumentException("Choose a new prefab path under Assets.");
            if (Hash(proposal.source) != proposal.sourceSha256)
                throw new InvalidOperationException("The source changed after preview. Create a new proposal.");
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(proposal.source);
            var checkedProposal = Propose(original, proposal.after);
            if (checkedProposal.before != proposal.before || checkedProposal.sourceSha256 != proposal.sourceSha256)
                throw new InvalidOperationException("The proposal no longer matches the source prefab.");

            var profiles = QaWorkflowPlan.Profiles();
            if (profiles.Length == 0) throw new InvalidOperationException("No viewport profiles are available for validation.");

            Directory.CreateDirectory(evidence);
            File.Copy(proposal.source, Path.Combine(evidence, "before.prefab"));
            if (File.Exists(proposal.source + ".meta")) File.Copy(proposal.source + ".meta", Path.Combine(evidence, "before.prefab.meta"));
            ReportFile.Write(Path.Combine(evidence, "proposal.json"), JsonUtility.ToJson(proposal, true));
            var result = new UiRepairResult { proposal = proposal, candidate = candidate };
            var before = Findings(original, profiles);
            var created = false;
            try
            {
                created = AssetDatabase.CopyAsset(proposal.source, candidate);
                if (!created) throw new IOException("Unity could not copy the prefab.");
                var contents = PrefabUtility.LoadPrefabContents(candidate);
                try
                {
                    contents.GetComponent<CanvasScaler>().referenceResolution = proposal.after;
                    if (!PrefabUtility.SaveAsPrefabAsset(contents, candidate)) throw new IOException("Unity could not save the candidate.");
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }

                var saved = AssetDatabase.LoadAssetAtPath<GameObject>(candidate);
                if (!saved || saved.GetComponent<CanvasScaler>().referenceResolution != proposal.after || Hash(proposal.source) != proposal.sourceSha256)
                    throw new InvalidOperationException("The candidate or source bytes did not pass validation.");
                var after = Findings(saved, profiles);
                if (after.Any(row => !before.TryGetValue(row.Key, out var count) || row.Value > count))
                    throw new InvalidOperationException("The candidate introduced a new scanner finding.");
                validateAdditional?.Invoke(saved);
                result.checkedViewports = profiles.Length;
                result.candidateSha256 = Hash(candidate);
                result.status = "CANDIDATE_FOR_REVIEW";
                ReportFile.Write(Path.Combine(evidence, "result.json"), JsonUtility.ToJson(result, true));
                return result;
            }
            catch (Exception error)
            {
                result.status = !created ? "BLOCKED" : AssetDatabase.DeleteAsset(candidate) ? "ROLLED_BACK" : "ROLLBACK_FAILED";
                result.error = error.Message;
                ReportFile.Write(Path.Combine(evidence, "result.json"), JsonUtility.ToJson(result, true));
                return result;
            }
        }

        static Dictionary<string, int> Findings(GameObject root, DeviceViewport[] profiles)
        {
            var findings = new List<Finding>();
            Diagnostics.Inspect(root, "prefab", findings);
            foreach (var profile in profiles)
                findings.AddRange(Diagnostics.Viewport((RectTransform)root.transform, profile).findings);
            return findings.GroupBy(item => $"{item.code}\n{item.location}\n{item.detail}").ToDictionary(group => group.Key, group => group.Count());
        }

        static bool IsProjectPrefab(string path) => !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
            path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && !path.Contains('\\') && !path.Split('/').Contains("..");

        static bool Positive(Vector2 value) => value.x > 0 && value.y > 0 && !float.IsInfinity(value.x) && !float.IsInfinity(value.y);

        internal static bool HasInvalidResolution(CanvasScaler scaler) => scaler &&
            scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize && !Positive(scaler.referenceResolution);

        static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }

    internal sealed class UiRepairWindow : EditorWindow
    {
        [SerializeField] GameObject prefab;
        [SerializeField] Vector2 resolution;
        [SerializeField] UiRepairProposal proposal;
        string notice, output;

        internal static void Open() => Open(null);

        internal static void Open(GameObject suggested)
        {
            var window = GetWindow<UiRepairWindow>("UI Repair Preview");
            if (!window.prefab && suggested) window.prefab = suggested;
        }

        internal static void ApplyReviewed()
        {
            var window = GetWindow<UiRepairWindow>("UI Repair Preview");
            if (window.proposal == null)
            {
                window.notice = "Preview a specific prefab and reference resolution first.";
                return;
            }
            window.Apply();
        }

        void OnGUI()
        {
            using (var changes = new EditorGUI.ChangeCheckScope())
            {
                prefab = (GameObject)EditorGUILayout.ObjectField("Prefab", prefab, typeof(GameObject), false);
                resolution = EditorGUILayout.Vector2Field("Reference resolution", resolution);
                if (changes.changed) proposal = null;
            }
            if (GUILayout.Button("Preview resolution fix"))
            {
                proposal = null;
                Try(() => proposal = PrefabUiRepair.Propose(prefab, resolution));
            }
            if (proposal != null)
            {
                EditorGUILayout.LabelField(proposal.source, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField($"Reference resolution {proposal.before} → {proposal.after}", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Create approved prefab candidate")) Apply();
            }
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            if (!string.IsNullOrEmpty(output) && Directory.Exists(output) && GUILayout.Button("Reveal repair evidence"))
                EditorUtility.RevealInFinder(output);
        }

        void Apply()
        {
            var candidate = EditorUtility.SaveFilePanelInProject("Save a separate repair candidate", "Repair Candidate", "prefab",
                "Choose a new prefab path for the approved resolution change.");
            if (string.IsNullOrEmpty(candidate)) return;
            Try(() =>
            {
                output = Path.GetFullPath(Path.Combine(TestBridge.Output, "ui-repairs", Guid.NewGuid().ToString("N")));
                var result = PrefabUiRepair.CreateCandidate(proposal, candidate, output);
                QaWorkflow.RecordRepair(result);
                notice = string.IsNullOrEmpty(result.error) ? result.status : result.status + " · " + result.error;
                if (result.status == "CANDIDATE_FOR_REVIEW") Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(candidate);
            });
        }

        void Try(Action action)
        {
            notice = null;
            try { action(); }
            catch (Exception error) { notice = error.Message; }
        }
    }
}

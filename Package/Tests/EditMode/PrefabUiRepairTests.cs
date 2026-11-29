using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA
{
    public sealed class PrefabUiRepairTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void PreservesSourceAndValidatesOrRollsBackTheCandidate(bool forceFailure)
        {
            var name = "LtaQaRepair-" + Guid.NewGuid().ToString("N");
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
            var source = folder + "/Original.prefab";
            var candidate = folder + "/Candidate.prefab";
            var evidence = Path.Combine("Library", name);
            var root = new GameObject("QA scaler", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            try
            {
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(-720, 1280);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, source);
                var original = File.ReadAllBytes(source);
                var proposal = PrefabUiRepair.Propose(prefab, new Vector2(720, 1280));
                Assert.That(proposal.before.x, Is.EqualTo(-720));
                Assert.That(proposal.after.x, Is.EqualTo(720));
                Assert.That(File.Exists(candidate), Is.False);
                var result = PrefabUiRepair.CreateCandidate(proposal, candidate, evidence, _ =>
                {
                    if (forceFailure) throw new InvalidOperationException("Intentional validation control.");
                });
                CollectionAssert.AreEqual(original, File.ReadAllBytes(Path.Combine(evidence, "before.prefab")));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
                Assert.That(File.Exists(Path.Combine(evidence, "proposal.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(evidence, "result.json")), Is.True);
                Assert.That(result.status, Is.EqualTo(forceFailure ? "ROLLED_BACK" : "CANDIDATE_FOR_REVIEW"));
                Assert.That(File.Exists(candidate), Is.EqualTo(!forceFailure));
                if (!forceFailure)
                {
                    Assert.That(result.checkedViewports, Is.GreaterThan(0));
                    Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(candidate).GetComponent<CanvasScaler>().referenceResolution.x,
                        Is.EqualTo(720));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(folder);
                if (Directory.Exists(evidence))
                {
                    foreach (var file in Directory.GetFiles(evidence)) File.Delete(file);
                    Directory.Delete(evidence);
                }
            }
        }
    }
}

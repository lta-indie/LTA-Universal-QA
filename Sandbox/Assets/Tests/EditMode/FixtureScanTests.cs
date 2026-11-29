using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LTA.UniversalQA.Sandbox
{
    public sealed class FixtureScanTests
    {
        const string ScenePath = "Assets/LTAQAFixtures/LayoutDefects.unity";

        [Test]
        public void ProjectScanFindsCanvasInTheSandboxSceneAndPrefab()
        {
            var result = Diagnostics.Project();
            Assert.That(result.findings.Any(f => f.code == "CANVAS_DISCOVERED" &&
                f.location.StartsWith("Assets/LTAQAFixtures/LayoutDefects.unity::")));
            Assert.That(result.findings.Any(f => f.code == "CANVAS_DISCOVERED" &&
                f.location.StartsWith("Assets/LTAQAFixtures/LayoutDefects.prefab::")));
            Assert.That(result.findings.Any(f => f.code == "SCAN_ERROR"), Is.False);
        }

        [Test]
        public void SelectsExactSceneObjectAfterPreviewClosesAndAssetMoves()
        {
            const string twinName = "Twin/Canvas";
            var previousScene = SceneManager.GetActiveScene();
            var previousSelection = Selection.activeObject;
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "LtaNavigation-" + Guid.NewGuid().ToString("N")));
            var file = folder + "/Original.unity";
            var moved = folder + "/Moved.unity";
            try
            {
                Assert.That(AssetDatabase.CopyAsset(ScenePath, file), Is.True);
                var source = EditorSceneManager.OpenScene(file, OpenSceneMode.Additive);
                var root = new GameObject("Navigation Twins");
                SceneManager.MoveGameObjectToScene(root, source);
                for (var index = 0; index < 2; index++)
                {
                    var child = new GameObject(twinName, typeof(RectTransform), typeof(Canvas));
                    child.transform.SetParent(root.transform, false);
                }
                Assert.That(EditorSceneManager.SaveScene(source), Is.True);
                var expected = GlobalObjectId.GetGlobalObjectIdSlow(root.transform.GetChild(1).gameObject).ToString();
                Assert.That(EditorSceneManager.CloseScene(source, true), Is.True);

                var report = JsonUtility.FromJson<ScanReport>(JsonUtility.ToJson(Diagnostics.Scene(file)));
                var twins = report.findings.Where(finding => finding.code == "CANVAS_DISCOVERED" &&
                    finding.location == file + "::" + twinName).ToArray();
                Assert.That(twins.Select(twin => twin.target.objectId).Distinct().Count(), Is.EqualTo(2));
                var target = twins.Single(twin => twin.target.objectId == expected).target;
                Assert.That(AssetDatabase.MoveAsset(file, moved), Is.Empty);
                Assert.That(FindingNavigation.SelectAsset(target), Is.Null);
                Assert.That(AssetDatabase.GetAssetPath(Selection.activeObject), Is.EqualTo(moved));
                Assert.That(SceneManager.GetSceneByPath(moved).isLoaded, Is.False);

                Assert.That(FindingNavigation.SelectObject(target), Is.Null);
                var selected = Selection.activeGameObject;
                Assert.That(previousScene.isLoaded, Is.True);
                Assert.That(selected.scene.path, Is.EqualTo(moved));
                Assert.That(selected.transform.GetSiblingIndex(), Is.EqualTo(1));
                Assert.That(GlobalObjectId.GetGlobalObjectIdSlow(selected).ToString(), Is.EqualTo(expected));

                var survivingTwin = selected.transform.parent.GetChild(0).gameObject;
                UnityEngine.Object.DestroyImmediate(selected);
                Selection.activeObject = survivingTwin;
                Assert.That(FindingNavigation.SelectObject(target), Does.Contain("unavailable"));
                Assert.That(Selection.activeObject, Is.EqualTo(survivingTwin));
            }
            finally
            {
                CloseTestScene(moved);
                CloseTestScene(file);
                AssetDatabase.DeleteAsset(folder);
                Selection.activeObject = previousSelection;
            }
        }

        static void CloseTestScene(string path)
        {
            var scene = SceneManager.GetSceneByPath(path);
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }
    }
}

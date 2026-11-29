using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LTA.UniversalQA
{
    public sealed class FindingNavigationTests
    {
        const string CanvasName = "Twin/Canvas";
        string folder;
        UnityEngine.Object previousSelection;

        [SetUp]
        public void SetUp()
        {
            previousSelection = Selection.activeObject;
            var name = "LtaNavigation-" + Guid.NewGuid().ToString("N");
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
        }

        [TearDown]
        public void TearDown()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.assetPath.StartsWith(folder + "/", StringComparison.Ordinal)) StageUtility.GoToMainStage();
            AssetDatabase.DeleteAsset(folder);
            Selection.activeObject = previousSelection;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SelectsAnExactPrefabChildInPrefabMode(bool nested)
        {
            var source = CreatePrefab(folder + "/Twins.prefab");
            var path = AssetDatabase.GetAssetPath(source);
            if (nested)
            {
                var outer = new GameObject("Outer");
                try
                {
                    for (var index = 0; index < 2; index++)
                    {
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
                        instance.transform.SetParent(outer.transform, false);
                    }
                    path = folder + "/Outer.prefab";
                    source = PrefabUtility.SaveAsPrefabAsset(outer, path);
                }
                finally { UnityEngine.Object.DestroyImmediate(outer); }
            }

            var report = new ScanReport();
            Diagnostics.Inspect(source, path, report.findings);
            var twins = report.findings.Where(finding => finding.code == "CANVAS_DISCOVERED").Select(finding => finding.target).ToArray();
            Assert.That(twins.Length, Is.EqualTo(nested ? 4 : 2));
            var saved = JsonUtility.FromJson<FindingTarget>(JsonUtility.ToJson(twins.Last()));
            Assert.That(FindingNavigation.SelectObject(saved), Is.Null);
            Assert.That(PrefabStageUtility.GetCurrentPrefabStage().assetPath, Is.EqualTo(path));
            Assert.That(Selection.activeGameObject.name, Is.EqualTo(CanvasName));
            Assert.That(Selection.activeGameObject.transform.GetSiblingIndex(), Is.EqualTo(1));
            if (nested) Assert.That(Selection.activeGameObject.transform.parent.GetSiblingIndex(), Is.EqualTo(1));
        }

        static GameObject CreatePrefab(string path)
        {
            var root = new GameObject("Prefab");
            try
            {
                AddTwinCanvases(root.transform);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void AddTwinCanvases(Transform root)
        {
            for (var index = 0; index < 2; index++)
            {
                var child = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas));
                child.transform.SetParent(root, false);
            }
        }
    }
}

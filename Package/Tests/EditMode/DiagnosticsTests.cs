using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace LTA.UniversalQA
{
    public class DiagnosticsTests
    {
        [Test]
        public void ViewportFindsUnsafeOverlappingAndOffscreenButtons()
        {
            var selection = UnityEditor.Selection.activeObject;
            var canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var root = (RectTransform)canvas.transform;
                root.sizeDelta = new Vector2(400, 800);
                ButtonAt(root, new Vector2(0, 0));
                ButtonAt(root, new Vector2(10, 0));
                ButtonAt(root, new Vector2(215, 0));
                var report = Diagnostics.Viewport(root, new DeviceViewport {
                    name = "fixture", width = 400, height = 800, right = 20,
                    hinges = new[] {
                        new ViewportHinge { name = "first", x = 190, width = 20, height = 800 },
                        new ViewportHinge { name = "second", x = 220, width = 12, height = 800 }
                    }
                });
                var codes = report.findings.Select(f => f.code).ToArray();
                CollectionAssert.IsSubsetOf(new[] { "SAFE_AREA", "UI_OVERLAP", "UI_OVERFLOW", "FOLD_HINGE" }, codes);
                Assert.That(report.findings.Any(f => f.code == "FOLD_HINGE" && f.detail == "fixture / second"));
                var overflow = report.findings.Single(f => f.code == "UI_OVERFLOW");
                Assert.That(overflow.target.liveObject, Is.EqualTo(root.GetChild(2).gameObject));
                Assert.That(FindingNavigation.SelectObject(overflow.target), Is.Null);
                Assert.That(UnityEditor.Selection.activeGameObject, Is.EqualTo(root.GetChild(2).gameObject));
                Assert.AreEqual(400, root.rect.width);
                Assert.AreEqual(3, root.childCount);
                var allowed = Diagnostics.Viewport(root, new DeviceViewport
                {
                    name = "fixture", width = 400, height = 800,
                    allowedOverlaps = new[] { new ViewportOverlap { first = "0", second = "1" } }
                });
                Assert.That(allowed.findings.Any(finding => finding.code == "UI_OVERLAP"), Is.False);
                Assert.That(allowed.findings.Any(finding => finding.code == "UI_OVERFLOW"), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
                UnityEditor.Selection.activeObject = selection;
            }
        }

        [Test]
        public void TmpWithNoFontProducesFinding()
        {
            var gameObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer));
            gameObject.SetActive(false);
            try
            {
                var findings = new List<Finding>();
                var text = gameObject.AddComponent<TextMeshProUGUI>();
                Assert.That(text.font, Is.Null, "Keep the fixture inactive so TMP leaves the project's default font unassigned.");
                Diagnostics.Inspect(gameObject, "fixture", findings);
                Assert.That(findings.Any(f => f.code == "TMP_FONT_MISSING"));
            }
            finally { Object.DestroyImmediate(gameObject); }
        }

        [Test]
        public void ArtifactInspectionFindsQaAssemblyInActualArchive()
        {
            var path = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid() + ".zip");
            try
            {
                using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
                    archive.CreateEntry("Game_Data/Managed/LTA.UniversalQA.Runtime.dll");
                Assert.That(ReleaseValidation.Artifact(path).findings.Any(f => f.code == "QA_ARTIFACT_MEMBER"));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void UnrelatedNonemptyFolderCannotPassBuildIsolation()
        {
            var folder = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "notes.txt");
            try
            {
                File.WriteAllText(file, "This is not build output.");
                Assert.That(ReleaseValidation.Artifact(folder).assets, Is.EqualTo(1));
                var result = ReleaseBuild.Verify(folder, UnityEditor.BuildTarget.StandaloneWindows64, new string('a', 40));
                Assert.That(result.findings.Select(f => f.code), Does.Contain("BUILD_RECEIPT_MISSING"));
            }
            finally
            {
                File.Delete(file);
                Directory.Delete(folder);
            }
        }

        [Test]
        public void DevelopmentBuildNeedsExplicitQaPurposeToIncludeTestAssemblies()
        {
            const string key = "LTA_QA_BUILD_PURPOSE";
            var saved = System.Environment.GetEnvironmentVariable(key);
            try
            {
                var guard = new ReleaseValidation();
                var assemblies = new[] { "Assembly-CSharp.dll", "LTA.UniversalQA.Runtime.dll" };
                System.Environment.SetEnvironmentVariable(key, null);
                Assert.Throws<UnityEditor.Build.BuildFailedException>(() => guard.OnFilterAssemblies(UnityEditor.BuildOptions.Development, assemblies));
                System.Environment.SetEnvironmentVariable(key, "qa");
                Assert.That(guard.OnFilterAssemblies(UnityEditor.BuildOptions.Development, assemblies), Is.EqualTo(assemblies));
                Assert.Throws<UnityEditor.Build.BuildFailedException>(() => guard.OnFilterAssemblies(UnityEditor.BuildOptions.None, assemblies));
            }
            finally { System.Environment.SetEnvironmentVariable(key, saved); }
        }

        static void ButtonAt(RectTransform root, Vector2 position)
        {
            var child = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            child.transform.SetParent(root, false);
            var rect = (RectTransform)child.transform;
            rect.sizeDelta = new Vector2(80, 60);
            rect.anchoredPosition = position;
            child.GetComponent<Button>().targetGraphic = child.GetComponent<Image>();
        }
    }
}

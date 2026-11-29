using System;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;

namespace LTA.UniversalQA
{
    public sealed class VisualReportTests
    {
        string directory, reportPath;

        [SetUp]
        public void Prepare()
        {
            directory = Path.GetFullPath(Path.Combine("Library", "LtaUniversalQA", "visual-test-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(directory);
            reportPath = Path.Combine(directory, "portrait.json");
        }

        [TearDown]
        public void CleanUp()
        {
            foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }

        [Test]
        public void LoadsBothVerifiedImages()
        {
            var saved = CreateReport();
            var report = SaveAndRead(saved);
            var actual = report.LoadActual(directory);
            try
            {
                var diff = report.LoadDiff(directory);
                try
                {
                    Assert.That(actual.width, Is.EqualTo(2));
                    Assert.That(actual.height, Is.EqualTo(3));
                    Assert.That(diff.width, Is.EqualTo(actual.width));
                    Assert.That(diff.height, Is.EqualTo(actual.height));
                }
                finally { UnityEngine.Object.DestroyImmediate(diff); }
            }
            finally { UnityEngine.Object.DestroyImmediate(actual); }
        }

        [Test]
        public void RejectsAReplacedDiffWithMatchingDimensions()
        {
            var report = SaveAndRead(CreateReport());
            File.WriteAllBytes(Path.Combine(directory, report.diffFile), Png(Color.green));
            Assert.Throws<InvalidDataException>(() => report.LoadDiff(directory));
        }

        [Test]
        public void RejectsAValidPngWithDifferentReportedDimensions()
        {
            var report = CreateReport();
            report.height = 2;
            report.changedRatio = 1f / 4;
            var saved = SaveAndRead(report);
            Assert.Throws<InvalidDataException>(() => saved.LoadActual(directory));
        }

        [Test]
        public void LoadsLegacyActualButRequiresDiffChecksum()
        {
            var saved = CreateReport();
            saved.diffSha256 = null;
            var report = SaveAndRead(saved);
            var actual = report.LoadActual(directory);
            UnityEngine.Object.DestroyImmediate(actual);
            Assert.Throws<InvalidDataException>(() => report.LoadDiff(directory));
        }

        [Test]
        public void RejectsAChangedVerdictAndPathsOutsideTheReportFolder()
        {
            var saved = CreateReport();
            saved.status = "PASS";
            Assert.Throws<InvalidDataException>(() => SaveAndRead(saved));
            saved.status = "REGRESSION";
            saved.actualFile = "../portrait-actual.png";
            Assert.Throws<InvalidDataException>(() => SaveAndRead(saved));
        }

        VisualReport SaveAndRead(VisualReport saved)
        {
            File.WriteAllText(reportPath, JsonUtility.ToJson(saved));
            return VisualReport.Read(reportPath);
        }

        VisualReport CreateReport()
        {
            var actual = Png(Color.blue);
            var diff = Png(Color.magenta);
            File.WriteAllBytes(Path.Combine(directory, "portrait-actual.png"), actual);
            File.WriteAllBytes(Path.Combine(directory, "portrait-diff.png"), diff);
            return new VisualReport
            {
                caseId = "portrait", status = "REGRESSION", actualFile = "portrait-actual.png", actualSha256 = Digest(actual),
                baselineSha256 = Digest(Png(Color.cyan)), diffFile = "portrait-diff.png", diffSha256 = Digest(diff),
                width = 2, height = 3, changedPixels = 1, changedRatio = 1f / 6, allowedRatio = .002f, channelTolerance = 2
            };
        }

        static byte[] Png(Color color)
        {
            var image = new Texture2D(2, 3, TextureFormat.RGBA32, false);
            try
            {
                image.SetPixel(0, 0, color);
                image.Apply();
                return image.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}

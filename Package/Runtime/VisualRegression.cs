using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LTA.UniversalQA
{
    public interface IQaScreenScenario
    {
        string Id { get; }
        IEnumerator Navigate();
        bool IsReady { get; }
        Texture2D Capture();
    }

    public static class VisualRegression
    {
        public const string Category = "LTA.Visual";

        public static IEnumerator CompareScreen(IQaScreenScenario scenario, string baselinePath, string output, Action<Result> receive)
        {
            if (scenario == null) throw new ArgumentNullException(nameof(scenario));
            if (receive == null) throw new ArgumentNullException(nameof(receive));
            yield return scenario.Navigate();
            if (!scenario.IsReady) throw new InvalidOperationException("The requested screen did not reach its expected state.");
            var texture = scenario.Capture();
            if (!texture) throw new InvalidOperationException("No rendered screen capture was returned.");
            try { receive(Compare(scenario.Id, texture, baselinePath, output)); }
            finally { UnityEngine.Object.Destroy(texture); }
        }

        [Serializable]
        public sealed class Result
        {
            public string status, caseId, actualFile, actualSha256, baselineSha256, diffFile, diffSha256;
            public string capturedAt;
            public string unityVersion, graphicsDeviceType, colorSpace;
            public int width, height, changedPixels, channelTolerance;
            public float changedRatio, allowedRatio;
        }

        public static string OutputDirectory()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-ltaQaVisualOutput");
            if (index >= 0)
            {
                if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
                    throw new ArgumentException("-ltaQaVisualOutput requires an output path.");
                return Path.GetFullPath(args[index + 1]);
            }
            return Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/LtaUniversalQA/visual"))
                : Path.Combine(Application.persistentDataPath, "LtaUniversalQA", "visual");
        }

        public static Result Compare(string caseId, Texture2D screenshot, string baselinePath, string output,
            int channelTolerance = 2, float allowedRatio = .002f)
        {
            if (string.IsNullOrEmpty(caseId) || !Regex.IsMatch(caseId, @"\A[A-Za-z0-9_-]+\z"))
                throw new ArgumentException("The case ID must be a simple file name.", nameof(caseId));
            if (channelTolerance < 0 || channelTolerance > 255 || !(allowedRatio >= 0 && allowedRatio <= 1))
                throw new ArgumentOutOfRangeException(nameof(allowedRatio), "Invalid pixel comparison tolerances.");

            Directory.CreateDirectory(output);
            var actual = screenshot.EncodeToPNG();
            var result = new Result
            {
                caseId = caseId, width = screenshot.width, height = screenshot.height,
                actualFile = caseId + "-actual.png", actualSha256 = Hash(actual),
                capturedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion, graphicsDeviceType = SystemInfo.graphicsDeviceType.ToString(),
                colorSpace = QualitySettings.activeColorSpace.ToString(), channelTolerance = channelTolerance, allowedRatio = allowedRatio
            };
            File.WriteAllBytes(Path.Combine(output, result.actualFile), actual);
            if (!File.Exists(baselinePath)) result.status = "BASELINE_MISSING";
            else CompareBaseline(result, screenshot, File.ReadAllBytes(baselinePath), output);
            File.WriteAllText(Path.Combine(output, caseId + ".json"), JsonUtility.ToJson(result, true));
            return result;
        }

        static void CompareBaseline(Result result, Texture2D screenshot, byte[] baselineBytes, string output)
        {
            result.baselineSha256 = Hash(baselineBytes);
            var baseline = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(baseline, baselineBytes))
                {
                    result.status = "BASELINE_INVALID";
                    return;
                }
                if (baseline.width != result.width || baseline.height != result.height)
                {
                    result.status = "SIZE_MISMATCH";
                    return;
                }

                var expected = baseline.GetPixels32();
                var actual = screenshot.GetPixels32();
                var diff = new Color32[actual.Length];
                for (var i = 0; i < actual.Length; i++)
                {
                    var e = expected[i];
                    var a = actual[i];
                    var changed = Math.Abs(e.r - a.r) > result.channelTolerance || Math.Abs(e.g - a.g) > result.channelTolerance ||
                        Math.Abs(e.b - a.b) > result.channelTolerance || Math.Abs(e.a - a.a) > result.channelTolerance;
                    if (changed) result.changedPixels++;
                    diff[i] = changed ? new Color32(255, 44, 101, 255) : new Color32((byte)(e.r / 3), (byte)(e.g / 3), (byte)(e.b / 3), 255);
                }
                result.changedRatio = (float)result.changedPixels / actual.Length;
                result.status = result.changedRatio <= result.allowedRatio ? "PASS" : "REGRESSION";
                result.diffFile = result.caseId + "-diff.png";
                var image = new Texture2D(result.width, result.height, TextureFormat.RGBA32, false);
                try
                {
                    image.SetPixels32(diff);
                    image.Apply(false);
                    var bytes = image.EncodeToPNG();
                    result.diffSha256 = Hash(bytes);
                    File.WriteAllBytes(Path.Combine(output, result.diffFile), bytes);
                }
                finally { UnityEngine.Object.Destroy(image); }
            }
            finally { UnityEngine.Object.Destroy(baseline); }
        }

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}

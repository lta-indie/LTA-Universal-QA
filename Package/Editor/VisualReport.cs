using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LTA.UniversalQA
{
    // The editor reads saved comparisons even when the optional QA runtime is disabled.
    [Serializable]
    internal sealed class VisualReport
    {
        static readonly Regex CaseId = new(@"\A[A-Za-z0-9_-]+\z");
        static readonly Regex Sha256 = new(@"\A[0-9a-f]{64}\z");
        static readonly byte[] PngHeader = { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 };

        public string status, caseId, actualFile, actualSha256, baselineSha256, diffFile, diffSha256, capturedAt;
        public string unityVersion, graphicsDeviceType, colorSpace;
        public int width, height, changedPixels, channelTolerance;
        public float changedRatio, allowedRatio;

        internal bool HasComparison => status is "PASS" or "REGRESSION";

        internal static VisualReport Read(string path)
        {
            var report = JsonUtility.FromJson<VisualReport>(File.ReadAllText(path));
            if (report == null || !report.IsValid(Path.GetFileNameWithoutExtension(path)))
                throw new InvalidDataException("Invalid visual comparison report.");
            return report;
        }

        bool IsValid(string name)
        {
            var pixels = (long)width * height;
            if (name != caseId || !CaseId.IsMatch(name) || width < 1 || height < 1 || pixels > int.MaxValue ||
                actualFile != caseId + "-actual.png" || !IsDigest(actualSha256) ||
                channelTolerance < 0 || channelTolerance > 255 || !(allowedRatio >= 0 && allowedRatio <= 1) ||
                (!string.IsNullOrEmpty(capturedAt) && !DateTimeOffset.TryParseExact(capturedAt, "O",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _))) return false;

            if (HasComparison)
                return IsDigest(baselineSha256) && diffFile == caseId + "-diff.png" &&
                       (string.IsNullOrEmpty(diffSha256) || IsDigest(diffSha256)) &&
                       changedPixels >= 0 && changedPixels <= pixels && Mathf.Approximately(changedRatio, (float)changedPixels / pixels) &&
                       status == (changedRatio <= allowedRatio ? "PASS" : "REGRESSION");

            return string.IsNullOrEmpty(diffFile) && string.IsNullOrEmpty(diffSha256) &&
                   changedPixels == 0 && changedRatio == 0 && (status switch
                   {
                       "BASELINE_MISSING" => string.IsNullOrEmpty(baselineSha256),
                       "BASELINE_INVALID" or "SIZE_MISMATCH" => IsDigest(baselineSha256),
                       _ => false
                   });
        }

        static bool IsDigest(string value) => value != null && Sha256.IsMatch(value);

        internal Texture2D LoadActual(string directory) => LoadPng(directory, caseId + "-actual.png", actualSha256);

        internal Texture2D LoadDiff(string directory) => LoadPng(directory, caseId + "-diff.png", diffSha256);

        Texture2D LoadPng(string directory, string name, string expectedHash)
        {
            if (!IsDigest(expectedHash)) throw new InvalidDataException("This report has no checksum for the image.");
            var bytes = File.ReadAllBytes(Path.Combine(directory, name));
            using var sha = SHA256.Create();
            var actualHash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (actualHash != expectedHash) throw new InvalidDataException("Image checksum differs from the report.");

            var sizeLimit = SystemInfo.maxTextureSize;
            if (bytes.Length < 24 || !bytes.AsSpan(0, PngHeader.Length).SequenceEqual(PngHeader) ||
                ReadBigEndianInt(bytes, 16) != width || ReadBigEndianInt(bytes, 20) != height ||
                (sizeLimit > 0 && (width > sizeLimit || height > sizeLimit)))
                throw new InvalidDataException("Image is not a PNG of the reported size supported by this Editor.");

            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (!ImageConversion.LoadImage(image, bytes, true) || image.width != width || image.height != height)
                    throw new InvalidDataException("Unity could not decode the PNG at the reported size.");
                return image;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(image);
                throw;
            }
        }

        static int ReadBigEndianInt(byte[] data, int offset) =>
            (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
    }
}

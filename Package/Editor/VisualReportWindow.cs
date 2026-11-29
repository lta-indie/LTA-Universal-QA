using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LTA.UniversalQA
{
    internal sealed class VisualReportWindow : EditorWindow
    {
        [SerializeField] string folder, selectedCase;
        string DirectoryPath => string.IsNullOrEmpty(folder) ? Path.GetFullPath(TestBridge.Output + "/visual") : folder;

        VisualReport[] reports = Array.Empty<VisualReport>();
        string[] labels = Array.Empty<string>();
        int selectedIndex, ignoredReports;
        string readError, actualError, diffError;
        Texture2D actual, diff;
        Vector2 scroll;

        internal static void Open() => GetWindow<VisualReportWindow>("Visual Regression");

        void OnEnable()
        {
            minSize = new Vector2(390, 290);
            TestBridge.HistoryChanged += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            TestBridge.HistoryChanged -= Refresh;
            ClearImages();
        }

        void Refresh()
        {
            var directory = DirectoryPath;
            var found = new List<VisualReport>();
            ignoredReports = 0;
            readError = null;
            if (Directory.Exists(directory))
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
                    {
                        try { found.Add(VisualReport.Read(path)); }
                        catch (Exception error) when (IsReadError(error))
                        {
                            ignoredReports++;
                        }
                    }
                }
                catch (Exception error) when (IsReadError(error))
                {
                    readError = error.Message;
                }
            }
            reports = found.OrderBy(report => report.status == "PASS").ThenBy(report => report.caseId, StringComparer.Ordinal).ToArray();
            labels = Array.ConvertAll(reports, report => $"{report.caseId} · {report.status}");
            Select(Mathf.Max(0, Array.FindIndex(reports, report => report.caseId == selectedCase)));
            Repaint();
        }

        void Select(int index)
        {
            ClearImages();
            actualError = diffError = null;
            selectedIndex = index;
            if (reports.Length == 0) return;
            var report = reports[index];
            selectedCase = report.caseId;
            var directory = DirectoryPath;
            try { actual = report.LoadActual(directory); }
            catch (Exception error) when (IsReadError(error))
            {
                actualError = error.Message;
            }
            if (!report.HasComparison) return;
            try { diff = report.LoadDiff(directory); }
            catch (Exception error) when (IsReadError(error))
            {
                diffError = error.Message;
            }
        }

        static bool IsReadError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException;

        void ClearImages()
        {
            if (actual) DestroyImmediate(actual);
            if (diff) DestroyImmediate(diff);
            actual = diff = null;
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) Refresh();
                if (GUILayout.Button("Choose folder…", EditorStyles.toolbarButton))
                {
                    var chosen = EditorUtility.OpenFolderPanel("Choose a visual reports folder", DirectoryPath, "");
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        folder = chosen;
                        Refresh();
                    }
                }
                if (!string.IsNullOrEmpty(folder) && GUILayout.Button("Use project reports", EditorStyles.toolbarButton))
                {
                    folder = null;
                    Refresh();
                }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!Directory.Exists(DirectoryPath)))
                    if (GUILayout.Button("Reveal folder", EditorStyles.toolbarButton)) EditorUtility.RevealInFinder(DirectoryPath);
            }

            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            EditorGUILayout.LabelField(DirectoryPath, EditorStyles.wordWrappedMiniLabel);
            if (!string.IsNullOrEmpty(readError)) EditorGUILayout.HelpBox(readError, MessageType.Warning);
            if (ignoredReports > 0)
                EditorGUILayout.HelpBox($"{ignoredReports} report(s) could not be read or validated.", MessageType.Warning);
            if (reports.Length == 0)
            {
                EditorGUILayout.HelpBox("No saved comparisons. Run the visual regression PlayMode suite or choose its output folder.",
                    MessageType.Info);
                return;
            }

            var index = EditorGUILayout.Popup("Comparison", selectedIndex, labels);
            if (index != selectedIndex) Select(index);
            var report = reports[selectedIndex];
            EditorGUILayout.LabelField($"{report.width} × {report.height} · {report.graphicsDeviceType} · {report.colorSpace} · Unity {report.unityVersion}",
                EditorStyles.wordWrappedLabel);
            if (DateTimeOffset.TryParseExact(report.capturedAt, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                EditorGUILayout.LabelField($"Captured {date.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}");
            if (report.HasComparison)
                EditorGUILayout.LabelField($"{report.changedPixels:N0} pixels changed ({report.changedRatio:P2}) · Allowed {report.allowedRatio:P2} · Channel tolerance {report.channelTolerance}",
                    EditorStyles.wordWrappedLabel);
            else
                EditorGUILayout.HelpBox(BaselineStatus(report.status), MessageType.Warning);

            if (!string.IsNullOrEmpty(actualError)) EditorGUILayout.HelpBox("Actual image. " + actualError, MessageType.Warning);
            if (!string.IsNullOrEmpty(diffError)) EditorGUILayout.HelpBox("Diff image. " + diffError, MessageType.Warning);
            var region = EditorGUILayout.GetControlRect(false, Mathf.Clamp(position.height * .65f, 170, 530));
            if (report.HasComparison)
            {
                const float gutter = 8;
                var width = (region.width - gutter) / 2;
                DrawImage(new Rect(region.x, region.y, width, region.height), "Actual", actual);
                DrawImage(new Rect(region.x + width + gutter, region.y, width, region.height), "Diff", diff);
            }
            else DrawImage(region, "Actual", actual);

            if (diff) EditorGUILayout.LabelField("Pink pixels exceed the channel tolerance.", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Reveal comparison JSON"))
                EditorUtility.RevealInFinder(Path.Combine(DirectoryPath, report.caseId + ".json"));
        }

        static string BaselineStatus(string status) => status switch
        {
            "BASELINE_MISSING" => "The baseline PNG is missing.",
            "BASELINE_INVALID" => "Unity could not read the baseline PNG.",
            _ => "The baseline and screenshot use different dimensions."
        };

        static void DrawImage(Rect region, string label, Texture2D image)
        {
            GUI.Label(new Rect(region.x, region.y, region.width, EditorGUIUtility.singleLineHeight), label, EditorStyles.boldLabel);
            region.yMin += EditorGUIUtility.singleLineHeight + 2;
            GUI.Box(region, GUIContent.none);
            if (image) GUI.DrawTexture(region, image, ScaleMode.ScaleToFit);
        }
    }
}

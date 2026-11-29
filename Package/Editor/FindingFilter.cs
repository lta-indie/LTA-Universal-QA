using System;
using System.Collections.Generic;
using System.Linq;

namespace LTA.UniversalQA
{
    internal enum FindingSeverity { All, Error, Warning, Info, Other }

    internal static class FindingFilter
    {
        internal static FindingSeverity Severity(string code) => code switch
        {
            "CANVAS_DISCOVERED" or "UI_SCALER_DISCOVERED" or "UI_DOCUMENT_DISCOVERED" or "SCROLL_VIEW_DISCOVERED" or
                "SDK_DECLARED" or "SDK_FILE_MARKER" or "NATIVE_PLUGIN_DECLARED" => FindingSeverity.Info,
            "UI_OVERFLOW" or "SAFE_AREA" or "FOLD_HINGE" or "DISPLAY_CUTOUT" or "UI_OVERLAP" or "TMP_OVERFLOW" or
                "QA_ARTIFACT_MEMBER" or "UI_SCALER_INVALID_REFERENCE" => FindingSeverity.Warning,
            "MISSING_SCRIPT" or "BROKEN_REFERENCE" or "TMP_FONT_MISSING" or "UNREADABLE_ASSET" or "SCAN_ERROR" or
                "QA_DEFINE" or "QA_BUILD_INPUT" or "QA_AUTO_INCLUDED" or "QA_TEST_ASSEMBLIES" or "ARTIFACT_UNSUPPORTED" or
                "EMPTY_ARTIFACT" or "BUILD_RECEIPT_MISSING" or "BUILD_IDENTITY_MISMATCH" or "BUILD_HASH_MISMATCH" or
                "BUILD_ARTIFACT_INVALID" or "UNITY_TEST_FAILURE" => FindingSeverity.Error,
            _ => FindingSeverity.Other
        };

        internal static string[] Codes(IEnumerable<Finding> findings) => findings.Select(item => item.code)
            .Where(code => !string.IsNullOrEmpty(code)).Distinct(StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray();

        internal static Finding[] Apply(IEnumerable<Finding> findings, FindingSeverity severity, string code, string query)
        {
            query = query?.Trim();
            return findings.Where(item =>
                (severity == FindingSeverity.All || Severity(item.code) == severity) &&
                (string.IsNullOrEmpty(code) || item.code == code) &&
                (string.IsNullOrEmpty(query) || Contains(item.code, query) || Contains(item.location, query) || Contains(item.detail, query)))
                .ToArray();
        }

        static bool Contains(string field, string query) => field != null && field.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}

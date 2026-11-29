using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace LTA.UniversalQA
{
    internal static class SdkInventory
    {
        internal static ScanReport Ads() => Scan(true);
        internal static ScanReport All() => Scan(false);

        static ScanReport Scan(bool adsOnly)
        {
            var packages = PackageInfo.GetAllRegisteredPackages();
            var paths = AssetDatabase.GetAllAssetPaths();
            var report = new ScanReport { kind = adsOnly ? "ads-sdk-inventory" : "project-sdk-inventory", assets = packages.Length };
            foreach (var package in packages)
            {
                var provider = Identify(package.name, adsOnly);
                if (provider == null) continue;
                var version = Regex.IsMatch(package.version ?? "", @"\A[0-9]+(\.[0-9]+){0,4}([+-][A-Za-z0-9.-]{1,32})?\z")
                    ? package.version : "unknown";
                report.findings.Add(new Finding("SDK_DECLARED", provider, $"Unity package {package.name} · version {version} · runtime NOT_VERIFIED"));
            }
            foreach (var root in LegacyMarkers.Where(root => paths.Any(path => path == root.path)))
                report.findings.Add(new Finding("SDK_FILE_MARKER", root.provider, "Legacy asset directory present · runtime NOT_VERIFIED",
                    FindingTarget.ForAsset(root.path)));
            if (!adsOnly)
                foreach (var root in NativeMarkers.Where(root => paths.Any(path => path == root.path)))
                    report.findings.Add(new Finding("SDK_FILE_MARKER", root.provider, "Project SDK directory present · runtime NOT_VERIFIED",
                        FindingTarget.ForAsset(root.path)));
            return report;
        }

        static readonly (string provider, string path)[] LegacyMarkers =
        {
            ("AppLovin MAX", "Assets/MaxSdk"), ("Google Mobile Ads", "Assets/GoogleMobileAds"),
            ("LevelPlay", "Assets/IronSource"), ("LevelPlay", "Assets/LevelPlay")
        };

        static readonly (string provider, string path)[] NativeMarkers =
        {
            ("Firebase", "Assets/Firebase"), ("Photon", "Assets/Photon"), ("Mirror", "Assets/Mirror"),
            ("Google Play Games", "Assets/GooglePlayGames")
        };

        internal static string Identify(string name, bool adsOnly)
        {
            if (name == "com.unity.services.levelplay") return "LevelPlay";
            if (name == "com.unity.ads") return "Unity Ads";
            if (name == "com.google.ads.mobile") return "Google Mobile Ads";
            if (name.StartsWith("com.google.ads.mobile.mediation.", StringComparison.Ordinal)) return "Google Mobile Ads mediation";
            if (name.StartsWith("com.applovin.mediation.", StringComparison.Ordinal)) return "AppLovin MAX";
            if (adsOnly) return null;
            if (name.StartsWith("com.google.firebase.", StringComparison.Ordinal)) return "Firebase";
            return name switch
            {
                "com.unity.purchasing" => "Unity IAP",
                "com.google.play.games" => "Google Play Games",
                "com.google.play.billing" => "Google Play Billing",
                "com.unity.services.analytics" => "Unity Analytics",
                "com.unity.mobile.notifications" => "Unity Mobile Notifications",
                _ => null
            };
        }
    }
}

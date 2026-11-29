import json
import tempfile
import unittest
from pathlib import Path

from qa.android_artifact import aab_manifest
from qa.native_audit import gradle_dependencies, manifest_entries, xml_tree_entries


class NativeAuditTests(unittest.TestCase):
    def test_android_metadata_redacts_manifest_values(self):
        raw = """  E: manifest
    E: uses-feature
      A: http://schemas.android.com/apk/res/android:name(0x1)="android.hardware.touchscreen" (Raw: "ignored")
      A: http://schemas.android.com/apk/res/android:required(0x2)=false
    E: application
      E: provider
        A: http://schemas.android.com/apk/res/android:name(0x1)="example.android.StartupProvider"
        A: http://schemas.android.com/apk/res/android:exported(0x2)=false
      E: meta-data
        A: http://schemas.android.com/apk/res/android:name(0x1)="example.ad.APP_KEY"
        A: http://schemas.android.com/apk/res/android:value(0x2)="SENSITIVE-FIXTURE-VALUE"
"""
        result = manifest_entries(xml_tree_entries(raw))
        self.assertEqual(result["startup_provider_candidates"][0]["class"], "example.android.StartupProvider")
        self.assertFalse(result["required_features"][0]["required"])
        self.assertNotIn("SENSITIVE", json.dumps(result))
        self.assertNotIn("APP_KEY", json.dumps(result))

    def test_gradle_report_keeps_the_selected_version(self):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "deps.txt"
            source.write_text("+--- com.example:plugin:1.0 -> 2.0\n\\--- com.example:plugin:2.0\n", encoding="utf-8")
            self.assertEqual(gradle_dependencies(source), [{
                "coordinate": "com.example:plugin", "requested": ["1.0", "2.0"], "selected": ["2.0"],
            }])

    def test_bundle_manifest_extracts_providers_without_configuration_values(self):
        value = aab_manifest("""<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="example.app">
            <application>
                <provider android:name="example.android.StartupProvider" android:exported="false" />
                <meta-data android:name="example.ads.API_KEY" android:value="SECRET-FIXTURE-VALUE" />
            </application>
        </manifest>""")
        self.assertEqual(value["native_metadata"]["startup_provider_candidates"][0]["class"], "example.android.StartupProvider")
        self.assertNotIn("SECRET-FIXTURE-VALUE", json.dumps(value))
        self.assertNotIn("API_KEY", json.dumps(value))

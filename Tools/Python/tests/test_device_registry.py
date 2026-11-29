import tempfile
import unittest
from pathlib import Path

from qa.device_registry import android_observation, build_registry, google_play, unity_device


class DeviceRegistryTests(unittest.TestCase):
    def test_google_play_import_keeps_versions_per_model_and_unknown_capabilities(self):
        csv = ('Manufacturer,Model Name,Model Code,RAM,Screen Sizes,ABIs,Android SDK versions\n'
               'Example,Fixture,abc,4096,"1080x1920,1440x2560","arm64-v8a,x86_64","33,35"\n')
        item, = google_play(csv, {"file": "fixture.csv"})
        self.assertEqual(item["sdkCapabilities"]["androidApiLevels"], ["33", "35"])
        self.assertEqual(item["screens"][1], {"width": 1440, "height": 2560})
        self.assertTrue(all(entry["state"] == "Unknown" for entry in item["capabilities"]))
        self.assertEqual(item["verification"], "NOT_VERIFIED")

    def test_simulator_retains_orientation_and_cutouts(self):
        item = unity_device({"version": 1, "friendlyName": "Fixture", "screens": [
            {"width": 600, "height": 1200, "orientations": [
                {"orientation": 1, "cutouts": [{"x": 0, "y": 1140, "width": 120, "height": 60}]}
            ]}
        ]}, {})
        self.assertEqual(item["screens"][0]["orientations"][0]["cutouts"][0]["height"], 60)
        with self.assertRaises(ValueError):
            unity_device({"version": 1, "friendlyName": "Broken", "screens": [{"width": -1, "height": 1}]}, {})

    def test_generic_pc_signal_is_not_google_play_games(self):
        features = "feature:android.hardware.type.pc\nfeature:android.hardware.touchscreen\n"
        observed = android_observation(features, {"ro.product.model": "Fixture", "ro.build.version.sdk": "35"})
        signals = observed["sdkCapabilities"]["platformSignals"]
        self.assertTrue(signals["Android PC form factor"])
        self.assertFalse(signals["Google Play Games on PC"])
        self.assertFalse(signals["ChromeOS"])

    def test_avd_configuration_never_claims_runtime_coverage(self):
        with tempfile.TemporaryDirectory() as directory:
            config = Path(directory) / "config.ini"
            config.write_text("AvdId=Fixture\nabi.type=x86_64\nhw.lcd.width=1080\nhw.lcd.height=1920", encoding="utf-8")
            result = build_registry([("avd", config), ("avd", config)])
        self.assertEqual(len(result["profiles"]), 1)
        self.assertEqual(result["profiles"][0]["sourceKind"], "avd")
        self.assertTrue(all(item["status"] != "PASS" for item in result["matrix"]))
        self.assertTrue(all(item["status"] == "NOT_APPLICABLE" for item in result["matrix"] if item["family"] == "Native Desktop"))

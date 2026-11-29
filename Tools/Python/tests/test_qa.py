import json
import hashlib
import plistlib
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4
from zipfile import ZipFile

from qa.apple import inventory, simulator_smoke
from qa.artifact import inspect_artifact
from qa.catalog import load_catalog
from qa.catalog_import import parse_page
from qa.evidence import entry_digest
from qa.matrix import BASE_ARTIFACT_CHECKS, UNITY_ARTIFACT_CHECKS, create_report, runtime_destinations
from qa.unity import read_test_results, test as run_unity_tests


class CompatibilityTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        (self.root / "evidence.txt").write_text("Synthetic unit-test fixture", encoding="utf-8")
        self.artifact_hash = "a" * 64
        self.revision = "b" * 40
        self.build_id = uuid4().hex
        self.bundle_id = "com.example.fixture"
        self.profile = {
            "project": "example", "suites": {"ios": {"minimums": {"unity": "16.0"},
                                                   "latest_supported": "18.0", "tests": ["smoke"]}},
            "builds": {"Release": {"release": True, "revision": self.revision,
                                   "build_id": self.build_id, "bundle_id": self.bundle_id}},
            "destinations": [],
            "release_gate": {"evidence_approvals": []},
        }
        check_names = BASE_ARTIFACT_CHECKS | UNITY_ARTIFACT_CHECKS | {"native-signature-architectures"}
        self.build = {"Release": {"minimum_os": "16.0", "fingerprint": self.artifact_hash, "bundle_id": self.bundle_id,
                                  "platforms": ["iPhoneOS"], "checks": [{"check": name, "status": "PASS"} for name in check_names]}}

    def destination(self, os_version, kind="simulator", channel="stable"):
        return {"suite": "ios", "device": f"{kind}-{os_version}", "os": "iOS",
                "version": os_version, "kind": kind, "channel": channel}

    def result(self, profile=None, evidence=()):
        return create_report(profile or self.profile, evidence, self.root, self.build)

    def evidence(self, row, approve=True, **extra):
        files = [{"path": "evidence.txt", "sha256": hashlib.sha256((self.root / "evidence.txt").read_bytes()).hexdigest()}]
        entry = {**row, "build": "Release", "test": "smoke", "status": "PASS", "schema_version": 1,
                 "fingerprint": self.artifact_hash, "revision": self.revision, "build_id": self.build_id,
                 "run_id": uuid4().hex, "adapter": "apple-xcresult", "files": files,
                 "recorded_at": (datetime.now(timezone.utc) - timedelta(minutes=1)).isoformat(), **extra}
        if approve:
            self.profile["release_gate"]["evidence_approvals"].append({"sha256": entry_digest(entry), "approved_by": "test QA reviewer"})
        return entry

    def require_att(self):
        row = self.destination("18.0")
        self.profile["suites"]["ios"].update(minimums={"unity": "18.0"}, tests=["smoke", "native:att"])
        self.profile["destinations"] = [row]
        return row

    def test_catalog_models_have_apple_sources_and_include_duo(self):
        records = load_catalog()
        duo = next(r for r in records if r["family"] == "iPhone Duo")
        self.assertEqual(len(duo["display"]), 2)
        self.assertGreater(len(records), 300)
        self.assertTrue(all("Series" not in d["name"] for d in records if d["family"] == "Apple Watch SE"))

    def test_import_preserves_model_ids_without_inventing_variants(self):
        page = "<h2>Apple Watch Series 10</h2><p>Model: A1234</p><h3>Apple Watch SE</h3><p>Model: A2345</p>"
        results = parse_page(page, "https://support.apple.com/en-us/108056", "watchOS", "Apple Watch")
        self.assertEqual([(r["family"], r["identifiers"]) for r in results],
                         [("Apple Watch", ["A1234"]), ("Apple Watch SE", ["A2345"])])

    def test_old_os_and_optional_suites_not_applicable(self):
        self.profile["destinations"] = [self.destination("15.9")]
        report = self.result()
        self.assertEqual(report["matrix"][0]["status"], "NOT_APPLICABLE")
        self.assertEqual(next(r for r in report["matrix"] if r["suite"] == "carplay")["status"], "NOT_APPLICABLE")
        self.assertEqual(report["gate"]["status"], "BLOCKED")

    def test_fixtures_beta_and_stale_build_cannot_unlock_release(self):
        minimum = self.destination("16.0", "fixture")
        latest = self.destination("18.0", channel="beta")
        stable = self.destination("18.0")
        self.profile["destinations"] = [minimum, latest, stable]
        report = self.result(evidence=[self.evidence(minimum), self.evidence(latest),
                                       self.evidence(stable, fingerprint="stale")])
        self.assertEqual(report["gate"]["verified_rows"]["simulator"], 0)
        self.assertEqual(report["gate"]["status"], "BLOCKED")

    def test_release_can_pass_with_matching_minimum_and_latest_evidence(self):
        minimum, latest = self.destination("16"), self.destination("18")
        self.profile["destinations"] = [minimum, latest]
        self.assertEqual(self.result(evidence=[self.evidence(minimum), self.evidence(latest)])["gate"]["status"], "PASS")
        self.profile["suites"]["ios"]["required_physical_models"] = ["A1234"]
        self.assertEqual(self.result(evidence=[self.evidence(minimum), self.evidence(latest)])["gate"]["status"], "BLOCKED")

    def test_required_test_cannot_skip_itself(self):
        row = self.require_att()
        smoke = self.evidence(row)
        att = self.evidence(row, test="native:att", status="NOT_APPLICABLE", files=[])
        report = self.result(evidence=[smoke, att])
        self.assertEqual(report["matrix"][0]["tests"][1]["status"], "BLOCKED")
        self.assertEqual(report["gate"]["status"], "BLOCKED")
        self.assertEqual(report["gate"]["verified_rows"]["simulator"], 0)

    def test_legacy_or_unapproved_pass_cannot_open_gate(self):
        row = self.require_att()
        smoke = self.evidence(row)
        legacy = self.evidence(row, test="native:att", schema_version=None, files=["evidence.txt"], recorded_at="audit-fixture")
        unapproved = self.evidence(row, approve=False, test="native:att")
        for claim, reason in ((legacy, "Legacy"), (unapproved, "approval")):
            with self.subTest(reason=reason):
                report = self.result(evidence=[smoke, claim])
                self.assertEqual(report["gate"]["status"], "BLOCKED")
                self.assertIn(reason, report["matrix"][0]["tests"][1]["reason"])

    def test_evidence_revision_build_id_date_and_file_digest_are_checked(self):
        row = self.require_att()
        smoke = self.evidence(row)
        for extra, reason in (({"revision": "c" * 40}, "revision"), ({"build_id": uuid4().hex}, "Build ID"),
                              ({"recorded_at": "not-a-date"}, "timestamp")):
            with self.subTest(reason=reason):
                att = self.evidence(row, test="native:att", **extra)
                report = self.result(evidence=[smoke, att])
                self.assertEqual(report["gate"]["status"], "BLOCKED")
                self.assertIn(reason, report["matrix"][0]["tests"][1]["reason"])
        att = self.evidence(row, test="native:att")
        (self.root / "evidence.txt").write_text("Changed after approval", encoding="utf-8")
        report = self.result(evidence=[smoke, att])
        self.assertEqual(report["gate"]["status"], "BLOCKED")
        self.assertIn("SHA-256 mismatch", report["matrix"][0]["tests"][1]["reason"])

    def test_scoped_unexpired_waiver_cannot_hide_failure_or_count_as_execution(self):
        row = self.require_att()
        smoke = self.evidence(row)
        waiver = {**row, "test": "native:att", "build": "Release", "build_id": self.build_id,
                  "revision": self.revision, "fingerprint": self.artifact_hash, "approved_by": "test QA reviewer",
                  "id": "QA-101", "reason": "Synthetic waiver acceptance fixture",
                  "expires_at": (datetime.now(timezone.utc) + timedelta(days=1)).isoformat()}
        self.profile["release_gate"]["waivers"] = [waiver]
        report = self.result(evidence=[smoke])
        self.assertEqual(report["gate"]["status"], "PASS")
        self.assertEqual(report["matrix"][0]["tests"][1]["status"], "WAIVED")
        self.assertEqual(report["gate"]["verified_rows"]["simulator"], 0)
        self.assertEqual(self.result()["gate"]["status"], "BLOCKED")
        failed = self.evidence(row, test="native:att", status="FAIL")
        self.assertEqual(self.result(evidence=[smoke, failed])["gate"]["status"], "BLOCKED")
        waiver["expires_at"] = (datetime.now(timezone.utc) - timedelta(days=1)).isoformat()
        self.assertEqual(self.result(evidence=[smoke])["gate"]["status"], "BLOCKED")

    def test_missing_native_check_wrong_platform_and_other_mandatory_destination_block(self):
        row = self.require_att()
        records = [self.evidence(row), self.evidence(row, test="native:att")]
        artifact = self.build["Release"]
        self.assertEqual(self.result(evidence=records)["gate"]["status"], "PASS")
        artifact["platforms"] = ["iPhoneSimulator"]
        self.assertEqual(self.result(evidence=records)["gate"]["status"], "BLOCKED")
        artifact["platforms"] = ["iPhoneOS"]
        checks = artifact["checks"]
        artifact["checks"] = [check for check in checks if check["check"] != "native-signature-architectures"]
        self.assertEqual(self.result(evidence=records)["gate"]["status"], "BLOCKED")
        artifact["checks"] = checks
        self.profile["destinations"].append({**row, "device": "second-required-simulator"})
        self.assertEqual(self.result(evidence=records)["gate"]["status"], "BLOCKED")

    def test_raised_artifact_floor_removes_obsolete_intermediate(self):
        self.build["Release"]["minimum_os"] = "17.0"
        self.profile["suites"]["ios"]["intermediate"] = ["16.5"]
        minimum, latest = self.destination("17"), self.destination("18")
        self.profile["destinations"] = [minimum, latest]
        report = self.result(evidence=[self.evidence(minimum), self.evidence(latest)])
        self.assertEqual(report["gate"]["status"], "PASS")

    def test_simulator_cannot_prove_physical_metrics(self):
        destination = self.destination("18.0")
        self.profile["destinations"] = [destination]
        self.profile["suites"]["ios"]["tests"] = ["hardware:thermal"]
        report = self.result(evidence=[self.evidence(destination, test="hardware:thermal")])
        self.assertEqual(report["matrix"][0]["tests"][0]["status"], "NOT_APPLICABLE")

    def test_storekit_requires_sandbox_evidence(self):
        destination = self.destination("18.0")
        self.profile["destinations"] = [destination]
        self.profile["suites"]["ios"]["tests"] = ["native:storekit"]
        report = self.result(evidence=[self.evidence(destination, test="native:storekit", environment="production")])
        self.assertEqual(report["matrix"][0]["status"], "BLOCKED")

    def test_missing_evidence_file_rejected(self):
        row = self.destination("18.0")
        with self.assertRaisesRegex(ValueError, "evidence file"):
            self.result(evidence=[self.evidence(row, files=["../outside.txt"])])

    def test_runtime_discovery_has_unclassified_channel_and_ipad_os(self):
        raw = {"simulator": {"runtimes": [{"identifier": "r1", "name": "iOS 18.0",
                                          "version": "18.0", "isAvailable": True}],
                             "devices": {"r1": [{"name": "iPad", "udid": "sim-1", "isAvailable": True,
                                                 "deviceTypeIdentifier": "com.apple.CoreSimulator.SimDeviceType.iPad-Air"}]}}}
        self.assertEqual(runtime_destinations(raw)[0]["os"], "iPadOS")
        self.assertEqual(runtime_destinations(raw)[0]["channel"], "unclassified")

    def test_windows_native_commands_report_blocked(self):
        with patch("qa.apple.platform.system", return_value="Windows"):
            self.assertEqual(inventory()["status"], "BLOCKED")
            self.assertEqual(simulator_smoke("none", self.root, self.root)["status"], "BLOCKED")

    def test_unity_result_distinguishes_empty_and_failed_runs(self):
        path = self.root / "result.xml"
        path.write_text('<test-run total="0" result="Passed" />', encoding="utf-8")
        self.assertEqual(read_test_results(path)["status"], "NOT_RUN")
        path.write_text('<test-run total="1" failed="1" result="Failed"><test-case fullname="Game.Test" result="Failed"><failure><message>Expected true</message></failure></test-case></test-run>', encoding="utf-8")
        parsed = read_test_results(path)
        self.assertEqual(parsed["status"], "FAIL")
        self.assertEqual(parsed["failures"][0]["test"], "Game.Test")

    def test_unity_cli_separates_headless_and_visual_playmode(self):
        project = self.root / "project"
        (project / "ProjectSettings").mkdir(parents=True)
        (project / "ProjectSettings" / "ProjectVersion.txt").touch()
        editor = self.root / "Unity.exe"
        editor.touch()
        with patch("qa.unity.run", return_value={"exit_code": 2}) as process:
            headless = run_unity_tests(project, editor, self.root / "headless", "PlayMode")
            args = process.call_args.args
            self.assertIn("-nographics", args)
            self.assertEqual(args[args.index("-testCategory") + 1], "!LTA.Visual")
            self.assertIsNone(headless["visual_output"])
            run_unity_tests(project, editor, self.root / "graphics", "PlayMode", "d3d11", "LTA.Visual")
            args = process.call_args.args
            self.assertNotIn("-nographics", args)
            self.assertIn("-force-d3d11", args)
            self.assertEqual(args[args.index("-testCategory") + 1], "LTA.Visual")
            self.assertEqual(Path(args[args.index("-ltaQaVisualOutput") + 1]), self.root / "graphics" / "visual")

    def test_native_artifact_detects_qa_leak_without_unpacking(self):
        path = self.root / "sample.ipa"
        info = {"CFBundleIdentifier": "com.example.product", "CFBundleVersion": "1",
                "CFBundleExecutable": "Game", "MinimumOSVersion": "17.0"}
        with ZipFile(path, "w") as output:
            output.writestr("Payload/Game.app/Info.plist", plistlib.dumps(info))
            output.writestr("Payload/Game.app/Game", b"synthetic")
            output.writestr("Payload/Game.app/Tests.storekit", json.dumps({"fixture": True}))
        artifact = inspect_artifact(path)
        self.assertEqual(artifact["minimum_os"], "17.0")
        self.assertEqual(next(c for c in artifact["checks"] if c["check"] == "qa-content-exclusion")["status"], "FAIL")

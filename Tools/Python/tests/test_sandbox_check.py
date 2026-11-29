import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from qa.sandbox_check import (
    SOURCE_DIRS, VISUAL_CASES, create_snapshot, file_digest, python_suite, sandbox_check, validate_visuals,
)
from qa.unity import test as run_unity_tests


class SandboxCheckTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.repository = self.root / "repo"
        for directory in SOURCE_DIRS:
            (self.repository / directory).mkdir(parents=True)
        self.project = self.repository / "Sandbox"
        (self.project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.21f1\n")
        self.asset = self.project / "Assets/fixture.txt"
        self.asset.write_text("original")

    def test_snapshot_keeps_only_the_declared_inputs(self):
        (self.project / "Library").mkdir()
        (self.project / "Library/private-cache").write_text("cache")
        cached = self.repository / "Tools/Python/qa/__pycache__"
        cached.mkdir()
        (cached / "cached.pyc").write_bytes(b"cache")
        output = self.root / "source"
        manifest = self.root / "manifest.json"
        inputs = create_snapshot(self.repository, output, manifest)
        self.assertEqual(json.loads(manifest.read_text()), inputs)
        self.assertEqual((output / "Sandbox/Assets/fixture.txt").read_text(), "original")
        self.assertEqual(inputs["Sandbox/Assets/fixture.txt"], file_digest(self.asset))
        self.assertFalse((output / "Sandbox/Library").exists())
        self.assertFalse((output / "Tools/Python/qa/__pycache__").exists())

    def test_python_zero_or_skipped_tests_cannot_pass(self):
        for count, outcome in ((0, "OK"), (3, "OK (skipped=1)")):
            with self.subTest(outcome=outcome), patch("qa.sandbox_check.run") as run:
                run.return_value = {"command": ["python"], "exit_code": 0, "stdout": "",
                                    "stderr": f"Ran {count} tests in 0.1s\n\n{outcome}\n"}
                self.assertEqual(python_suite(self.repository, self.root, 30)["status"], "NOT_RUN")

    def test_snapshot_rejects_an_importer_guid_that_would_hide_a_test(self):
        self.asset.with_suffix(".txt.meta").write_text("fileFormatVersion: 2\nguid: " + "a" * 33 + "\n")
        with self.assertRaisesRegex(ValueError, "Invalid Unity metadata GUID"):
            create_snapshot(self.repository, self.root / "source", self.root / "manifest.json")

    def test_modified_snapshot_blocks_a_passing_run(self):
        def unity_lane(lane, project, editor, out, version, timeout):
            (project / "Assets/fixture.txt").write_text("changed")
            return {"status": "PASS"}

        with patch("qa.sandbox_check.python_suite", return_value={"status": "PASS"}), \
                patch("qa.sandbox_check.unity_lane", side_effect=unity_lane):
            result = sandbox_check(self.repository, self.root / "unity", self.root / "report")
        self.assertEqual(result["status"], "BLOCKED")
        self.assertEqual(result["source"]["changed_paths"], ["Sandbox/Assets/fixture.txt"])
        self.assertEqual(self.asset.read_text(), "original")

    def test_visual_capture_must_match_recorded_hash(self):
        visuals = self.root / "visual"
        visuals.mkdir()
        baselines = self.project / "QA/Baselines"
        baselines.mkdir()
        for name in (*VISUAL_CASES, "intentional-regression"):
            is_control = name == "intentional-regression"
            baseline = baselines / f"{'portrait' if is_control else name}.png"
            baseline.write_bytes(b"baseline")
            actual = visuals / f"{name}-actual.png"
            actual.write_bytes(b"image")
            diff = visuals / f"{name}-diff.png"
            diff.write_bytes(b"diff")
            row = {"caseId": name, "status": "REGRESSION" if is_control else "PASS", "unityVersion": "6000.3.21f1",
                   "graphicsDeviceType": "Direct3D11", "actualFile": actual.name, "diffFile": diff.name,
                   "actualSha256": file_digest(actual), "baselineSha256": file_digest(baseline),
                   "changedPixels": 100 if is_control else 0}
            (visuals / f"{name}.json").write_text(json.dumps(row))
        self.assertEqual(len(validate_visuals(visuals, self.project, "6000.3.21f1")), 6)
        (visuals / "portrait-actual.png").write_bytes(b"changed image")
        with self.assertRaisesRegex(ValueError, "portrait"):
            validate_visuals(visuals, self.project, "6000.3.21f1")

    def test_unusable_unity_xml_keeps_a_blocked_result(self):
        editor = self.root / "unity"
        editor.touch()
        output = self.root / "unity-output"

        def run(*args, **kwargs):
            (output / "results.xml").write_text("<test-run bad")
            return {"command": args, "exit_code": 0, "stdout": "", "stderr": ""}

        with patch("qa.unity.run", side_effect=run):
            result = run_unity_tests(self.project, editor, output, "EditMode")
        self.assertEqual(result["status"], "BLOCKED")
        self.assertIn("unusable NUnit", result["reason"])

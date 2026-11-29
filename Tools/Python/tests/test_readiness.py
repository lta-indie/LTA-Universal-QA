import tempfile
import unittest
from pathlib import Path

from qa.evidence import entry_digest
from qa.readiness import REQUIRED, build_checks
from qa.sandbox_check import file_digest


class ReleaseReadinessTests(unittest.TestCase):
    def test_missing_or_editor_only_evidence_blocks_physical_coverage(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            artifact = root / "controlled-fixture.bin"
            artifact.write_bytes(b"unit-test artifact")
            raw = root / "observed.txt"
            raw.write_bytes(b"unit-test control")
            build = {"artifact": artifact.name, "fingerprint": file_digest(artifact), "revision": "a" * 40,
                     "build_id": "1" * 32, "platform": "Android", "configuration": "Release"}
            entry = {"schema_version": 1, "build": "app", "kind": "artifact", "check": "physical-compatibility",
                     "platform": "Android", "configuration": "Release", "environment": "unity-editor",
                     "hardware_model": "Fixture", "os": "15", "fingerprint": build["fingerprint"], "revision": build["revision"],
                     "build_id": build["build_id"], "run_id": "2" * 32, "adapter": "manual-review",
                     "status": "PASS", "recorded_at": "2025-01-01T00:00:00Z",
                     "files": [{"path": raw.name, "sha256": file_digest(raw)}]}
            profile = {"builds": {"app": build}, "release_gate": {"evidence_approvals": [
                {"sha256": entry_digest(entry), "approved_by": "test control"}]}}
            result = build_checks(profile, root, [entry], root)
            by_check = {row["check"]: row["status"] for row in result}
            self.assertEqual(by_check["release-artifact"], "PASS")
            self.assertTrue(all(by_check[check] == "BLOCKED" for check in REQUIRED))
            artifact.write_bytes(b"different content")
            self.assertEqual(build_checks(profile, root, [entry], root)[0]["status"], "BLOCKED")

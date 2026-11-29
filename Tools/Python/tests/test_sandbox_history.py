import json
import tempfile
import unittest
from pathlib import Path

from qa.evidence import entry_digest
from qa.sandbox_check import SOURCE_DIRS, UNITY_LANES, evidence_paths, file_digest, source_files
from qa.sandbox_history import render_history, sandbox_history
from qa.unity import read_execution_result


class SandboxHistoryTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()

    def make_run(self, name, minute, *, asset="initial", failed=False):
        run = self.root / name
        snapshot = run / "source"
        for relative in SOURCE_DIRS:
            (snapshot / relative).mkdir(parents=True)
        (snapshot / "Sandbox/ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.21f1\n")
        (snapshot / "Sandbox/Assets/fixture.txt").write_text(asset)
        manifest = source_files(snapshot)
        (run / "source-manifest.json").write_text(json.dumps(manifest))
        (run / "python-unittest.log").write_text("Ran 2 tests in 0.1s\n\nOK\n")
        lanes = {"python": {"status": "PASS", "exit_code": 0, "total": 2, "log": "python-unittest.log"}}
        lanes.update({name: {"status": "BLOCKED", "reason": "<script>test</script>"} for name, _, _ in UNITY_LANES})
        if failed:
            xml = run / "editmode/results.xml"
            xml.parent.mkdir()
            xml.write_text(
                '<test-run total="1" passed="0" failed="1" result="Failed"><test-case name="case" result="Failed">'
                '<failure><message>Regression</message></failure></test-case></test-run>')
            lanes["editmode"] = {**read_execution_result(xml, 1), "operation": {"exit_code": 1},
                                 "mode": "EditMode", "graphics": "headless", "test_category": None}
        report = {
            "kind": "local-sandbox-check", "status": "FAIL" if failed else "BLOCKED",
            "run_id": f"{minute + 1:032x}", "recorded_at": f"2026-11-29T07:{minute:02d}:00+00:00",
            "host": "Windows", "unity_version": "6000.3.21f1", "lanes": lanes,
            "source": {"manifest": "source-manifest.json", "files": len(manifest),
                       "sha256": entry_digest(manifest), "changed_paths": []},
            "files": [{"path": path.relative_to(run).as_posix(), "sha256": file_digest(path)}
                      for path in evidence_paths(run)],
        }
        (run / "report.json").write_text(json.dumps(report), encoding="utf-8")
        return run, report

    def test_history_orders_verified_runs_and_compares_inputs(self):
        earlier, _ = self.make_run("run one", 0)
        later, _ = self.make_run("run two", 1, asset="changed", failed=True)
        result = sandbox_history([later, earlier])
        self.assertEqual(result["status"], "PASS")
        self.assertEqual([run["status"] for run in result["runs"]], ["BLOCKED", "FAIL"])
        self.assertEqual(result["runs"][1]["changed_inputs_since_previous"], ["Sandbox/Assets/fixture.txt"])
        page = render_history(result, self.root / "output")
        self.assertIn("run%20two/editmode/results.xml", page)
        self.assertIn("&lt;script&gt;test&lt;/script&gt;", page)
        self.assertNotIn("<script>", page)

    def test_swapped_unity_status_cannot_pass_with_a_failing_nunit_file(self):
        run, report = self.make_run("tampered-status", 0, failed=True)
        report["lanes"]["editmode"]["status"] = "PASS"
        report["status"] = "PASS"
        (run / "report.json").write_text(json.dumps(report), encoding="utf-8")
        result = sandbox_history([run])
        self.assertEqual(result["status"], "BLOCKED")
        self.assertEqual(result["runs"], [])
        self.assertIn("saved Unity evidence", result["errors"][0]["reason"])

    def test_changed_test_log_hides_the_unverified_run(self):
        run, _ = self.make_run("tampered-log", 0)
        (run / "python-unittest.log").write_text("Ran 3 tests in 0.1s\n\nOK\n")
        result = sandbox_history([run])
        self.assertEqual(result["status"], "BLOCKED")
        self.assertIn("Evidence SHA-256 mismatch", result["errors"][0]["reason"])

    def test_changed_snapshot_is_detected_with_unchanged_evidence(self):
        run, _ = self.make_run("changed-snapshot", 0)
        (run / "source/Sandbox/Assets/fixture.txt").write_text("late edit")
        result = sandbox_history([run])
        self.assertEqual(result["status"], "BLOCKED")
        self.assertIn("Source snapshot", result["errors"][0]["reason"])

    def test_paths_must_stay_inside_the_run(self):
        run, report = self.make_run("outside-run", 0)
        external = self.root / "external.txt"
        external.write_text("other")
        report["files"].append({"path": "../external.txt", "sha256": file_digest(external)})
        (run / "report.json").write_text(json.dumps(report), encoding="utf-8")
        result = sandbox_history([run])
        self.assertEqual(result["status"], "BLOCKED")
        self.assertIn("outside the run", result["errors"][0]["reason"])

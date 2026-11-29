import hashlib
import json
import platform
import re
import shutil
import sys
from datetime import datetime, timezone
from pathlib import Path
from uuid import uuid4

from .apple import run
from .evidence import entry_digest, revision
from .unity import test as test_unity


SOURCE_DIRS = (
    "Package", "Sandbox/Assets", "Sandbox/Packages", "Sandbox/ProjectSettings", "Sandbox/QA",
    "Tools/Python/data", "Tools/Python/fixtures", "Tools/Python/qa", "Tools/Python/tests",
)
UNITY_LANES = (
    ("editmode", "EditMode", "headless"),
    ("playmode-headless", "PlayMode", "headless"),
    ("playmode-d3d11", "PlayMode", "d3d11"),
)
VISUAL_CASES = ("portrait", "landscape", "square", "dual-hinge", "ultrawide")


def file_digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def source_files(root):
    files = {}
    for name in SOURCE_DIRS:
        directory = root / name
        if not directory.is_dir() or not directory.resolve().is_relative_to(root):
            raise ValueError(f"Missing Sandbox source directory: {name}")
        for path in directory.rglob("*"):
            relative = path.relative_to(root)
            if "__pycache__" in relative.parts or path.suffix in {".pyc", ".pyo"} or not path.is_file():
                continue
            if not path.resolve().is_relative_to(root):
                raise ValueError(f"Sandbox source points outside the checkout: {relative}")
            if name in {"Package", "Sandbox/Assets"} and path.suffix == ".meta":
                if not re.search(r"^guid: [0-9a-f]{32}[ \t]*$", path.read_text(encoding="utf-8-sig"), re.MULTILINE):
                    raise ValueError(f"Invalid Unity metadata GUID: {relative}")
            files[relative.as_posix()] = file_digest(path)
    return files


def create_snapshot(repo, snapshot, manifest_path):
    before = source_files(repo)
    for name in SOURCE_DIRS:
        (snapshot / name).mkdir(parents=True, exist_ok=True)
    for relative in before:
        target = snapshot / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(repo / relative, target)
    if source_files(snapshot) != before or source_files(repo) != before:
        raise ValueError("Sandbox source changed while it was being copied")
    manifest_path.write_text(json.dumps(before, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return before


def python_result(output, exit_code):
    count = re.search(r"^Ran ([0-9]+) tests? in ", output, re.MULTILINE)
    total = int(count[1]) if count else 0
    status = "BLOCKED" if exit_code is None else "FAIL" if exit_code else "NOT_RUN"
    if exit_code == 0 and total and re.search(r"^OK[ \t]*$", output, re.MULTILINE):
        status = "PASS"
    return {"status": status, "total": total}


def python_suite(snapshot, out, timeout):
    result = run(sys.executable, "-B", "-m", "unittest", "discover", "-s", "tests",
                 cwd=snapshot / "Tools/Python", timeout=timeout)
    output = result["stdout"] + result["stderr"]
    log = out / "python-unittest.log"
    log.write_text(output, encoding="utf-8")
    return {**python_result(output, result["exit_code"]), "command": result["command"],
            "exit_code": result["exit_code"], "log": log.name}


def validate_visuals(directory, project, version):
    outcomes = []
    for name in (*VISUAL_CASES, "intentional-regression"):
        baseline = "portrait" if name == "intentional-regression" else name
        expected = "REGRESSION" if name == "intentional-regression" else "PASS"
        value = json.loads((directory / f"{name}.json").read_text(encoding="utf-8"))
        actual, diff = f"{name}-actual.png", f"{name}-diff.png"
        if (value["caseId"] != name or value["status"] != expected or value["unityVersion"] != version
                or value["graphicsDeviceType"] != "Direct3D11" or value["actualFile"] != actual or value["diffFile"] != diff
                or value["actualSha256"] != file_digest(directory / actual)
                or value["baselineSha256"] != file_digest(project / "QA" / "Baselines" / f"{baseline}.png")
                or not (directory / diff).stat().st_size):
            raise ValueError(f"Invalid or incomplete visual evidence for {name}")
        outcomes.append({"case": name, "status": expected, "changed_pixels": value["changedPixels"]})
    return outcomes


def verify_unity_output(result, directory, project, version, graphics):
    try:
        if result["status"] == "PASS":
            log = (directory / "unity.log").read_text(encoding="utf-8", errors="replace")
            match = re.search(r"^Initialize engine version: (\S+)", log, re.MULTILINE)
            result["observed_unity_version"] = match[1] if match else None
            if result["observed_unity_version"] != version:
                result.update(status="BLOCKED", reason="Unity log does not confirm the project Editor version")
            elif graphics == "d3d11":
                result["visuals"] = validate_visuals(directory / "visual", project, version)
        return result
    except (OSError, ValueError, KeyError, TypeError) as error:
        return {**result, "status": "BLOCKED", "reason": str(error)}


def unity_lane(lane, project, editor, out, version, timeout):
    name, mode, graphics = lane
    if graphics == "d3d11" and platform.system() != "Windows":
        return {"status": "BLOCKED", "reason": "The reviewed D3D11 visual baselines require a Windows host"}
    directory = out / name
    try:
        result = test_unity(project, editor, directory, mode, graphics, timeout=timeout)
    except (OSError, ValueError, KeyError, TypeError) as error:
        return {"status": "BLOCKED", "reason": str(error)}
    return verify_unity_output(result, directory, project, version, graphics)


def sandbox_status(lanes, changed_paths):
    statuses = {lane["status"] for lane in lanes.values()}
    if "FAIL" in statuses:
        return "FAIL"
    return "PASS" if statuses == {"PASS"} and not changed_paths else "BLOCKED"


def evidence_paths(out):
    evidence = [out / "source-manifest.json", out / "python-unittest.log"]
    for name, _, _ in UNITY_LANES:
        directory = out / name
        evidence.extend((directory / "results.xml", directory / "unity.log"))
        evidence.extend(sorted((directory / "visual").glob("*")))
    return [path for path in evidence if path.is_file()]


def sandbox_check(repo, editor, out, *, timeout=1800):
    repo, editor, out = repo.resolve(), editor.resolve(), out.resolve()
    if timeout <= 0:
        raise ValueError("The lane timeout must be positive")
    if any(out.is_relative_to(repo / name) for name in SOURCE_DIRS):
        raise ValueError("Place the output outside the copied Sandbox source directories")
    out.mkdir(parents=True, exist_ok=False)
    snapshot = out / "source"
    manifest = out / "source-manifest.json"
    result = {"kind": "local-sandbox-check", "status": "BLOCKED", "run_id": uuid4().hex,
              "recorded_at": datetime.now(timezone.utc).isoformat(), "host": platform.system(),
              "scope": "Python and Unity Editor Sandbox checks", "lanes": {}, "files": []}
    try:
        inputs = create_snapshot(repo, snapshot, manifest)
        project = snapshot / "Sandbox"
        project_version = (project / "ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8-sig")
        match = re.search(r"^m_EditorVersion: (\S+)", project_version, re.MULTILINE)
        if not match:
            raise ValueError("Sandbox ProjectVersion.txt does not identify a Unity version")
        version = match[1]
        result["unity_version"] = version
        result["source"] = {"manifest": manifest.name, "sha256": entry_digest(inputs), "files": len(inputs)}
        if (repo / ".git").exists():
            head = run("git", "-C", str(repo), "rev-parse", "--verify", "HEAD", timeout=10)
            observed = head["stdout"].strip()
            result["source"]["git_head"] = observed if head["exit_code"] == 0 and revision(observed) else None
        lanes = result["lanes"]
        lanes["python"] = python_suite(snapshot, out, timeout)
        for lane in UNITY_LANES:
            lanes[lane[0]] = unity_lane(lane, project, editor, out, version, timeout)
        changed = source_files(snapshot)
        result["source"]["changed_paths"] = sorted(name for name in inputs.keys() | changed.keys()
                                                    if inputs.get(name) != changed.get(name))
        result["status"] = sandbox_status(lanes, result["source"]["changed_paths"])
        if result["source"]["changed_paths"]:
            result["reason"] = "Sandbox tests changed files in the source snapshot"
    except (OSError, ValueError) as error:
        result["reason"] = str(error)
    result["files"] = [{"path": path.relative_to(out).as_posix(), "sha256": file_digest(path)}
                       for path in evidence_paths(out)]
    return result

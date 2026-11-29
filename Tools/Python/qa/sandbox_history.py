import os
import re
from datetime import datetime, timezone
from html import escape
from pathlib import Path
from urllib.parse import quote

from .catalog import read_json
from .evidence import entry_digest, identity, nonempty, sha256, utc_timestamp
from .sandbox_check import (
    UNITY_LANES, evidence_paths, file_digest, python_result, sandbox_status, source_files, verify_unity_output,
)
from .unity import read_execution_result


LANES = ("python", *(name for name, _, _ in UNITY_LANES))


def changed_inputs(before, after):
    return sorted(name for name in before.keys() | after.keys() if before.get(name) != after.get(name))


def contained_file(root, name):
    relative = Path(name)
    path = root / relative
    if (relative.drive or relative.is_absolute() or relative.as_posix() != name
            or ".." in relative.parts or not path.resolve().is_relative_to(root)):
        raise ValueError(f"Evidence points outside the run: {name}")
    if not path.is_file():
        raise ValueError(f"Missing evidence file: {name}")
    return path


def verify_files(root, recorded):
    seen = {}
    for entry in recorded:
        name, digest = entry["path"], entry["sha256"]
        if name in seen or not sha256(digest):
            raise ValueError(f"Duplicate evidence or invalid SHA-256: {name}")
        if file_digest(contained_file(root, name)) != digest:
            raise ValueError(f"Evidence SHA-256 mismatch: {name}")
        seen[name] = digest
    if seen.keys() != {path.relative_to(root).as_posix() for path in evidence_paths(root)}:
        raise ValueError("Report file inventory differs from the recorded evidence directory")
    return seen


def verify_lanes(root, project, version, lanes):
    if set(lanes) != set(LANES):
        raise ValueError("The report needs all four Sandbox check results")
    python = lanes["python"]
    output = contained_file(root, "python-unittest.log").read_text(encoding="utf-8")
    if python.get("log") != "python-unittest.log" or any(
            python.get(key) != value for key, value in python_result(output, python["exit_code"]).items()):
        raise ValueError("Python result does not match the saved test log")

    for name, mode, graphics in UNITY_LANES:
        reported = lanes[name]
        directory = root / name
        xml = directory / "results.xml"
        if "operation" not in reported:
            if reported["status"] != "BLOCKED" or xml.exists() or (directory / "unity.log").exists():
                raise ValueError(f"{name} has inconsistent execution evidence")
            continue
        category = "!LTA.Visual" if name == "playmode-headless" else None
        if (reported["mode"], reported["graphics"], reported.get("test_category")) != (mode, graphics, category):
            raise ValueError(f"{name} does not match its Sandbox test configuration")
        result = read_execution_result(xml, reported["operation"]["exit_code"])
        actual = verify_unity_output(result, directory, project, version, graphics)
        fields = ("status", "counts", "failures", "observed_unity_version", "visuals")
        if any(actual.get(key) != reported.get(key) for key in fields):
            raise ValueError(f"{name} result does not match its saved Unity evidence")


def verify_run(root):
    report_path = contained_file(root, "report.json")
    report_digest = file_digest(report_path)
    report = read_json(report_path)
    stamp = utc_timestamp(report.get("recorded_at"))
    if (report.get("kind") != "local-sandbox-check" or not identity(report.get("run_id"))
            or stamp is None or not nonempty(report.get("host"))):
        raise ValueError("Invalid Sandbox check report identity")

    files = verify_files(root, report["files"])
    if "source-manifest.json" not in files or "python-unittest.log" not in files:
        raise ValueError("Report needs a source manifest and Python log")
    inputs = read_json(contained_file(root, "source-manifest.json"))
    source = report["source"]
    if (source["manifest"] != "source-manifest.json" or source["files"] != len(inputs)
            or source["sha256"] != entry_digest(inputs)):
        raise ValueError("Source manifest does not match its recorded SHA-256")
    snapshot = root / "source"
    if not snapshot.resolve().is_relative_to(root):
        raise ValueError("Source snapshot points outside its run directory")
    changes = changed_inputs(inputs, source_files(snapshot))
    if source["changed_paths"] != changes:
        raise ValueError("Source snapshot does not match the recorded changes")

    project = snapshot / "Sandbox"
    version_path = project / "ProjectSettings" / "ProjectVersion.txt"
    version_match = re.search(r"^m_EditorVersion: (\S+)", version_path.read_text(encoding="utf-8-sig"), re.MULTILINE)
    if not version_match or version_match[1] != report["unity_version"]:
        raise ValueError("Sandbox Editor version does not match the source snapshot")
    lanes = report["lanes"]
    verify_lanes(root, project, report["unity_version"], lanes)
    if sandbox_status(lanes, changes) != report["status"]:
        raise ValueError("Sandbox outcome does not match the lane results and source evidence")
    if file_digest(report_path) != report_digest:
        raise ValueError("Sandbox report changed during verification")
    lane_fields = ("status", "counts", "total", "reason", "failures", "visuals")
    summary = {name: {key: lanes[name][key] for key in lane_fields if key in lanes[name]} for name in LANES}
    return {
        "directory": str(root), "run_id": report["run_id"], "recorded_at": stamp.isoformat(),
        "status": report["status"], "host": report["host"], "unity_version": report["unity_version"],
        "source_sha256": source["sha256"], "report_sha256": report_digest, "lanes": summary,
        "files": sorted(files),
    }, inputs


def sandbox_history(runs):
    verified, errors, seen_ids = [], [], set()
    for root in dict.fromkeys(path.resolve() for path in runs):
        try:
            result, inputs = verify_run(root)
            run_id = result["run_id"]
            if run_id in seen_ids:
                raise ValueError(f"Duplicate run ID: {run_id}")
            seen_ids.add(run_id)
            verified.append((result, inputs))
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
            errors.append({"directory": str(root), "reason": str(error)})

    output = []
    previous_inputs = None
    for result, inputs in sorted(verified, key=lambda run: (utc_timestamp(run[0]["recorded_at"]), run[0]["run_id"])):
        result["changed_inputs_since_previous"] = (
            changed_inputs(previous_inputs, inputs) if previous_inputs is not None else None)
        output.append(result)
        previous_inputs = inputs
    return {"kind": "local-sandbox-history", "schema_version": 1, "status": "BLOCKED" if errors or not output else "PASS",
            "recorded_at": datetime.now(timezone.utc).isoformat(), "runs": output, "errors": errors}


def link(file, directory, out, label):
    path = directory / file
    try:
        url = quote(os.path.relpath(path, out).replace(os.sep, "/"), safe="/")
    except ValueError:
        url = path.as_uri()
    return f'<a href="{escape(url, quote=True)}">{escape(label)}</a>'


def render_history(history, out):
    rows, details = [], []
    files = (("report.json", "Run JSON"), ("source-manifest.json", "Source manifest"),
             ("python-unittest.log", "Python log"))
    for run in history["runs"]:
        directory = Path(run["directory"])
        run_name = escape(directory.name)
        detail_id = "run-" + run["run_id"]
        changes = run["changed_inputs_since_previous"]
        change_label = "First run" if changes is None else str(len(changes))
        link_to_run = f'<a href="#{detail_id}">{run_name}</a>'
        statuses = "".join(f'<td>{escape(run["lanes"][lane]["status"])}</td>' for lane in LANES)
        rows.append(f'<tr><td>{link_to_run}</td><td>{escape(run["status"])}</td>{statuses}<td>{change_label}</td></tr>')

        links = [link(file, directory, out, label) for file, label in files]
        for name, _, _ in UNITY_LANES:
            for file, label in (("results.xml", "NUnit"), ("unity.log", "log")):
                relative = f"{name}/{file}"
                if relative in run["files"]:
                    links.append(link(relative, directory, out, f"{name} {label}"))
        lane_notes = []
        for name in LANES:
            lane = run["lanes"][name]
            if lane.get("reason"):
                lane_notes.append(f'<li><strong>{escape(name)}</strong> {escape(str(lane["reason"]))}</li>')
            for failure in lane.get("failures", []):
                lane_notes.append(f'<li><strong>{escape(failure["test"] or name)}</strong><pre>{escape(failure["message"] or "")}</pre></li>')
        visual_links = []
        for file in run["files"]:
            if file.startswith("playmode-d3d11/visual/") and file.endswith(("-actual.png", "-diff.png")):
                visual_links.append(link(file, directory, out, Path(file).name))
        changed_list = "".join(f"<li><code>{escape(name)}</code></li>" for name in (changes or []))
        changed_section = f"<h3>Changed source inputs</h3><ul>{changed_list}</ul>" if changed_list else ""
        lane_section = f"<h3>Lane details</h3><ul>{''.join(lane_notes)}</ul>" if lane_notes else ""
        visual_section = f"<h3>Visual evidence</h3><p>{' · '.join(visual_links)}</p>" if visual_links else ""
        details.append(f'<details id="{detail_id}"><summary>{run_name} · {escape(run["status"])}</summary>'
                       f'<p>{escape(run["recorded_at"])} · {escape(run["host"])} · Unity {escape(run["unity_version"])}</p>'
                       f'<p>Source SHA-256 <code>{escape(run["source_sha256"])}</code></p>'
                       f'<p>{" · ".join(links)}</p>{changed_section}{lane_section}{visual_section}</details>')

    errors = "".join(f'<li><code>{escape(row["directory"])}</code> {escape(row["reason"])}</li>' for row in history["errors"])
    invalid_section = f"<h2>Unverified inputs</h2><ul>{errors}</ul>" if errors else ""
    return (
        '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width">'
        '<title>Sandbox check history</title><style>body{font:16px system-ui;background:#111827;color:#e9eef8;'
        'max-width:70rem;margin:2rem auto;padding:0 1rem}a{color:#a5ddff}section{overflow:auto}'
        'table{border-collapse:collapse;width:100%}td,th{text-align:left;padding:.65rem;border-bottom:1px solid #46546c}'
        'details{padding:1rem;margin-block:1rem;border:1px solid #46546c;border-radius:.5rem}'
        'summary{cursor:pointer;font-weight:650}:target{outline:2px solid #a5ddff}code,pre{overflow-wrap:anywhere}'
        'pre{white-space:pre-wrap}h3{font-size:1rem}</style>'
        '<main><h1>Sandbox check history</h1>'
        f'<p>Evidence verification {history["status"]} · {len(history["runs"])} verified runs</p>'
        '<section><table><thead><tr><th>Run</th><th>Result</th><th>Python</th><th>EditMode</th>'
        '<th>Headless PlayMode</th><th>D3D11 PlayMode</th><th>Changed inputs</th></tr></thead>'
        f'<tbody>{"".join(rows)}</tbody></table></section>{invalid_section}{"".join(details)}</main></html>'
    )

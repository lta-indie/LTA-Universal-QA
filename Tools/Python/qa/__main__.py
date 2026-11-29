import argparse
import json
from html import escape
from pathlib import Path
from zipfile import BadZipFile
import plistlib

from .apple import inventory, normalize_xcresult, simulator_smoke
from .artifact import inspect_artifact
from .catalog import read_json
from .matrix import create_report
from .sandbox_check import sandbox_check
from .sandbox_history import render_history, sandbox_history
from .unity import test as test_unity
from .android import inventory as android_inventory
from .android_artifact import inspect_artifact as inspect_android_artifact
from .android_emulator import emulator_smoke
from .android_smoke import PAGE_SIZES, UpgradeApk, smoke as android_smoke
from .evidence import ReleaseEvidence, entry_digest, payload_files
from .device_registry import build_registry, markdown as registry_markdown
from .native_audit import audit_native
from .readiness import readiness, render_readiness
from .junit import write_junit


def save_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def render_dashboard(report):
    def table(headers, rows):
        cells = lambda values, tag: "".join(f"<{tag}>{escape(str(v))}</{tag}>" for v in values)
        return ("<table><thead><tr>" + cells(headers, "th") + "</tr></thead><tbody>"
                + "".join("<tr>" + cells(row, "td") + "</tr>" for row in rows) + "</tbody></table>")
    grid = table(("Suite", "Device", "OS", "Version", "Build", "Evidence kind", "Channel", "Status"),
                 ([row.get(k, "—") for k in ("suite", "device", "os", "version", "build", "kind", "channel", "status")]
                  for row in report["matrix"]))
    details = table(("Suite", "Destination", "Test", "Result", "Evidence"),
                    ((row["suite"], row.get("device", "—"), check["test"], check["status"],
                      check.get("reason") or check.get("waiver", {}).get("reason") or ", ".join(check.get("evidence", [])) or "—")
                     for row in report["matrix"] for check in row.get("tests", [])))
    artifacts = table(("Build", "Native check", "Status"),
                      ((name, check["check"], check["status"]) for name, artifact in report["artifacts"].items()
                       for check in artifact["checks"]))
    catalog = table(("Family", "Sourced records"), ((r["family"], r["records"]) for r in report["catalog_coverage"]))
    models = table(("Model", "Family", "Identifiers", "Source"),
                   ((r["name"], r["family"], ", ".join(r["identifiers"]), r["source"]) for r in report["catalog"]))
    discovered = table(("Simulator", "OS", "Runtime version", "Channel"),
                       ((r["name"], r["os"], r["version"], r["channel"]) for r in report["discovered_destinations"]))
    physical = table(("Device", "Observed model", "Observed OS"),
                     ((r["name"], r["hardware_model"], r["os_version"]) for r in report["discovered_physical"]))
    blockers = "".join("<li>" + escape(item) + "</li>" for item in report["gate"]["blockers"])
    covered = table(("Execution kind", "Passing stable release rows"), report["gate"]["verified_rows"].items())
    return (
        '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width">'
        '<title>LTA Universal QA</title><style>body{font:16px system-ui;margin:2rem auto;max-width:72rem;padding:0 1rem;'
        'background:#101827;color:#e9eef8}section{overflow:auto}table{border-collapse:collapse;width:100%}'
        'th,td{text-align:left;padding:.65rem;border-bottom:1px solid #41516a}h2{margin-top:2rem}</style>'
        f'<main><h1>{escape(report["project"])}</h1><h2>Release gate · {report["gate"]["status"]}</h2>'
        f'<ul>{blockers}</ul><section>{covered}</section><h2>Compatibility matrix</h2><section>{grid}</section>'
        f'<h2>Test evidence</h2><section>{details}</section><h2>Native build validation</h2><section>{artifacts}</section>'
        f'<h2>Discovered simulators</h2><section>{discovered}</section>'
        f'<h2>Discovered physical devices</h2><section>{physical}</section>'
        f'<h2>Catalog coverage · {report["catalog_count"]} records</h2><section>{catalog}</section>'
        f'<details><summary>Device identifiers and sources</summary><section>{models}</section></details></main></html>'
    )


def build_report(args):
    profile = read_json(args.profile)
    evidence = read_json(args.evidence) if args.evidence else []
    evidence_root = args.evidence.resolve().parent if args.evidence else args.profile.resolve().parent
    artifacts = {}
    for name, cfg in profile["builds"].items():
        if cfg.get("artifact"):
            path = args.profile.resolve().parent / cfg["artifact"]
            if path.exists():
                artifacts[name] = inspect_artifact(path, cfg.get("required_members", []), cfg.get("qa_prefixes", []))
    if args.artifact_evidence:
        base = args.artifact_evidence.resolve().parent
        policy = ReleaseEvidence(profile.get("release_gate", {}))
        seen = set()
        for entry in read_json(args.artifact_evidence):
            name, check = entry["build"], entry["check"]
            if (name, check) in seen:
                raise ValueError("Duplicate evidence for a native artifact check")
            seen.add((name, check))
            artifact = artifacts.get(name, {})
            if artifact.get("fingerprint") != entry["fingerprint"]:
                raise ValueError("Native evidence does not match this build artifact")
            files = [file for file, _, _ in payload_files(entry, base)]
            if entry["status"] not in {"PASS", "FAIL"}:
                raise ValueError("Native evidence must record an executed result")
            match = next((item for item in artifact["checks"] if item["check"] == check), None)
            if match is None or match["status"] not in {"MANUAL_REQUIRED", "BLOCKED"}:
                raise ValueError("Native evidence can only supplement a pending check")
            if entry["status"] == "FAIL":
                match.update(status="FAIL", detail=files)
                continue
            error = policy.verify(entry, base, profile["builds"][name], artifact, "artifact")
            if not error and (entry.get("kind") != "artifact" or entry.get("bundle_id") != artifact["bundle_id"]
                              or set(entry.get("platforms", [])) != set(artifact["platforms"])):
                error = "Native evidence must match the artifact bundle ID and platforms"
            if error:
                match.update(status="BLOCKED", detail=error, reported_status="PASS")
            else:
                match.update(status="PASS", detail=files, recorded_at=entry["recorded_at"], run_id=entry["run_id"])
    report = create_report(profile, evidence, evidence_root, artifacts, args.catalog,
                           read_json(args.inventory) if args.inventory else None)
    save_json(args.out / "report.json", report)
    (args.out / "index.html").write_text(render_dashboard(report), encoding="utf-8")
    print(f"Release gate: {report['gate']['status']}. Report: {args.out / 'report.json'}")
    return 2 if report["gate"]["status"] == "BLOCKED" else 0


def main():
    parser = argparse.ArgumentParser(description="Optional external orchestration for LTA Universal QA")
    commands = parser.add_subparsers(dest="command", required=True)
    discover = commands.add_parser("discover")
    discover.add_argument("--project", type=Path)
    discover.add_argument("--scheme")
    discover.add_argument("--out", type=Path, default=Path("out/inventory.json"))
    inspect = commands.add_parser("inspect")
    inspect.add_argument("app", type=Path)
    inspect.add_argument("--out", type=Path, default=Path("out/artifact.json"))
    report = commands.add_parser("report")
    report.add_argument("--profile", type=Path, required=True)
    report.add_argument("--evidence", type=Path)
    report.add_argument("--artifact-evidence", type=Path)
    report.add_argument("--catalog", type=Path)
    report.add_argument("--inventory", type=Path)
    report.add_argument("--out", type=Path, default=Path("out/report"))
    digest = commands.add_parser("evidence-digest", help="Calculate review pins for evidence records")
    digest.add_argument("evidence", type=Path)
    smoke = commands.add_parser("simulator-smoke")
    smoke.add_argument("--device", required=True)
    smoke.add_argument("--app", type=Path, required=True)
    smoke.add_argument("--xctestrun", type=Path)
    smoke.add_argument("--out", type=Path, required=True)
    smoke.add_argument("--sandbox-fixture", action="store_true", required=True)
    result_parser = commands.add_parser("xcresult")
    result_parser.add_argument("bundle", type=Path)
    result_parser.add_argument("--out", type=Path, default=Path("out/xcresult.json"))
    unity = commands.add_parser("unity-test")
    unity.add_argument("--project", type=Path, required=True)
    unity.add_argument("--editor", type=Path, required=True)
    unity.add_argument("--mode", choices=("EditMode", "PlayMode"), default="EditMode")
    unity.add_argument("--graphics", choices=("headless", "default", "d3d11"), default="headless")
    unity.add_argument("--test-category", help="Unity Test Framework category filter")
    unity.add_argument("--out", type=Path, required=True)
    sandbox = commands.add_parser("sandbox-check", help="Run reproducible Python and Unity checks on a disposable Sandbox snapshot")
    sandbox.add_argument("--repo", type=Path, required=True)
    sandbox.add_argument("--editor", type=Path, required=True)
    sandbox.add_argument("--timeout", type=int, default=1800, help="Timeout in seconds per lane")
    sandbox.add_argument("--out", type=Path, required=True)
    history = commands.add_parser("sandbox-history", help="Verify and compare existing local Sandbox runs")
    history.add_argument("--run", action="append", type=Path, required=True, help="Sandbox run directory. Repeat for each run.")
    history.add_argument("--out", type=Path, required=True)
    release = commands.add_parser("release-readiness", help="Verify current Sandbox regression and approved candidate evidence")
    release.add_argument("--repo", type=Path, required=True)
    release.add_argument("--sandbox-run", type=Path, required=True)
    release.add_argument("--profile", type=Path)
    release.add_argument("--evidence", type=Path)
    release.add_argument("--out", type=Path, required=True)
    junit = commands.add_parser("export-junit", help="Export CI test results from a verified Sandbox run")
    junit.add_argument("--sandbox-run", type=Path, required=True)
    junit.add_argument("--out", type=Path, required=True)
    android = commands.add_parser("android-inventory")
    android.add_argument("--sdk", type=Path)
    android.add_argument("--out", type=Path, default=Path("out/android-inventory.json"))
    registry = commands.add_parser("device-registry", help="Import device metadata without assigning execution coverage")
    for source in ("google-play", "unity-device", "apple", "custom", "avd"):
        registry.add_argument("--" + source, action="append", type=Path, default=[])
    registry.add_argument("--native-desktop", action="store_true")
    registry.add_argument("--sdk", type=Path)
    registry.add_argument("--serial", help="Read only the explicitly selected Android ADB transport")
    registry.add_argument("--out", type=Path, required=True)
    android_package = commands.add_parser("android-inspect", help="Inspect APK or AAB packaging and native code")
    android_package.add_argument("artifact", type=Path)
    android_package.add_argument("--sdk", type=Path)
    android_package.add_argument("--bundletool", type=Path)
    android_package.add_argument("--receipt", type=Path)
    android_package.add_argument("--application-id")
    android_package.add_argument("--min-target-sdk", type=int)
    android_package.add_argument("--out", type=Path, default=Path("out/android-artifact.json"))
    native = commands.add_parser("native-audit", help="Inspect native artifacts and redact raw manifest values")
    native.add_argument("artifact", type=Path)
    native.add_argument("--sdk", type=Path)
    native.add_argument("--require-abi", action="append", default=[])
    native.add_argument("--gradle-tree", type=Path, help="Captured Gradle dependencies output")
    native.add_argument("--out", type=Path, required=True)
    android_run = commands.add_parser("android-smoke", help="Run the isolated Sandbox APK on one ADB target")
    android_run.add_argument("--serial", required=True)
    managed = commands.add_parser("android-emulator-smoke", help="Boot a disposable virtual device and run the Sandbox APK")
    managed.add_argument("--system-image", type=Path, required=True, help="Installed x86_64 system image directory")
    managed.add_argument("--emulator", type=Path, help="Emulator executable if outside the selected SDK")
    managed.add_argument("--port", type=int, required=True, help="Unused even emulator console port")
    managed.add_argument("--boot-timeout", type=int, default=240, help="Boot timeout in seconds")
    managed.add_argument("--upgrade-apk", type=Path, help="Higher-version APK for the Sandbox save-retention scenario")
    managed.add_argument("--upgrade-sha256")
    managed.add_argument("--upgrade-receipt", type=Path)
    for android_smoke_parser in (android_run, managed):
        android_smoke_parser.add_argument("apk", type=Path)
        android_smoke_parser.add_argument("--sdk", type=Path)
        android_smoke_parser.add_argument("--sha256", required=True)
        android_smoke_parser.add_argument("--receipt", type=Path)
        android_smoke_parser.add_argument("--require-page-size", type=int, choices=PAGE_SIZES, help="Require this Android page size in bytes before install")
        android_smoke_parser.add_argument("--verify-resume", action="store_true", help="Send HOME and reopen the Sandbox without a process restart")
        android_smoke_parser.add_argument("--profile-smoke", action="store_true", help="Measure launch and app-scoped Android memory")
        android_smoke_parser.add_argument("--resume-cycles", type=int, choices=range(1, 101), help="Run 1 to 100 background/foreground cycles")
        android_smoke_parser.add_argument("--sandbox-fixture", action="store_true", required=True)
        android_smoke_parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    try:
        if args.command == "report":
            return build_report(args)
        if args.command == "export-junit":
            write_junit(args.sandbox_run, args.out)
            return 0
        if args.command == "release-readiness":
            value = readiness(args.repo, args.sandbox_run, args.profile, args.evidence)
            args.out.mkdir(parents=True, exist_ok=False)
            save_json(args.out / "readiness.json", value)
            (args.out / "FINAL_PRODUCTION_READINESS_REPORT.md").write_text(render_readiness(value), encoding="utf-8")
            (args.out / "index.html").write_text("<!doctype html><html lang='en'><meta charset='utf-8'>"
                                                "<title>LTA QA production readiness</title><pre>" +
                                                escape(render_readiness(value)) + "</pre></html>", encoding="utf-8")
            print(f"release-readiness: {value['status']}")
            return {"READY": 0, "NOT_READY": 1, "BLOCKED": 2}[value["status"]]
        if args.command == "native-audit":
            value = audit_native(args.artifact, args.sdk, args.require_abi, args.gradle_tree)
            save_json(args.out, value)
            print(f"native-audit: {value['status']}")
            return {"INSPECTED": 0, "FAIL": 1, "BLOCKED": 2}[value["status"]]
        if args.command == "device-registry":
            inputs = [(source, path) for source in ("google-play", "unity-device", "apple", "custom", "avd")
                      for path in getattr(args, source.replace("-", "_"))]
            value = build_registry(inputs, desktop=args.native_desktop, sdk=args.sdk, serial=args.serial)
            args.out.mkdir(parents=True, exist_ok=False)
            save_json(args.out / "device-registry.json", value)
            (args.out / "DEVICE_COMPATIBILITY_MATRIX.md").write_text(registry_markdown(value), encoding="utf-8")
            print(f"Imported {len(value['profiles'])} device profiles")
            return 2 if any(item["status"] == "BLOCKED" for item in value["observations"]) else 0
        if args.command == "evidence-digest":
            records = read_json(args.evidence)
            if not isinstance(records, list) or not all(isinstance(entry, dict) for entry in records):
                raise ValueError("Evidence must be a JSON array of records")
            print(json.dumps([{"index": index, "sha256": entry_digest(entry)} for index, entry in enumerate(records)], indent=2))
            return 0
        if args.command == "discover":
            if bool(args.project) != bool(args.scheme):
                raise ValueError("Use --project and --scheme together.")
            value = inventory(args.project, args.scheme)
        elif args.command == "inspect":
            value = inspect_artifact(args.app)
            statuses = {item["status"] for item in value["checks"]}
            value["status"] = "FAIL" if "FAIL" in statuses else "BLOCKED" if statuses - {"PASS"} else "PASS"
        elif args.command == "simulator-smoke":
            value = simulator_smoke(args.device, args.app.resolve(), args.out.resolve(),
                                    args.xctestrun.resolve() if args.xctestrun else None)
            save_json(args.out / "smoke.json", value)
        elif args.command == "unity-test":
            value = test_unity(args.project, args.editor, args.out, args.mode, args.graphics, args.test_category)
            save_json(args.out / "report.json", value)
        elif args.command == "sandbox-check":
            value = sandbox_check(args.repo, args.editor, args.out, timeout=args.timeout)
            save_json(args.out / "report.json", value)
        elif args.command == "sandbox-history":
            value = sandbox_history(args.run)
            args.out.mkdir(parents=True, exist_ok=False)
            save_json(args.out / "history.json", value)
            (args.out / "index.html").write_text(render_history(value, args.out.resolve()), encoding="utf-8")
        elif args.command == "android-inventory":
            value = android_inventory(args.sdk)
        elif args.command == "android-inspect":
            if args.min_target_sdk is not None and args.min_target_sdk < 1:
                raise ValueError("The minimum target SDK must be a positive API level")
            value = inspect_android_artifact(args.artifact, args.sdk, args.bundletool, args.receipt,
                                             args.application_id, args.min_target_sdk)
        elif args.command == "android-smoke":
            value = android_smoke(args.apk, args.sdk, args.serial, args.sha256, args.out.resolve(), args.receipt,
                                  require_page_size=args.require_page_size, verify_resume=args.verify_resume,
                                  profile=args.profile_smoke, resume_cycles=args.resume_cycles or 0)
            save_json(args.out / "smoke.json", value)
        elif args.command == "android-emulator-smoke":
            upgrade_options = (args.upgrade_apk, args.upgrade_sha256, args.upgrade_receipt)
            upgrade = None
            if any(upgrade_options):
                if not all(upgrade_options) or args.receipt is None:
                    raise ValueError("Upgrade requires the APK, SHA-256, and Unity receipt for both versions")
                upgrade = UpgradeApk(*upgrade_options)
            value = emulator_smoke(args.apk, args.sdk, args.system_image, args.port, args.sha256, args.out.resolve(),
                                   args.receipt, emulator=args.emulator, require_page_size=args.require_page_size,
                                   verify_resume=args.verify_resume, boot_timeout=args.boot_timeout, upgrade=upgrade,
                                   profile=args.profile_smoke, resume_cycles=args.resume_cycles or 0)
            save_json(args.out / "emulator.json", value)
        else:
            value = normalize_xcresult(args.bundle)
        if args.command not in {"simulator-smoke", "unity-test", "sandbox-check", "sandbox-history", "android-smoke",
                                "android-emulator-smoke"}:
            save_json(args.out, value)
        print(f"{args.command}: {value['status']}")
        return {"PASS": 0, "BLOCKED": 2, "NOT_RUN": 2}.get(value["status"], 1)
    except (OSError, ValueError, KeyError, TypeError, AttributeError, plistlib.InvalidFileException, BadZipFile) as error:
        parser.exit(1, f"QA input error: {error}\n")


if __name__ == "__main__":
    raise SystemExit(main())

"""Aggregate verified framework regression and approved release evidence."""
from datetime import datetime, timezone
from pathlib import Path

from .catalog import read_json
from .evidence import ReleaseEvidence, identity, revision, sha256
from .sandbox_check import file_digest, source_files
from .sandbox_history import verify_run


REQUIRED = ("compile", "build", "critical-issues", "ui-critical", "native-startup", "ads-flow",
            "reward-duplication", "save-integrity", "regression", "physical-compatibility")


def build_checks(profile, root, entries, evidence_root):
    builds = profile.get("builds", {})
    policy = ReleaseEvidence(profile.get("release_gate", {}))
    if not builds:
        return [{"check": "release-candidate", "status": "BLOCKED", "reason": "No release build was declared"}]
    result = []
    for name, build in builds.items():
        artifact = (root / build["artifact"]).resolve() if build.get("artifact") else None
        digest = build.get("fingerprint")
        target = build.get("platform")
        configuration = build.get("configuration")
        if not (artifact and artifact.is_file() and sha256(digest) and file_digest(artifact) == digest and
                revision(build.get("revision")) and identity(build.get("build_id")) and target and configuration):
            result.append({"build": name, "check": "release-artifact", "status": "BLOCKED",
                           "reason": "Provide the exact artifact, SHA-256, full revision, build ID, platform and configuration"})
            continue
        result.append({"build": name, "check": "release-artifact", "status": "PASS"})
        for check in dict.fromkeys((*REQUIRED, *build.get("additional_checks", []))):
            matches = [item for item in entries if item.get("build") == name and item.get("check") == check]
            row = {"build": name, "check": check, "status": "BLOCKED"}
            if len(matches) != 1:
                row["reason"] = "Exactly one reviewed execution record is required"
            else:
                entry = matches[0]
                if (entry.get("kind") != "artifact" or entry.get("platform") != target or
                        entry.get("configuration") != configuration or entry.get("status") not in {"PASS", "FAIL"}):
                    row["reason"] = "The record must match this executed check, platform and configuration"
                elif check == "physical-compatibility" and (
                        entry.get("environment") != "physical" or not entry.get("hardware_model") or not entry.get("os")):
                    row["reason"] = "An executed physical result needs the exact device model and OS"
                else:
                    try:
                        error = policy.verify(entry, evidence_root, build, {"fingerprint": digest}, "artifact")
                    except (OSError, ValueError, TypeError) as error:
                        row["reason"] = str(error)
                    else:
                        if error:
                            row["reason"] = error
                        else:
                            row.update(status=entry["status"], run_id=entry["run_id"])
            result.append(row)
    return result


def readiness(repo, sandbox, profile_path=None, evidence_path=None):
    report = {"kind": "production-readiness", "timestamp": datetime.now(timezone.utc).isoformat(), "checks": []}
    try:
        verified, inputs = verify_run(sandbox.resolve())
        if inputs != source_files(repo.resolve()):
            raise ValueError("Sandbox evidence refers to different framework source files")
        report["sandbox"] = verified
        report["checks"].append({"check": "framework-regression", "status": verified["status"]})
    except (OSError, ValueError, TypeError, KeyError) as error:
        report["checks"].append({"check": "framework-regression", "status": "BLOCKED", "reason": str(error)})
    if not profile_path:
        report["checks"].append({"check": "release-candidate", "status": "BLOCKED", "reason": "No trusted release profile supplied"})
    else:
        profile_path = profile_path.resolve()
        entries = read_json(evidence_path) if evidence_path else []
        if not isinstance(entries, list) or any(not isinstance(item, dict) for item in entries):
            raise ValueError("Release evidence must be a JSON array of records")
        report["checks"].extend(build_checks(read_json(profile_path), profile_path.parent, entries,
                                              evidence_path.resolve().parent if evidence_path else profile_path.parent))
    statuses = {item["status"] for item in report["checks"]}
    report["status"] = "NOT_READY" if "FAIL" in statuses else "READY" if statuses == {"PASS"} else "BLOCKED"
    return report


def render_readiness(report):
    def detail(item):
        return item.get("reason", item.get("run_id", "")).replace("|", "/").replace("\n", " ")
    return ("# Production readiness\n\n" + f"**{report['status']}**\n\n" +
            "| Build | Check | Result | Evidence or blocker |\n|---|---|---|---|\n" +
            "".join(f"| {item.get('build', 'Framework')} | {item['check']} | {item['status']} | "
                    f"{detail(item)} |\n"
                    for item in report["checks"]))

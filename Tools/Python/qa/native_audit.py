"""Static native build diagnostics with redacted, structured evidence."""
import re
from collections import defaultdict

from .android import AndroidTools
from .android_artifact import ABI_HEADERS, file_sha256, inspect_artifact as inspect_android
from .android_manifest import IDENTIFIER, manifest_entries, xml_tree_entries
from .apple import run
from .artifact import inspect_artifact as inspect_apple


GRADLE_COORDINATE = re.compile(r"(?:\+---|\\---) ([\w.-]+):([\w.-]+):([0-9][\w.+-]*)(?: -> ([0-9][\w.+-]*))?")


def gradle_dependencies(path):
    versions = defaultdict(set)
    selected = defaultdict(set)
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        match = GRADLE_COORDINATE.search(line)
        if not match:
            continue
        group, artifact, requested, resolved = match.groups()
        key = f"{group}:{artifact}"
        versions[key].add(requested)
        selected[key].add(resolved or requested)
    return [{"coordinate": key, "requested": sorted(versions[key]), "selected": sorted(selected[key])}
            for key in sorted(versions)]


def audit_android(path, sdk, required_abis, dependency_tree=None):
    if set(required_abis) - ABI_HEADERS.keys():
        raise ValueError("An explicitly required ABI is unsupported by the inspector")
    report = inspect_android(path, sdk)
    checks = {name: item["status"] for name, item in report["checks"].items()}
    metadata = {"status": "BLOCKED"}
    try:
        if report["format"] == "aab":
            extracted = report["manifest"].get("native_metadata")
            if extracted is not None:
                metadata = {"status": "INSPECTED", **extracted}
        else:
            tool = AndroidTools(sdk).build_tool("aapt2")
            if tool:
                result = run(tool, "dump", "xmltree", "--file", "AndroidManifest.xml", str(path.resolve()))
                if result["exit_code"] == 0:
                    entries = xml_tree_entries(result["stdout"])
                    if any(kind == "manifest" for kind, _ in entries):
                        metadata = {"status": "INSPECTED", **manifest_entries(entries)}
    except (ValueError, IndexError):
        pass
    libraries = defaultdict(set)
    for item in report["libraries"]:
        libraries[item["name"]].add(item["abi"])
    abis = sorted({abi for variants in libraries.values() for abi in variants})
    missing = sorted(set(required_abis) - set(abis))
    if missing:
        checks["required_abis"] = "FAIL"
    elif required_abis:
        checks["required_abis"] = "PASS"
    if report["artifact_sha256"] != file_sha256(path):
        checks["artifact_changed"] = "FAIL"
    status = "FAIL" if "FAIL" in checks.values() else (
        "BLOCKED" if "BLOCKED" in checks.values() or metadata["status"] == "BLOCKED" else "INSPECTED")
    versions = gradle_dependencies(dependency_tree) if dependency_tree else []
    manifest = report["manifest"]
    return {"status": status, "kind": "android-native-audit", "format": report["format"], "artifact_sha256": report["artifact_sha256"],
            "scope": "Static build checks and manifest startup candidates", "runtime": "NOT_VERIFIED", "checks": checks,
            "sdk": {key: manifest.get(key) for key in ("compile_sdk", "target_sdk", "min_sdk")},
            "permissions": [item for item in manifest.get("permissions", []) if IDENTIFIER.fullmatch(item)],
            "abis": abis, "missing_required_abis": missing, "manifest": metadata,
            "libraries": [{"name": name, "abis": sorted(variants), "variants_to_review": sorted(set(abis) - variants)}
                          for name, variants in sorted(libraries.items())],
            "gradle_coordinates": versions, "gradle_graph": "INSPECTED" if dependency_tree else "NOT_VERIFIED"}


def audit_native(path, sdk=None, required_abis=(), dependency_tree=None):
    if path.suffix.lower() in {".apk", ".aab"}:
        return audit_android(path, sdk, required_abis, dependency_tree)
    result = inspect_apple(path)
    checks = {item["check"]: item["status"] for item in result["checks"]}
    status = "FAIL" if "FAIL" in checks.values() else (
        "BLOCKED" if {"MANUAL_REQUIRED", "BLOCKED"} & set(checks.values()) else "INSPECTED")
    return {"status": status, "kind": "apple-native-audit", "scope": "Static bundle checks", "runtime": "NOT_VERIFIED",
            "artifact_sha256": result["fingerprint"], "minimum_os": result["minimum_os"], "platforms": result["platforms"],
            "frameworks": result["frameworks"], "privacy_manifests": result["privacy_manifests"], "checks": checks}

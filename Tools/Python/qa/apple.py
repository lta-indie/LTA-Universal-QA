import json
import platform
import plistlib
import re
import subprocess
import tempfile
from pathlib import Path


def run(*args, timeout=120, env=None, cwd=None):
    try:
        result = subprocess.run(args, capture_output=True, text=True, encoding="utf-8",
                                errors="replace", timeout=timeout, check=False, env=env, cwd=cwd)
        return {"command": list(args), "exit_code": result.returncode,
                "stdout": result.stdout, "stderr": result.stderr}
    except (OSError, subprocess.TimeoutExpired) as error:
        return {"command": list(args), "exit_code": None, "stdout": "", "stderr": str(error)}


def decoded(result):
    try:
        return json.loads(result["stdout"]) if result["exit_code"] == 0 else None
    except (ValueError, TypeError):
        return None


def inventory(project=None, scheme=None):
    if platform.system() != "Darwin":
        return {"status": "BLOCKED", "reason": "Full Xcode is required on macOS.",
                "host": platform.system()}
    report = {"host": "Darwin", "commands": {}}
    commands = report["commands"]
    commands["xcode"] = run("xcodebuild", "-version")
    commands["sdks"] = run("xcodebuild", "-showsdks", "-json")
    commands["simulator"] = run("xcrun", "simctl", "list", "-j")
    report["sdks"] = decoded(commands["sdks"])
    report["simulator"] = decoded(commands["simulator"])
    with tempfile.TemporaryDirectory(prefix="lta-devices-") as temporary:
        output = Path(temporary) / "devices.json"
        commands["devices"] = run("xcrun", "devicectl", "list", "devices", "--json-output", str(output))
        if commands["devices"]["exit_code"] == 0 and output.is_file():
            report["devices"] = json.loads(output.read_text(encoding="utf-8"))
    if project and scheme:
        switch = "-workspace" if str(project).endswith(".xcworkspace") else "-project"
        base = ("xcodebuild", switch, str(project), "-scheme", scheme)
        commands["destinations"] = run(*base, "-showdestinations")
        commands["settings"] = run(*base, "-showBuildSettings", "-json")
        settings = decoded(commands["settings"]) or []
        suffixes = ("_DEPLOYMENT_TARGET",)
        fields = {"SDKROOT", "SDK_VERSION", "ARCHS", "SUPPORTED_PLATFORMS", "TARGETED_DEVICE_FAMILY",
                  "PRODUCT_BUNDLE_IDENTIFIER", "CODE_SIGN_STYLE", "CODE_SIGN_ENTITLEMENTS", "CONFIGURATION"}
        report["build_settings"] = [{"target": row.get("target"), "settings": {
            key: value for key, value in row.get("buildSettings", {}).items()
            if key in fields or key.endswith(suffixes)}} for row in settings]
    required = ["xcode", "sdks", "simulator", "devices"]
    if project and scheme:
        required.extend(("destinations", "settings"))
    report["status"] = "PASS" if all(commands[name]["exit_code"] == 0 for name in required) else "BLOCKED"
    return report


def simulator_smoke(device, app, out, xctestrun=None):
    if platform.system() != "Darwin":
        return {"status": "BLOCKED", "reason": "Full Xcode is required on macOS."}
    if not re.fullmatch(r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", device):
        raise ValueError("Select an explicit simulator UUID from discover.")
    if app.suffix != ".app":
        raise ValueError("Simulator smoke expects a .app bundle.")
    with (app / "Info.plist").open("rb") as fp:
        info = plistlib.load(fp)
    bundle = info.get("CFBundleIdentifier", "")
    if (info.get("LTAQASandboxOnly") is not True or not bundle.endswith(".qa")
            or info.get("LTAQAProductionAdsDisabled") is not True
            or info.get("LTAQAEnvironment") not in {"offline-fixture", "storekit-xcode"}):
        raise ValueError("Use a sandbox .qa app with production ad delivery disabled.")
    devices = decoded(run("xcrun", "simctl", "list", "devices", "available", "-j"))
    matches = [entry for group in (devices or {}).get("devices", {}).values()
               for entry in group if entry.get("udid") == device and entry.get("isAvailable")]
    if not matches:
        return {"status": "BLOCKED", "reason": "The simulator is unavailable."}
    out.mkdir(parents=True, exist_ok=True)
    operations = []
    if matches[0].get("state") != "Booted":
        operations.append(("xcrun", "simctl", "boot", device))
    operations.extend([
        ("xcrun", "simctl", "bootstatus", device, "-b"),
        ("xcrun", "simctl", "install", device, str(app)),
        ("xcrun", "simctl", "launch", device, bundle),
        ("xcrun", "simctl", "io", device, "screenshot", str(out / "screen.png")),
    ])
    if xctestrun:
        operations.append(("xcodebuild", "test-without-building", "-xctestrun", str(xctestrun),
                           "-destination", f"id={device}", "-resultBundlePath", str(out / "tests.xcresult")))
    steps = []
    for operation in operations:
        result = run(*operation, timeout=600)
        steps.append(result)
        if result["exit_code"] != 0:
            break
    logs = run("xcrun", "simctl", "spawn", device, "log", "show", "--last", "2m",
               "--predicate", "subsystem == " + json.dumps(bundle))
    (out / "simulator.log").write_text(logs["stdout"], encoding="utf-8")
    return {"status": "PASS" if len(steps) == len(operations) and all(s["exit_code"] == 0 for s in steps)
            else "FAIL", "kind": "simulator", "device": device, "bundle": bundle,
            "steps": steps, "log_collection": logs["exit_code"], "scope": "sandbox smoke only"}


def normalize_xcresult(result):
    if platform.system() != "Darwin":
        return {"status": "BLOCKED", "reason": "xcresulttool requires Xcode on macOS."}
    output = run("xcrun", "xcresulttool", "get", "test-results", "summary", "--path", str(result))
    summary = decoded(output)
    if not summary:
        return {"status": "BLOCKED", "tool": output}
    passed, failed = summary.get("passedTests", 0), summary.get("failedTests", 0)
    status = "FAIL" if failed else "PASS" if passed else "NOT_RUN"
    return {"status": status, "summary": summary, "scope": "XCTest summary, no inferred device coverage"}

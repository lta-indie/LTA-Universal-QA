import re
import shutil
import struct
import subprocess
import tempfile
import time
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
from uuid import uuid4

from .android import AndroidTools, adb_destinations
from .android_artifact import file_sha256, inspect_artifact
from .apple import run
from .evidence import sha256


SANDBOX_APPLICATION_ID = "com.lta.universalqa.sandbox"
OBSERVATION_SECONDS = 8
RESUME_OBSERVATION_SECONDS = 4
PAGE_SIZES = (4096, 16384)
SERIAL = re.compile(r"[A-Za-z0-9][A-Za-z0-9_.:-]*")
ACTIVITY = re.compile(r"\.?[A-Za-z][A-Za-z0-9_.]*")
RESUMED_ACTIVITY = re.compile(r"\b(topResumedActivity|mResumedActivity)\s*[:=]\s*ActivityRecord\s*\{")
CRASH_EVENT = re.compile(r"\b(?:am_crash|am_anr)\s*:")
UPGRADE_STATE = re.compile(r"\bLTA_SANDBOX_UPGRADE_(SEEDED|RETAINED|MISSING)(?: ([0-9a-f]{32}))?[ \t]*$", re.MULTILINE)


@dataclass(frozen=True)
class UpgradeApk:
    path: Path
    sha256: str
    receipt: Path


class SmokeStop(Exception):
    def __init__(self, status, message):
        super().__init__(message)
        self.status = status


def activity_component(name):
    if not name or not ACTIVITY.fullmatch(name):
        raise SmokeStop("BLOCKED", "A safe Sandbox launcher activity was not found")
    if "." not in name:
        name = "." + name
    return SANDBOX_APPLICATION_ID + "/" + name


def app_crash_events(output, since):
    escaped_id = re.escape(SANDBOX_APPLICATION_ID)
    matched = []
    for line in output.splitlines():
        clock = re.match(r"^\s*(\d+\.\d+)\s", line)
        if (clock and float(clock[1]) >= since and CRASH_EVENT.search(line)
                and re.search(r"(?<![\w.])" + escaped_id + r"(?![\w.])", line)):
            matched.append(line)
    return matched


def screencap(adb, selector, path):
    command = [adb, *selector, "exec-out", "screencap", "-p"]
    try:
        operation = subprocess.run(command, capture_output=True, timeout=20, check=False)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise SmokeStop("BLOCKED", f"Screenshot capture failed: {error}") from error
    data = operation.stdout
    if operation.returncode or len(data) < 45 or data[:8] != b"\x89PNG\r\n\x1a\n" or data[-8:-4] != b"IEND":
        raise SmokeStop("BLOCKED", "ADB did not return a complete PNG screenshot")
    width, height = struct.unpack(">II", data[16:24])
    if data[12:16] != b"IHDR" or not width or not height:
        raise SmokeStop("BLOCKED", "ADB returned a PNG with invalid dimensions")
    path.write_bytes(data)
    return {"path": path.name, "sha256": file_sha256(path), "width": width, "height": height, "command": command}


def wait_for_activity(execute, step, foreground):
    deadline = time.monotonic() + 10
    while True:
        activities = execute(step, "shell", "dumpsys", "activity", "activities", query=True, timeout=6, record_output=False)
        top = []
        resumed = []
        for line in activities.splitlines():
            match = RESUMED_ACTIVITY.search(line)
            if match:
                (top if match[1] == "topResumedActivity" else resumed).append(line.strip())
        resumed = top or resumed
        app = next((line for line in resumed if SANDBOX_APPLICATION_ID + "/" in line), None)
        if foreground and app:
            return app
        if not foreground and resumed and app is None:
            return None
        if time.monotonic() >= deadline:
            state = "foreground" if foreground else "background"
            raise SmokeStop("FAIL", f"Sandbox activity did not reach the {state}")
        time.sleep(0.25)


def validate_request(apk, serial, expected_sha256, require_page_size):
    if not SERIAL.fullmatch(serial) or not sha256(expected_sha256):
        raise ValueError("Specify an exact ADB serial and a lowercase APK SHA-256")
    if apk.suffix.lower() != ".apk":
        raise ValueError("The Android smoke runner requires an installable APK")
    if require_page_size is not None and require_page_size not in PAGE_SIZES:
        raise ValueError("The required Android page size must be 4096 or 16384 bytes")


def check_package(apk, digest, sdk, receipt, report, label):
    if not apk.is_file() or file_sha256(apk) != digest:
        raise SmokeStop("BLOCKED", f"The {label} APK does not match the requested SHA-256")
    inspection = inspect_artifact(apk, sdk, receipt=receipt, application_id=SANDBOX_APPLICATION_ID)
    report["artifact_inspection"] = {name: inspection[name] for name in ("status", "checks", "build", "manifest")}
    report["artifact_inspection"]["signer_certificate_sha256"] = inspection.get("signer_certificate_sha256", [])
    if inspection["status"] != "PASS":
        raise SmokeStop(inspection["status"], f"The {label} APK did not pass static validation")
    if inspection["artifact_sha256"] != digest:
        raise SmokeStop("BLOCKED", f"The {label} APK changed before static validation")
    activities = inspection["manifest"]["launcher_activities"]
    if len(activities) != 1:
        raise SmokeStop("BLOCKED", f"The {label} APK must have exactly one launcher activity")
    return inspection, activity_component(activities[0])


def require_upgrade_pair(baseline, candidate):
    old_code = baseline["manifest"]["version_code"]
    new_code = candidate["manifest"]["version_code"]
    if new_code <= old_code:
        raise SmokeStop("BLOCKED", f"Upgrade versionCode must exceed {old_code}. Observed: {new_code}")
    old_signers = baseline["signer_certificate_sha256"]
    new_signers = candidate["signer_certificate_sha256"]
    if not old_signers or old_signers != new_signers:
        raise SmokeStop("BLOCKED", "The two APKs must have the same verified signer certificates")


def install_apk(execute, step, apk, digest, *, replace=False):
    with tempfile.TemporaryDirectory(prefix="lta-android-install-") as temp:
        staged = Path(temp) / "SandboxProof.apk"
        shutil.copyfile(apk, staged)
        if file_sha256(staged) != digest:
            raise SmokeStop("BLOCKED", f"APK bytes changed before {step}")
        options = ["-r"] if replace else []
        success = execute(step, "install", *options, "--no-incremental", str(staged), timeout=180)
        if "Success" not in success.splitlines():
            raise SmokeStop("FAIL", f"ADB did not acknowledge {step}")


def installed_version(execute, step, expected):
    result = execute(step, "shell", "dumpsys", "package", SANDBOX_APPLICATION_ID, query=True, record_output=False)
    versions = set(re.findall(r"^\s*versionCode=([0-9]+)\b", result, re.MULTILINE))
    if versions != {str(expected)}:
        raise SmokeStop("FAIL", f"Installed versionCode did not match {expected} at {step}")
    return expected


def parse_memory(output):
    values = {}
    for label, key in (("PSS", "pss_kib"), ("RSS", "rss_kib")):
        match = re.search(rf"\bTOTAL {label}:\s*([0-9]+)\b", output)
        if match and int(match[1]) > 0:
            values[key] = int(match[1])
    return values


def observe_app(execute, capture, out, report, component, *, stage="", verify_resume=False, profile=False, resume_cycles=0):
    prefix = "upgrade_" if stage == "updated" else ""
    started = time.monotonic()
    launched = execute(prefix + "launch", "shell", "am", "start", "-W", "-n", component, timeout=60)
    launch_wall_ms = round((time.monotonic() - started) * 1000)
    if not re.search(r"^Status:\s*ok\s*$", launched, re.MULTILINE):
        raise SmokeStop("FAIL", "Activity Manager did not confirm launch")
    started_pid = execute(prefix + "pid_started", "shell", "pidof", SANDBOX_APPLICATION_ID)
    if not started_pid.isdigit():
        raise SmokeStop("FAIL", "No unique Sandbox process ID after launch")
    stats = None
    if profile:
        launch_ms = re.search(r"^TotalTime:\s*([0-9]+)\s*$", launched, re.MULTILINE)
        stats = report[prefix + "metrics"] = {
            "scope": "Android Activity Manager and app-scoped dumpsys meminfo",
            "launch_total_time_ms": int(launch_ms[1]) if launch_ms else None,
            "launch_host_wall_ms": launch_wall_ms, "memory": [],
            "frame_rate": "NOT_VERIFIED", "thermal": "NOT_VERIFIED",
        }

    def memory(label):
        if stats is None:
            return
        output = execute(prefix + "memory_" + label, "shell", "dumpsys", "meminfo", started_pid,
                         query=True, record_output=False)
        values = parse_memory(output)
        if not values:
            raise SmokeStop("BLOCKED", "Android did not return app-scoped memory measurements")
        stats["memory"].append({"sample": label, **values})

    time.sleep(OBSERVATION_SECONDS)
    if execute(prefix + "pid_observed", "shell", "pidof", SANDBOX_APPLICATION_ID) != started_pid:
        raise SmokeStop("FAIL", "The Sandbox process exited or restarted during observation")
    report[prefix + "foreground_activity"] = wait_for_activity(execute, prefix + "activities", foreground=True)
    memory("foreground")
    cycles = resume_cycles or int(verify_resume)
    completed_cycles = []
    if resume_cycles:
        report["resume_cycles"] = completed_cycles
    for index in range(cycles):
        suffix = "" if index == 0 else f"_{index + 1}"
        lifecycle = {"background_confirmed": False}
        if index == 0:
            report["resume_lifecycle"] = lifecycle
        execute("home" + suffix, "shell", "input", "keyevent", "KEYCODE_HOME")
        wait_for_activity(execute, "background_activities" + suffix, foreground=False)
        lifecycle["background_confirmed"] = True
        reopened = execute("resume" + suffix, "shell", "am", "start", "-W", "-a", "android.intent.action.MAIN",
                           "-c", "android.intent.category.LAUNCHER", "-f", "0x10200000", "-n", component, timeout=60)
        if not re.search(r"^Status:\s*ok\s*$", reopened, re.MULTILINE):
            raise SmokeStop("FAIL", "Activity Manager did not confirm resume")
        lifecycle["observation_seconds"] = RESUME_OBSERVATION_SECONDS
        time.sleep(RESUME_OBSERVATION_SECONDS)
        lifecycle["resumed_activity"] = wait_for_activity(execute, "resumed_activities" + suffix, foreground=True)
        lifecycle["same_process"] = execute("pid_resumed" + suffix, "shell", "pidof", SANDBOX_APPLICATION_ID) == started_pid
        if not lifecycle["same_process"]:
            raise SmokeStop("FAIL", "The Sandbox process restarted across the background and resume cycle")
        memory(f"resume_{index + 1}")
        completed_cycles.append(lifecycle)
    shot_name = "baseline-screen.png" if stage == "baseline" else "screen.png"
    log_name = "baseline-logcat.txt" if stage == "baseline" else "sandbox-logcat.txt"
    report["files"].append(capture(out / shot_name))
    process_log = execute(prefix + "logcat_pid", "logcat", "-d", "-t", "500", f"--pid={started_pid}", query=True, record_output=False)
    log_file = out / log_name
    log_file.write_text(process_log + "\n", encoding="utf-8")
    report["files"].append({"path": log_file.name, "sha256": file_sha256(log_file)})
    if re.search(r"FATAL EXCEPTION|Fatal signal", process_log):
        raise SmokeStop("FAIL", "Sandbox process log contains a fatal exception or signal")
    return process_log


def upgrade_token(process_log, expected):
    states = set(UPGRADE_STATE.findall(process_log))
    if len(states) != 1:
        raise SmokeStop("FAIL", f"Expected a single Sandbox {expected.lower()} state")
    state, token = states.pop()
    if state != expected or not token:
        raise SmokeStop("FAIL", f"Expected Sandbox {expected.lower()} state. Observed: {state.lower()}")
    return token


def selected_device(devices, serial):
    if devices["exit_code"] != 0:
        return None
    return next((item for item in adb_destinations(devices["stdout"])
                 if item["serial"] == serial and item["state"] == "device"), None)


def smoke(apk, sdk, serial, expected_sha256, out, receipt=None, *, require_page_size=None, verify_resume=False,
          transport_id=None, upgrade=None, profile=False, resume_cycles=0):
    validate_request(apk, serial, expected_sha256, require_page_size)
    if type(resume_cycles) is not int or not 0 <= resume_cycles <= 100:
        raise ValueError("Resume cycles must be an integer from 0 to 100")
    started = time.monotonic()
    if transport_id is not None and (type(transport_id) is not int or transport_id <= 0):
        raise ValueError("ADB transport ID must be a positive integer")
    if upgrade is not None:
        if receipt is None or upgrade.receipt is None or transport_id is None:
            raise ValueError("An upgrade requires both receipts and a verified emulator transport")
        validate_request(upgrade.path, serial, upgrade.sha256, require_page_size)
    selector = ("-s", serial) if transport_id is None else ("-t", str(transport_id))
    apk = apk.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {"status": "BLOCKED", "kind": "android-device-smoke", "scope": "isolated Sandbox fresh install and launch",
              "run_id": uuid4().hex, "recorded_at": datetime.now(timezone.utc).isoformat(),
              "artifact_sha256": expected_sha256, "application_id": SANDBOX_APPLICATION_ID,
              "requested_serial": serial, "observation_seconds": OBSERVATION_SECONDS, "require_page_size_bytes": require_page_size,
              "verify_resume": verify_resume, "steps": {}, "files": []}
    installed = False
    adb = AndroidTools(sdk).sdk_tool("adb", "platform-tools")

    def transport_matches():
        if transport_id is None:
            return True
        target = selected_device(run(adb, "devices", "-l", timeout=10), serial)
        return target is not None and target["attributes"].get("transport_id") == str(transport_id)

    def require_transport():
        if not transport_matches():
            raise SmokeStop("BLOCKED", "The selected emulator transport changed during the smoke run")

    def capture(path):
        require_transport()
        return screencap(adb, selector, path)

    def execute(name, *args, query=False, timeout=30, record_output=True):
        require_transport()
        result = run(adb, *selector, *args, timeout=timeout)
        report["steps"][name] = result if record_output else {"command": result["command"], "exit_code": result["exit_code"]}
        if result["exit_code"] != 0:
            raise SmokeStop("BLOCKED" if query or result["exit_code"] is None else "FAIL", f"ADB step did not complete: {name}")
        return result["stdout"].strip()

    try:
        inspection, component = check_package(apk, expected_sha256, sdk, receipt, report, "Sandbox")
        if profile or resume_cycles:
            report["test_case_id"] = "sandbox.android.lifecycle"
            report["expected_result"] = "Launch the Sandbox and preserve its main process through every requested resume cycle"
            report["build_version"] = inspection["manifest"]["version_code"]
            report["build_identity"] = inspection["build"]
        packages = [inspection]
        if upgrade is not None:
            report["scope"] = "isolated Sandbox version upgrade and local save retention"
            upgrade_report = report["upgrade"] = {"artifact_sha256": upgrade.sha256}
            candidate, upgrade_component = check_package(upgrade.path, upgrade.sha256, sdk, upgrade.receipt,
                                                         upgrade_report, "upgrade")
            require_upgrade_pair(inspection, candidate)
            packages.append(candidate)
        if not adb:
            raise SmokeStop("BLOCKED", "ADB is not available")
        devices = run(adb, "devices", "-l", timeout=30)
        report["steps"]["device_list"] = {"command": devices["command"], "exit_code": devices["exit_code"]}
        match = selected_device(devices, serial)
        if match is None:
            raise SmokeStop("BLOCKED", "The requested ADB target is missing, offline or unauthorized")
        if transport_id is not None:
            if match["attributes"].get("transport_id") != str(transport_id):
                raise SmokeStop("BLOCKED", "The selected emulator transport changed before the smoke run")
            report["adb_transport_id"] = transport_id
        props = {}
        for key, prop in {"model": "ro.product.model", "os_version": "ro.build.version.release", "api": "ro.build.version.sdk",
                          "abis": "ro.product.cpu.abilist", "build_fingerprint": "ro.build.fingerprint",
                          "qemu": "ro.kernel.qemu", "boot_qemu": "ro.boot.qemu"}.items():
            props[key] = execute("getprop_" + key, "shell", "getprop", prop, query=True)
        if not props["api"].isdigit() or not props["os_version"] or not props["model"] or not props["abis"]:
            raise SmokeStop("BLOCKED", "Could not establish the target device identity and API level")
        report["destination"] = {"serial": serial, "model": props["model"], "os_version": props["os_version"],
                                 "api": int(props["api"]), "abis": props["abis"].split(","),
                                 "build_fingerprint": props["build_fingerprint"],
                                 "kind": "emulator" if serial.startswith("emulator-") or "1" in {props["qemu"], props["boot_qemu"]} else "physical"}
        if upgrade is not None and report["destination"]["kind"] != "emulator":
            raise SmokeStop("BLOCKED", "The upgrade scenario requires an emulator")
        for package in packages:
            expected_abis = {item["abi"] for item in package["libraries"]}
            if int(props["api"]) < package["manifest"]["min_sdk"] or (
                    expected_abis and not expected_abis.intersection(report["destination"]["abis"])):
                raise SmokeStop("BLOCKED", "The selected device is below minSdk or lacks an ABI in a required APK")
        require_transport()
        page_size = run(adb, *selector, "shell", "getconf", "PAGE_SIZE", timeout=15)
        report["steps"]["page_size"] = page_size
        raw_size = page_size["stdout"].strip()
        measured_size = int(raw_size) if page_size["exit_code"] == 0 and re.fullmatch(r"[1-9][0-9]{0,8}", raw_size) else None
        report["destination"]["page_size_bytes"] = measured_size
        if require_page_size is not None and measured_size != require_page_size:
            observed = f"{measured_size} bytes" if measured_size is not None else "unavailable"
            raise SmokeStop("BLOCKED", f"Required page size is {require_page_size} bytes. Observed: {observed}")
        if "package:" + SANDBOX_APPLICATION_ID in execute("preinstalled", "shell", "pm", "list", "packages", SANDBOX_APPLICATION_ID, query=True).splitlines():
            raise SmokeStop("BLOCKED", "Sandbox package already exists on this device and was preserved")
        clock = execute("device_clock", "shell", "date", "+%s", query=True)
        if not clock.isdigit():
            raise SmokeStop("BLOCKED", "Could not read the target clock for crash-event attribution")

        install_apk(execute, "install", apk, expected_sha256)
        installed = True

        launch_error = None
        try:
            if upgrade is None:
                observe_app(execute, capture, out, report, component, verify_resume=verify_resume, profile=profile, resume_cycles=resume_cycles)
            else:
                upgrade_report["installed_baseline_version_code"] = installed_version(
                    execute, "version_before_update", inspection["manifest"]["version_code"])
                baseline_log = observe_app(execute, capture, out, report, component, stage="baseline")
                state = upgrade_report["save_state"] = {"retained": False, "baseline_token": upgrade_token(baseline_log, "SEEDED")}
                install_apk(execute, "upgrade_install", upgrade.path, upgrade.sha256, replace=True)
                upgrade_report["installed_candidate_version_code"] = installed_version(
                    execute, "version_after_update", candidate["manifest"]["version_code"])
                updated_log = observe_app(execute, capture, out, report, upgrade_component,
                                          stage="updated", verify_resume=verify_resume, profile=profile, resume_cycles=resume_cycles)
                state["candidate_token"] = upgrade_token(updated_log, "RETAINED")
                state["retained"] = state["candidate_token"] == state["baseline_token"]
                if not state["retained"]:
                    raise SmokeStop("FAIL", "The upgrade did not retain the original Sandbox save token")
        except SmokeStop as error:
            launch_error = error

        try:
            event_log = execute("logcat_events", "logcat", "-b", "events", "-d", "-t", "1000", "-v", "epoch", query=True, record_output=False)
        except SmokeStop:
            if launch_error is not None:
                raise launch_error
            raise
        crashes = app_crash_events(event_log, int(clock))
        report["crash_or_anr_events"] = crashes
        if crashes:
            raise SmokeStop("FAIL", "Android reported a Sandbox crash or ANR during this run")
        if launch_error is not None:
            raise launch_error
        report["status"] = "PASS"
    except SmokeStop as error:
        report.update(status=error.status, reason=str(error))
    finally:
        if installed:
            if transport_matches():
                cleanup = run(adb, *selector, "uninstall", SANDBOX_APPLICATION_ID, timeout=60)
                report["steps"]["uninstall_fixture"] = cleanup
                if cleanup["exit_code"] != 0 or "Success" not in cleanup["stdout"].splitlines():
                    report["cleanup_error"] = "Sandbox package cleanup could not be confirmed"
            else:
                report["cleanup_error"] = "Sandbox uninstall skipped because the emulator transport changed"
            if report.get("cleanup_error") and report["status"] == "PASS":
                report["status"] = "BLOCKED"
        if profile or resume_cycles:
            report["duration_seconds"] = round(time.monotonic() - started, 3)
            report["observed_result"] = report.get("reason") or report.get("cleanup_error") or report["status"]
    return report

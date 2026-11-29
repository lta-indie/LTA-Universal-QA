import os
import re
import signal
import socket
import subprocess
import tempfile
import time
from datetime import datetime, timezone
from pathlib import Path
from uuid import uuid4

from .android import AndroidTools, adb_destinations
from .android_artifact import file_sha256
from .android_smoke import SmokeStop, smoke, validate_request
from .apple import run


def image_details(system_image):
    source = system_image / "source.properties"
    if not source.is_file() or not (system_image / "system.img").is_file():
        raise SmokeStop("BLOCKED", "The system image needs system.img and source.properties")
    properties = dict(line.split("=", 1) for line in source.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
    api = properties.get("AndroidVersion.ApiLevel", "").strip()
    abi = properties.get("SystemImage.Abi", "").strip()
    tag = properties.get("SystemImage.TagId", "default").split(",")[0].strip()
    if not re.fullmatch(r"[1-9][0-9]{0,2}", api) or not re.fullmatch(r"[a-zA-Z0-9_.-]+", tag):
        raise SmokeStop("BLOCKED", "The system image API level or tag is invalid")
    if abi != "x86_64":
        raise SmokeStop("BLOCKED", "The managed emulator runner supports x86_64 images")
    return {"path": str(system_image), "api": int(api), "abi": abi, "tag": tag,
            "revision": properties.get("Pkg.Revision"), "source_properties_sha256": file_sha256(source)}


def create_avd(work, name, image, sdk):
    avd = work / (name + ".avd")
    avd.mkdir()
    user = work / "android-user"
    user.mkdir()
    (work / (name + ".ini")).write_text(
        f"avd.ini.encoding=UTF-8\npath={avd.as_posix()}\ntarget=android-{image['api']}\n", encoding="utf-8")
    config = {"AvdId": name, "avd.ini.encoding": "UTF-8", "abi.type": image["abi"], "hw.cpu.arch": image["abi"],
              "hw.cpu.ncore": 2, "hw.ramSize": 3072, "disk.dataPartition.size": 6442450944,
              "hw.gpu.enabled": "yes", "hw.gpu.mode": "swiftshader_indirect", "hw.lcd.width": 1080,
              "hw.lcd.height": 1920, "hw.lcd.density": 420, "hw.sdCard": "no", "skin.dynamic": "yes",
              "showDeviceFrame": "no", "PlayStore.enabled": "false", "tag.id": image["tag"],
              "image.sysdir.1": Path(image["path"]).as_posix()}
    (avd / "config.ini").write_text("".join(f"{key}={value}\n" for key, value in config.items()), encoding="utf-8")
    env = {**os.environ, "ANDROID_AVD_HOME": str(work), "ANDROID_USER_HOME": str(user),
           "ANDROID_EMULATOR_HOME": str(user)}
    if sdk:
        env.update(ANDROID_HOME=str(sdk), ANDROID_SDK_ROOT=str(sdk))
    return env


def port_open(port):
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as connection:
        connection.settimeout(0.2)
        return connection.connect_ex(("127.0.0.1", port)) == 0


def emulator_name(adb, serial, env):
    result = run(adb, "-s", serial, "emu", "avd", "name", timeout=5, env=env)
    lines = [line.strip() for line in result["stdout"].splitlines() if line.strip()]
    name = lines[0] if result["exit_code"] == 0 and len(lines) == 2 and lines[1] == "OK" else None
    return name, result


def wait_for_boot(process, adb, serial, name, env, timeout, steps):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise SmokeStop("BLOCKED", f"Emulator exited before boot (exit code {process.returncode})")
        devices = run(adb, "devices", "-l", timeout=5)
        if devices["exit_code"] == 0:
            target = next((item for item in adb_destinations(devices["stdout"]) if item["serial"] == serial), None)
            if target and target["state"] == "device":
                actual, steps["console_name"] = emulator_name(adb, serial, env)
                if actual is not None and actual != name:
                    raise SmokeStop("BLOCKED", "The emulator console belongs to another AVD")
                transport = target["attributes"].get("transport_id", "")
                if actual == name and re.fullmatch(r"[1-9][0-9]*", transport):
                    boot = run(adb, "-t", transport, "shell", "getprop", "sys.boot_completed", timeout=5)
                    steps["boot_completed"] = boot
                    if boot["exit_code"] == 0 and boot["stdout"].strip() == "1":
                        return int(transport)
        time.sleep(1)
    raise SmokeStop("BLOCKED", "The owned emulator did not complete boot within the timeout")


def stop_emulator(process, adb, serial, name, env, port):
    cleanup = {}
    try:
        if port_open(port) and emulator_name(adb, serial, env)[0] == name:
            cleanup["console_kill"] = run(adb, "-s", serial, "emu", "kill", timeout=10, env=env)
            try:
                process.wait(timeout=15)
            except subprocess.TimeoutExpired:
                pass
        if process.poll() is None:
            if os.name == "nt":
                cleanup["process_tree_kill"] = run("taskkill.exe", "/PID", str(process.pid), "/T", "/F", timeout=10)
                if process.poll() is None:
                    process.kill()
            else:
                os.killpg(process.pid, signal.SIGKILL)
            process.wait(timeout=10)
    except (OSError, subprocess.TimeoutExpired) as error:
        cleanup["error"] = str(error)
    cleanup["exit_code"] = process.poll()
    console_open = port_open(port)
    remaining_name = emulator_name(adb, serial, env)[0] if console_open else None
    ports_released = not console_open and not port_open(port + 1)
    other_avd = remaining_name is not None and remaining_name != name
    cleanup["stopped"] = cleanup["exit_code"] is not None and (ports_released or other_avd)
    return cleanup


def emulator_smoke(apk, sdk, system_image, port, expected_sha256, out, receipt=None, *, emulator=None,
                   require_page_size=None, verify_resume=False, boot_timeout=240, upgrade=None, profile=False, resume_cycles=0):
    if not 5554 <= port <= 5682 or port % 2 or boot_timeout <= 0:
        raise ValueError("Specify an even emulator port from 5554 to 5682 and a positive boot timeout")
    serial = f"emulator-{port}"
    validate_request(apk, serial, expected_sha256, require_page_size)
    if upgrade is not None:
        if receipt is None or upgrade.receipt is None:
            raise ValueError("An upgrade requires both Unity receipts")
        validate_request(upgrade.path, serial, upgrade.sha256, require_page_size)
    out.mkdir(parents=True, exist_ok=False)
    run_id = uuid4().hex
    name = "LTAQA_" + run_id[:16]
    report = {"status": "BLOCKED", "kind": "android-emulator-smoke", "run_id": run_id,
              "recorded_at": datetime.now(timezone.utc).isoformat(), "requested_serial": serial,
              "artifact_sha256": expected_sha256, "avd_name": name, "boot_timeout_seconds": boot_timeout,
              "started": False, "steps": {}, "files": []}
    steps = report["steps"]
    tools = AndroidTools(sdk)
    adb = tools.sdk_tool("adb", "platform-tools")
    emulator = str(emulator.resolve()) if emulator else tools.sdk_tool("emulator", "emulator")
    logs = [out / "emulator-stdout.log", out / "emulator-stderr.log"]
    workspace = None
    try:
        if not apk.is_file() or file_sha256(apk) != expected_sha256:
            raise SmokeStop("BLOCKED", "APK does not match the requested SHA-256")
        if upgrade is not None:
            report["upgrade_artifact_sha256"] = upgrade.sha256
            if not upgrade.path.is_file() or file_sha256(upgrade.path) != upgrade.sha256:
                raise SmokeStop("BLOCKED", "Upgrade APK does not match the requested SHA-256")
        if not adb or not emulator or not Path(emulator).is_file():
            raise SmokeStop("BLOCKED", "ADB or the Android emulator executable is unavailable")
        report["system_image"] = image_details(system_image.resolve())
        devices = run(adb, "devices", "-l", timeout=20)
        steps["preflight_devices"] = {name: devices[name] for name in ("command", "exit_code", "stderr")}
        if devices["exit_code"] != 0:
            raise SmokeStop("BLOCKED", "ADB device discovery did not complete")
        if any(item["serial"] == serial for item in adb_destinations(devices["stdout"])) or port_open(port) or port_open(port + 1):
            raise SmokeStop("BLOCKED", "The emulator port pair or serial is already in use")
        with tempfile.TemporaryDirectory(prefix="avd-", dir=out) as work, logs[0].open("wb") as stdout, logs[1].open("wb") as stderr:
            workspace = Path(work)
            env = create_avd(workspace, name, report["system_image"], tools.sdk)
            command = [emulator, "-avd", name, "-sysdir", str(system_image.resolve()), "-port", str(port),
                       "-no-window", "-no-audio", "-no-snapshot", "-no-boot-anim", "-gpu", "swiftshader_indirect"]
            steps["start"] = {"command": command}
            process = subprocess.Popen(command, env=env, stdin=subprocess.DEVNULL, stdout=stdout, stderr=stderr,
                                       creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
                                       start_new_session=os.name != "nt")
            report["started"] = True
            steps["start"]["pid"] = process.pid
            try:
                transport = wait_for_boot(process, adb, serial, name, env, boot_timeout, steps)
                api = run(adb, "-t", str(transport), "shell", "getprop", "ro.build.version.sdk", timeout=10)
                steps["boot_api"] = api
                if api["exit_code"] != 0 or api["stdout"].strip() != str(report["system_image"]["api"]):
                    raise SmokeStop("BLOCKED", "The booted emulator API level does not match the selected image")
                selector = ("-t", str(transport), "shell", "settings")
                confirmation = "immersive_mode_confirmations"
                steps["immersive_confirmation"] = run(adb, *selector, "put", "secure", confirmation, "confirmed", timeout=10)
                readback = run(adb, *selector, "get", "secure", confirmation, timeout=10)
                steps["immersive_confirmation_readback"] = readback
                if steps["immersive_confirmation"]["exit_code"] != 0 or (
                        readback["exit_code"] != 0 or readback["stdout"].strip() != "confirmed"):
                    raise SmokeStop("BLOCKED", "Could not confirm the fullscreen tutorial setting on the disposable emulator")
                report["smoke_directory"] = "smoke"
                result = smoke(apk, sdk, serial, expected_sha256, out / "smoke", receipt, require_page_size=require_page_size,
                               verify_resume=verify_resume, transport_id=transport, upgrade=upgrade,
                               **({"profile": profile, "resume_cycles": resume_cycles} if profile or resume_cycles else {}))
                report.update(status=result["status"], smoke=result)
                if "reason" in result:
                    report["reason"] = result["reason"]
            finally:
                report["cleanup"] = stop_emulator(process, adb, serial, name, env, port)
    except SmokeStop as error:
        report.update(status=error.status, reason=str(error))
    except (OSError, UnicodeError, KeyboardInterrupt) as error:
        report.update(status="BLOCKED", reason=str(error) or "Emulator run cancelled")
    if workspace is not None:
        report["temporary_avd_removed"] = not workspace.exists()
    if report.get("cleanup") and not report["cleanup"]["stopped"]:
        report["cleanup_error"] = "Emulator shutdown could not be confirmed"
        if report["status"] == "PASS":
            report["status"] = "BLOCKED"
    report["files"] = [{"path": path.name, "sha256": file_sha256(path)} for path in logs if path.is_file()]
    return report

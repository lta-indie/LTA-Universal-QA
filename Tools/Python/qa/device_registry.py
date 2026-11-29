"""Import profile metadata and observe one Android destination without installing an app."""
import csv
import hashlib
import io
import json
import re
from pathlib import Path

from .android import AndroidTools, adb_destinations
from .apple import run
from .catalog import official


CAPABILITIES = (
    "SupportsTouch", "SupportsMouse", "SupportsKeyboard", "SupportsGamepad", "SupportsXRInput",
    "SupportsWindowResize", "SupportsOrientationChange", "SupportsMultipleDisplays",
    "SupportsFoldablePosture", "SupportsHingeDetection", "SupportsAds", "SupportsIAP", "SupportsSubscription",
)
STATES = {"Supported", "Unsupported", "Unknown", "NotVerified"}
FEATURES = {
    "Google Play Games on PC": "com.google.android.play.feature.HPE_EXPERIENCE",
    "Android PC form factor": "android.hardware.type.pc",
    "ChromeOS": "org.chromium.arc",
    "Android TV": "android.software.leanback",
    "Android XR": "android.software.xr.api.spatial",
    "Android Automotive OS": "android.hardware.type.automotive",
    "Wear OS form factor": "android.hardware.type.watch",
}
TARGETS = {
    "Android": ("Phone", "Tablet", "Book foldable", "Flip foldable", "Tri-fold", "Dual screen", "Gaming handheld",
                "Chromebook", "ChromeOS convertible", "Google Play Games on PC", "Android TV", "Google TV",
                "Android XR", "Wear OS", "Android Automotive OS", "Android Auto", "External display",
                "Desktop mode", "Multi-window"),
    "Apple": ("iPhone", "iPad", "iPad multitasking", "iPad external display", "iOS app on Mac",
              "Apple Silicon Mac", "Compatible iOS app on visionOS", "Native visionOS", "Apple TV", "Apple Watch"),
    "Native Desktop": ("Windows", "macOS", "Linux", "Steam Deck", "Windows gaming handheld"),
}
PROFILE_FIELDS = (
    "manufacturer", "model", "modelCode", "os", "osVersion", "formFactor", "gpu", "ramMiB", "architectures",
    "screens", "displays", "externalDisplay", "windowSize", "graphicsApis", "sdkCapabilities", "capabilities",
)


def profile(kind, provenance, details):
    model = details.get("model")
    if not isinstance(model, str) or not model.strip():
        raise ValueError("Every device profile needs a model name")
    result = {name: details[name] for name in PROFILE_FIELDS if name in details and details[name] is not None}
    capabilities = result.get("capabilities", [])
    declared = {}
    for entry in capabilities:
        if not isinstance(entry, dict) or entry.get("name") not in CAPABILITIES or entry.get("state") not in STATES:
            raise ValueError("Unknown capability or capability state")
        name = entry["name"]
        if name in declared:
            raise ValueError(f"Duplicate capability {name}")
        declared[name] = entry["state"]
    result["capabilities"] = [{"name": name, "state": declared.get(name, "Unknown")} for name in CAPABILITIES]
    result.update(sourceKind=kind, source=provenance, verification="NOT_VERIFIED")
    return result


def tokens(value):
    return [item.strip() for item in re.split(r"[,;|]", value or "") if item.strip()]


def number(value):
    value = (value or "").strip()
    return int(value) if re.fullmatch(r"[0-9]+", value) else None


def google_play(content, source):
    reader = csv.DictReader(io.StringIO(content, newline=""))
    if not reader.fieldnames:
        raise ValueError("Google Play CSV has no header")
    fields = {re.sub(r"[^a-z0-9]", "", name.lower()) for name in reader.fieldnames}
    if not fields.intersection({"modelname", "marketingname", "devicename", "model", "modelcode"}):
        raise ValueError("Google Play CSV has no model column")
    for row in reader:
        cells = {re.sub(r"[^a-z0-9]", "", key.lower()): (value or "").strip()
                 for key, value in row.items() if key is not None}
        def get(*names):
            return next((cells[name] for name in names if cells.get(name)), None)
        sizes = []
        for value in tokens(get("screensizes", "screenresolutions")):
            pair = re.fullmatch(r"(\d+)\s*[x×]\s*(\d+)", value, flags=re.I)
            if pair and all(int(dimension) > 0 for dimension in pair.groups()):
                width, height = map(int, pair.groups())
                sizes.append({"width": width, "height": height})
        apis = get("openglesversion", "opengles")
        yield profile("google-play", source, {
            "manufacturer": get("manufacturer", "retailbranding", "brand"), "os": "Android",
            "model": get("modelname", "marketingname", "devicename", "model", "modelcode"),
            "modelCode": get("modelcode", "device"), "formFactor": get("formfactor"), "gpu": get("gpu"),
            "ramMiB": number(get("ram", "rammib", "rammb")), "architectures": tokens(get("abis", "abi")),
            "screens": sizes, "graphicsApis": [f"OpenGL ES {apis}"] if apis else [],
            "sdkCapabilities": {"androidApiLevels": tokens(get("androidsdkversions", "sdkversions")),
                                "densityOptions": tokens(get("screendensities", "density"))}
        })


def unity_device(data, source):
    if data.get("version") != 1 or not isinstance(data.get("screens"), list) or not data["screens"]:
        raise ValueError("Expected Unity Device Simulator .device schema version 1")
    screens = []
    for item in data["screens"]:
        width, height = item.get("width"), item.get("height")
        if type(width) is not int or type(height) is not int or min(width, height) < 1:
            raise ValueError("Device Simulator screen dimensions must be positive integers")
        screens.append({key: item[key] for key in ("width", "height", "dpi", "orientations") if key in item})
    info = data.get("systemInfo") or {}
    return profile("unity-device", source, {
        "model": data.get("friendlyName"), "modelCode": info.get("deviceModel"),
        "os": info.get("operatingSystem"), "gpu": info.get("graphicsDeviceName"),
        "ramMiB": info.get("systemMemorySize"), "screens": screens,
        "graphicsApis": [item["graphicsDeviceType"] for item in info.get("graphicsDependentData", [])
                         if item.get("graphicsDeviceType")],
    })


def apple_devices(data, source):
    for item in data["devices"]:
        url = item.get("source")
        if not official(url):
            raise ValueError("Apple profile requires an official model or technical-specifications URL")
        yield profile("apple", {**source, "url": url}, {
            **item, "manufacturer": "Apple", "model": item.get("model") or item.get("name"),
            "modelCode": item.get("modelCode") or ", ".join(item.get("identifiers", [])),
            "formFactor": item.get("formFactor") or item.get("family"),
        })


def avd_profile(content, source):
    properties = dict(line.split("=", 1) for line in content.splitlines()
                      if "=" in line and not line.lstrip().startswith("#"))
    properties = {key.strip(): value.strip() for key, value in properties.items()}
    width, height = (number(properties.get(f"hw.lcd.{axis}")) for axis in ("width", "height"))
    return profile("avd", source, {
        "model": properties.get("avd.ini.displayname") or properties.get("AvdId") or properties.get("hw.device.name"),
        "manufacturer": properties.get("hw.device.manufacturer"), "os": "Android",
        "architectures": [properties["abi.type"]] if properties.get("abi.type") else [],
        "ramMiB": number(properties.get("hw.ramSize")),
        "screens": [{"width": width, "height": height, "dpi": number(properties.get("hw.lcd.density"))}] if width and height else [],
        "sdkCapabilities": {"image": properties.get("image.sysdir.1")},
    })


def import_file(kind, path):
    content = path.read_bytes()
    source = {"file": path.name, "sha256": hashlib.sha256(content).hexdigest()}
    text = content.decode("utf-8-sig")
    if kind == "google-play":
        return list(google_play(text, source))
    if kind == "avd":
        return [avd_profile(text, source)]
    data = json.loads(text)
    if kind == "unity-device":
        return [unity_device(data, source)]
    if kind == "apple":
        return list(apple_devices(data, source))
    if kind == "custom":
        return [profile(kind, source, item) for item in data["profiles"]]
    raise ValueError(f"Unknown registry input kind {kind}")


def android_observation(features, properties):
    available = {match[1] for line in features.splitlines()
                 if (match := re.fullmatch(r"feature:([A-Za-z][\w.]*)(?:=\d+)?", line.strip()))}
    if not available:
        raise ValueError("Android did not return a usable system features list")
    hardware = {"SupportsTouch": "android.hardware.touchscreen", "SupportsGamepad": "android.hardware.gamepad",
                "SupportsXRInput": "android.hardware.xr.input.controller"}
    return {
        "model": properties.get("ro.product.model"), "manufacturer": properties.get("ro.product.manufacturer"),
        "os": "Android", "osVersion": properties.get("ro.build.version.release"), "architectures": tokens(properties.get("ro.product.cpu.abilist")),
        "capabilities": [{"name": name, "state": "Supported" if feature in available else "NotVerified"}
                         for name, feature in hardware.items()],
        "sdkCapabilities": {"androidApiLevel": number(properties.get("ro.build.version.sdk")),
                            "systemFeatures": sorted(available),
                            "platformSignals": {key: value in available for key, value in FEATURES.items()}},
    }


def observe_adb(sdk, serial):
    adb = AndroidTools(sdk).sdk_tool("adb", "platform-tools")
    if not adb:
        raise ValueError("Android platform-tools adb is unavailable")
    inventory = run(adb, "devices", "-l")
    candidates = [device for device in adb_destinations(inventory["stdout"]) if device["serial"] == serial]
    if inventory["exit_code"] != 0 or len(candidates) != 1 or candidates[0]["state"] != "device":
        raise ValueError("The selected ADB destination is unavailable or unauthorized")
    transport = candidates[0]["attributes"].get("transport_id", "")
    if not transport.isdecimal():
        raise ValueError("ADB did not provide an exact transport ID")
    props = run(adb, "-t", transport, "shell", "getprop")
    features = run(adb, "-t", transport, "shell", "pm", "list", "features")
    if props["exit_code"] or features["exit_code"]:
        raise ValueError("Could not read properties and system features from the selected ADB transport")
    values = dict(re.findall(r"^\[([^]]+)\]: \[([^]]*)\]", props["stdout"], re.M))
    kind = "emulator" if values.get("ro.kernel.qemu") == "1" or serial.startswith("emulator-") else "adb-device"
    return profile(kind, {"method": "adb property and PackageManager feature discovery"}, android_observation(features["stdout"], values))


def build_registry(inputs, *, desktop=False, sdk=None, serial=None):
    profiles = [item for kind, path in inputs for item in import_file(kind, path)]
    observations = []
    if serial:
        try:
            profiles.append(observe_adb(sdk, serial))
            observations.append({"provider": "adb", "status": "OBSERVED"})
        except ValueError as error:
            observations.append({"provider": "adb", "status": "BLOCKED", "reason": str(error)})
    unique = {}
    for item in profiles:
        key = hashlib.sha256(json.dumps(item, sort_keys=True).encode()).hexdigest()
        unique[key] = {"id": key, **item}
    matrix = [{"family": family, "target": target,
               "status": "NOT_APPLICABLE" if family == "Native Desktop" and not desktop else "NOT_VERIFIED"}
              for family, targets in TARGETS.items() for target in targets]
    return {"schemaVersion": 1, "profiles": list(unique.values()), "matrix": matrix, "observations": observations,
            "scope": "Imported metadata and platform signals. Compatibility requires execution evidence."}


def markdown(registry):
    return ("# Device compatibility matrix\n\n" + registry["scope"] + "\n\n"
            f"Imported profiles: {len(registry['profiles'])}.\n\n"
            "| Family | Destination | Execution status |\n|---|---|---|\n" +
            "".join(f"| {row['family']} | {row['target']} | {row['status']} |\n" for row in registry["matrix"]) +
            "\n" + "".join(f"- {item['provider']} metadata observation `{item['status']}`. {item.get('reason', '')}\n"
                            for item in registry["observations"]))

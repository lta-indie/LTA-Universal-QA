import os
import re
import shutil
from pathlib import Path

from .apple import run


class AndroidTools:
    def __init__(self, sdk=None, bundletool=None):
        sdk = sdk or os.environ.get("ANDROID_SDK_ROOT") or os.environ.get("ANDROID_HOME")
        self.sdk = Path(sdk).resolve() if sdk else None
        self.suffix = ".exe" if os.name == "nt" else ""
        self.build_tools = []
        if self.sdk and (self.sdk / "build-tools").is_dir():
            self.build_tools = sorted((p for p in (self.sdk / "build-tools").iterdir()
                                       if p.is_dir() and re.fullmatch(r"\d+(?:\.\d+)*", p.name)),
                                      key=lambda p: tuple(map(int, p.name.split("."))), reverse=True)
        java_home = os.environ.get("JAVA_HOME")
        self.java_dirs = ([self.sdk.parent / "OpenJDK" / "bin"] if self.sdk else [])
        if java_home:
            self.java_dirs.append(Path(java_home) / "bin")
        self.bundletool = self._bundletool(bundletool)

    def _bundletool(self, explicit):
        jar = explicit or os.environ.get("BUNDLETOOL_JAR")
        if jar:
            jar = Path(jar).resolve()
            return jar if jar.is_file() else None
        if self.sdk:
            choices = sorted((self.sdk.parent / "Tools").glob("bundletool-all-*.jar"), reverse=True)
            return next((jar for jar in choices if jar.is_file()), None)
        return None

    def executable(self, name, directories=()):
        for directory in directories:
            candidate = directory / (name + self.suffix)
            if candidate.is_file():
                return str(candidate)
        return shutil.which(name)

    def sdk_tool(self, name, directory):
        return self.executable(name, [self.sdk / directory] if self.sdk else [])

    def build_tool(self, name):
        return self.executable(name, self.build_tools)

    def java_tool(self, name):
        return self.executable(name, self.java_dirs)

    def apksigner(self):
        java = self.java_tool("java")
        if java:
            for directory in self.build_tools:
                jar = directory / "lib" / "apksigner.jar"
                if jar.is_file():
                    return [java, "-jar", str(jar)]
        executable = self.build_tool("apksigner")
        return [executable] if executable else None


def adb_destinations(output):
    devices = []
    for line in output.splitlines():
        match = re.match(r"^(\S+)\s+(device|offline|unauthorized|recovery|sideload|bootloader|rescue|connecting|no permissions)\b(.*)$", line)
        if not match:
            continue
        serial, state, fields = match.groups()
        attrs = dict(field.split(":", 1) for field in fields.split() if ":" in field and not field.startswith(":"))
        devices.append({"serial": serial, "state": state, "attributes": attrs})
    return devices


def inventory(sdk=None):
    tools = AndroidTools(sdk)
    adb = tools.sdk_tool("adb", "platform-tools")
    emulator = tools.sdk_tool("emulator", "emulator")
    results = {}
    if adb:
        results["adb"] = run(adb, "devices", "-l")
    if emulator:
        results["emulator"] = run(emulator, "-list-avds")
    devices = adb_destinations(results["adb"]["stdout"]) if adb and results["adb"]["exit_code"] == 0 else []
    avds = results["emulator"]["stdout"].splitlines() if emulator and results["emulator"]["exit_code"] == 0 else []
    return {"status": "PASS" if len(results) == 2 and all(r["exit_code"] == 0 for r in results.values()) else "BLOCKED",
            "scope": "tool and destination discovery only", "commands": results, "devices": devices, "avds": avds,
            "missing": [name for name in ("adb", "emulator") if name not in results]}

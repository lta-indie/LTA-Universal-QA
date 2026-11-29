import hashlib
import json
import re
import struct
from datetime import datetime, timezone
from pathlib import PurePosixPath
from uuid import uuid4
from xml.etree import ElementTree
from zipfile import BadZipFile, ZipFile

from .android import AndroidTools
from .android_manifest import ANDROID, manifest_entries
from .apple import run
from .catalog import read_json
from .evidence import identity, revision


ABI_HEADERS = {"armeabi-v7a": (1, 40), "arm64-v8a": (2, 183), "x86": (1, 3), "x86_64": (2, 62)}
LIBRARY_PATH = re.compile(r"(?:(?P<module>[^/]+)/)?lib/(?P<abi>[^/]+)/(?P<library>[^/]+\.so)")
APPLICATION_ID = re.compile(r"[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+")
UNITY_TEST_ASSEMBLIES = {"nunit.framework", "unityengine.testrunner", "unityeditor.testrunner"}


def check(status, detail):
    return {"status": status, "detail": detail}


def report_status(checks):
    statuses = {item["status"] for item in checks.values()}
    return "FAIL" if "FAIL" in statuses else "BLOCKED" if "BLOCKED" in statuses else "PASS"


def file_sha256(path):
    with path.open("rb") as fp:
        return hashlib.file_digest(fp, "sha256").hexdigest()


def attributes(text):
    return dict(re.findall(r"([A-Za-z][A-Za-z0-9]*?)='([^']*)'", text))


def sdk_number(value):
    return int(value) if isinstance(value, str) and re.fullmatch(r"[0-9]+", value) else None


def apk_manifest(output):
    entries = output.splitlines()
    package_line = next((line for line in entries if line.startswith("package:")), "")
    package = attributes(package_line)
    minimum = re.search(r"^(?:minSdkVersion|sdkVersion):'([^']*)'", output, re.MULTILINE)
    target = re.search(r"^targetSdkVersion:'([^']*)'", output, re.MULTILINE)
    return {"application_id": package.get("name"), "version_code": sdk_number(package.get("versionCode")),
            "version_name": package.get("versionName"), "compile_sdk": sdk_number(package.get("compileSdkVersion")),
            "min_sdk": sdk_number(minimum[1]) if minimum else None,
            "target_sdk": sdk_number(target[1]) if target else None,
            "permissions": sorted({name for line in entries if re.match(r"^uses-permission(?:-sdk-\d+)?:", line)
                                   if (name := attributes(line).get("name"))}),
            "launcher_activities": sorted({name for line in entries if line.startswith("launchable-activity:")
                                           if (name := attributes(line).get("name"))}),
            "debuggable": "application-debuggable" in entries}


def aab_manifest(output):
    root = ElementTree.fromstring(output)
    if root.tag != "manifest":
        raise ValueError("Expected an Android manifest from bundletool")
    sdk = root.find("uses-sdk")
    app = root.find("application")
    launchers = []
    if app is not None:
        for component in app:
            if component.tag not in {"activity", "activity-alias"} or component.get(ANDROID + "enabled") == "false":
                continue
            for intent in component.findall("intent-filter"):
                if (intent.find(f"action[@{ANDROID}name='android.intent.action.MAIN']") is not None and
                        intent.find(f"category[@{ANDROID}name='android.intent.category.LAUNCHER']") is not None):
                    if name := component.get(ANDROID + "name"):
                        launchers.append(name)
    return {"application_id": root.get("package"), "version_code": sdk_number(root.get(ANDROID + "versionCode")),
            "version_name": root.get(ANDROID + "versionName"),
            "compile_sdk": sdk_number(root.get(ANDROID + "compileSdkVersion")),
            "min_sdk": sdk_number(sdk.get(ANDROID + "minSdkVersion")) if sdk is not None else None,
            "target_sdk": sdk_number(sdk.get(ANDROID + "targetSdkVersion")) if sdk is not None else None,
            "permissions": sorted({name for entry in root if entry.tag in {"uses-permission", "uses-permission-sdk-23"}
                                   if (name := entry.get(ANDROID + "name"))}),
            "launcher_activities": sorted(set(launchers)),
            "debuggable": app is not None and app.get(ANDROID + "debuggable") == "true",
            "native_metadata": manifest_entries((item.tag, {key.removeprefix(ANDROID): value for key, value in item.attrib.items()})
                                                for item in root.iter() if item.tag in {"uses-feature", "provider"})}


def inspect_elf(stream, length, abi):
    ident = stream.read(16)
    if len(ident) != 16 or ident[:4] != b"\x7fELF" or ident[5:7] != b"\x01\x01" or abi not in ABI_HEADERS:
        raise ValueError("Invalid or unsupported ELF format or ABI")
    elf_class, expected_machine = ABI_HEADERS[abi]
    if ident[4] != elf_class:
        raise ValueError("ELF class does not match the package ABI")
    header = struct.Struct("<HHIQQQIHHHHHH" if elf_class == 2 else "<HHIIIIIHHHHHH")
    program = struct.Struct("<IIQQQQQQ" if elf_class == 2 else "<IIIIIIII")
    try:
        values = header.unpack(stream.read(header.size))
    except struct.error as error:
        raise ValueError("Truncated ELF header") from error
    kind, machine, elf_version, _, offset, _, _, header_size, stride, count, *_ = values
    if (kind, machine, elf_version) != (3, expected_machine, 1):
        raise ValueError("Expected a shared ELF library with the declared machine architecture")
    if (not 0 < count <= 4096 or stride < program.size or header_size < 16 + header.size
            or offset < header_size or offset + stride * count > length):
        raise ValueError("Invalid ELF program header table")

    load_alignments = []
    supports_16k = True
    stream.seek(offset)
    for index in range(count):
        row = program.unpack(stream.read(program.size))
        if stride != program.size:
            stream.seek(offset + (index + 1) * stride)
        if row[0] != 1:
            continue
        start, address, _, file_bytes, memory_bytes = row[2:7] if elf_class == 2 else row[1:6]
        align = row[-1]
        if start + file_bytes > length or file_bytes > memory_bytes or (align > 1 and (align & (align - 1) or (address - start) % align)):
            raise ValueError("Invalid ELF load segment")
        load_alignments.append(align)
        supports_16k &= align >= 16384 and (address - start) % 16384 == 0
    if not load_alignments:
        raise ValueError("ELF library has no loadable segments")
    return {"machine": machine, "elf_bits": 64 if elf_class == 2 else 32,
            "load_alignments": load_alignments, "supports_16k": supports_16k}


def read_archive(archive, bundle, checks):
    names = archive.namelist()
    manifest = "base/manifest/AndroidManifest.xml" if bundle else "AndroidManifest.xml"
    if (len(names) != len(set(names)) or any("\\" in name or ":" in name or PurePosixPath(name).is_absolute()
            or ".." in PurePosixPath(name).parts for name in names)):
        checks["archive"] = check("FAIL", "Unsafe or duplicate archive member names")
        return []
    if manifest not in names or archive.getinfo(manifest).file_size == 0 or (bundle and "BundleConfig.pb" not in names):
        checks["archive"] = check("FAIL", "The expected Android package manifest or bundle configuration is absent")
        return []
    checks["archive"] = check("PASS", {"members": len(names), "format": "aab" if bundle else "apk"})
    table = ("base/" if bundle else "") + "assets/bin/Data/ScriptingAssemblies.json"
    if table in names:
        try:
            assemblies = json.loads(archive.read(table))["names"]
            if not isinstance(assemblies, list) or not assemblies or not all(isinstance(name, str) and name for name in assemblies):
                raise ValueError("Empty or invalid Unity scripting assembly table")
            leaked = [name for name in assemblies if name.lower().removesuffix(".dll") in UNITY_TEST_ASSEMBLIES
                      or name.lower().startswith("lta.universalqa")]
            checks["unity_test_assembly_exclusion"] = check("FAIL" if leaked else "PASS",
                                                           {"assemblies_checked": len(assemblies), "qa_assemblies": leaked})
        except (TypeError, ValueError, KeyError, BadZipFile) as error:
            checks["unity_test_assembly_exclusion"] = check("FAIL", str(error))
    libraries = []
    for item in archive.infolist():
        match = LIBRARY_PATH.fullmatch(item.filename)
        if not match or bundle != bool(match["module"]):
            continue
        info = {"path": item.filename, "abi": match["abi"], "name": match["library"], "compressed": item.compress_type != 0}
        try:
            with archive.open(item) as stream:
                info.update(inspect_elf(stream, item.file_size, match["abi"]))
        except (ValueError, struct.error, BadZipFile) as error:
            info["error"] = str(error)
        libraries.append(info)
    return libraries


def collect_tool(commands, key, command):
    if command:
        commands[key] = run(*command)
        return commands[key]
    return None


def tool_status(result, missing, *, valid=True):
    if result is None or result["exit_code"] is None:
        return check("BLOCKED", missing if result is None else result["stderr"])
    if result["exit_code"] != 0 or not valid:
        return check("FAIL", result["stderr"].strip() or result["stdout"].strip() or "Tool check failed")
    return check("PASS", "Verified by the Android/JDK toolchain")


def apk_signer_certificates(result):
    if result is None or result["exit_code"] != 0:
        return []
    pattern = r"^Signer #[0-9]+ certificate SHA-256 digest:[ \t]*([0-9a-fA-F]{64})[ \t]*$"
    return sorted({digest.lower() for digest in re.findall(pattern, result["stdout"], re.MULTILINE)})


def inspect_artifact(path, sdk=None, bundletool=None, receipt=None, application_id=None, min_target_sdk=None):
    path = path.resolve()
    kind = path.suffix.lower()
    if kind not in {".apk", ".aab"} or not path.is_file():
        raise ValueError("Select an existing APK or AAB")
    tools = AndroidTools(sdk, bundletool)
    bundle = kind == ".aab"
    initial_hash = file_sha256(path)
    checks, commands, manifest = {}, {}, {}
    signer_certificates = []
    try:
        with ZipFile(path) as archive:
            libraries = read_archive(archive, bundle, checks)
    except BadZipFile as error:
        checks["archive"] = check("FAIL", str(error))
        libraries = []

    if checks["archive"]["status"] == "PASS":
        native_abis = sorted({item["abi"] for item in libraries})
        abi_errors = [item["path"] for item in libraries if "error" in item]
        checks["native_elf_abi"] = check("FAIL" if abi_errors else "PASS" if libraries else "NOT_APPLICABLE",
                                        {"abis": native_abis, "invalid_libraries": abi_errors})
        native_64 = [item for item in libraries if ABI_HEADERS.get(item["abi"], (0, 0))[0] == 2]
        unaligned = [item["path"] for item in native_64 if not item.get("supports_16k")]
        checks["elf_16k"] = check("FAIL" if unaligned else "PASS" if native_64 else "NOT_APPLICABLE", unaligned)
        if bundle:
            java, jarsigner = tools.java_tool("java"), tools.java_tool("jarsigner")
            bundle_cmd = [java, "-jar", str(tools.bundletool)] if java and tools.bundletool else None
            validate = collect_tool(commands, "bundletool_validate", [*bundle_cmd, "validate", f"--bundle={path}"] if bundle_cmd else None)
            checks["bundle_validation"] = tool_status(validate, "Java and bundletool are required for AAB validation")
            dump = collect_tool(commands, "manifest", [*bundle_cmd, "dump", "manifest", f"--bundle={path}", "--module=base"] if bundle_cmd else None)
            signature = collect_tool(commands, "signature", [jarsigner, "-J-Duser.language=en", "-J-Duser.country=US", "-verify", str(path)] if jarsigner else None)
            verified = (signature is not None and re.search(r"^jar verified\.$", signature["stdout"], re.MULTILINE) is not None
                        and "unsigned entries" not in (signature["stdout"] + signature["stderr"]).lower())
            checks["signature"] = tool_status(signature, "JDK jarsigner is required for AAB signature integrity", valid=verified)
            if native_64:
                config = collect_tool(commands, "bundle_config", [*bundle_cmd, "dump", "config", f"--bundle={path}"] if bundle_cmd else None)
                aligns = config is not None and "PAGE_ALIGNMENT_16K" in config["stdout"]
                checks["bundle_16k_request"] = tool_status(config, "Java and bundletool are required for bundle alignment", valid=aligns)
                if aligns and checks["bundle_16k_request"]["status"] == "PASS":
                    checks["bundle_16k_request"]["detail"] = "Bundle requests 16 KB alignment for generated APKs"
        else:
            aapt2 = tools.build_tool("aapt2")
            dump = collect_tool(commands, "manifest", [aapt2, "dump", "badging", str(path)] if aapt2 else None)
            signer = tools.apksigner()
            signature = collect_tool(commands, "signature", [*signer, "verify", "--verbose", "--print-certs", str(path)] if signer else None)
            checks["signature"] = tool_status(signature, "Android SDK apksigner and its JDK are required")
            signer_certificates = apk_signer_certificates(signature)
            if native_64:
                zipalign = tools.build_tool("zipalign")
                alignment = collect_tool(commands, "zipalign", [zipalign, "-c", "-P", "16", "4", str(path)] if zipalign else None)
                checks["apk_zip_16k"] = tool_status(alignment, "Android SDK zipalign with 16 KB support is required")

        checks["manifest"] = tool_status(dump, "Android SDK aapt2 or Java/bundletool is required for manifest inspection")
        if dump is not None and checks["manifest"]["status"] != "PASS":
            checks["manifest"]["detail"] = "Manifest inspection did not complete"
        if checks["manifest"]["status"] == "PASS":
            try:
                manifest = aab_manifest(dump["stdout"]) if bundle else apk_manifest(dump["stdout"])
                if (not APPLICATION_ID.fullmatch(manifest.get("application_id") or "") or not manifest.get("version_code")
                        or not 0 < (manifest.get("min_sdk") or 0) <= (manifest.get("target_sdk") or 0)):
                    raise ValueError("Manifest is missing a valid app ID, version code, minimum SDK or target SDK")
                checks["manifest"] = check("PASS", "Application identity and SDK versions were parsed")
            except (ValueError, ElementTree.ParseError) as error:
                checks["manifest"] = check("FAIL", str(error))
        if dump is not None:
            # Manifest XML and tool diagnostics can contain service configuration values.
            commands["manifest"] = {**dump, "stdout": "", "stderr": "", "redacted": True}
        if application_id is not None:
            observed = manifest.get("application_id")
            status = ("PASS" if observed == application_id else "FAIL") if observed else "BLOCKED"
            checks["expected_application_id"] = check(status, {"expected": application_id, "actual": observed})
        if min_target_sdk is not None:
            target = manifest.get("target_sdk")
            status = ("PASS" if target >= min_target_sdk else "FAIL") if target else "BLOCKED"
            checks["target_sdk_policy"] = check(status, {"minimum_target_sdk": min_target_sdk, "actual": target})

    receipt_info = None
    if receipt is not None:
        data = read_json(receipt)
        rev = data.get("revision")
        normalized_revision = rev.removeprefix("sha256:") if isinstance(rev, str) else None
        matching = (data.get("version") == 1 and data.get("target") == "Android" and data.get("sha256") == initial_hash
                    and identity(data.get("buildId")) and revision(normalized_revision))
        checks["unity_receipt"] = check("PASS" if matching else "FAIL", "Unity build receipt matched" if matching else "Build receipt target or SHA-256 does not match")
        if matching:
            receipt_info = {"build_id": data["buildId"], "source_revision": rev, "unity_version": data.get("unityVersion"),
                            "build_profile": data.get("profile"), "scripting_backend": data.get("scriptingBackend")}
            if "unity_test_assembly_exclusion" not in checks:
                checks["unity_test_assembly_exclusion"] = check("BLOCKED", "Unity scripting assembly table was not found")
    if file_sha256(path) != initial_hash:
        checks["artifact_changed"] = check("FAIL", "Artifact bytes changed during inspection")
    return {"status": report_status(checks), "kind": "android-artifact", "scope": "static package validation",
            "run_id": uuid4().hex, "recorded_at": datetime.now(timezone.utc).isoformat(), "artifact": str(path),
            "format": kind[1:], "artifact_sha256": initial_hash, "manifest": manifest, "libraries": libraries,
            "checks": checks, "commands": commands, "build": receipt_info, "signer_certificate_sha256": signer_certificates}

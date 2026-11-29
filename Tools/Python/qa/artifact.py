import hashlib
import platform
import plistlib
import re
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from .apple import run

MACHO_MAGIC = {bytes.fromhex(magic) for magic in
              ("feedface", "cefaedfe", "feedfacf", "cffaedfe", "cafebabe", "bebafeca", "cafebabf", "bfbafeca")}


def file_header(open_stream):
    with open_stream as stream:
        return stream.read(4)


def inspect_artifact(path, required=(), qa_prefixes=()):
    digest = hashlib.sha256()
    if path.is_dir() and path.suffix == ".app":
        files = {}
        for item in sorted(path.rglob("*")):
            rel = item.relative_to(path).as_posix()
            if item.is_symlink():
                digest.update(repr((rel, "link", str(item.readlink()))).encode())
            elif item.is_file():
                blob = hashlib.sha256()
                with item.open("rb") as stream:
                    while chunk := stream.read(1024 * 1024):
                        blob.update(chunk)
                digest.update(repr((rel, "file", blob.hexdigest())).encode())
                files[rel] = item
        info_name = "Contents/Info.plist" if "Contents/Info.plist" in files else "Info.plist"
        return inspect_members(files, info_name, lambda name: files[name].read_bytes(),
                               lambda name: file_header(files[name].open("rb")),
                               digest.hexdigest(), required, qa_prefixes, path)
    if path.suffix == ".ipa" and path.is_file():
        with path.open("rb") as source:
            digest = hashlib.file_digest(source, "sha256")
        with ZipFile(path) as archive:
            names = archive.namelist()
            infos = [name for name in names if re.fullmatch(r"Payload/[^/]+\.app/Info\.plist", name)]
            if len(infos) != 1 or len(names) != len(set(names)):
                raise ValueError("Expected exactly one top-level app Info.plist and unique ZIP members")
            prefix = infos[0].removesuffix("Info.plist")
            relative = [name.removeprefix(prefix) for name in names if name.startswith(prefix)]
            return inspect_members(relative, "Info.plist", lambda name: archive.read(prefix + name),
                                   lambda name: file_header(archive.open(prefix + name)),
                                   digest.hexdigest(), required, qa_prefixes)
    raise ValueError("Expected a built .ipa or .app")


def inspect_members(files, info_name, read, header, fingerprint, required, qa_prefixes, app=None):
    info = plistlib.loads(read(info_name))
    checks = []
    add = lambda name, status, detail: checks.append({"check": name, "status": status, "detail": detail})
    members = list(files)
    unsafe = [name for name in members if PurePosixPath(name).is_absolute() or ".." in PurePosixPath(name).parts or "\\" in name]
    add("archive-paths", "FAIL" if unsafe else "PASS", unsafe)
    missing = [key for key in ("CFBundleIdentifier", "CFBundleExecutable", "CFBundleVersion") if not info.get(key)]
    add("info-plist", "FAIL" if missing else "PASS", missing)
    binary = info.get("CFBundleExecutable")
    executable = "Contents/MacOS/" + binary if binary and info_name.startswith("Contents/") else binary
    valid_executable = executable in members and header(executable) in MACHO_MAGIC
    add("executable", "PASS" if valid_executable else "FAIL", executable)
    prefixes = ("LTAQA", "LTA.UniversalQA", "StoreKitTest", "MockAds", "MockIAP", *qa_prefixes)
    qa_files = [name for name in members if any(part.lower().startswith(tuple(p.lower() for p in prefixes))
                or part.endswith((".xctest", ".storekit", ".xctestrun")) for part in PurePosixPath(name).parts)]
    qa_keys = [key for key in info if key.startswith("LTAQA")]
    if str(info.get("CFBundleIdentifier", "")).endswith(".qa"):
        qa_keys.append("CFBundleIdentifier (.qa)")
    add("qa-content-exclusion", "FAIL" if qa_files or qa_keys else "PASS", qa_files + qa_keys)
    for name in required:
        add(f"required:{name}", "PASS" if name in members else "FAIL", name)
    manifests = [name for name in members if name.endswith("/PrivacyInfo.xcprivacy") or name == "PrivacyInfo.xcprivacy"]
    for name in manifests:
        try:
            value = plistlib.loads(read(name))
            add(f"privacy:{name}", "PASS" if isinstance(value, dict) else "FAIL", "plist syntax")
        except (ValueError, plistlib.InvalidFileException):
            add(f"privacy:{name}", "FAIL", "invalid plist")
    if app and platform.system() == "Darwin":
        signature = run("codesign", "--verify", "--deep", "--strict", str(app))
        add("code-signature", "PASS" if signature["exit_code"] == 0 else "FAIL", signature)
        entitlements = run("codesign", "-d", "--entitlements", ":-", str(app))
        add("entitlements-extraction", "PASS" if entitlements["exit_code"] == 0 else "BLOCKED",
            "codesign entitlement output is available for local review" if entitlements["exit_code"] == 0
            else "codesign could not extract entitlements")
        if executable in members:
            architectures = run("lipo", "-archs", str(app / executable))
            add("binary-architectures", "PASS" if architectures["exit_code"] == 0 else "BLOCKED", architectures)
    else:
        add("native-signature-architectures", "MANUAL_REQUIRED", "Inspect the built .app with macOS native tools.")
    for name in ("il2cpp-aot", "managed-stripping", "metal-shaders", "entitlement-policy",
                 "provisioning-policy", "store-distribution"):
        add(name, "MANUAL_REQUIRED", "Attach build-specific evidence from the export pipeline or signed archive.")
    floor = info.get("MinimumOSVersion") or info.get("LSMinimumSystemVersion")
    return {"fingerprint": fingerprint, "minimum_os": floor, "bundle_id": info.get("CFBundleIdentifier"),
            "platforms": info.get("CFBundleSupportedPlatforms", []),
            "device_families": info.get("UIDeviceFamily", []),
            "device_capabilities": info.get("UIRequiredDeviceCapabilities", []),
            "frameworks": sorted({part for name in members for part in PurePosixPath(name).parts if part.endswith(".framework")}),
            "privacy_manifests": manifests, "checks": checks}

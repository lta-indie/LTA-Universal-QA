from collections import defaultdict
from pathlib import Path

from .catalog import DISPLAY, PHYSICAL, RELEASE, SERVICES, STATUSES, SUITES, catalog_coverage, load_catalog, version
from .evidence import ReleaseEvidence, identity, payload_files, revision, sha256

KINDS = ("simulator", "physical", "manual", "fixture")
CHANNELS = ("stable", "beta")
HARDWARE = {f"hardware:{name}" for name in PHYSICAL}
TESTS = {"smoke", "carplay:restrictions"} | HARDWARE | {
    f"{group}:{name}" for group, values in (("native", SERVICES), ("display", DISPLAY), ("release", RELEASE))
    for name in values
}
SANDBOX_ONLY = {"native:storekit", "native:iap", "native:subscription", "native:restore-purchase"}
DEPLOYMENT_KEYS = {"iOS": "IPHONEOS_DEPLOYMENT_TARGET", "iPadOS": "IPHONEOS_DEPLOYMENT_TARGET",
                   "tvOS": "TVOS_DEPLOYMENT_TARGET", "watchOS": "WATCHOS_DEPLOYMENT_TARGET",
                   "visionOS": "XROS_DEPLOYMENT_TARGET", "macOS": "MACOSX_DEPLOYMENT_TARGET"}
ARTIFACT_PLATFORMS = {"iOS": "iPhoneOS", "iPadOS": "iPhoneOS", "tvOS": "AppleTVOS",
                      "watchOS": "WatchOS", "visionOS": "XROS", "macOS": "MacOSX"}
BASE_ARTIFACT_CHECKS = {"archive-paths", "info-plist", "executable", "qa-content-exclusion",
                        "entitlement-policy", "provisioning-policy", "store-distribution"}
UNITY_ARTIFACT_CHECKS = {"il2cpp-aot", "managed-stripping", "metal-shaders"}


def runtime_destinations(inventory):
    simulator = inventory.get("simulator") or {}
    platforms = {"iOS": "iOS", "watchOS": "watchOS", "tvOS": "tvOS", "visionOS": "visionOS", "xrOS": "visionOS"}
    runtimes = {r["identifier"]: r for r in simulator.get("runtimes", []) if r.get("isAvailable")}
    destinations = []
    for runtime_id, devices in simulator.get("devices", {}).items():
        runtime = runtimes.get(runtime_id)
        if not runtime or runtime.get("version") is None:
            continue
        platform = platforms.get(runtime.get("platform") or runtime.get("name", "").split(" ")[0])
        if not platform:
            continue
        for device in devices:
            if not device.get("isAvailable"):
                continue
            device_type = device.get("deviceTypeIdentifier", "").split(".")[-1] or device.get("name", "")
            os_name = "iPadOS" if platform == "iOS" and device_type.startswith("iPad") else platform
            # Xcode can expose beta build numbers without a beta label. Require explicit channel assignment for discovery.
            destinations.append({"device": device["udid"], "name": device["name"], "os": os_name,
                                 "version": runtime["version"], "runtime": runtime_id,
                                 "kind": "simulator", "channel": "unclassified"})
    return destinations


def physical_destinations(inventory):
    entries = ((inventory.get("devices") or {}).get("result") or {}).get("devices") or []
    return [{
        "device": entry.get("identifier"),
        "name": (entry.get("deviceProperties") or {}).get("name"),
        "hardware_model": (entry.get("hardwareProperties") or {}).get("productType"),
        "os_version": (entry.get("deviceProperties") or {}).get("osVersionNumber"),
        "kind": "physical",
    } for entry in entries if entry.get("identifier")]


def row_key(row):
    return (row["suite"], row["device"], row["os"], version(row["version"]),
            row["build"], row["kind"], row["channel"])


def evidence_index(records, base):
    found = {}
    for entry in records:
        key = (*row_key(entry), entry["test"], entry["fingerprint"])
        if key in found or entry["test"] not in TESTS or entry["status"] not in STATUSES:
            raise ValueError(f"Invalid or duplicate evidence: {key}")
        if entry["status"] in ("PASS", "FAIL"):
            list(payload_files(entry, base))
            if entry["kind"] == "physical" and not entry.get("hardware_model"):
                raise ValueError("Physical evidence needs an observed hardware model identifier")
        found[key] = entry
    return found


def outcome(test, entry, row, policy, root, build, artifact):
    kind = row["kind"]
    if test in HARDWARE and kind != "physical":
        return {"test": test, "status": "NOT_APPLICABLE", "reason": "Requires physical hardware"}
    if entry and entry["status"] in {"PASS", "FAIL"}:
        paths = [name for name, _, _ in payload_files(entry, root)]
        if entry["status"] == "FAIL":
            return {"test": test, "status": "FAIL", "evidence": paths}
        if test in SANDBOX_ONLY and entry.get("environment") not in {"storekit-xcode", "apple-sandbox", "testflight"}:
            return {"test": test, "status": "BLOCKED", "reason": "Commerce requires Apple test evidence"}
        if row.get("hardware_model") and entry.get("hardware_model") != row["hardware_model"]:
            return {"test": test, "status": "BLOCKED", "reason": "Observed hardware model does not match the destination"}
        error = policy.verify(entry, root, build, artifact, kind)
        if error:
            return {"test": test, "status": "BLOCKED", "reported_status": "PASS", "reason": error, "evidence": paths}
        return {"test": test, "status": "PASS", "evidence": paths, "run_id": entry["run_id"],
                "hardware_model": entry.get("hardware_model")}
    waiver = policy.waiver({**row, "test": test}, build, artifact)
    if waiver:
        return {"test": test, "status": "WAIVED", "waiver": waiver}
    if entry:
        status = entry["status"]
        if status == "NOT_APPLICABLE":
            return {"test": test, "status": "BLOCKED", "reason": "Mandatory test cannot self-declare non-applicability"}
        return {"test": test, "status": status}
    manual = test in {"carplay:restrictions", "release:testflight", "release:store-settings",
                      "native:voiceover", "display:outer-display", "display:inner-display", "display:fold-posture"}
    return {"test": test, "status": "MANUAL_REQUIRED" if manual else "NOT_RUN"}


def create_report(profile, evidence, evidence_root, artifacts=None, catalog_path=None, inventory=None):
    records = load_catalog(catalog_path) if catalog_path else load_catalog()
    known = {record["id"]: record for record in records}
    root = Path(evidence_root).resolve()
    evidence = evidence_index(evidence, root)
    policy = ReleaseEvidence(profile.get("release_gate", {}))
    artifacts = artifacts or {}
    builds = profile["builds"]
    selected = profile["suites"]
    if set(selected) - SUITES.keys() or not builds or not selected:
        raise ValueError("Profile needs builds and at least one known Apple suite")
    for name, config in builds.items():
        scope = config.get("suites", selected)
        if not scope or set(scope) - selected.keys():
            raise ValueError(f"Build {name} must target at least one declared suite")
    discovered = runtime_destinations(inventory or {})
    destinations = list(profile.get("destinations", []))
    channels = profile.get("runtime_channels", {})
    if set(channels.values()) - set(CHANNELS):
        raise ValueError("Runtime channels must be explicitly stable or beta")
    if profile.get("include_discovered_simulators"):
        declared_ids = {(row["suite"], row["device"]) for row in destinations}
        for candidate in discovered:
            channel = channels.get(candidate["runtime"])
            suite = candidate["os"].lower()
            if suite in selected and channel and (suite, candidate["device"]) not in declared_ids:
                destinations.append({**candidate, "suite": suite, "channel": channel})
    rows = []
    row_keys = set()
    for suite, config in SUITES.items():
        if suite not in selected:
            rows.append({"suite": suite, "os": config, "status": "NOT_APPLICABLE",
                         "reason": "Platform or capability is not declared by the project"})
            continue
        spec = selected[suite]
        tests = spec.get("tests", ["smoke"])
        if not tests or not set(tests) <= TESTS:
            raise ValueError(f"Missing or unknown tests for {suite}")
        for build, build_config in builds.items():
            if suite not in build_config.get("suites", selected):
                continue
            artifact = artifacts.get(build, {})
            mins = list(spec.get("minimums", {}).values())
            target = build_config.get("xcode_target")
            if target:
                for setting in (inventory or {}).get("build_settings", []):
                    values = setting["settings"]
                    minimum = values.get(DEPLOYMENT_KEYS[config])
                    if setting["target"] == target and values.get("CONFIGURATION") == name and minimum:
                        mins.append(minimum)
            if artifact.get("minimum_os"):
                mins.append(artifact["minimum_os"])
            floor = max(mins, key=version) if mins else None
            latest = spec.get("latest_supported")
            if latest:
                version(latest)
            if floor and latest and version(latest) < version(floor):
                raise ValueError(f"Latest supported OS is below deployment floor for {suite}")
            for item in destinations:
                if item["suite"] != suite or item["os"] != config:
                    continue
                if item["kind"] not in KINDS or item["channel"] not in CHANNELS:
                    raise ValueError(f"Invalid destination kind or channel: {item}")
                v = version(item["version"])
                catalog_id = item.get("catalog_id")
                if catalog_id and catalog_id not in known:
                    raise ValueError(f"Unknown catalog record: {catalog_id}")
                row = {**item, "build": build, "minimum_os": floor}
                key = row_key(row)
                if key in row_keys:
                    raise ValueError(f"Duplicate destination for {suite}: {key}")
                row_keys.add(key)
                if ((floor and v < version(floor)) or (latest and v > version(latest) and item["channel"] == "stable")):
                    row.update(status="NOT_APPLICABLE", reason="OS outside the supported range", tests=[])
                else:
                    digest = artifact.get("fingerprint")
                    row["tests"] = [outcome(test, evidence.get((*key, test, digest)) if digest else None,
                                            row, policy, root, build_config, artifact) for test in tests]
                    statuses = {test["status"] for test in row["tests"]} - {"NOT_APPLICABLE"}
                    row["status"] = next((s for s in ("FAIL", "BLOCKED", "MANUAL_REQUIRED", "NOT_RUN", "WAIVED", "PASS")
                                          if s in statuses), "NOT_APPLICABLE")
                rows.append(row)
    return {"project": profile["project"], "matrix": rows, "artifacts": artifacts,
            "catalog_coverage": catalog_coverage(records), "catalog_count": len(records), "catalog": records,
            "discovered_destinations": discovered, "discovered_physical": physical_destinations(inventory or {}),
            "gate": release_gate(profile, rows, artifacts)}


def release_gate(profile, rows, artifacts):
    blockers = []
    coverage = defaultdict(int)
    rules = profile.get("release_gate", {})
    for name, config in profile["builds"].items():
        if not config.get("release"):
            continue
        artifact = artifacts.get(name)
        if not artifact:
            blockers.append(f"{name}: no production artifact")
        else:
            suites = config.get("suites", profile["suites"])
            platforms = {ARTIFACT_PLATFORMS[SUITES[suite]] for suite in suites}
            if not sha256(artifact.get("fingerprint")) or not revision(config.get("revision")) or not identity(config.get("build_id")):
                blockers.append(f"{name}: missing artifact SHA-256, source revision or build ID")
            if not config.get("bundle_id") or config["bundle_id"] != artifact.get("bundle_id") or platforms != set(artifact.get("platforms", [])):
                blockers.append(f"{name}: artifact bundle ID or platform does not match the release profile")
            checks = {c["check"]: c["status"] for c in artifact["checks"]}
            signature_checks = ({"code-signature", "binary-architectures"} if "code-signature" in checks else {"native-signature-architectures"})
            required_checks = BASE_ARTIFACT_CHECKS | signature_checks | set(rules.get("native_checks", []))
            if platforms != {"WatchOS"}:
                required_checks |= UNITY_ARTIFACT_CHECKS
            for check in sorted(required_checks | {k for k, status in checks.items() if status == "FAIL"}):
                if checks.get(check) != "PASS":
                    blockers.append(f"{name}: {check} ({checks.get(check, 'missing')})")
        for suite, spec in profile["suites"].items():
            if suite not in config.get("suites", profile["suites"]):
                continue
            stable = [row for row in rows if row.get("build") == name and row["suite"] == suite
                      and row.get("channel") == "stable" and row["status"] != "NOT_APPLICABLE"
                      and row["kind"] != "fixture"]
            passed = [row for row in stable if row["status"] == "PASS"]
            eligible = [row for row in stable if row["status"] in {"PASS", "WAIVED"}
                        and any(result["status"] == "PASS" for result in row["tests"])]
            for row in passed:
                coverage[row["kind"]] += 1
            floor = next((row["minimum_os"] for row in stable if row["minimum_os"]), None)
            latest = spec.get("latest_supported")
            if not floor or not latest:
                blockers.append(f"{name}/{suite}: confirm deployment floor and latest supported OS")
            intermediates = [value for value in spec.get("intermediate", [])
                             if (not floor or version(value) >= version(floor))
                             and (not latest or version(value) <= version(latest))]
            required_versions = [value for value in (floor, latest, *intermediates) if value]
            for value in dict.fromkeys(required_versions):
                if not any(version(row["version"]) == version(value) for row in eligible):
                    blockers.append(f"{name}/{suite}: missing stable evidence for OS {value}")
            if not eligible:
                blockers.append(f"{name}/{suite}: no executed stable coverage")
            for row in stable:
                if row not in eligible:
                    blockers.append(f"{name}/{suite}: incomplete mandatory destination {row['device']} on {row['version']} ({row['status']})")
            for test in sorted(set(spec.get("tests", [])) & HARDWARE):
                if not any(result["test"] == test and result["status"] in {"PASS", "WAIVED"}
                           for row in eligible if row["kind"] == "physical" for result in row["tests"]):
                    blockers.append(f"{name}/{suite}: missing applicable physical result for {test}")
            devices = {result.get("hardware_model") for row in eligible if row["kind"] == "physical"
                       for result in row["tests"] if result["status"] == "PASS"} - {None}
            for model in spec.get("required_physical_models", []):
                if model not in devices:
                    blockers.append(f"{name}/{suite}: missing physical evidence for {model}")
    if not any(config.get("release") for config in profile["builds"].values()):
        blockers.append("No build is designated for release")
    return {"status": "BLOCKED" if blockers else "PASS", "blockers": list(dict.fromkeys(blockers)),
            "verified_rows": {kind: coverage[kind] for kind in ("physical", "simulator", "manual")}}

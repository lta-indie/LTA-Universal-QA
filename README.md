# LTA Universal QA

LTA Universal QA is a Unity package for running QA checks and collecting reproducible evidence. Version `0.0.2` includes the One-Click QA workflow for isolated QA projects. `Package` contains the UPM package, `Sandbox` contains the Unity fixtures, and `Tools/Python` contains the optional CLI. [0.0.2 release notes](Documentation/Releases/0.0.2.md)

## Install in Unity

The Phase 16–22 reports and workflow cover the device registry, optional input adapter, SDK audit, approved repair candidates, emulator telemetry and release evidence. [Workflow](Documentation/PHASE_16_22_WORKFLOW.md) · [Readiness report](Reports/FINAL_PRODUCTION_READINESS_REPORT.md)

Open `Sandbox` in Unity 6000.3.21f1 to load the local package automatically. Open **Tools > LTA Universal QA > Dashboard**. To use another QA project from a local checkout, choose **Add package from disk** and select `Package/package.json`.

To install version `0.0.2`, choose **Add package from Git URL** in Unity Package Manager and paste the following URL.

~~~text
https://github.com/lta-indie/LTA-Universal-QA.git?path=/Package#v0.0.2
~~~

Open **Tools → LTA → Universal QA Framework** for the One-Click QA workflow. Initialize the project, then use **Run Full QA**, **Scan Only**, or **Test Selected Devices**. [One-Click QA Quick Start](Package/Documentation~/one-click-quick-start.md)

The Dashboard runs Unity scanners, viewport simulations, tests and release isolation checks without Python. The Sandbox has a scene and prefab named `LayoutDefects` with deliberate overlap and overflow to check the scanner. [Package guide](Package/README.md) · [Unity Git dependencies](https://docs.unity3d.com/Manual/upm-git.html)

## Run locally

The optional CLI requires Python 3.11 or newer. Run its commands from Tools/Python. Catalog, artifact metadata and dashboard checks support Windows. Apple device operations require full Xcode on macOS.

~~~powershell
py -3.11 -m unittest discover -s tests
py -3.11 -m qa discover --out out/inventory.json
py -3.11 -m qa report --profile fixtures/profile.json --inventory out/inventory.json --out out/demo
~~~

The sample deliberately blocks release. Open out/demo/index.html for the dashboard and out/demo/report.json for the full matrix, evidence and gate reasons. Exit code 0 indicates successful execution, 1 invalid input or test failure, and 2 a blocked or unexecuted check.

## Run the full Sandbox check

From `Tools/Python` on Windows, run:

~~~powershell
py -3.11 -m qa sandbox-check --repo ../.. --editor D:/Unity/6000.3.21f1/Editor/Unity.exe --out ../../out/sandbox-check
~~~

The command copies the package, Sandbox fixtures and Python sources into a fresh output directory and records the input file hashes in `source-manifest.json`. It runs Python unit tests, Unity EditMode, headless PlayMode and PlayMode with D3D11 against that snapshot. The D3D11 check validates the baseline and capture hashes for five reviewed views and the intentional regression.

`report.json` records every result and hashes the logs, NUnit XML and visual evidence. Use a fresh `--out` directory for each run. `--timeout` sets the limit per lane in seconds. The default is 1800. It returns 0 when all checks pass, 1 for a failed test or invalid input, and 2 when a required check is blocked or unexecuted. The report describes local Sandbox testing. [Unity Test Framework command-line reference](https://docs.unity3d.com/Packages/com.unity.test-framework@1.6/manual/reference-command-line.html)

## Review Sandbox run history

From `Tools/Python`, pass one `--run` for each completed `sandbox-check` directory.

~~~powershell
py -3.11 -m qa sandbox-history --run ../../out/sandbox-check-a --run ../../out/sandbox-check-b --out ../../out/sandbox-history
~~~

Open `index.html` for the ordered results, changed input paths, and links to the logs, NUnit XML and screenshots. `history.json` contains the same run summaries and the SHA-256 of each verified report.

Verification checks the saved source manifest and snapshot, evidence hashes, and recorded results against the saved Python and Unity output. The command returns 0 when it verifies every input, including valid runs with FAIL or BLOCKED outcomes. It returns 2 if evidence is missing or inconsistent, and retains the verified runs alongside the rejected inputs. The checks establish consistency of the local records. Keep each original run directory available for the evidence links.

## Unity Editor tests

Run the project's existing Unity Test Framework tests in batch mode and keep NUnit results, the Editor log and a normalized report in a fresh output directory. Example from this repository on Windows:

~~~powershell
py -3.11 -m qa unity-test --project ../../Sandbox --editor D:/Unity/6000.3.21f1/Editor/Unity.exe --mode EditMode --out ../../out/sandbox-editmode
py -3.11 -m qa unity-test --project ../../Sandbox --editor D:/Unity/6000.3.21f1/Editor/Unity.exe --mode PlayMode --out ../../out/sandbox-playmode
py -3.11 -m qa unity-test --project ../../Sandbox --editor D:/Unity/6000.3.21f1/Editor/Unity.exe --mode PlayMode --graphics d3d11 --out ../../out/sandbox-graphics
~~~

A missing result or zero tests yields `NOT_RUN` or `BLOCKED`. These runs provide Windows Editor evidence. The optional `android-inventory` command reads ADB destinations and installed emulator profiles.

Headless PlayMode excludes the `LTA.Visual` category by default. The graphics run executes the runtime resize, simulated pointer, and rendered PNG checks. `--test-category LTA.Visual` selects the graphics-only tests. Compare approved fixture PNGs in `Sandbox/QA/Baselines` with actual and diff images in the run's `visual` directory. Missing or mismatched baselines fail the graphical test and leave candidate captures for review. Review changes before updating the baseline files.

## Project profile and evidence

Copy fixtures/profile.json and replace its demonstration values. Declare supported suites and scope each build with builds.<configuration>.suites. Specify Unity, plugin and third-party SDK requirements under minimums. The matrix takes the highest configured, artifact or matching Xcode deployment target. Set the stable upper bound and representative intermediate versions explicitly. When importing discovered simulators, enable include_discovered_simulators and map runtime identifiers to stable or beta under runtime_channels.

The `report` command accepts `--evidence` and `--artifact-evidence` JSON arrays. Legacy evidence remains readable and cannot clear a release. Keep the release profile in a reviewed location controlled by the QA approver. The profile is the trust root for result approval and waivers.

- For each release build, supply `bundle_id`, full source commit `revision`, and the 32-character Unity `build_id`. Get the artifact `fingerprint` (SHA-256) from `qa inspect` for the exact final Apple artifact.
- A schema version 1 result contains `schema_version`, `suite`, `device`, `os`, `version`, `build`, `kind`, `channel`, `test`, `status`, `fingerprint`, `revision`, `build_id`, `run_id` (32 hexadecimal characters), `adapter` and `recorded_at` (RFC 3339). Each `files` item holds `path` and `sha256` for a nonempty raw result under the evidence directory. Physical evidence also needs `hardware_model`. Commerce evidence must specify its sandbox `environment`.
- Run `py -3.11 -m qa evidence-digest out/evidence.json` to compute each record's review pin. After reviewing the full record and raw runner results, put `sha256` and `approved_by` in `release_gate.evidence_approvals` in the trusted profile. `apple-xcresult`, `physical-review` and `manual-review` apply to their supported destination kinds. Pinning authenticates the reviewed record in the trusted profile. Reviewers must verify the origin and actual execution of its files before approval.
- Artifact records replace destination fields with `kind: artifact`, `check`, `bundle_id` and `platforms`, and use `apple-artifact`, `unity-build` or `manual-review`. The gate requires actual baseline artifact checks, including signature and architecture evidence. Platform-specific checks can be added in `release_gate.native_checks`.
- A waiver in `release_gate.waivers` requires `id`, `approved_by`, `reason`, `expires_at`, the exact destination/test scope, and the same `build_id`, `revision` and `fingerprint`. A waiver never hides a recorded failure or counts toward executed coverage. Each required stable destination needs at least one verified result. The policy also enforces minimum, latest and configured intermediate OS versions, hardware-test coverage and required physical models.

## Android artifact and device checks

Run from `Tools/Python`. Use the SDK bundled with Unity or your Android SDK. AAB inspection also uses a JDK and `bundletool`. The Unity SDK's bundled JDK and bundletool are discovered automatically. Provide `--bundletool <jar>` for a standalone SDK.

~~~powershell
$sdk = 'D:/Unity/6000.3.21f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK'
py -3.11 -m qa android-inventory --sdk $sdk --out out/android-inventory.json
py -3.11 -m qa android-inspect SandboxProof.apk --sdk $sdk --application-id com.lta.universalqa.sandbox --out out/android-apk.json
py -3.11 -m qa android-inspect SandboxProof.aab --sdk $sdk --out out/android-aab.json
~~~

Inspection records the manifest, SDK levels, permissions, ABI/ELF checks, per-library 16 KB alignment and signature integrity. AAB evidence covers its requested packaging alignment. APK evidence covers the actual ZIP alignment of the artifact inspected. `--receipt <json>` binds the inspected bytes to a Unity Android build receipt and requires a clean Unity scripting assembly table. `--min-target-sdk <api>` applies the API floor you specify. Inspecting a package produces static evidence and accepts valid debug signing for Sandbox fixtures.

`android-smoke` takes the exact ADB serial, the expected APK SHA-256, `--sandbox-fixture`, and a fresh output directory. It only installs the fixture ID `com.lta.universalqa.sandbox` and stops if that app is already present. It collects launch, foreground, screenshot and app-scoped log evidence, then removes its own install. A missing or unauthorized ADB target yields `BLOCKED`.

~~~powershell
$digest = (Get-FileHash -Algorithm SHA256 -LiteralPath 'SandboxProof.apk').Hash.ToLowerInvariant()
py -3.11 -m qa android-smoke SandboxProof.apk --sdk $sdk --serial '<adb serial>' --sha256 $digest --sandbox-fixture --out out/android-smoke
~~~

For an x86_64 emulator, run `LTA.UniversalQA.Sandbox.ReleaseProof.ConfigureAndroidIl2CppWithX64` and then `LTA.UniversalQA.Sandbox.ReleaseProof.BuildAndroidEmulatorSmoke` in Unity batch mode with Android active and a disposable copy of Sandbox. Use its `SandboxEmulatorSmoke.apk` with the matching `--receipt`. Its launch scene draws an identifiable panel for screenshot review.

The smoke report records the selected device's build fingerprint and page size from `adb shell getconf PAGE_SIZE`. Use `--require-page-size 16384` for a 16 KB runtime run or `--require-page-size 4096` for a 4 KB run. A mismatch or unavailable measurement returns `BLOCKED` before install. Use `--verify-resume` to send HOME, confirm the Sandbox is in the background and reopen it. The runner waits four seconds after reopening before checking the foreground process and capturing the screenshot.

~~~powershell
$digest = (Get-FileHash -Algorithm SHA256 -LiteralPath 'SandboxEmulatorSmoke.apk').Hash.ToLowerInvariant()
py -3.11 -m qa android-smoke SandboxEmulatorSmoke.apk --sdk $sdk --serial '<adb serial>' --sha256 $digest --receipt '<Unity build receipt>' --require-page-size 16384 --verify-resume --sandbox-fixture --out out/android-16k
~~~

Use a booted Android 15 or later emulator image or a device configured for 16 KB. The report distinguishes emulator and physical destinations. [Android 16 KB runtime testing guide](https://developer.android.com/guide/practices/page-sizes#test)

### Start and test a disposable emulator

`android-emulator-smoke` takes an installed x86_64 system image directory and a free even console port. It creates a temporary AVD, waits for Android to boot, checks the AVD name, and runs the same Sandbox smoke test over the verified ADB transport. It marks the Android fullscreen tutorial as acknowledged inside the temporary AVD so the tutorial leaves the app visible for capture. It shuts down the emulator it started and removes the temporary AVD. An occupied port yields `BLOCKED` before launch. [Android Emulator command-line options](https://developer.android.com/studio/run/emulator-commandline) · [Android fullscreen tutorial setting](https://android.googlesource.com/platform/frameworks/base.git/+/4df38aa2bad694545374e839713083031ba3a681)

~~~powershell
$apk = 'SandboxEmulatorSmoke.apk'
$digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $apk).Hash.ToLowerInvariant()
py -3.11 -m qa android-emulator-smoke $apk --sdk $sdk --emulator '<emulator executable>' --system-image '<installed x86_64 image directory>' --port 5576 --sha256 $digest --receipt '<Unity build receipt>' --require-page-size 16384 --verify-resume --sandbox-fixture --out out/emulator-16k
~~~

Omit `--emulator` if the tool is installed in the SDK or available on PATH. The boot deadline defaults to 240 seconds and can be set with `--boot-timeout`. Each run uses a fresh output directory and writes `emulator.json`, emulator logs, and a `smoke` directory with the app log and screenshot when capture succeeds.

### Verify an in-place update and save retention

Run `LTA.UniversalQA.Sandbox.ReleaseProof.ConfigureAndroidIl2CppWithX64` and then `LTA.UniversalQA.Sandbox.ReleaseProof.BuildAndroidUpgradeProofs` in Unity batch mode on a disposable Sandbox copy. Supply `LTA_QA_SOURCE_REVISION` for the build receipts. The build produces `SandboxUpgradeV1.apk` and `SandboxUpgradeV2.apk` with version codes 1 and 2.

~~~powershell
$v1 = 'SandboxUpgradeV1.apk'
$v2 = 'SandboxUpgradeV2.apk'
$v1Digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $v1).Hash.ToLowerInvariant()
$v2Digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $v2).Hash.ToLowerInvariant()
py -3.11 -m qa android-emulator-smoke $v1 --sdk $sdk --emulator '<emulator executable>' --system-image '<installed x86_64 image directory>' --port 5576 --sha256 $v1Digest --receipt '<v1 Unity receipt>' --upgrade-apk $v2 --upgrade-sha256 $v2Digest --upgrade-receipt '<v2 Unity receipt>' --require-page-size 16384 --verify-resume --sandbox-fixture --out out/emulator-update
~~~

The runner verifies both receipts and requires the same verified APK signing certificates and a higher candidate version code before installing. V1 writes a unique `PlayerPrefs` token. The runner uses `adb install -r`, reads the installed version code from Android, and compares the token V2 reports. It retains both logs and screenshots and removes the app at cleanup. A change to the selected ADB transport stops the run. [Android Debug Bridge install options](https://developer.android.com/tools/adb) · [APK certificate verification](https://developer.android.com/tools/apksigner)

## Mac and native services

~~~bash
python3 -m qa discover --project Build/Unity-iPhone.xcodeproj --scheme Unity-iPhone
python3 -m qa inspect Build/Game.ipa
python3 -m qa simulator-smoke --device SIMULATOR_UUID --app Game.qa.app --sandbox-fixture --out out/smoke
python3 -m qa xcresult out/smoke/tests.xcresult
~~~

Use a dedicated QA bundle with production ad delivery disabled and sandbox or offline services. The plist in fixtures illustrates the QA markers required by the runner. Add --xctestrun only for a trusted test product built for the same isolated environment. Existing simulator storage is preserved. Device Hub, hardware measurements, CarPlay, native services and App Store Connect checks can be recorded as scoped evidence.

Apple references include [Xcode command-line tools](https://developer.apple.com/documentation/xcode/xcode-command-line-tool-reference), [simulated and physical destinations](https://developer.apple.com/documentation/xcode/running-your-app-on-simulated-or-physical-devices), [CarPlay Simulator](https://developer.apple.com/documentation/carplay/testing-your-app-in-carplay-simulator) and [StoreKit test environments](https://developer.apple.com/documentation/storekit/testing-at-all-stages-of-development-with-xcode-and-the-sandbox).

## Catalog and status

The catalog comes from Apple model-identification pages listed in qa/catalog_import.py. To refresh it, save the English-language sources as files named by source key, then run python -m qa.catalog_import snapshots data/devices.json. Review changes against the sources. Apple model identifiers may cover several retail configurations, and generations may share identifiers. Fields absent from the source remain unknown.

See [implementation status](IMPLEMENTATION_STATUS.md) for coverage and limits.

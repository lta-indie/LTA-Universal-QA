# LTA Universal QA implementation status

## Phases 16–22 — Framework extension and readiness review

| Phase | Verified implementation | Outstanding verification |
|---|---|---|
| 16 | Metadata registry imported 349 Apple model records and kept device verification separate. Registry viewport and cutout conversion passed. | Native platform detection, distribution and live posture/display coverage. |
| 17 | Legacy input, Unity Input System 1.20.1 with a simulated gamepad, HUD guard and uGUI navigation exits exercised. | Physical input methods, game adapters and matchmaking contracts. |
| 18 | Ads SDK inventory and fixture callback, reward and fallback rules. | Vendor test SDKs, mediation, commerce and native Ads runtime. |
| 19 | Static audit on a real Unity APK and AAB, with a missing ABI control. | Complete native dependency and signed Apple artifact evidence. |
| 20 | Rendered screen scenario and baseline checks, overlap allowlist, isolated prefab repair and rollback. | Game screen render approval, localization, additional fixes and the full before/after pipeline. |
| 21 | Android 15 emulator launch, memory and two background/foreground cycles with exact APK and cleanup. | Physical devices, Apple toolchain and unsupported telemetry. |
| 22 | Windows CI entry point, JUnit export, 57 Unity tests and 70 Python tests passed. Verified readiness returned `BLOCKED`. | Hosted CI, signed release profiles and approved production evidence. |

[Audit of phases 1–15](Reports/AUDIT_PHASE_01_15.md) · [Production readiness](Reports/FINAL_PRODUCTION_READINESS_REPORT.md) · [Install and CI workflow](Documentation/PHASE_16_22_WORKFLOW.md)

## Phase 15 — Scan findings filters and per-run reports

| Area | Verification |
|---|---|
| Findings | The Dashboard filters by severity, code and case-insensitive search across the finding's fields. On the Sandbox viewport fixture, the combined filter returned one of three findings and still selected the original offscreen GameObject. The archived report retained all three findings. |
| Scan attempts | The Dashboard archived four attempts with distinct IDs, action names, timestamps and execution status. Invalid viewport input recorded a `BLOCKED` attempt, replaced the latest saved report and cleared the old findings from the Dashboard. The previous archive remained intact. A subsequent scene scan succeeded. |
| Partial scans and save errors | A native unit test recorded `INCOMPLETE` for an asset scan error while retaining results for other assets. A failed archive write preserved the last saved report. |
| Regression | Unity 6000.3.21f1 passed EditMode 29/29, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Python passed 61/61. |

Windows Sandbox verification exercised the Dashboard scan handlers in Unity batch with `LTA_QA_RUNTIME` disabled. [Phase 15 evidence](out/phase15/verification.json)

## Phase 14 — Performance captures and budgets

| Area | Verification |
|---|---|
| Performance fixture | Unity played the transform workload and archived 120 individual frame times after 15 warm-up frames per capture. Three reviewed captures each had 120 positive Unity used-memory readings. The reported mean, p95, worst frame and peak memory matched the raw data. |
| Comparison | Two independently launched `LTA.Performance` runs on D3D11 were eligible for comparison. The headless capture was excluded from their baseline options. The Dashboard read the samples in a Unity Editor with `LTA_QA_RUNTIME` disabled. |
| Budgets and evidence | Explicit limits produced PASS or FAIL based on measured timing and memory. A missing memory series produced BLOCKED for a memory budget. An altered p95 summary was rejected. The latest capture matched `runtime-sample.json` byte for byte. |
| Regression | Unity 6000.3.21f1 passed EditMode 25/25, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Python passed 61/61. |

Verification ran through Unity batch on Windows Sandbox copies. Captures describe fixture performance in the Editor process. The validation limits exercise budget behavior. [Phase 14 evidence](out/phase14/verification.json)

## Phase 13 — Navigate from dashboard findings

| Area | Verification |
|---|---|
| Scene and asset selection | A finding selected the exact Canvas after the preview scene closed, the result went through JSON, and the scene asset moved. Selecting the asset kept the scene closed. Selecting its GameObject opened it additively and preserved the original scene. After deletion, the stale finding left the identically named surviving object alone. |
| Prefab and viewport selection | Prefab Mode selected the correct child in both a plain prefab and an outer prefab with two identical nested instances. Viewport findings selected the original offscreen control. |
| Dashboard workflow | A Windows Sandbox ran the Dashboard project scanner with `LTA_QA_RUNTIME` disabled and saved `latest-scan.json`. Native Editor selections matched the recorded scene and prefab IDs. The build-input finding also opened its asset selection. |
| Regression | Unity 6000.3.21f1 passed EditMode 21/21, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Python passed 61/61. |

Navigation was checked programmatically in Unity batch. Saved scene objects use Unity's persistent IDs. Nested prefab mapping was verified on Unity 6000.3.21f1. [Unity GlobalObjectId reference](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityeditor/globalobjectid) · [Phase 13 evidence](out/phase13/verification.json)

## Phase 12 — Unity Dashboard visual comparison viewer

| Area | Verification |
|---|---|
| Viewer | The Dashboard opens the visual comparison window with actual and diff previews, dimensions, render metadata and changed-pixel metrics. The window opens local project reports and batch output folders. Unity loaded all six D3D11 cases and released textures when switching cases and closing the viewer while `LTA_QA_RUNTIME` was disabled. |
| Evidence integrity | The runner adds capture times and diff SHA-256 values. The viewer checks both PNGs against the case report. A same-size replacement diff was hidden, and the verified actual PNG stayed visible. A legacy case retained its actual preview with an explanation for the unavailable diff. A missing baseline also retained its actual preview. |
| Visual results | Five reviewed views matched their baselines. The intentional regression had 5,376 changed pixels, confirmed by counting the highlighted pixels in the stored diff. |
| Regression | Unity 6000.3.21f1 passed EditMode 18/18, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Python passed 61/61. |

The viewer's selection, validation and texture lifecycle were exercised programmatically in Unity batch on Windows Sandbox copies. [Phase 12 evidence](out/phase12/verification.json)

## Phase 11 — Unity Dashboard test progress and cancellation

| Area | Verification |
|---|---|
| Current run | The Dashboard shows Unity's progress and current test or setup step for its own run. Test Framework 1.6.0 reported per-run progress during EditMode and PlayMode. The PlayMode run retained its ID across domain reload. A duplicate Dashboard start preserved the active run. |
| Cancellation | Unity accepted cancellation once for each running EditMode and PlayMode control. The Dashboard archived each as `CANCELLED` after Unity cleanup. The saved summaries include the framework run ID, mode, category and request time. A subsequent Dashboard run passed, and a separate Test Runner API run completed outside Dashboard cancellation. |
| Evidence | Both cancellation records had JSON summaries. The two completed runs had valid NUnit XML and matching SHA-256 values. The latest report matched its archive byte for byte. |
| Regression | Unity 6000.3.21f1 passed EditMode 13/13, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Python passed 61/61. |

Verification exercised the Dashboard's run and cancel methods through Unity batch on Windows Sandbox copies. The progress integration uses the per-run event in Test Framework 1.6.0. The Dashboard directs users to Unity Test Runner when this event is unavailable. [Phase 11 evidence](out/phase11/verification.json)

## Phase 10 — Unity Dashboard test run history

| Area | Verification |
|---|---|
| Unity archive | Test Runner callbacks saved each run to `Library/LtaUniversalQA/test-runs/<id>`. Each completed run has its JSON summary and NUnit XML. The retained `test-results.json` matched the latest archive byte for byte in both Sandbox copies. |
| Dashboard | The Test run history view filters by mode and outcome, shows counts and failures, and reveals the selected JSON and NUnit files. History refreshes after a run and checks the XML hash, outcome and counts before listing it. |
| Native controls | An intentional assertion failure archived as FAIL. A prebuild setup exception archived as BLOCKED with the framework error. The visual category in headless mode archived as NOT_RUN with two skipped tests. |
| Regression | Unity 6000.3.21f1 passed EditMode 11/11, headless PlayMode 4/4 and D3D11 PlayMode 6/6. Five native history tests covered archive ordering, latest report retention, invalid XML hashes, changed verdicts and startup errors. Python passed 61/61. |

Verification ran through Unity batch on Windows Sandbox copies. [Phase 10 evidence](out/phase10/verification.json)

## Phase 9 — Verified local Sandbox history

| Area | Verification |
|---|---|
| History | `sandbox-history` verified four local runs, kept their PASS, FAIL and BLOCKED outcomes, and ordered them by recorded time. It showed that the missing-Editor run and the first passing run shared a snapshot, and that the visual failure changed only the portrait baseline. |
| Evidence verification | The history rechecked the input snapshots, artifact SHA-256 values, Python log, NUnit results and D3D11 evidence. A modified capture and a passing verdict substituted into a failing run were both rejected. The valid run in the same command remained available. |
| HTML | The history page links to source manifests, test results, Editor logs and actual/diff images. All 68 links in the verified history resolved, and Microsoft Edge rendered the page. |
| Current Sandbox run | Python passed 61/61. Unity 6000.3.21f1 passed EditMode 6/6, headless PlayMode 4/4 and D3D11 PlayMode 6/6. |

This phase verified the consistency of locally saved Windows Sandbox runs. [History](out/phase9/history/index.html) · [Phase 9 evidence](out/phase9/verification.json)

## Phase 8 — Local Sandbox regression check

| Area | Verification |
|---|---|
| Reproducible input | `sandbox-check` copied and hashed 123 checked inputs, then ran the tests on the disposable snapshot. The snapshot stayed byte-identical across the run. Unity logs confirmed the project Editor version, 6000.3.21f1. |
| Passing run | Python passed 56/56. Unity passed EditMode 6/6, headless PlayMode 4/4, and D3D11 PlayMode 6/6. All five reviewed views matched their baselines with zero changed pixels. The intentional regression showed 5,376 changed pixels. The command returned exit code 0. |
| Failure controls | A missing Editor returned exit code 2 and preserved the completed Python result. Replacing only the portrait baseline in an isolated copy produced a real D3D11 test failure with 5,376 changed pixels and returned exit code 1. |
| Evidence | The report hashes its source manifest, log files, NUnit XML, actual screenshots and visual diffs. The verification independently rechecked each recorded hash. |

This phase exercised the local Windows workflow against a SHA-256 source snapshot. The repository currently has no Git HEAD, and remote CI remains open. [Phase 8 evidence](out/phase8/verification.json)

## Phase 7 — Android in-place update and save retention

| Area | Verification |
|---|---|
| Unity packages | Unity 6000.3.21f1 built two IL2CPP Sandbox APKs with version codes 1 and 2. Both passed receipt, signature, and 16 KB ZIP and ELF checks across ARM64 and x86_64. The APKs had separate build IDs and the same debug signer certificate. |
| In-place update | Android 13 (API 33, 4 KB) and Android 15 (API 35, 16 KB) x86_64 passed with disposable AVDs. Android reported versionCode 1 before `adb install -r` and 2 after it. V2 read the exact `PlayerPrefs` token written by V1. Both runs captured the result and reported zero app crashes or ANRs. |
| Controls | A fresh V2 install displayed “Save missing.” An incorrect candidate SHA-256 blocked emulator startup. A same-version candidate and a mismatched Unity receipt were rejected before any ADB steps. |
| Runner isolation | Acknowledging the Android fullscreen tutorial inside the disposable AVD resolved the initial startup overlay. App commands and cleanup recheck the selected ADB transport. The unit suite covers a recycled transport ID after install. |
| Python | 51/51 tests passed. |

The update tested a synthetic local save in the Unity Sandbox. [Phase 7 evidence](out/phase7/verification.json)

## Phase 6 — Managed Android emulator runs

| Area | Verification |
|---|---|
| Emulator automation | `android-emulator-smoke` created a fresh AVD, waited for boot, checked its console name, and bound the smoke test to the verified ADB transport. Android 13 (API 33, 4 KB) and Android 15 (API 35, 16 KB) x86_64 both passed with the same Unity Sandbox APK. Both runs removed the test app and temporary AVD and shut down their emulator. |
| Failure handling | A real occupied port returned `BLOCKED` and the existing emulator remained booted. An intentional boot timeout returned `BLOCKED` and removed the owned emulator and AVD. |
| Screenshot timing | The first Android 15 capture immediately after reopening was black. With a four-second post-resume wait and a foreground/PID check, the final 1080 × 1920 captures both matched the reviewed Phase 5 frame pixel for pixel. |
| Python | 44/44 tests passed. |

The managed workflow was exercised on Windows with installed x86_64 images. [Phase 6 evidence](out/phase6/verification.json)

## Phase 5 — Android runtime page size and lifecycle

| Area | Verification |
|---|---|
| 4 KB runtime | Android 13 (API 33) x86_64 reported 4,096 bytes. The Phase 4 Unity APK passed fresh install, launch, HOME, foreground resume with the same process, and uninstall. Its post-resume screenshot matched the Phase 4 screenshot byte for byte. |
| Wrong page size | Requiring 16,384 bytes on the same 4 KB emulator returned `BLOCKED` before install or lifecycle actions. |
| 16 KB runtime | The official Android 15 (API 35) 16 KB x86_64 emulator image reported 16,384 bytes. The same APK passed fresh install, Unity IL2CPP launch, HOME, foreground resume with the same process, and uninstall. The 1080 × 1920 screenshot rendered the Sandbox scene and matched the Android 13 capture pixel for pixel. |
| Python | 35/35 tests passed. |

The runner recorded zero crashes or ANRs in both smoke runs. The Android 15 emulator used the isolated lab and both emulators were stopped after testing. Physical ARM64 execution, Play distribution signing, and signed iOS archive verification remain open. [Phase 5 evidence](out/phase5/verification.json)

## Phase 4 — Android package and device QA

| Area | Verification |
|---|---|
| Android package inspection | Unity 6000.3.21f1 built Sandbox APK and AAB using ARM64 IL2CPP and debug signing. Both passed manifest, signature, ELF ABI/16 KB and Unity receipt checks. The APK and AAB each list 80 scripting assemblies with no known QA/test assemblies. Min SDK is 25 and target SDK is 36 for these fixtures. |
| Bundle packaging | bundletool validated the AAB and read its 16 KB packaging request. A universal APK derived locally from the AAB passed the APK signature, native library and ZIP alignment checks. This is locally generated packaging evidence. |
| Negative checks | A real package with the wrong receipt and a higher requested target SDK failed validation. The inspector rejects unsigned bundle content even when the signing utility exits successfully. |
| ADB smoke | The Android 13 (API 33) x86_64 AOSP emulator passed a fresh install, Unity IL2CPP launch, eight seconds of foreground process observation and uninstall. The screenshot showed the Sandbox launch scene at 1080 × 1920. No app crash or ANR was recorded during the run. The initial run with no ADB target returned `BLOCKED` before install. |
| Emulator package | The rendered-smoke APK passed signature and Unity receipt verification and 16 KB ZIP and ELF checks across 12 ARM64 and x86_64 libraries. |
| Python | 30/30 tests passed. |

The emulator used a lab under the repository's ignored output directory and reused the existing host emulator binary. See Phase 5 for the subsequent 16 KB runtime verification. [Phase 4 evidence](out/phase4/verification.json)

## Phase 3 — Runtime viewport, uGUI input, and visual regression

| Area | Verified in Windows Sandbox |
|---|---|
| Runtime resize | The same PlayMode canvas and camera passed all 16 requested aspect ratios and their portrait inversions (31 distinct sizes), plus a custom `451×307` size with two exclusion regions. Tests assert safe-area placement, camera aspect and restoration. |
| UI input | A simulated mouse drives Unity's `StandaloneInputModule`. The test verifies clicks before and after resizing, cancellation of a held pointer, rejection at the previous coordinate, overlay raycast blocking, and begin/drag/end events. |
| Visual regression | Five D3D11/Gamma renders matched reviewed Sandbox baselines with zero changed pixels. A deliberately changed HUD rendered 5,376 different pixels (6.48%) and was identified as a regression. A run with missing baselines failed and saved candidate captures. |
| Execution | Unity 6000.3.21f1 passed EditMode 6/6, headless PlayMode 4/4, and D3D11 PlayMode 6/6. Python passed 19/19. |
| Build isolation regression | The Windows Mono Sandbox rebuilt successfully. Verification inspected 142 files and found no QA assemblies or baseline PNGs in the player. A changed output and a wrong revision were both rejected. |

The fixture uses an offscreen world-space uGUI canvas and Unity's Built-in Render Pipeline. Real OS resize and safe-area events, device touch/gamepad, native fold transitions, SRP captures and published-game scenarios remain outside this evidence. Phase 2 production release requirements still apply. [Phase 3 evidence](out/phase3/verification.json)

## Phase 2 — Release Gate and build isolation

| Audit gap | Implemented and verified scope |
|---|---|
| G01 mandatory evidence | The Python gate blocks legacy or unapproved pass claims, self-declared non-applicability, stale identity, changed files and incomplete mandatory destinations. Version 1 evidence binds to the artifact, source and build ID. A separately reviewed release profile pins records and scopes expiring waivers. Python tests passed 18/18. |
| G02 build artifact identity | Unity records the output SHA-256, build GUID, target, active profile and source revision. Verification rejects unrelated folders, stale revisions and changes to recorded output. Windows x64 and Android ARM64 APK paths were exercised with actual builds. The AAB structural path has no test build. EditMode passed 6/6 and PlayMode 3/3. |
| G03 Sandbox Windows and Android | Windows Mono built clean and verified 142 files. Android ARM64 IL2CPP generated a debug-signed Sandbox APK and verified 403 archive entries. APK signature, 16 KB archive alignment and ELF load alignment for all six ARM64 libraries passed. Negative builds for a QA scene, extra QA define and QA Resources canary were blocked on both targets. |
| G03 Sandbox iOS | Unity exported an Xcode project with generated IL2CPP C++ on Windows. The export checked 2,672 files and reported no known marker findings. The same three build canaries were rejected. Building, signing and validating the final iOS app archive requires macOS and Xcode. |

The Sandbox builds provide isolation evidence for these fixtures. Published-game integration, distribution signing, native device suites and iOS IPA verification remain open. The prior independent audit is preserved as a pre-fix snapshot.

## Unity Phase 1

| Area | Verified or available |
|---|---|
| Unity package | `com.lta.universal-qa` 0.1.0 compiled on Unity 6000.3.21f1 for Windows. Unity resolved `?path=/Package` from a temporary local Git repository and wrote a Git hash to its packages lock. EditMode passed 4/4 with the Git install. Installation from the published GitHub remote remains pending. |
| Native scanners | Sandbox EditMode tests discover the scene and prefab canvas, detect TMP configuration issues and validate overlap, overflow, safe area and multiple hinge regions. The viewport fixtures are geometric Editor simulations. |
| Gameplay and runtime | Sandbox PlayMode passed 3/3. The suite covers scene loading, a Button event, a 120-frame transform exercise with Unity frame/memory sampling, and lifecycle contract calls. Actual game mechanics, OS lifecycle hooks and mobile performance budgets need QA project or device runs. |
| Release isolation | A Sandbox Windows player built successfully with QA disabled. The artifact scan found no known QA markers in 142 files. A release build that explicitly listed the QA fixture was blocked by the build callback. The Unity gate covers known Unity leakage markers. |
| Devices | The Unity package has 20 synthetic viewport profiles and 349 sourced Apple identification records. Fold, flip, tri-fold, rollable and dual-screen geometry can be exercised. Device hardware specs, supported OS versions and native capabilities require separate evidence. |
| External automation | The Python CLI retains Apple inventory, matrix, evidence, native inspection and orchestration. Python tests passed 13/13. Android ADB discovery ran without attached devices, and the local SDK lacked the emulator. Android emulator execution, Firebase Test Lab, device-farm integration and dedicated Codex automation remain open. |
| Screenshots | The Dashboard can request a Game View PNG from Unity Play Mode. The headless batch verification exercised the tests and player build. A screenshot from a graphical session still needs verification. |

## Apple compatibility v1

| Area | Current state |
|---|---|
| Apple catalog | Imports Apple model-identification pages with per-model sources. Technical specifications, OS ranges and native capabilities need source enrichment. Future form factors without sourced entries stay empty. |
| Matrix and dashboard | Device × OS × configuration with stable/beta and separate fixture, simulator and physical evidence. Profile-driven SDK and plugin constraints. Automated extraction from arbitrary Unity packages and native plugins is pending. |
| Xcode | Adapters for inventory, SDK/runtime discovery, simulator boot/install/launch/screenshots/logs, XCTest invocation and result summaries. macOS execution remains unverified. |
| Native build | Reads app and IPA metadata, frameworks and privacy manifests, detects known QA markers, and invokes macOS signature and architecture tools for .app. IL2CPP, stripping, Metal, entitlement policy, provisioning and distribution require production-artifact evidence. |
| Native and hardware suites | Test IDs and manual evidence intake are available. App-specific integrations and hardware measurements require host-app tests and physical devices. |
| Release evidence | No Apple simulator, physical hardware, TestFlight or production release has been tested in this repository. |

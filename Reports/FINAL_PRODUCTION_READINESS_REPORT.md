# Final production readiness

**BLOCKED**. The current framework regression was verified. Production approval still requires a trusted release profile, an exact candidate artifact and reviewed execution evidence for its targets. The results support continued use in a disposable Unity Sandbox. [Executed readiness gate](../out/phase22/delivery-readiness/readiness.json)

## Architecture

The UPM package contains an Editor assembly, opt-in QA runtime and Unity test assemblies. Editor actions reuse the scanner, viewport simulator, report archives and Unity Test Framework. The Sandbox contains the only game fixtures changed or exercised. Optional Python tools import metadata, inspect artifacts, run managed Android and Apple tooling, verify test evidence and export reports. Release gate approvals bind results to an artifact, build identity, revision, configuration and destination.

## Phase completion

| Phase | Status | Verified scope or gap |
|---|---|---|
| 1 | PARTIAL | Local UPM and scratch Git install on Windows Sandbox |
| 2 | PARTIAL | Windows and Android isolation and Apple export, signed Apple release pending |
| 3 | PASSED | Synthetic viewport, pointer and D3D11 fixtures |
| 4 | PASSED | Android artifact checks and managed emulator smoke |
| 5 | PASSED | Emulator page-size and lifecycle fixtures |
| 6 | PASSED | Owned emulator lifecycle and cleanup controls |
| 7 | PASSED | Sandbox emulator update and save retention |
| 8 | PASSED | Snapshot-based local regression |
| 9 | PASSED | Local run and evidence history |
| 10 | PASSED | Unity test history and raw results |
| 11 | PASSED | Owned test progress, cancellation and recovery |
| 12 | PASSED | Verified actual and diff image viewer |
| 13 | PASSED | Finding-to-source navigation |
| 14 | PASSED | Editor operation timing/memory and budget comparison |
| 15 | PASSED | Finding filters and independent scan attempts |
| 16 | PARTIAL | Device imports, metadata matrix, Android feature parser and safe-area simulation. Native platform execution remains open. |
| 17 | PARTIAL | Legacy/Input System observation and uGUI exit/HUD fixtures. Game screen, action and matchmaking integration remain open. |
| 18 | PARTIAL | SDK inventory and callback contract tests. Approved vendor test app, native startup, mediation and entitlements remain open. |
| 19 | PARTIAL | Real APK/AAB static audit and missing ABI control. Full Gradle, DEX, plugin and Apple verification remain open. |
| 20 | PARTIAL | Rendered scenario fixture, allowlist and approved prefab candidate transaction. Localization, other repair rules and game-specific rendered acceptance remain open. |
| 21 | PARTIAL | Android emulator app startup, memory and resume stress. Physical, Apple and longer device coverage remain open. |
| 22 | PARTIAL | Current regression, JUnit export, Windows CI entry point and production gate. Hosted CI, distribution and actual release approval remain open. |

[Phase 1–15 audit](AUDIT_PHASE_01_15.md) · [Regression results](REGRESSION_REPORT.md)

## Remaining verification

- Run an authorized QA build on an Android ARM64 phone, a foldable and the official Google Play Games on PC developer emulator when applicable. Use separate runs for changing posture, displays, input devices and sandbox commerce. Repeat on target device classes declared by the app.
- On macOS, use Xcode to discover appropriate Apple simulators and devices. Verify the signed release archive, startup, iPhone/iPad navigation and optional Apple Silicon Mac or visionOS hosting. Use app capabilities and official runtime detection for each host.
- Use an authorized representative game adapter for loading, account, shop and in-game screens. Verify keyboard/gamepad/touch reachability, localization, screenshots on each supported profile and candidate repair approval against the reviewed baseline. Exercise SDKs in vendor test mode and StoreKit or Play purchase sandboxes.
- Run prolonged sessions and device telemetry on designated targets. Record missing GPU, thermal or battery metrics as unverified. Run both hosted CI workflows on protected infrastructure and validate Git-based package installation separately. Repository distribution license remains an owner decision.

[Installation, integration and CI instructions](../Documentation/PHASE_16_22_WORKFLOW.md) · [Changed files](DELIVERY_FILE_LIST.md) · [Device execution](REAL_DEVICE_TEST_REPORT.md) · [SDK audit](NATIVE_SDK_AUDIT.md) · [Visual QA](VISUAL_QA_REPORT.md) · [UI repair](UI_AUTO_FIX_REPORT.md)

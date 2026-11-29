# Device execution

| Destination | Result | Observation |
|---|---|---|
| Android 15 API 35 x86-64 emulator, 16 KB pages | PASS | Verified exact APK and Unity receipt, launch and two background/foreground cycles with the same process, three memory readings, screenshot, scoped logs, zero crash/ANR events and cleanup. |
| Earlier Android 13 and 15 managed emulators | PASS | Fresh install and save retention through the isolated version update. |
| Android ARM64 physical, foldable and Google Play Games on PC | NOT_VERIFIED | Run the published-target Sandbox build on a separately selected device or developer emulator. |
| Apple simulators/physical devices | BLOCKED | Current host is Windows. Verify on macOS with Xcode and the appropriate signed or simulator build. |
| External device lab | NOT_VERIFIED | Requires configured provider, target credentials and approved test execution. |

The emulator run used a previously built Sandbox APK with a verified receipt. The report binds the SHA-256 and build identity and labels the target as an emulator. [Android 15 run](../out/phase21/android15/emulator.json) · [Save retention evidence](../out/phase7/verification.json)

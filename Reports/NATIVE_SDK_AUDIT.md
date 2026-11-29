# Native SDK audit

`native-audit` extends the existing artifact inspectors. It summarizes build SDK levels, ABI coverage, Android manifest feature declarations, startup provider candidates and optional Gradle resolution output. Its structured report omits raw manifest and Gradle contents. A provider declaration identifies a candidate for native startup review. [Android APK Analyzer](https://developer.android.com/tools/apkanalyzer)

| Case | Outcome | Evidence |
|---|---|---|
| Sandbox APK required ARM64 and x86-64 | INSPECTED | [APK report](../out/phase19/apk.json) |
| Sandbox AAB required ARM64 | INSPECTED | [AAB report](../out/phase19/aab-redacted.json) |
| ARM64-only APK required x86-64 | FAIL | [Negative ABI control](../out/phase19/missing-abi.json) |
| Apple signing and native plugin runtime | BLOCKED | Requires an exact Apple artifact and Xcode/macOS for the missing native checks. |

Both Android export paths omit raw manifest output and retain structured features and provider candidates. Full dependency tracing for every SDK, DEX class conflicts, JNI loading, R8 and Apple framework initialization remain open. The Android results are static checks on the named builds. [Redacted Android package report](../out/phase19/aab-redacted-artifact.json)

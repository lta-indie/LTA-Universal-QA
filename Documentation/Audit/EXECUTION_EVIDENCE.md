# Execution evidence

**Date** 29/11/2026, Asia/Bangkok. **Host** Windows NT 10.0.26200, Git 2.39.2.windows.1, Python 3.11.9, Unity 6000.3.21f1 c02631ffc030, Android platform-tools 36.0.0. A directory or tool's presence is separate from execution.

- E0 documentation, E1 source inspection, E2 executed static inspection, E3 executed automated functional check, E4 actual Unity/native environment, E5 inspected artifact or tested physical device. E5 below applies only to the Windows Sandbox player fixture.
- L0 catalog, L1 static compatibility, L2 synthetic Unity, L3 native emulator/simulator, L4 actual hardware, L5 production telemetry. No L3–L5 device result. Existing reports were used for orientation. The results below were produced during this audit.
- All command outputs/artifacts were written under temporary directory `C:\Users\Admin\AppData\Local\Temp\lta-qa-audit-84b1e500fc4144b5acea0a6db2d692fe` (variable `$A` below). `$P = "$A/copy/Sandbox"`, `$G = "$A/git-project"`, `$U = "D:/Unity/6000.3.21f1/Editor/Unity.exe"`, `$SDK = "D:/Unity/6000.3.21f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK"`. Raw files remain local and may be cleaned by host temp policy. This report records the results independently.

| ID | Exact command or invocation | Working directory | Exit and result | Log / Evidence | Scope |
|---|---|---|---|---|---|
| GIT | git rev-parse --show-toplevel; git remote -v; git symbolic-ref --short HEAD; git rev-parse --verify HEAD; git tag --list; git status --porcelain=v1 --untracked-files=normal | Audited root | Root/remote/branch/status commands successful, HEAD verify 128, no local tags | Baseline before.json and Architecture Compliance | E2 |
| STATIC | git -c core.quotepath=false ls-files --cached --others --exclude-standard; Get-FileHash -Algorithm SHA256; Get-Content/ConvertFrom-Json; rg inventory; Get-Item version info | Audited root | 103 source/metadata/doc/settings baseline files; 6 asmdefs, sidecars present, package and manifest valid JSON | before.json and traceability | E2 |
| PY | py -3.11 -B -m unittest discover -s tests -v | $A/copy/Tools/Python | 0, 13/13 pass, 0 fail/skip | $A/python.log | E3 Python, no native |
| U-E | py -3.11 -B -m qa unity-test --project "$P" --editor "$U" --mode EditMode --out "$A/evidence/EditMode" | $A/copy/Tools/Python | 0, Unity 0, 4/4 pass, 0 fail/skip/inconclusive | evidence/EditMode/results.xml, unity.log, report.json | E4 local UPM, compiled Editor and preview geometry |
| U-P | py -3.11 -B -m qa unity-test --project "$P" --editor "$U" --mode PlayMode --out "$A/evidence/PlayMode" | $A/copy/Tools/Python | 0, Unity 0, 3/3 pass, 0 fail/skip/inconclusive | evidence/PlayMode/results.xml, unity.log, report.json | E4 scene event, memory/sample/lifecycle |
| U-G | py -3.11 -B -m qa unity-test --project "$G" --editor "$U" --mode EditMode --out "$A/evidence/PinnedGit" | $A/copy/Tools/Python | 0, Unity 0, 4/4 pass, 0 fail/skip/inconclusive | evidence/PinnedGit/results.xml, unity.log, report.json; git-project/Packages/packages-lock.json | E4, pin on existing local Git repo |
| U-GL | Unity.exe -batchmode -force-d3d11 -projectPath "$G" -runTests -testPlatform PlayMode -testResults "$A/evidence/Graphics.xml" -logFile "$A/evidence/Graphics.log" | Audited root via Start-Process | 0, 3/3 pass, 0 fail/skip/inconclusive | Graphics.xml and Graphics.log, Direct3D 11.0 device RTX 3060 | E4, render device initialized, tests have no screenshot/pixel assertion |
| PERF | RuntimeTests.FrameSamplingExercisesARealTransform as part of U-P | Temporary Sandbox | 120 frames, mean 0.12956 ms, worst 4.20260 ms, memory counter true, peak 102182957 bytes | evidence/runtime-sample.json | E4 headless fixture, no game/device performance budget |
| ISO | Unity.exe -batchmode -nographics -quit -projectPath "$P" -executeMethod LTA.UniversalQA.Sandbox.ReleaseProof.<stage> -logFile "$A/evidence/release-<stage>.log". Stages Prepare, RejectFixture, Build, Restore (finally) | $A/copy/Tools/Python via Start-Process | Unity exits 0/0/0/0. RejectFixture logs BuildFailedException; no rejected executable. Build logs Success. Restore returned to Sandbox QA scene/define | copy/out/sandbox/release-proof/rejected-inputs.json, player-artifact.json and player; evidence/release-*.log | E4 build + E5 output. Windows x64 Mono, Sandbox only |
| ADB | py -3.11 -B -m qa android-inventory --sdk "$SDK" --out "$A/android.json" | $A/copy/Tools/Python | 2 BLOCKED; adb devices -l exit 0, zero destinations; emulator missing | android.json; adb version 1.0.41 platform-tools 36.0.0 | E4 ADB discovery only |
| X-WIN | py -3.11 -B -m qa discover --out "$A/apple.json" | $A/copy/Tools/Python | 2 BLOCKED, Full Xcode is required on macOS | apple.json | E3 Windows guard |
| DEMO | py -3.11 -B -m qa report --profile fixtures/profile.json --out "$A/demo" | $A/copy/Tools/Python | 2 BLOCKED as intended. Demo matrix no supported execution evidence | demo/report.json, index.html | E3 fixture output, no device result |
| AUD-GATE | py -3.11 -B - with inline read-only harness calling qa.matrix.create_report three times with offline temporary fixture inputs | $A/copy/Tools/Python | 0 harness; expected BLOCKED for first two inputs, observed wrongful PASS for third. No app run | gate-probe.jsonl, result below | E3 defensive policy validation |
| CAT | Get-FileHash for both Apple data files; ConvertFrom-Json group/count/cross-check official sources | Audited root | 349 records, 20 geometric presets. Apple data copies share SHA-256 E17F31DD1EC094BD0B27DAFD5474B10F045E06689DB0748008BDFC20BC51A276 | Device coverage audit | E2 static, verification of cited official IDs only |

Unity CLI's subprocess command was `"$U" -batchmode -nographics -projectPath <project> -runTests -testPlatform <mode> -testResults <fresh-output>/results.xml -logFile <fresh-output>/unity.log`. It had a 1800 s timeout. Package pin used `git+file:///D:/Projects/LTA_Production/Release/LTA-Universal-QA/out/sandbox/upm-git-proof/source/.git?path=/Package#2c5d2f5ca8f6ea35658e31c23e837204b49a90d0`. The lock hash matched. Normalized content matched for 39 of 40 package files. The package manifest retained identical authored key values and gained only Unity's `_fingerprint` field. Pre-existing scratch Git commit was read and reused.

## ISO artifact

- Actual output contains 142 files and 106 Managed DLLs. A filename filter found no `LTA.UniversalQA*`, NUnit, fixture/test/mock markers or Python payload. No GameAssembly.dll. `SandboxProof.exe` SHA-256 `48EFAB523AA684C653BD1254A6962D3410127B5C02DC1310F6F16F4810666556`.
- Prepare reports `QA_DEFINE` and `QA_BUILD_INPUT`. RejectFixture supplies the fixture explicitly to BuildPipeline when the default scene list is clean. It logs `BuildFailedException: LTA Universal QA blocked the release: QA_BUILD_INPUT Assets/LTAQAFixtures/LayoutDefects.unity`. The helper returns Unity process exit 0. The log and missing player are the negative evidence, not the exit code. Build succeeds on the clean path. No signed mobile production artifact or IL2CPP proof.

## AUD-GATE offline inspection

A synthetic profile required both smoke and native:att for one stable OS. Three calls used an isolated directory and synthetic artifact identity. A test record status NOT_APPLICABLE had no waiver or execution file. The smoke record referred to a nonempty plain-text fixture and used a nonempty arbitrary recorded_at string. Host device, automation and production services were unused.

| Case | Smoke | ATT | Gate |
|---|---|---|---|
| no_records | NOT_RUN | NOT_RUN | BLOCKED |
| att_missing | submitted fixture PASS | NOT_RUN | BLOCKED |
| att_excluded_without_waiver | same fixture PASS | NOT_APPLICABLE, no evidence | **PASS, 1 verified simulator row, zero blockers** |

The E3 result proves policy behavior using synthetic data. No fixture row is counted as executed mobile evidence in this audit. [Evidence intake](../../Tools/Python/qa/matrix.py#L59) · [Outcome reduction](../../Tools/Python/qa/matrix.py#L164) · [Gate](../../Tools/Python/qa/matrix.py#L178)


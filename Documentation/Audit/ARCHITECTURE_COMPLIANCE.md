# Architecture compliance

## Repository discovery

| Check | Actual state | Evidence |
|---|---|---|
| Root | `D:/Projects/LTA_Production/Release/LTA-Universal-QA` | GIT, E2 |
| Origin | `git@github.com:lta-indie/LTA-Universal-QA.git` fetch/push | Local git remote -v, E2. Remote contents and remote tags not checked |
| Branch, HEAD, tags | `main` unborn, HEAD unavailable, no local tags. The local git metadata has a tooling checkpoint ref outside branches/tags | GIT, E2 |
| Initial working tree | Untracked .gitignore, AGENTS.md, IMPLEMENTATION_STATUS.md, Package, README.md, Sandbox and Tools | GIT, E2. Source baseline 103 nonignored files |
| Repo instructions | Root AGENTS.md applies. No nested instructions found in audited source. Sandbox isolation, QA defines and evidence rules followed | [AGENTS](../../AGENTS.md) |
| Unity | Package declares Unity 6000.3. Sandbox is 6000.3.21f1 c02631ffc030. 6000.5.11f1 copies also installed and outside validated baseline | [Package manifest](../../Package/package.json#L2) · [ProjectVersion](../../Sandbox/ProjectSettings/ProjectVersion.txt) · [Unity 6.3 manual](https://docs.unity3d.com/6000.3/Documentation/Manual/upm-git.html) |
| Python | 3.11.9 executed; 3.7 and 2.7 also present. CLI README specifies 3.11+. Stdlib toolkit | [README](../../README.md#L16) · PY |
| Android SDK | Unity 6000.3 Android module includes ADB 36.0.0, sdkmanager, apkanalyzer, aapt2/zipalign 36.0.0 and OpenJDK. Emulator executable unavailable in selected SDK/PATH. No ADB devices | ADB, E2/E4 |
| Apple toolchain | Windows host, no xcodebuild/xcrun/devicectl on PATH. Unity iOSSupport directory does not supply Xcode | X-WIN BLOCKED |
| CI | No GitHub Actions, GitLab pipeline, Jenkins/Azure config or execution logs in source inventory | STATIC, E2 |
| Existing evidence | Local ignored out contains Sandbox NUnit and earlier reports, Git test fixture and Mini Hero reports. Audit reran current source in a copy and kept prior app reports out of acceptance scoring | [Evidence](EXECUTION_EVIDENCE.md) |

## Classification and architecture

**D — partially implemented hybrid.** Package is the primary product in the actual layout, with native Editor/Runtime/Test code, a Unity Sandbox and optional Python adapters. Package is viable for isolated Windows QA. Product intent also requires functional modules, native platforms, device farm, CI and trusted release controls.

| Expected component | Actual implementation / verdict |
|---|---|
| Package/ | Real `com.lta.universal-qa` v0.1.0, namespace `LTA.UniversalQA`, DeviceProfiles, Samples~ documentation and Unity .meta. Static metadata check passed. |
| Sandbox/ | Complete Unity project root, local UPM and testables. Clean ReleaseProof scene, LayoutDefects scene and prefab, two Sandbox NUnit integrations. Beside Package so Git path does not include Sandbox. |
| Tools/Python/ | Stdlib CLI executes Unity and adapters. Own Python suite vs Unity NUnit XML/JSON, no Python dependency in C# essentials. |
| NativeTests/Android equivalent | Android adapter with inventory only. No Gradle/test app, APK/AAB validation or native runner. |
| NativeTests/Apple equivalent | Python Xcode/Simulator and artifact source. No Xcode test target/test product, native services or macOS result in repo. |
| Scripts/ equivalent | CLI entry points and Unity Editor fixture/build methods are real local orchestration. No CI/farm/paid-run orchestration or native suite scripts. |
| Documentation/, AGENTS, README, CHANGELOG | README, package README, sample guide, status, instructions. Prior implementation had no changelog or versioned compatibility contract. |
| Native Unity modules | Diagnostics, preview layout, Profiler sampling, lifecycle callbacks, build guards exist. Many required modules missing or partial. |
| Release workflow | Unity artifact marker check and Python Apple matrix are separate paths. Neither establishes the mandatory multi-platform release acceptance chain. |

[Manifest](../../Package/package.json) · [Sandbox package manifest](../../Sandbox/Packages/manifest.json) · [Module audit](MODULE_AUDIT.md) · [UPM test guidance](https://docs.unity3d.com/6000.3/Documentation/Manual/cus-tests.html)

## UPM resolution and test isolation

- Local File dependency `file:../../Package` in Sandbox resolved and ran. The Git subdirectory dependency was retested with the full existing scratch commit hash `2c5d2f5ca8f6ea35658e31c23e837204b49a90d0`. Lock recorded `source: git` and the exact hash. The cached package matches after newline normalization and a Package Manager generated `_fingerprint` field. No pass is asserted for the GitHub origin or a published version tag. [Execution evidence](EXECUTION_EVIDENCE.md) · [Unity Git dependency format](https://docs.unity3d.com/6000.3/Documentation/Manual/upm-git.html)
- Package dependencies are UGUI/TMP via UGUI, Test Framework and ScreenCapture module. No ads, IAP, analytics or native production SDK in manifest. Editor and EditMode constrain Editor. Runtime and PlayMode require `LTA_QA_RUNTIME`. Test asmdefs include TestAssemblies, and Sandbox opts in through testables. [Editor asmdef](../../Package/Editor/LTA.UniversalQA.Editor.asmdef) · [Runtime asmdef](../../Package/Runtime/LTA.UniversalQA.Runtime.asmdef) · [Sandbox manifest](../../Sandbox/Packages/manifest.json)
- Existing Python Apple orchestration is reusable. It does not replace Unity-native UI fixture execution. Batch Unity C# tests can launch directly as verified by the D3D11 run. The Dashboard's normal C# paths call Unity APIs. No test via manual Package Manager UI click was needed to prove dependency resolution. [Execution evidence](EXECUTION_EVIDENCE.md)

## Editor Dashboard action audit

Menu is registered at `Tools > LTA Universal QA > Dashboard` and opens a real `EditorWindow`. No manual click-through session took place. E4 below refers to dated execution of the handler class or equivalent existing runner. E1 covers presentation and input gating. UI lines link to the action mapping. [Dashboard](../../Package/Editor/Dashboard.cs#L29)

| Visible action or control | Lines / Callback | Actual handler and output | Status |
|---|---|---|---|
| Open menu | 29–37, Open/OnEnable | GetWindow + AssetDatabase loads Apple and viewport JSON | E1 compile, menu clicking NOT_TESTED |
| Scan scenes and prefabs | 44, Execute | Diagnostics.Project → latest-scan.json | Handler E4, working scope |
| Scan selected scene | 45–46, Execute | Diagnostics.Scene opens preview from SceneAsset → latest-scan.json | Handler E4 through Project |
| Scan selected hierarchy | 47–53, Execute | Diagnostics.Inspect with active GameObject → latest-scan.json | Handler exercised via Project |
| Apple catalog foldout / filter | 57–65, OnGUI | Actual deserialized records, dynamic results count, top 25 | E1/E2, results source verified, no native coverage stats |
| Profile popup / profile validate | 67–75, Execute | Diagnostics.Viewport selected canvas, latest-scan.json | Geometry handler E4 on fixture |
| Validate all profiles | 76–87, Execute | Loop 20 profiles, attach profile to finding and save merged JSON | E1, whole matrix not executed |
| Custom width/height, insets and centered vertical hinge | 89–109, Execute | Parse ints, check positive usable rectangles, call Diagnostics.Viewport, report | E1 UI, E4 geometry method sample |
| Run EditMode / Run PlayMode | 115–116, TestBridge.Run | TestRunnerApi Execute all tests filtered by mode. Callback saves test-results.json | Existing suites and reports E4, direct button NOT_TESTED |
| Read Unity memory counters | 117–118 | Editor Profiler GetTotal*; label | E1 action, Runtime ProfilerRecorder E4 via PlayMode |
| Capture current Game view | 119–126 | ScreenCapture.CaptureScreenshot queue, generated PNG path in notice | Real API, output/capture NOT_TESTED |
| Open latest test report | 127–132 | Reveal Library/LtaUniversalQA/test-results.json or NOT_RUN | E1 action, files generated E4 |
| Open latest runtime sample | 133–138 | Reveal runtime-sample.json, produced by QA test, or NOT_RUN | E1 action, file generated E4 |
| Check enabled build inputs | 142 | ReleaseValidation.Inputs selected target group then JSON | E4 Sandbox helper |
| Inspect built archive | 143–147 | OpenFilePanel → Artifact ZIP member-name scan → JSON | Handler E4 synthetic archive |
| Inspect player output folder | 148–152 | OpenFolderPanel → Artifact directory file-name scan → JSON | Handler E4/E5 Windows Sandbox |
| Run Unity release gate on player output | 153–164 | Merge inputs + folder markers and emit PASS on zero findings | E1 action, insufficient artifact identity and mandatory tests |
| Show notice, finding list | 166–185 | Displays report counts/labels and writes latest-scan.json | E1. No severity filter, drill-down link, object focus or report history |

Coverage view, suite/module selection, per-run progress/cancel, visual baseline/PNG browser, open object/asset, performance trend and diff are absent. No evidence of hardcoded counts or fake progress in present controls. Generic notices can imply report scope. Execute errors leave the old in-memory report/latest file available, so stale data needs an explicit run identity. Pass labels in release paths are too permissive. [Dashboard](../../Package/Editor/Dashboard.cs#L153) · [TestBridge](../../Package/Editor/TestBridge.cs#L27)

## CLI and CI/CD

`unity-test` requires fresh output paths, calls Unity with -batchmode/-nographics, has 1800 s runner timeout and reports exit/result counts. Unittest covers zero/failure XML, not subprocess timeout/cancellation. Tool status is kept separate from native evidence. Direct Unity D3D11 PlayMode works; CLI graphics option absent. Reports lack commit/run ID and fingerprint for Unity runs, Dashboard emits latest-only files. Python Apple uses actual native commands on Darwin; native execution blocked on Windows. Android inventory runs ADB only. Device Farm/Firebase, dry-run, spend controls, hosted orchestration and CI lanes are missing. No paid execution performed. [Unity CLI](../../Tools/Python/qa/unity.py#L20) · [Native subprocess](../../Tools/Python/qa/apple.py#L10) · [CLI dispatch](../../Tools/Python/qa/__main__.py#L91)


# Test quality audit

The audit reran the 13 Python, 4 Unity EditMode and 3 Unity PlayMode tests. The same Unity tests repeated under the pinned Git install and D3D11 bring no additional unique cases. Evidence shows actual fixtures and assertions. Test infrastructure tests, game testing and device/production testing are separate scopes. [Execution evidence](EXECUTION_EVIDENCE.md)

| Test or cluster | Meaningful assertion | Coverage and blind spots |
|---|---|---|
| ViewportFindsUnsafeOverlappingAndOffscreenButtons | Code set contains SAFE_AREA/UI_OVERLAP/UI_OVERFLOW/FOLD_HINGE, also second region detail, original canvas dimensions and child count | Unity AABB/layout fixture, negative coverage. Identical button names, fixture-specific; no valid/exception/unsupported pattern matrix, pointer or mobile capture. [DiagnosticsTests](../../Package/Tests/EditMode/DiagnosticsTests.cs#L15) |
| TmpWithNoFontProducesFinding | Missing TMP font yields finding | Verifies only null font. No real overflow, font fallback, glyph, CJK or clipped screenshot test. [DiagnosticsTests](../../Package/Tests/EditMode/DiagnosticsTests.cs#L44) |
| ArtifactInspectionFindsQaAssemblyInActualArchive | Marker in ZIP produces QA_ARTIFACT_MEMBER | Synthetic ZIP member name; DLL need not exist or be valid. No arbitrary-folder rejection, actual APK/AAB/IPA authenticity or IL2CPP linkage. [DiagnosticsTests](../../Package/Tests/EditMode/DiagnosticsTests.cs#L59) |
| ProjectScanFindsCanvasInTheSandboxSceneAndPrefab | Canvas discovered for both real asset paths, no SCAN_ERROR | Prevents passing with zero applicable assets for these fixtures. No broken/missing reference/script canaries. [FixtureScanTests](../../Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs#L9) |
| SandboxSceneLoadsAndDispatchesItsButtonEvent | Additive scene loaded, listener fires once | Invokes onClick directly, skips EventSystem, click coordinates, raycast and controller/touch. No game mechanic or screen-state scenario. [FixtureInteractionTests](../../Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs#L12) |
| FrameSamplingExercisesARealTransform | Moves real transform 120 units in 120 frames and checks timing invariants | Measurement artifact is generated during execution. Does not assert memory counter supported, memory thresholds, GPU/CPU or soak; checks timing can pass for all zero readings. [RuntimeTests](../../Package/Tests/PlayMode/RuntimeTests.cs#L13) |
| LifecycleTransitionsInvokeTheSandboxContractInOrder | Focus and pause callbacks arrive in expected order | Handler contract only. Does not generate native pause/foreground and checks no state restoration. [RuntimeTests](../../Package/Tests/PlayMode/RuntimeTests.cs#L38) |
| Apple import/metadata unit tests | Minimum record count, Duo display keys, watch variants, parser fixture | Claims about correctness of every supported model and specification cannot be inferred. No source refresh drift check, SDK/hardware validation or native test. [test_qa.py](../../Tools/Python/tests/test_qa.py#L42) |
| Release/evidence unit tests | Reject beta, fixture, stale digest, missing path, incompatible OS, fake physical metrics in sim and production StoreKit declaration | Positive PASS uses synthetic text and stub artifact. Scope is decision logic. It never proves a real execution. No unauthorized NOT_APPLICABLE regression test. AUD-GATE independently reproduced failure. [test_qa.py](../../Tools/Python/tests/test_qa.py#L55) |
| Discovery and Windows guards | Inputs classify iPadOS and no platform command executes under Windows | Fake JSON + guarded Windows checks. No Xcode success, device/runtime validity, Android emulator or ADB connected case. [test_qa.py](../../Tools/Python/tests/test_qa.py#L106) |
| Unity XML parser | Zero runs NOT_RUN, failure FAIL with message | Hardcoded fixture XML clearly scoped to parser. No CLI subprocess exit/timeout/stale integration test in suite. Audit exercised actual CLI happy path. [test_qa.py](../../Tools/Python/tests/test_qa.py#L119) |
| Apple artifact parser | Synthetic zip with plist and QA marker yields leak finding | No IL2CPP, app signing or real native library. [test_qa.py](../../Tools/Python/tests/test_qa.py#L128) |
| Sandbox ReleaseProof | Actual clean build and design-time marker failures; explicit faulty scene triggers guard | Build verification meaningful. Negative helper returns process 0 even on reported build failure, so CI cannot infer outcome from process alone. [ReleaseProof](../../Sandbox/Assets/Editor/ReleaseProof.cs#L35) |

No empty or unconditional true tests found. No fabricated screenshots were used as evidence. Reports preserve Unity XML and logs for audit runs. Some Python tests intentionally inject fixtures. Runtime/data/prod evidence must retain its original scope. Dashboard latest-only persistence can expose old results after an exception. Render-enabled execution by itself offers no visual regression proof.

## Fixture acceptance gaps

| Validator | Valid fixture | Invalid fixture | Intentional exception | Unsupported capability |
|---|---|---|---|---|
| Unity scene/prefab scan | Real scene/prefab discovered | No missing-script/broken-reference real fixture | None | None |
| Viewport/safe-area | Original canvas stays unchanged | Offscreen, overlap, insets and multi-hinge | None | None |
| TMP | None fixture with valid font and layout | Null font covered, actual overflow absent | None | None |
| Build validation | Windows Sandbox no markers | Real fixture scene blocked, mock ZIP marker detected | None for legitimate marker-looking names | Unsupported/empty handler in source, no tests |
| Performance / lifecycle | Frames and event call order observed | No budget/recovery failure fixture | None | Profiler invalid state can report availability; untested |
| Python release gate | Synthetic artifact+rows reach PASS | Beta/stale/missing/no suite rows blocked; mandatory N/A falsely passes | No authorized waiver | Simulator hardware outcome and unsupported OS cases covered |
| Native platform tests | No native target ran | Windows native guard tested | None | Emulator absent; watchOS input targets absent |

Next test quality work pairs clean and intentionally failing fixtures for each P0 rule, negative tests for manufactured/missing/waived evidence, and rendered/native assertions on a known image/device. Those tests are proposed only.


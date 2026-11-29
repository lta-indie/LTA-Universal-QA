# Module audit

`PASS` cấp module ghi nhận thành phần hữu hạn đã có test thành công. Để kết luận cả module phải đủ nghiệm thu cho toàn bộ yêu cầu. `FAIL` ở M30 là lỗi hành vi đã tái hiện. E1–E5 được định nghĩa trong [Execution Evidence](EXECUTION_EVIDENCE.md).

| ID | Module | Implementation | Validation | Severity | Evidence | Đạt triển khai | Đạt xác minh |
|---|---|---|---|---|---|---:|---:|
| M01 | Project Scanner | PARTIAL | PASS | P1 | E1+E4 | 4/6 | 2/6 |
| M02 | Asset Validator | PARTIAL | PASS | P1 | E1+E4 | 2/13 | 2/13 |
| M03 | Configuration Validator | PARTIAL | NOT_TESTED | P1 | E1 | 0/8 | 0/8 |
| M04 | Production Build Validator | PARTIAL | PASS | P0 | E1+E4+E5 | 3/8 | 2/8 |
| M05 | Universal Device Catalog | PARTIAL | PASS | P1 | E1+E2+E3 | 1/9 | 0/9 |
| M06 | Multi-screen Tester | PARTIAL | PASS | P1 | E1+E4 | 6/9 | 2/9 |
| M07 | Dynamic Resize Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/7 | 0/7 |
| M08 | Universal Foldable Tester | PARTIAL | PASS | P1 | E1+E4 | 1/15 | 1/15 |
| M09 | Safe Area Validator | PARTIAL | PASS | P1 | E1+E4 | 2/9 | 2/9 |
| M10 | Hardware Compatibility Validator | PARTIAL | BLOCKED | P1 | E1 | 0/9 | 0/9 |
| M11 | Graphics API Validator | PLACEHOLDER | NOT_TESTED | P1 | E1 | 0/8 | 0/8 |
| M12 | Input Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/11 | 0/11 |
| M13 | Gameplay Automation | PARTIAL | PASS | P1 | E1+E4 | 0/9 | 0/9 |
| M14 | UI Automation and Visual Regression | PARTIAL | PASS | P1 | E1+E4 | 5/10 | 4/10 |
| M15 | Physics Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/7 | 0/7 |
| M16 | Economy Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/7 | 0/7 |
| M17 | Save Data Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/7 | 0/7 |
| M18 | Performance Tester | PARTIAL | PASS | P1 | E1+E4 | 1/9 | 1/9 |
| M19 | Memory Tester | PARTIAL | PASS | P1 | E1+E4 | 2/6 | 2/6 |
| M20 | Stress and Soak Tester | PARTIAL | PASS | P1 | E1+E4 | 0/7 | 0/7 |
| M21 | Lifecycle Tester | PARTIAL | PASS | P1 | E1+E4 | 0/8 | 0/8 |
| M22 | Network Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/9 | 0/9 |
| M23 | Multiplayer Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/7 | 0/7 |
| M24 | Advertisement Tester | PLACEHOLDER | NOT_TESTED | P1 | E1 | 0/12 | 0/12 |
| M25 | IAP Tester | PARTIAL | BLOCKED | P1 | E1+E3 | 0/10 | 0/10 |
| M26 | Analytics and Remote Config Tester | NOT_STARTED | NOT_TESTED | P1 | E1 | 0/8 | 0/8 |
| M27 | Security Validator | PARTIAL | PASS | P0 | E1+E3+E4 | 0/6 | 0/6 |
| M28 | Localization Tester | PARTIAL | NOT_TESTED | P1 | E1+E4 | 1/9 | 0/9 |
| M29 | Accessibility and Audio Tester | PLACEHOLDER | NOT_TESTED | P2 | E1 | 0/8 | 0/8 |
| M30 | Regression and Release Gate | INCORRECT | FAIL | P0 | E1+E3+E4 | 1/8 | 1/8 |

## M01 — Project Scanner

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Missing scripts. Missing serialized references. Scene validation. Prefab validation. Broken references. Configuration validation.
- **Actual path:** AssetDatabase duyệt `Assets`, mở preview scene, đọc prefab và SerializedObject thực. `D.Project, Scene, Inspect`. [Package/Editor/Diagnostics.cs:32-91](../../Package/Editor/Diagnostics.cs#L32)
- **Test và kết quả:** Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs:9-21 · ProjectScanFindsCanvasInTheSandboxSceneAndPrefab. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Fixture chỉ khẳng định khám phá Canvas. Null bắt buộc, missing script/reference và thiết lập project thiếu fixture chuyên biệt. Property reference lỗi chỉ dựa instance ID.
- **Hành động:** Tạo fixture có script/missing object thật và rule trường bắt buộc có phạm vi.
- **Traceability:** M01.01–M01.06. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M02 — Asset Validator

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Textures. Materials. Shaders. Meshes. Audio. Animations. Fonts. Prefabs. Scenes. Addressables. Resources. StreamingAssets. Platform-specific import settings.
- **Actual path:** Quét prefab, scene và TMP font null. Các đường dẫn Resources, StreamingAssets chỉ được quét dấu QA khi build. `D.Project, Inspect; R.Inputs`. [Package/Editor/Diagnostics.cs:32-91](../../Package/Editor/Diagnostics.cs#L32); [Package/Editor/ReleaseValidation.cs:27-35](../../Package/Editor/ReleaseValidation.cs#L27)
- **Test và kết quả:** Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs:9-21; Package/Tests/EditMode/DiagnosticsTests.cs:44-56. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu import policy, texture/material/shader/mesh/audio/animation, Addressables và xác thực nội dung Resources.
- **Hành động:** Thêm rule dựa AssetImporter và integration fixture theo asset type.
- **Traceability:** M02.01–M02.13. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M03 — Configuration Validator

**Implementation:** PARTIAL. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Player Settings. Build Profiles. Graphics Settings. Quality Settings. Input settings. Physics settings. Native platform configuration. SDK dependencies.
- **Actual path:** Chỉ kiểm flag QA trong Player Settings và tùy chọn của build. `R.Inputs, PrepareForBuild`. [Package/Editor/ReleaseValidation.cs:15-35,74-85](../../Package/Editor/ReleaseValidation.cs#L15)
- **Test và kết quả:** Không có suite Settings/Build Profiles. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu trình xác thực settings tổng quát, build profiles, graphics, quality, input, physics và SDK.
- **Hành động:** Thêm rule có phiên bản theo Build Profile và target.
- **Traceability:** M03.01–M03.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M04 — Production Build Validator

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P0. **Evidence:** E1+E4+E5 (U-E, ISO).

- **Yêu cầu:** Pre-build validation. Post-build validation. Assembly isolation checks. Test asset exclusion. QA symbol exclusion. Mock service exclusion. Production artifact inspection. IL2CPP-compatible validation.
- **Actual path:** Guard thật chặn scene đánh dấu. Windows Sandbox Mono build sạch. Quét tên tệp trong thư mục/ZIP và tên source asset đã pack. `R.Inputs, PrepareForBuild, OnPostprocessBuild, Artifact`. [Package/Editor/ReleaseValidation.cs:15-94](../../Package/Editor/ReleaseValidation.cs#L15); [Sandbox/Assets/Editor/ReleaseProof.cs:16-75](../../Sandbox/Assets/Editor/ReleaseProof.cs#L16)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:59-70; Sandbox/Assets/Editor/ReleaseProof.cs:16-75. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Chấp nhận thư mục có tệp nhưng thiếu chữ ký artifact/player. Bỏ qua Development. Thiếu IL2CPP, graph player, mock/native library và leak theo nội dung.
- **Hành động:** Xác thực manifest và fingerprint, build đúng target/profile, graph và binary IL2CPP, test canary sạch/bẩn.
- **Traceability:** M04.01–M04.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M05 — Universal Device Catalog

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E2+E3 (PY, CAT, ADB, X-WIN).

- **Yêu cầu:** Data-driven device profiles. Google Play Device Catalog import. Apple device profiles. Unity Device Simulator profiles. Emulator and simulator discovery. Device farm discovery. Profile validation. Source verification. Coverage reporting.
- **Actual path:** Apple model records có provenance, 20 preset và bộ đọc discovery cho hai hệ sinh thái. `load_catalog, parse_page, catalog_coverage, inventory`. [Tools/Python/qa/catalog_import.py:10-120](../../Tools/Python/qa/catalog_import.py#L10); [Tools/Python/qa/catalog.py:58-79](../../Tools/Python/qa/catalog.py#L58); [Tools/Python/qa/apple.py:27-59](../../Tools/Python/qa/apple.py#L27); [Tools/Python/qa/android.py:8-25](../../Tools/Python/qa/android.py#L8); [Package/DeviceProfiles/viewports.json:1-24](../../Package/DeviceProfiles/viewports.json#L1)
- **Test và kết quả:** Tools/Python/tests/test_qa.py:42-54,106-117. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu Google Play import, Device Simulator và farm. Android chỉ output lệnh thô. Validator Apple kiểm cấu trúc và tên miền, không đối chiếu từng spec.
- **Hành động:** Chuẩn hóa fingerprint nguồn và join với inventory; thêm Google Play, Unity Device Simulator.
- **Traceability:** M05.01–M05.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M06 — Multi-screen Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Actual UI execution. Configurable resolutions. Configurable aspect ratios. Multiple orientations. Smartphone layouts. Tablet layouts. Near-square foldable layouts. Screenshots. UI state coverage.
- **Actual path:** Clone uGUI trong preview scene, chuyển WorldSpace, resize RectTransform và gọi Unity layout. `D.Viewport; UI.OnGUI`. [Package/Editor/Diagnostics.cs:95-137](../../Package/Editor/Diagnostics.cs#L95); [Package/Editor/Dashboard.cs:67-125](../../Package/Editor/Dashboard.cs#L67); [Package/DeviceProfiles/viewports.json:1-24](../../Package/DeviceProfiles/viewports.json#L1)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:15-40 · ViewportFindsUnsafeOverlappingAndOffscreenButtons. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Không đổi Game View hoặc screen runtime, không đi qua các trạng thái UI, ảnh Game View là thao tác riêng chưa xác minh.
- **Hành động:** Runner PlayMode cho viewport, orientation và UI state có PNG kèm fingerprint.
- **Traceability:** M06.01–M06.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M07 — Dynamic Resize Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Runtime viewport changes. Dynamic UI relayout. Camera aspect changes. Safe area changes. Input coordinate changes. Gameplay continuity. Repeated resize tests.
- **Actual path:** Mỗi mẫu tạo clone mới trong EditMode. `D.Viewport là kiểm tra ảnh chụp hình học độc lập`. [Package/Editor/Diagnostics.cs:95-109](../../Package/Editor/Diagnostics.cs#L95); [Package/Editor/Dashboard.cs:74-109](../../Package/Editor/Dashboard.cs#L74)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu resize trong runtime, camera, input coordinate, state continuity và lặp transition.
- **Hành động:** Tạo adapter resize transitions trong PlayMode + native host.
- **Traceability:** M07.01–M07.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M08 — Universal Foldable Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Fold. Flip. Tri-Fold. Multi-Fold. Dual Screen. Rollable. Expandable displays. Outer display. Inner display. Cover display. Display transitions. Partial fold states. Hinge occlusion. Multi-window. Apple foldable compatibility.
- **Actual path:** Kiểm hình học với nhiều vùng occlusion trên uGUI, presets cho nhiều kiểu màn hình. `D.Viewport, ViewportHinge; Apple simulator_smoke tổng quát`. [Package/Editor/Diagnostics.cs:110-126,160-174](../../Package/Editor/Diagnostics.cs#L110); [Package/DeviceProfiles/viewports.json:6-22](../../Package/DeviceProfiles/viewports.json#L6); [Tools/Python/qa/apple.py:62-105](../../Tools/Python/qa/apple.py#L62)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:15-40 · viewport 2 vùng hinge. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Resize/posture không có state machine, không có cảm biến, input restoration hay nhánh native foldables. Tên preset chỉ là hình học.
- **Hành động:** Cung cấp posture transitions Android/iPhone Duo và ghi evidence theo pose.
- **Traceability:** M08.01–M08.15. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M09 — Safe Area Validator

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Notches. Dynamic Island. Camera cutouts. Rounded corners. System bars. System gestures. Hinge occlusion. Unsafe interactive UI detection. Configurable intentional exceptions.
- **Actual path:** Kiểm interactable Selectable với rectangle ngoài safe insets hoặc chồng vùng hinge. `D.Viewport, Contains, BoundsIn`. [Package/Editor/Diagnostics.cs:110-128,140-156](../../Package/Editor/Diagnostics.cs#L110); [Package/Editor/Dashboard.cs:89-109](../../Package/Editor/Dashboard.cs#L89)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:15-40. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu hình học native riêng của notch, rounded corners, bars/gestures, exception policy và raycast topology.
- **Hành động:** Thêm polygon/OS inset snapshots, waiver theo control và native edge-frame fixture.
- **Traceability:** M09.01–M09.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M10 — Hardware Compatibility Validator

**Implementation:** PARTIAL. **Validation:** BLOCKED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (PY, X-WIN).

- **Yêu cầu:** GPU family. CPU architecture. SoC. RAM. Graphics APIs. Native libraries. Texture compression. Refresh rate. Hardware capability validation.
- **Actual path:** Đọc kiến trúc executable của Apple qua lipo khi Darwin; định danh loại bằng chứng hardware. `inspect_members; outcome; release_gate`. [Tools/Python/qa/artifact.py:72-91](../../Tools/Python/qa/artifact.py#L72); [Tools/Python/qa/catalog.py:23-45](../../Tools/Python/qa/catalog.py#L23); [Tools/Python/qa/matrix.py:79-89,219-223](../../Tools/Python/qa/matrix.py#L79)
- **Test và kết quả:** Tools/Python/tests/test_qa.py:87-93 kiểm phân loại. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Không quyết định compatibility từ CPU/GPU/SoC/RAM/API/refresh, không đo phần cứng và không có native library matrix.
- **Hành động:** Thêm runtime capability probe + cấu hình yêu cầu per build và soát binary ở hai nền tảng.
- **Traceability:** M10.01–M10.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M11 — Graphics API Validator

**Implementation:** PLACEHOLDER. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** OpenGL ES. Vulkan. Metal. ASTC. ETC2. Shader compatibility. Shader variants. Render pipeline configuration.
- **Actual path:** Hiện chỉ có tên kiểm tra Metal trong artifact report. `inspect_members tạo marker MANUAL_REQUIRED cho metal-shaders`. [Tools/Python/qa/artifact.py:82-84](../../Tools/Python/qa/artifact.py#L82); [Tools/Python/qa/catalog.py:23-45](../../Tools/Python/qa/catalog.py#L23)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu API execution, compression, shader/variant và RenderPipeline checks. D3D11 Sandbox không chứng minh các API mobile.
- **Hành động:** Thêm shader fixture và lựa chọn backend theo target, capture shader diagnostics.
- **Traceability:** M11.01–M11.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M12 — Input Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (U-P liên quan, không test input).

- **Yêu cầu:** Touch. Simulated simultaneous inputs. Tap. Swipe. Drag. Joystick. Mouse. Keyboard. Gamepad. Input switching. Input state restoration.
- **Actual path:** PlayMode gọi delegate trực tiếp. `FixtureInteractionTests gọi button.onClick.Invoke()`. [Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs:12-36](../../Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs#L12)
- **Test và kết quả:** Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs:12-36 kiểm event dispatch. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu EventSystem/device injection, multitouch, gesture, switching và restoration.
- **Hành động:** Thêm Input System tests với input pointer/touch quyết định được và raycast.
- **Traceability:** M12.01–M12.11. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M13 — Gameplay Automation

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-P).

- **Yêu cầu:** Game-agnostic scenario runner. Game-specific adapters. Setup. Actions. Assertions. Timeouts. Cleanup. Deterministic scenarios. Actual gameplay execution.
- **Actual path:** Fixture load scene additive, assert event, loop actor transform 120 frame và cleanup. `RuntimeProbe.Sample; FixtureInteractionTests; RuntimeTests`. [Package/Runtime/RuntimeProbe.cs:27-44](../../Package/Runtime/RuntimeProbe.cs#L27); [Package/Tests/PlayMode/RuntimeTests.cs:13-36](../../Package/Tests/PlayMode/RuntimeTests.cs#L13); [Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs:12-36](../../Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs#L12)
- **Test và kết quả:** Package/Tests/PlayMode/RuntimeTests.cs:13-36; Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs:12-36. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Code fixture thực, chưa có runner scenario hợp đồng, adapter game, timeouts, replay và gameplay có trạng thái.
- **Hành động:** Thêm API scenario setup/action/assertion/cleanup và một game fixture end-to-end.
- **Traceability:** M13.01–M13.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M14 — UI Automation and Visual Regression

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E).

- **Yêu cầu:** Actual UI discovery. Overflow detection. Text clipping. Unexpected overlap. Raycast blocking. Unreachable controls. Canvas and layout validation. Screenshot capture. Baseline comparison. Configurable intentional exceptions.
- **Actual path:** Canvas discovery, AABB overlap/overflow, TMP ForceMeshUpdate, nút ảnh PlayMode. `Inspect, Viewport, ScreenCapture.CaptureScreenshot`. [Package/Editor/Diagnostics.cs:70-137](../../Package/Editor/Diagnostics.cs#L70); [Package/Editor/Dashboard.cs:119-126](../../Package/Editor/Dashboard.cs#L119)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:15-56; Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs:9-21. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Text clipping chỉ dựa TMP và thiếu fixture overflow thực. Không raycast blocker, reachability, baseline hoặc exceptions. Nút capture chưa có PNG xác minh.
- **Hành động:** Thêm graphics fixture, baseline theo viewport và kiểm hit-test/ánh xạ lỗi tới object.
- **Traceability:** M14.01–M14.10. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M15 — Physics Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** 2D and 3D physics. Collision. Trigger. Collider validation. Rigidbody validation. Invalid transforms. Out-of-bounds detection.
- **Actual path:** Không có tester Physics 2D/3D. `Chỉ có fixture UI`. [Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs:9-21](../../Sandbox/Assets/Tests/EditMode/FixtureScanTests.cs#L9); [Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs:12-36](../../Sandbox/Assets/Tests/PlayMode/FixtureInteractionTests.cs#L12)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu toàn bộ collision, trigger, collider/rigidbody, bounds và transforms.
- **Hành động:** Tạo fixture 2D/3D, cố định time step và rule bounds.
- **Traceability:** M15.01–M15.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M16 — Economy Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Balance validation. Earn and spend. Duplicate transactions. Negative balances. Overflow. Invalid rewards. Game-specific economy assertions.
- **Actual path:** Không có adapter kinh tế hay ledger tester. `IQaService chỉ là hợp đồng reset`. [Package/Runtime/RuntimeProbe.cs:8-13](../../Package/Runtime/RuntimeProbe.cs#L8)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu balance, earn/spend, idempotency/reward và overflow.
- **Hành động:** Thêm ledger fixture dùng dữ liệu QA có idempotency và assertions.
- **Traceability:** M16.01–M16.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M17 — Save Data Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Save and load. Serialization. Corrupted data. Data migration. Interrupted operations. Temporary storage. Production data isolation.
- **Actual path:** Không có adapter save/load của game. `Temp directory của unit test, ngoài runtime tester`. [Tools/Python/tests/test_qa.py:18-22](../../Tools/Python/tests/test_qa.py#L18); [Tools/Python/qa/apple.py:62-105](../../Tools/Python/qa/apple.py#L62)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu corruption/migration/interruption/isolated storage cho game.
- **Hành động:** Thêm disposable storage adapter và migration matrix.
- **Traceability:** M17.01–M17.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M18 — Performance Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-P, PERF).

- **Yêu cầu:** Actual FPS measurements where available. Frame time. CPU timing. GPU timing. GC allocations. Rendering metrics. Loading time. Performance baselines. Regression comparison.
- **Actual path:** Đo Time.unscaledDeltaTime thật của Editor, tính mean và worst. `RuntimeProbe.Sample`. [Package/Runtime/RuntimeProbe.cs:20-44](../../Package/Runtime/RuntimeProbe.cs#L20); [Package/Tests/PlayMode/RuntimeTests.cs:13-36](../../Package/Tests/PlayMode/RuntimeTests.cs#L13); [Package/Editor/Dashboard.cs:117-118](../../Package/Editor/Dashboard.cs#L117)
- **Test và kết quả:** Package/Tests/PlayMode/RuntimeTests.cs:13-36. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Không báo FPS riêng, CPU/GPU, GC, rendering/loading, percentiles hay regression. Headless khác game/render/device.
- **Hành động:** Thêm profiler counters theo capability và baseline performance per device/config.
- **Traceability:** M18.01–M18.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M19 — Memory Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-P, PERF).

- **Yêu cầu:** Actual memory measurements where available. Object counts. Repeated operation testing. Memory growth detection. Sampling. Baselines.
- **Actual path:** Editor memory counter và peak của 120 khung hình, trạng thái `memoryCounterAvailable`. `ProfilerRecorder, RuntimeProbe.Sample`. [Package/Runtime/RuntimeProbe.cs:20-44](../../Package/Runtime/RuntimeProbe.cs#L20); [Package/Editor/Dashboard.cs:117-118](../../Package/Editor/Dashboard.cs#L117); [Package/Tests/PlayMode/RuntimeTests.cs:13-36](../../Package/Tests/PlayMode/RuntimeTests.cs#L13)
- **Test và kết quả:** Package/Tests/PlayMode/RuntimeTests.cs:13-36; runtime sample JSON. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Tests không assert ngưỡng hoặc tăng trưởng. Không object counts, series, baseline và leak detection.
- **Hành động:** Thêm warmup, series/repeated operations, growth threshold và positive/negative fixture.
- **Traceability:** M19.01–M19.06. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M20 — Stress and Soak Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-P).

- **Yêu cầu:** Repeated scenarios. Configurable duration. Resource limits. Timeout. Cancellation. Hang detection. Partial reports.
- **Actual path:** Lặp action mỗi frame, có số frame truyền vào. CLI có timeout tổng tiến trình. `RuntimeProbe.Sample; Python process timeout`. [Package/Runtime/RuntimeProbe.cs:27-44](../../Package/Runtime/RuntimeProbe.cs#L27); [Package/Tests/PlayMode/RuntimeTests.cs:13-36](../../Package/Tests/PlayMode/RuntimeTests.cs#L13); [Tools/Python/qa/unity.py:28-32](../../Tools/Python/qa/unity.py#L28)
- **Test và kết quả:** Package/Tests/PlayMode/RuntimeTests.cs:13-36. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu duration độc lập FPS, resource bounds, cancellation, hang watchdog và checkpoint partial.
- **Hành động:** Runner soak với deadline/cancel và ghi partial evidence.
- **Traceability:** M20.01–M20.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M21 — Lifecycle Tester

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-P).

- **Yêu cầu:** Pause. Resume. Background. Foreground. Focus. Low memory simulation. Interrupted gameplay. State restoration.
- **Actual path:** Gọi IQaLifecycle focus/pause theo thứ tự synthetic đã assert. `RuntimeProbe.SimulateLifecycle`. [Package/Runtime/RuntimeProbe.cs:14-17,47-51](../../Package/Runtime/RuntimeProbe.cs#L14); [Package/Tests/PlayMode/RuntimeTests.cs:38-53](../../Package/Tests/PlayMode/RuntimeTests.cs#L38)
- **Test và kết quả:** Package/Tests/PlayMode/RuntimeTests.cs:38-53 · LifecycleTransitionsInvokeTheSandboxContractInOrder. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu event do OS, low-memory, interrupt gameplay và kiểm state restored.
- **Hành động:** Thêm PlayMode recovery và instrumentation OS lifecycle riêng.
- **Traceability:** M21.01–M21.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M22 — Network Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Latency. Packet loss. Jitter. Offline mode. Timeout. Reconnection. Invalid responses. Duplicate responses. Transport-specific adapters.
- **Actual path:** Không có network tester, impairment injection hoặc transport adapter. `IQaService không định nghĩa transport`. [Package/Runtime/RuntimeProbe.cs:8-13](../../Package/Runtime/RuntimeProbe.cs#L8)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu toàn bộ latency/loss/jitter/offline/timeout/reconnection/payload cases.
- **Hành động:** Tạo offline transport adapter với fault scenarios có seed.
- **Traceability:** M22.01–M22.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M23 — Multiplayer Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Multi-client execution or appropriate adapter support. Matchmaking. Join and leave. Reconnect. Synchronization. Match results. Host migration where applicable.
- **Actual path:** Không có mô-đun client/host. `Không có multiplayer orchestrator`. [Package/Runtime/RuntimeProbe.cs:8-13](../../Package/Runtime/RuntimeProbe.cs#L8)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu matchmaking, join/leave, sync, disconnect và migration.
- **Hành động:** Thêm adapter local multi-client và kịch bản reconnect deterministic.
- **Traceability:** M23.01–M23.07. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M24 — Advertisement Tester

**Implementation:** PLACEHOLDER. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Mock Ads. App Open Ads. Interstitial. Rewarded Ads. Banner. No fill. Timeout. Failed display. Duplicate reward prevention. Frequency caps. Remove Ads entitlement. Native test-mode workflow.
- **Actual path:** Contract chung và guard chống chạy production ads là scaffolding. `IQaService; plist yêu cầu ads disabled`. [Package/Runtime/RuntimeProbe.cs:8-13](../../Package/Runtime/RuntimeProbe.cs#L8); [Tools/Python/qa/apple.py:69-75](../../Tools/Python/qa/apple.py#L69)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu mock ad cụ thể, format matrix, no fill, reward dedupe, cap/remove ads và native test ads.
- **Hành động:** Thêm fake Ads provider và test-mode adapter có explicit opt-in QA.
- **Traceability:** M24.01–M24.12. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M25 — IAP Tester

**Implementation:** PARTIAL. **Validation:** BLOCKED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E3 (PY, X-WIN).

- **Yêu cầu:** Mock IAP. Success. Failure. Cancel. Pending. Duplicate receipts. Restore. Subscription. Entitlement validation. Official sandbox workflow.
- **Actual path:** Guard environment commerce và adapter generic nhận .xctestrun có hỗ trợ luồng bên ngoài. `simulator_smoke, outcome của commerce`. [Tools/Python/qa/apple.py:69-105](../../Tools/Python/qa/apple.py#L69); [Tools/Python/qa/matrix.py:13,79-89](../../Tools/Python/qa/matrix.py#L13)
- **Test và kết quả:** Tools/Python/tests/test_qa.py:94-100 thử evidence environment, không gọi StoreKit. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Chưa có mock, sandbox StoreKit test plan/scenarios hoặc kiểm receipt/entitlement. Metadata tự khai.
- **Hành động:** Thêm StoreKit test plan và mock transaction lifecycle, kiểm entitlement/duplicate receipts.
- **Traceability:** M25.01–M25.10. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M26 — Analytics and Remote Config Tester

**Implementation:** NOT_STARTED. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1 (—).

- **Yêu cầu:** Event validation. Parameter validation. Duplicate events. Missing events. Mock collectors. Configuration defaults. Fetch failures. Offline fallback.
- **Actual path:** Không có collector/remote config runner. `Contract chung và danh mục test IDs`. [Package/Runtime/RuntimeProbe.cs:8-13](../../Package/Runtime/RuntimeProbe.cs#L8); [Tools/Python/qa/catalog.py:23-45](../../Tools/Python/qa/catalog.py#L23)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu toàn bộ event schema, duplicates, defaults, fetch errors và offline assertions.
- **Hành động:** Thêm collector in-memory và provider mock với fixtures.
- **Traceability:** M26.01–M26.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M27 — Security Validator

**Implementation:** PARTIAL. **Validation:** PASS cho phạm vi được nêu. **Severity:** P0. **Evidence:** E1+E3+E4 (U-E, PY, ISO).

- **Yêu cầu:** Secret detection. Test endpoint detection. QA leakage detection. Invalid entitlement checks. Unsafe debug features. Economy security checks.
- **Actual path:** Quét marker QA qua đường dẫn, metadata Apple và kiểm release symbol. `IsQaPath; Artifact; inspect_members`. [Package/Editor/ReleaseValidation.cs:39-94](../../Package/Editor/ReleaseValidation.cs#L39); [Tools/Python/qa/artifact.py:56-84](../../Tools/Python/qa/artifact.py#L56)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:59-70, Tools/Python/tests/test_qa.py:128-148; Sandbox/Assets/Editor/ReleaseProof.cs:16-75. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu binary/content scans, secrets, endpoint, entitlements policy, debug tools và economy. Rủi ro false negative.
- **Hành động:** Định nghĩa QA marker signed, scan nội dung và entitlement policy có allowlist.
- **Traceability:** M27.01–M27.06. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M28 — Localization Tester

**Implementation:** PARTIAL. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P1. **Evidence:** E1+E4 (U-E liên quan).

- **Yêu cầu:** Missing translations. Missing keys. Missing glyphs. Font fallback. Text overflow. CJK characters. RTL where applicable. Pseudo-localization. Multi-screen localization.
- **Actual path:** Có nhánh TMP text overflow và font null. `Inspect; Viewport/TMP`. [Package/Editor/Diagnostics.cs:88-89,129-132](../../Package/Editor/Diagnostics.cs#L88)
- **Test và kết quả:** Package/Tests/EditMode/DiagnosticsTests.cs:44-56 chỉ font null, không text overflow. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu fixture text overflow, key/glyph/fallback/CJK/RTL/pseudo và locale x viewport.
- **Hành động:** Thêm cảnh font fixture, danh mục language keys và capture theo locale.
- **Traceability:** M28.01–M28.09. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M29 — Accessibility and Audio Tester

**Implementation:** PLACEHOLDER. **Validation:** NOT_TESTED cho phạm vi được nêu. **Severity:** P2. **Evidence:** E1 (—).

- **Yêu cầu:** Touch target size. Text size. Contrast estimation. Navigation. Audio configuration. Audio restoration. Missing audio references. Manual assessment classification.
- **Actual path:** Gợi ý manual cho VoiceOver, chưa có bộ kiểm accessibility/audio chuyên biệt. `Quét object refs chung và phân loại VoiceOver manual`. [Package/Editor/Diagnostics.cs:84-90](../../Package/Editor/Diagnostics.cs#L84); [Tools/Python/qa/matrix.py:79-89](../../Tools/Python/qa/matrix.py#L79)
- **Test và kết quả:** Không có. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Thiếu touch/text size, contrast, navigation, audio restoration, config và audio refs bắt buộc.
- **Hành động:** Thêm rule đo trên Canvas, audio assertions và manual evidence checklist.
- **Traceability:** M29.01–M29.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)

## M30 — Regression and Release Gate

**Implementation:** INCORRECT. **Validation:** FAIL cho phạm vi được nêu. **Severity:** P0. **Evidence:** E1+E3+E4 (PY, AUD-GATE, ISO).

- **Yêu cầu:** Aggregate actual results. Severity classification. Mandatory test tracking. Missing coverage tracking. Release blocking. Build identity tracking. Authorized waivers. Production isolation validation.
- **Actual path:** Gate CLI tính version/build evidence và thường chặn thiếu. Unity tổng hợp marker inputs + folder. SHA-256 artifact ở CLI Apple. `create_report, evidence_index, release_gate, UI.OnGUI`. [Tools/Python/qa/matrix.py:59-89,164-226](../../Tools/Python/qa/matrix.py#L59); [Package/Editor/Dashboard.cs:153-164](../../Package/Editor/Dashboard.cs#L153); [Tools/Python/qa/artifact.py:11-40](../../Tools/Python/qa/artifact.py#L11)
- **Test và kết quả:** Tools/Python/tests/test_qa.py:55-105 cộng probe offline AUD-GATE. Xem ID bằng chứng trong [Execution Evidence](EXECUTION_EVIDENCE.md).
- **Khoảng trống/khiếm khuyết:** Phép thử offline `NOT_APPLICABLE` vô quyền cho test khai là mandatory tạo PASS. File text và timestamp tùy ý được nhận là proof. Unity Gate không buộc artifact đúng build hoặc baseline/case bắt buộc.
- **Hành động:** Gate fail-closed dựa danh mục bắt buộc và envelope provenance, waiver được duyệt, suite scope và audit log.
- **Traceability:** M30.01–M30.08. [CSV theo tiêu chí](REQUIREMENTS_TRACEABILITY_MATRIX.csv)


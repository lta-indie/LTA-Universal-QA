# Device coverage audit

**CAT · E2** ghi nhận hai bản Apple catalog cùng SHA-256, 349 bản ghi định danh và 20 preset geometric Editor. **U-E · E4** chạy một fixture hình học với button và hai vùng hinge. **ADB · E4** chạy ADB và trả danh sách rỗng. **X-WIN · E3** xác nhận CLI báo BLOCKED trên Windows. L0 là catalog, L1 static compatibility, L2 synthetic Unity simulation, L3 native emulator/simulator, L4 hardware, L5 production telemetry. Các preset cho thấy khả năng chạy hình học L2. Chạy theo từng model hoặc category, L3, L4 và L5 đều chưa được xác minh. [Execution Evidence](EXECUTION_EVIDENCE.md)

## Apple

Các dòng dưới có provenance định danh L0 khi cột Imported khác 0. CLI có static OS matrix theo profile/artifact, thiếu mapping chính xác model/OS và device capabilities. Tất cả dòng đều thiếu runtime resize, input test, physical run và native dedicated suite. Cột tuyến native mô tả target/công cụ tiềm năng theo Apple. Repo hiện có runner simctl chung, nhận test product bên ngoài. Host audit `BLOCKED` cho native. [Apple model identification](https://support.apple.com/en-us/108044) · [Apple Xcode destinations](https://developer.apple.com/documentation/Xcode/running-your-app-on-simulated-or-physical-devices) · [Catalog source](../../Package/DeviceProfiles/apple-devices.json)

| Category | Imported L0 | Synthetic UI có thể chạy | Dynamic resize / Input | Tuyến native, chưa chạy | Physical / Dedicated suite | Spec, L1, khoảng trống |
|---|---|---|---|---|---|---|
| All supported iPhone generations | 55 iPhone records trên 9 nhóm; chưa map supported theo app | Compact / Dynamic Island chung | — / — | iOS | — / — | Dải OS và thế hệ tương thích theo game chưa chứng nhận |
| Legacy supported iPhones | 16 Legacy iPhone | Compact chung | — / — | iOS, tùy runtime | — / — | Cần min OS và hỗ trợ SDK thật cho các mẫu đã khai |
| iPhone SE | 3 | Compact chung | — / — | iOS | — / — | Chưa map độ phân giải/OS từng SE |
| iPhone Mini | 2 | Compact chung | — / — | iOS | — / — | Chưa map 12/13 mini theo runtime |
| Standard iPhone | 7 | Compact / Dynamic Island chung | — / — | iOS | — / — | Chưa join model với simulator cụ thể |
| iPhone Plus | 7 | — | — / — | iOS | — / — | Thiếu layout và spec chính xác từng Plus |
| iPhone Pro | 8 | Dynamic Island chung | — / — | iOS | — / — | Thiếu spec/OS theo model và ProMotion |
| iPhone Pro Max | 8 | Dynamic Island chung | — / — | iOS | — / — | Thiếu spec/OS theo model và GPU/runtime |
| iPhone Air | 1 | Dynamic Island chung | — / — | iOS | — / — | Catalog có diagonal 6,5 inch và source; thiếu màn hình/API/runtime evidence |
| iPhone e-series | 2 | Compact chung | — / — | iOS | — / — | Thiếu profile theo model và OS range |
| iPhone Duo / official foldable | 1 · A3447, A3719, A3721, A3720 | Duo outer 375×812, inner 800×960 | — / — | Device Hub Xcode 27.1; không có runner posture | — / — | Identification và 5,4/7,6 inch có nguồn; fixture sizes không phải specs; chưa chạy native |
| Future Apple foldables | 0 | — | — / — | — | — / — | Chưa có thiết bị hoặc target chính thức trong phạm vi đã xác minh |
| iPod Touch | 8 | — | — / — | iOS, tùy runtime | — / — | Thiếu OS/hardware compatibility theo version |
| iPad | 11 | Tablet viewport dùng chung | — / — | iPadOS | — / — | Thiếu Variant/OS matrix verified và multitasking |
| iPad Mini | 8 | Tablet viewport dùng chung | — / — | iPadOS | — / — | Thiếu size classes và Model-specific orientation |
| iPad Air | 11 | Tablet viewport dùng chung | — / — | iPadOS | — / — | Thiếu multi-window và external display |
| iPad Pro | 16 | Tablet viewport dùng chung | — / — | iPadOS | — / — | Thiếu graphics/refresh và external display |
| Apple Watch | 70 records; không phải 70 đời | — | — / — | watchOS target riêng | — / — | Thiếu native companion/standalone watchOS test target |
| Apple Watch SE | 6 | — | — / — | watchOS target riêng | — / — | Thiếu watchOS exact OS và display validation |
| Apple Watch Ultra | 5 | — | — / — | watchOS target riêng | — / — | Thiếu watchOS target và hardware metrics |
| Apple TV | 6 (HD 1 + 4K 5) | TV 16:9 dùng chung, không ánh xạ | — / — | tvOS target | — / — | Thiếu remote/focus, native tvOS smoke |
| Apple Vision Pro | 2 | — | — / — | visionOS target | — / — | Thiếu spatial input, native target và performance |
| Compatible Apple Silicon Macs | 151 Mac records trước lọc Apple Silicon/app | — | — / — | macOS local test, không dùng iOS simulator thay thế | — / — | Thiếu Apple Silicon/OS filter và chạy macOS thực |

**iPhone Duo.** Tài liệu Apple theo vùng xác minh mẫu và thông tin outer/inner. Apple Developer công bố iPhone Duo simulator và posture controls trong Device Hub với Xcode 27.1. Repo giữ riêng model record và hai preset bố cục. Các cỡ preset/inset chưa được hiệu chuẩn theo thông số máy. Generic simctl runner của repo chưa đổi posture. Đóng, mở và gập một phần là `MANUAL_REQUIRED` trong Device Hub trên môi trường phù hợp. Audit này `BLOCKED`. [Apple model identification](https://support.apple.com/en-in/108044) · [Apple iPhone Duo preparation](https://developer.apple.com/iphone-duo/prepare/) · [Apple Device Hub](https://developer.apple.com/documentation/xcode/interacting-with-your-app-in-device-hub)

**Apple Watch.** Catalog, suite key watchOS và deployment target riêng được phân loại đúng. Cần native watchOS app/test targets và appropriate paired destination nếu áp dụng. iOS Unity Player không cung cấp evidence cho watchOS. [Apple run destinations](https://developer.apple.com/documentation/Xcode/running-your-app-on-simulated-or-physical-devices)

## Android

Mỗi dòng dưới có **0 imported model profiles**, chưa có verified hardware specs, static compatibility L1, native execution, input hoặc dedicated suite. ADB inventory là bằng chứng công cụ dùng chung. Emulator binary thiếu nên source gọi `-list-avds` chưa được xác minh. [Viewport presets](../../Package/DeviceProfiles/viewports.json) · [ADB adapter](../../Tools/Python/qa/android.py#L8)

| Category | Imported / Specs / L1 | Synthetic UI có thể chạy | Dynamic resize / Input | Emulator / Physical / Suite | Evidence và khoảng trống |
|---|---|---|---|---|---|
| Standard smartphones | 0 / — / — | Android phone portrait | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu model spec, min/target SDK và runtime |
| Low-end smartphones | 0 / — / — | Android Go compact phone dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu phân loại RAM/GPU và low-memory run |
| Android Go | 0 / — / — | Android Go compact phone | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu Android Go system image/physical và đo tài nguyên |
| Mid-range smartphones | 0 / — / — | Android phone portrait dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu nhóm model/SoC và graphics |
| Flagship smartphones | 0 / — / — | Android phone portrait dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu high refresh/API/device |
| Gaming smartphones | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu SoC/thermal/refresh/touch input |
| Rugged smartphones | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu OEM controls/aspect/hardware |
| Android tablets | 0 / — / — | Android tablet window | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu multi-window hoặc landscape runtime |
| Gaming tablets | 0 / — / — | Android tablet window dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu graphics, focus, controller và thermal |
| Book-style foldables | 0 / — / — | fold unfolded + cover | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu WindowManager posture transitions và continuity |
| Clamshell foldables | 0 / — / — | flip tabletop + cover | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu flex posture, cover touch và transition |
| Tri-Fold | 0 / — / — | tri-fold / multi-fold unfolded | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu exact panel geometry và chuyển tư thế thật |
| Multi-Fold | 0 / — / — | tri-fold / multi-fold unfolded | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu chuyển trạng thái per fold |
| Multi-hinge devices | 0 / — / — | tri-fold preset có 2 occlusion rect | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Generic double-hinge E4, không per-device test |
| Dual Screen | 0 / — / — | dual screen có gap | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu display mapping/input routing native |
| Rollable devices | 0 / — / — | rollable compact + expanded | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Hai clone độc lập, thiếu resize khi mở rộng |
| Expandable displays | 0 / — / — | rollable preset dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu resize transitions và camera/input remap |
| Cover screens | 0 / — / — | fold / flip cover | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu native display ID, controls và activation |
| Android gaming handhelds | 0 / — / — | handheld landscape | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu gamepad, performance, device image |
| Android TV | 0 / — / — | TV / TV Box overscan | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu TV target, focus, D-pad/remote |
| Google TV | 0 / — / — | TV / TV Box dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu launcher/remote/GMS variant |
| Android TV Box | 0 / — / — | TV / TV Box overscan | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu OEM image và remote/input compatibility |
| Android projectors | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu overscan/EDID/OEM test |
| Android smart monitors | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu windowing/remote/OEM profiles |
| Android Mini PCs | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu architecture, display và keyboard |
| Chromebook | 0 / — / — | Chromebook window | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu ChromeOS native compatibility, mouse/keyboard/resizing |
| Google Play Games on PC | 0 / — / — | Google Play Games on PC window | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu product runtime/install/input và ABI checks |
| Android Emulator | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. SDK emulator binary thiếu. Có source -list-avds, không boot/install/test |
| Wear OS | 0 / — / — | Wear OS compact overlay | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Chỉ canvas chữ nhật nhỏ. Cần Wear OS native target và round-screen input |
| Android XR | 0 / — / — | Android XR flat panel | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Chỉ canvas phẳng. Cần XR target, spatial tracking và input |
| Android Automotive | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu Automotive target, UX restriction và emulator/device evidence |
| Amazon Fire Tablet | 0 / — / — | Android tablet dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu Fire OS/SDK/non-GMS validation và Amazon target |
| Amazon Fire TV | 0 / — / — | TV / TV Box dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu Fire TV target, remote và Store/service compatibility |
| Devices without GMS | 0 / — / — | Android phone portrait dùng chung | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Tên preset đề cập non-GMS, chưa probe services availability |
| Compatible custom Android distributions | 0 / — / — | — | — / — | — / — / — | E1, L3/L4 NOT_TESTED. Thiếu xác định distribution, features, ABI, store và device evidence |

## Tỷ lệ và orientation

So sánh preset bằng nhân chéo width:height và tỷ lệ đảo (E2). Dashboard nhận kích thước nguyên tùy chỉnh. Fixture Editor 400×800 kiểm resize clone và không đại diện toàn bộ ratio, orientation hoặc trạng thái. [Dashboard](../../Package/Editor/Dashboard.cs#L67) · [Diagnostics tests](../../Package/Tests/EditMode/DiagnosticsTests.cs#L15)

| Landscape ratio | Preset landscape chính xác | Preset portrait đảo chính xác | Custom integers | Acceptance theo tỷ lệ |
|---|---|---|---|---|
| 1:1 | Wear OS compact overlay | Wear OS compact overlay | Available | NOT_TESTED |
| 5:4 | — | Android rollable expanded | Available | NOT_TESTED |
| 4:3 | — | Android tablet window | Available | NOT_TESTED |
| 3:2 | Android tri-fold / multi-fold unfolded, Android dual screen | — | Available | NOT_TESTED |
| 16:10 | Chromebook window | — | Available | NOT_TESTED |
| 16:9 | Android handheld landscape, Android TV / TV Box, Android XR flat panel, Google Play Games on PC window | — | Available | NOT_TESTED |
| 18:9 | — | Android Go compact phone | Available | NOT_TESTED |
| 18.5:9 | — | — | Available | NOT_TESTED |
| 19:9 | — | — | Available | NOT_TESTED |
| 19.5:9 | — | — | Available | NOT_TESTED |
| 20:9 | — | Android phone portrait, Android rollable compact | Available | NOT_TESTED |
| 21:9 | — | — | Available | NOT_TESTED |
| 22:9 | — | — | Available | NOT_TESTED |
| 23:9 | — | — | Available | NOT_TESTED |
| 24:9 | — | — | Available | NOT_TESTED |
| 32:9 | — | — | Available | NOT_TESTED |
| Arbitrary dimensions | — | — | width/height dương | E4 ở một fixture |

## Multi-screen và foldable deep audit

| Bước | Kết quả | Evidence |
|---|---|---|
| Nạp scene Unity thật | Preview scene scan và additive PlayMode scene load | PASS E4 · U-E, U-P |
| Kích hoạt UI state | Button delegate gọi listener. Thiếu UI state matrix, pointer hit-test và input route | PARTIAL E4 · U-P |
| Thay viewport và rebuild | Resize RectTransform của clone, đổi WorldSpace, ForceRebuildLayoutImmediate | PASS scope clone E4/L2 · U-E |
| Áp safe area / phát hiện button lệch | Rect insets, overflow, overlap và hai hinge exclusion regions | PASS E4/L2 · U-E |
| Text overflow | Có ForceMeshUpdate/isTextOverflowing. NUnit hiện chỉ kiểm font missing | NOT_TESTED E1 · Diagnostics.cs:129–132 |
| Ảnh rendered và baseline | Nút queued Game View PNG có API. D3D11 suite không chạy capture hoặc assert pixel | NOT_TESTED capture E1. U-GL chỉ cho PlayMode thực |
| Resize trong gameplay và phát hiện state sau resize | Mỗi lần clone độc lập, thiếu runtime viewport change, camera, input remap | NOT_STARTED E1 |
| Failure report tái lập | JSON có code, tên UI và detail. Thiếu scene/profile hash, action trace, ảnh | PARTIAL E1/E4 · Dashboard.cs:176–185 |
| Closed, opened, outer, inner, cover, tabletop | Một số geometry preset; chưa có chuỗi posture hoặc từng device run | PARTIAL E1, L2 generic E4 |
| Hinge đơn và nhiều vùng | Rectangle array có hai vùng đã dùng trong Editor test, chưa hiệu chuẩn native | PASS scope geometry E4/L2 |
| Multi-window, rapid transitions, restoration, gameplay continuity | Một số preset window size. Chưa có runtime behavior suite | NOT_STARTED E1 |

## Native Apple

| Nhóm | Đường thực thi | Validation và khoảng trống |
|---|---|---|
| iOS/iPadOS | xcodebuild settings/destinations, simctl list/boot/install/launch; iPadOS tách theo device type | E1, X-WIN BLOCKED. Chưa test multitasking, external display, resize và hardware |
| watchOS/tvOS/visionOS | Xcode suite/runtime/deployment keys, generic app runner | E1 BLOCKED. Thiếu native fixture/test targets theo nền tảng |
| macOS | Đọc app/Contents, config deployment keys, Darwin codesign/lipo | E1 BLOCKED. Chưa chạy player hoặc xác minh Apple Silicon |
| Xcode/SDK/Simulator/discovery | xcodebuild version/showsdks, simctl JSON, devicectl list, settings/destinations | E1 X-WIN. devicectl chỉ discovery |
| XCTest/XCUITest, ảnh và log | test-without-building với .xctestrun, xcresulttool, simctl screenshot/log show | BLOCKED E1. Không có test target. Smoke chưa assert app ready, screenshot file, log success hoặc nonzero tests |
| Info.plist, framework, privacy manifests | Đọc metadata và plist syntax, unit test IPA marker | E1/E3 fixture. Thiếu policy/required manifest checks và signed artifact |
| Entitlements/signing/provisioning | Darwin codesign verify/extract, lipo, policy MANUAL_REQUIRED | E1 BLOCKED. Thiếu policy validator và distribution proof |
| Metal, IL2CPP/AOT, stripping | Evidence keys MANUAL_REQUIRED | NOT_TESTED E1 |
| Sign in with Apple, Game Center, StoreKit/IAP, ATT, iCloud, push, native audio/lifecycle | Test IDs và sandbox environment guard. Lifecycle C# có test synthetic | E1/E3 guard. Thiếu native suite và kết quả thực |
| External display, iPad multitasking, Duo posture | Manual evidence keys, geometry ở Editor | NOT_TESTED E1. Device Hub workflow riêng |

[Apple CLI reference](https://developer.apple.com/documentation/xcode/xcode-command-line-tool-reference) · [Apple runner](../../Tools/Python/qa/apple.py#L27) · [Artifact inspector](../../Tools/Python/qa/artifact.py#L44) · [Evidence keys](../../Tools/Python/qa/catalog.py#L19)

## Native Android

| Nhóm | Hiện trạng | Validation |
|---|---|---|
| Device Catalog, API levels, minSdk và targetSdk | Thiếu importer, manifest reader và SDK policy | NOT_STARTED E1 |
| Manifest/permissions/ARM64/ARM32/16 KB/APK/AAB | C# nhận ZIP extensions và quét tên entry. Bộ build tools đã có, repo chưa gọi | PARTIAL archive markers. Artifact native NOT_TESTED |
| ADB, emulator, logcat | Có devices -l, source -list-avds. Thiếu boot/install/launch/logcat | Discovery ADB PASS E4. Emulator BLOCKED |
| Gesture navigation, 3-button, edge-to-edge, cutout, multi-window, fold | Rect insets/preset geometry. Thiếu WindowManager, OS posture và Android execution | E1, L2 generic E4. Từng native behavior NOT_TESTED |
| Background restrictions, ANR, crash, fresh install, update | Không có native runner | NOT_STARTED E1 |
| GMS và alternative distribution | Preset phone được ghi non-GMS, thiếu probe Play services, sideload/store suite | NOT_STARTED E1 |

Đánh giá 16 KB cần kiểm artifact và thiết bị áp dụng theo Android, gồm native binaries và archive alignment. Android có API lấy trạng thái fold/occlusion qua Jetpack WindowManager để làm tiêu chí nghiệm thu native. [Android page sizes](https://developer.android.com/guide/practices/page-sizes) · [Android foldable WindowManager](https://developer.android.com/codelabs/android-window-manager-dual-screen-foldables)


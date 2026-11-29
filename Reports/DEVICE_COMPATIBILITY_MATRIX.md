# Device compatibility matrix

Imported metadata and platform signals. Compatibility requires execution evidence.

Imported profiles: 349.

| Family | Destination | Execution status |
|---|---|---|
| Android | Phone | NOT_VERIFIED |
| Android | Tablet | NOT_VERIFIED |
| Android | Book foldable | NOT_VERIFIED |
| Android | Flip foldable | NOT_VERIFIED |
| Android | Tri-fold | NOT_VERIFIED |
| Android | Dual screen | NOT_VERIFIED |
| Android | Gaming handheld | NOT_VERIFIED |
| Android | Chromebook | NOT_VERIFIED |
| Android | ChromeOS convertible | NOT_VERIFIED |
| Android | Google Play Games on PC | NOT_VERIFIED |
| Android | Android TV | NOT_VERIFIED |
| Android | Google TV | NOT_VERIFIED |
| Android | Android XR | NOT_VERIFIED |
| Android | Wear OS | NOT_VERIFIED |
| Android | Android Automotive OS | NOT_VERIFIED |
| Android | Android Auto | NOT_VERIFIED |
| Android | External display | NOT_VERIFIED |
| Android | Desktop mode | NOT_VERIFIED |
| Android | Multi-window | NOT_VERIFIED |
| Apple | iPhone | NOT_VERIFIED |
| Apple | iPad | NOT_VERIFIED |
| Apple | iPad multitasking | NOT_VERIFIED |
| Apple | iPad external display | NOT_VERIFIED |
| Apple | iOS app on Mac | NOT_VERIFIED |
| Apple | Apple Silicon Mac | NOT_VERIFIED |
| Apple | Compatible iOS app on visionOS | NOT_VERIFIED |
| Apple | Native visionOS | NOT_VERIFIED |
| Apple | Apple TV | NOT_VERIFIED |
| Apple | Apple Watch | NOT_VERIFIED |
| Native Desktop | Windows | NOT_APPLICABLE |
| Native Desktop | macOS | NOT_APPLICABLE |
| Native Desktop | Linux | NOT_APPLICABLE |
| Native Desktop | Steam Deck | NOT_APPLICABLE |
| Native Desktop | Windows gaming handheld | NOT_APPLICABLE |

## Sources and execution limits

Imported records are metadata. Built-in QA viewport and rendered fixtures carry their own Editor evidence. Native posture, display migration, distribution and compatibility need separate execution tied to a device and build. No source row is promoted from matching screen dimensions.

The Google Play export and Unity Device Simulator schema have parser tests. The Apple import ran against the bundled catalog of 349 sourced model records. The ADB control reported BLOCKED for an unavailable destination. Apple native host signals and physical device validation remain pending.

Google documents the specific Google Play Games on PC feature key. Android tablet and mobile compatibility need separate artifact and device runs. [Google Play Device Catalog](https://support.google.com/googleplay/android-developer/answer/9859371) · [Google Play Games on PC detection](https://developer.android.com/games/playgames/pc-compatibility) · [Unity Device Simulator format](https://docs.unity3d.com/2022.3/Documentation/Manual/device-simulator-adding-a-device.html) · [Apple app on Mac detection](https://developer.apple.com/documentation/foundation/processinfo/isiosapponmac)

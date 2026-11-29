# LTA Universal QA workflow

## Install and integrate

Open the Sandbox with Unity 6000.3.21f1 or use Package Manager's **Add package from disk** in a disposable copy of a Unity project. Select Package/package.json. Enable package tests in the project's Packages/manifest.json through testables, and define LTA_QA_RUNTIME for the QA configuration. Use an ordinary release configuration to exercise the existing build isolation checks. [Package guide](../Package/README.md)

Open **Tools → LTA Universal QA → Dashboard**. The Editor tools include the local scanner, device registry viewer, test execution, performance and visual evidence, SDK inventory and repair preview. The runtime APIs only observe or execute the integrations supplied by the QA fixture. Register a screen navigation and capture adapter per game through IQaScreenScenario. Call QaInputTracker from the input backend actually used by the QA project. Report explicit action bindings and gameplay locks from the app's integration.

## Import device data

Run the following examples from Tools/Python.

~~~powershell
py -3.11 -m qa device-registry --apple data/devices.json --out ../../out/device-registry
py -3.11 -m qa device-registry --google-play devices.csv --unity-device Phone.device --avd config.ini --out ../../out/combined-registry
~~~

Choose a new output directory and repeat source options to combine inputs. An Apple technical specification can be curated into the same devices array shape with its official source URL and known fields. A custom source uses a profiles array and can include screens, orientations, safe area, cutouts and explicit capabilities. Native desktop rows are enabled by --native-desktop. Supply --serial and --sdk to read metadata from an explicitly selected ADB device.

Open device-registry.json in **Open device registry**. Profile viewport checks use Editor simulation. Supplement the matrix with build-specific device results. [Device matrix](../Reports/DEVICE_COMPATIBILITY_MATRIX.md)

## Review repairs and SDKs

In **Preview UI repair**, choose a prefab with an invalid root Canvas Scaler reference resolution. Supply a positive replacement resolution and review the property diff. Create an approved candidate at a new asset path. Read the stored backup, proposal and validation result before reviewing the candidate on the target screen. Add approved overlap pairs as sibling-index paths relative to a selected Canvas. For example, 1/0 is the first child of the Canvas's second child.

Inventory installed SDKs in the Dashboard and inspect compiled native artifacts from Python. Use the Android SDK path already installed with Unity. Supply a real dependency tree with --gradle-tree when available.

~~~powershell
py -3.11 -m qa native-audit Sandbox.apk --sdk '<Android SDK>' --require-abi arm64-v8a --out ../../out/native-audit.json
~~~

For Ads, install the selected SDK only in a QA app and use its supported vendor test modes. Record initialization, test loading and display, callbacks and fallback separately from release distribution. Review actual Remove Ads entitlements in the platform purchase sandbox. [Ads report](../Reports/ADS_COMPATIBILITY_REPORT.md)

## CI and release

Run the local CI entry point in the repository root. Use a new output directory for each run.

~~~powershell
powershell -NoProfile -File Tools/CI/Invoke-Sandbox.ps1 -UnityEditor 'D:/Unity/6000.3.21f1/Editor/Unity.exe' -Output out/ci-local
~~~

Register a licensed Windows self-hosted runner tagged lta-unity, with Python 3.11 and a D3D11 graphics context. Set LTA_UNITY_EDITOR on GitHub or GitLab and launch the manual Windows job from a protected ref. The job uploads evidence for its own run. The CLI uses distinct exit codes for a failure and blocked execution. To enable the optional Android audit job, set LTA_ANDROID_ARTIFACT and LTA_ANDROID_SDK on the runner. To enable the Apple audit job, register a macOS/Xcode runner and set LTA_APPLE_ARTIFACT. Both jobs inspect externally staged candidates. Hosted execution and a signed Apple CI build remain unverified. [GitHub workflow](../.github/workflows/sandbox.yml) · [GitLab pipeline](../.gitlab-ci.yml)

~~~powershell
py -3.11 -m qa release-readiness --repo ../.. --sandbox-run ../../out/ci-local --profile trusted-release.json --evidence executed-checks.json --out ../../out/release-review
~~~

A trusted profile supplies builds keyed by build name. Each build declares artifact, fingerprint, revision, build_id, platform and configuration. Additional mandatory checks can be declared through additional_checks. Supply one reviewed schema-version-one evidence record per check and build. Include the platform and configuration along with the existing identity, raw evidence hashes and approval pin. Physical compatibility requires a physical environment, hardware model and OS. Inspect the JSON/Markdown/HTML output before a release decision. The framework's Windows regression is verified separately from candidate checks.

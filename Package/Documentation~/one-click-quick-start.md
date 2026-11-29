# One-Click QA

## Run the first check

1. Install the package in a Unity 6000.3 QA project with Package Manager. For a local checkout, choose **Add package from disk** and select `Package/package.json`.
2. Open **Tools → LTA → Universal QA Framework**. The existing **Tools → LTA Universal QA → Dashboard** also opens the workflow.
3. Review the detected build target, build profile, scenes, prefabs, packages and native plugin importers. Click **Initialize Project** to save the settings in `ProjectSettings/LtaUniversalQA.json`.
4. Click **Run Full QA**. It scans project scenes and prefabs in the Editor, inventories SDKs and native plugins, simulates the selected viewport profiles for active uGUI canvases, and runs configured test assemblies when available. **Scan Only** runs the project and dependency scans. **Test Selected Devices** reruns Editor viewport simulations for the profiles you select.
5. Click **Review Issues** to filter and navigate findings. Click **Export Reports** to save JSON, a Markdown summary and verified NUnit XML for completed Unity test runs.

The static scans work with the imported package and the project's existing assets. A profile is an Editor simulation. UI Toolkit documents are discoverable in static scans, and rendered UI tests require a runtime fixture.

## Review, repair and retest

**Preview Fixes** opens the prefab repair tool. For a supported invalid root Canvas Scaler, enter a positive reference resolution and review the property change. **Apply Approved Fixes** asks where to save a separate prefab candidate and records its backup, checksums and validation results. Review the candidate in your scene before adopting it. **Retest Failed Cases** reruns failed tests and static findings that need review. For an approved repair in the current run, it checks the candidate and records the source path.

**Cancel** pauses between editor checks or requests cancellation of the active Unity test run. **Resume** continues pending cases and reruns an interrupted test case. **Retry Incomplete Modules** starts a new run for blocked, incomplete or unexecuted cases. If the project asset list or build configuration changes while paused, start a fresh run. Local checkpoints live in `Library/LtaUniversalQA/workflow`.

## Configure extra test coverage

For the package's EditMode tests, add `com.lta.universal-qa` to the top-level `testables` array in `Packages/manifest.json`. To use your own test assembly, find or enter it in **Setup Wizard** and save.

Open **Game Adapter Wizard** to select a scene and a PlayMode test assembly for your game. Enable it on an isolated QA configuration with ads disabled and commerce services in sandbox mode. A test suite can read `QaGameAdapterContext.ScenePath` to load the selected scene and supply its game's navigation, readiness, or gameplay assertions. Enable `LTA_QA_RUNTIME` only for the QA target if you use the runtime helpers, including `IQaScreenScenario` and `VisualRegression`.

An unconfigured module reports `NOT_CONFIGURED`. A module with no relevant assets reports `NOT_APPLICABLE`. Device execution, vendor SDK behavior and store sandbox evidence require separate runs. The workflow exposes these states in its reports.

## Check for production leakage

Switch to the production build profile and use **Validate Production Readiness**. It checks enabled build inputs for QA assets and defines. You can select a Windows player folder or Android APK/AAB with a matching local build receipt to verify its hash and build inputs. The production decision stays `BLOCKED` while candidate-bound release evidence awaits review. Build-time isolation checks continue to run independently of the Dashboard.

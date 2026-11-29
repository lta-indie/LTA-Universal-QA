# Optional Unity Input System adapter

Install the Unity Input System separately and enable it in the Sandbox's Active Input Handling setting. Import the sample only into the QA project. Call `InputSystemSource.Read()` from the QA driver each update and pass the frame to `QaInputTracker.Observe`. Call `QaLegacyInput.TryRead` instead in a Legacy Input Manager project. A project with both backends should choose the input backend it actually uses for gameplay.

The sample observes Input System devices and input activity. Its caller supplies game rules, explicit gameplay locks and action bindings. XR connectivity and XR action coverage are separate. [Unity Input System](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/Devices.html)

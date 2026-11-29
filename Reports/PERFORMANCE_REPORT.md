# Performance evidence

The Editor performance fixture records 120 frame times after warm-up, nearest-rank p95, worst frame and Unity used-memory readings. Comparison requires matching workload and recorded configuration. The phase verified D3D11 runs and a separate headless control. [Phase 14 performance evidence](../out/phase14/verification.json)

Android Activity Manager measured **1,187 ms** for the Sandbox app launch on the Android 15 x86-64 emulator. ADB measured **112,271–112,939 KiB PSS** across foreground and two resume samples. GPU, frame rate, thermal, battery and long-session device limits remain `NOT_VERIFIED`. [Android execution](../out/phase21/android15/emulator.json)

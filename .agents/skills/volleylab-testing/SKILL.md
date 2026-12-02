---
name: volleylab-testing
description: "Automate checks or diagnose failures in VolleyLab VR. Use for C# tests, Godot headless integration, ball physics regressions, simulated tracking and triage between editor and headset."
---

# Tests and diagnostics

- Reuse the project's test runner and build commands. Compile the intended C# project before smoke or scene tests to avoid running a stale assembly. Use `dotnet test` for a compatible existing .NET test project and engine-backed checks for nodes, scenes, physics or native Godot bindings. Select a runner compatible with the pinned engine and SDK only when the project needs one.
- Exercise pure rules with fixed inputs, such as scoring and serve/reset state. Feed synthetic tracking sequences to rules that consume pose data, including gaps, reacquisition and invalid samples. Keep actual XR calls out of desktop unit tests by using the existing input boundary.
- In engine-backed tests, wait for explicit physics ticks and assert observable outcomes. Use tolerances and meaningful time limits for trajectories and bounce. Check missed high-speed contacts and duplicate strike/scoring events where relevant. Keep a controlled initial state and record the physics backend when reproducing a failure.
- Bound headless smoke runs and read the output alongside the exit status. Look for runtime errors even on exit 0. Require assertions and a nonzero exit on failure for behavioral checks. Headless output can establish scene loading and simulation outcomes. Label real rendering, OpenXR initialization and hand-tracking results as device checks.
- During triage capture the first actionable error, reproduction steps, test or scene name, relevant versions, and expected versus observed behavior. Use the smallest failing case. For a headset-only failure, record the build and relevant logs plus the device/OS and tracking mode. Redact unrelated identifiers and secrets before sharing logs.

---
name: volleylab-xr-tracking
description: "Configure or diagnose OpenXR and optical hand tracking in VolleyLab VR. Use for XR startup, tracker poses, joint validity, tracking loss or hand-to-ball input."
---

# OpenXR and hand tracking

- Read the project configuration and the docs for the installed Godot version. Check the active OpenXR runtime, renderer, initialization result and session state before debugging input. Enable XR on the viewport once the intended interface is initialized. Keep the headset camera under `XROrigin3D` and use the origin for changes to the world reference.
- Keep controller actions, optical joint samples and hand-mesh animation distinct. Confirm the tracker paths and C# bindings against the actual engine. Use `XRHandTracker` for joint transforms, validity and available velocity data, and `XRHandModifier3D` when retargeting a compatible hand skeleton. Check the tracking source when the feature requires optical input. An emulated hand from a controller can still return joint data.
- Use an explicit coordinate space and timestamp when sending samples to fixed-step physics. Transform from tracking space to the gameplay space once, applying the project’s XR scale and reference frame consistently. Derive velocity only from consecutive valid samples within the same reference frame. Reset history after tracking loss, recentering or a long gap so reacquisition cannot generate a false ball strike.
- Test left and right separately, occlusion and reacquisition, loss of session focus, and hands/controllers switching if supported. Use simulated pose sequences to check filtering and event logic. Confirm actual joint availability, latency and contact behavior on the target headset.
- For headset configuration, check the matching Quest preset and runtime capabilities alongside project settings. Use [Godot XR setup](https://docs.godotengine.org/en/stable/tutorials/xr/setting_up_xr.html), [hand tracking](https://docs.godotengine.org/en/stable/tutorials/xr/openxr_hand_tracking.html) and [XRHandTracker](https://docs.godotengine.org/en/stable/classes/class_xrhandtracker.html), selecting the project's version.

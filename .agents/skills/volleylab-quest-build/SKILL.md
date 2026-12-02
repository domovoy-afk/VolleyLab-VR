---
name: volleylab-quest-build
description: "Build and verify VolleyLab VR Android APKs for Meta Quest. Use for Godot .NET export presets, SDK/template issues, signing checks and authorized device deployment."
---

# Quest APK export and verification

- Read the existing `project.godot`, `export_presets.cfg` and C# project before changing the toolchain. Verify the exact Godot .NET editor and matching .NET export templates, the SDK in `global.json` if present, and the Android target in the project file. Check Java, Android SDK/NDK and Gradle requirements in the documentation for that Godot release. Treat C# Android export as experimental where the version docs label it so.
- Check the Quest preset name, Android package ID, `arm64-v8a`, XR mode and hand-tracking requirements. Determine from the pinned Godot version and target features whether Gradle and a vendor loader are required. Godot 4.6+ can export to many Android XR devices without the vendor plugin, while vendor-specific features can still depend on it. Keep existing signing material private and use the configured debug or release identity for the requested build.
- Use the selected .NET Godot executable and the existing preset. After import where needed, run `<godot> --headless --path <project> --export-debug "<preset>" "<new-output>.apk"` or the requested release equivalent. Use a fresh output path and review the exit status and diagnostics. Confirm that a new, nonempty APK exists, inspect the package and ABI with Android SDK tools and verify its signature with `apksigner verify --verbose <apk>`. Record the APK path, SHA-256 and build type.
- When device deployment is in scope, use `adb devices -l` and target the intended authorized headset explicitly. Preserve app data. Investigate package or signature conflicts before considering an uninstall. Check launch, OpenXR startup and relevant hand-tracking behavior, and collect focused `logcat` output. Report export, package validation, installation and headset behavior as separate outcomes.
- Sources: [Godot Android export](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_android.html), [Android XR deployment](https://docs.godotengine.org/en/stable/tutorials/xr/deploying_to_android.html), [Android APK verification](https://developer.android.com/tools/apksigner).

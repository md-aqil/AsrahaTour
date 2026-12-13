# AsrahaTour

A VR tour game for Meta Quest 2 built with Unity (Built-in RP, XR Interaction Toolkit, Meta XR Core + Movement SDK).

- Grab the broom to start the guided village tour; fly along waypoints with the full-body tracked character.
- Meta XR Movement SDK v210.0.0 (embedded under `Packages/`) drives the realistic full-body avatar via body tracking.
- Premium VFX: proximity sparkles, attract particles, waypoint shimmer, banking flight, pause menu (Reset/Vignette).

## Open in Unity

- Unity **6000.4.8f1**, Android build target (Quest 2 / Oculus XR Plugin loader).
- `Assets/AsrahaTour/Scenes/AsrahaTour.unity` is the main scene.
- Build with the `AsrahaTour/Build Android APK` editor menu; APK output lands in `Builds/` (git-ignored).

## Notes

- `Packages/com.meta.xr.sdk.core` and `Packages/com.meta.xr.sdk.movement` are embedded packages — the project will not compile without them.
- Body tracking requires the Oculus XR Plugin loader and granting the on-device body-tracking permission on first launch.

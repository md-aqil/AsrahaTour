# Adding a character later — read this first

The previous full-body character (Meta Movement SDK "RealisticCharacter") was invisible on the
Quest 2. Post-mortem found three stacked causes. Any replacement character must avoid them:

1. **Quest 2 body tracking is UPPER BODY ONLY.** The old rig requested `_providedSkeletonType: 1`
   (FullBody) with the AI Motion Synthesizer disabled, so no valid skeleton ever arrived.
   - Use **UpperBody** joint set on Quest 2, and either enable **AI Motion Synthesizer**
     (estimated legs) or check **Hide Lower Body When Upper Body Tracking**.
   - The user must accept the **body-tracking permission prompt** on first launch.

2. **Stale skinned-mesh bounds cause invisibility.** 4 of 6 renderers had
   `Update When Offscreen = 0` with tiny baked AABBs (~0.17 m). Once the skeleton is driven
   anywhere the baked bounds don't cover, Unity frustum-culls the mesh — the character
   disappears even though it exists.
   - For any runtime-animated skinned character: enable **Update When Offscreen** on every
     SkinnedMeshRenderer, or refresh `localBounds` from script each frame.

3. **A broken material can poison the whole frame.** The imported fox's mesh threw
   `GL_INVALID_OPERATION` every frame on Quest GLES3, killing the rendering of everything drawn
   after it (the character among them). The fox is removed; keep third-party meshes on
   proven mobile shaders and check `adb logcat` for GL errors after importing any new model.

Recommendation for the FBX: skip body tracking entirely at first — animate or pose the FBX
to the camera rig (or ride-pose it on the broom), verify it renders on device, then opt into
body tracking with the settings above.

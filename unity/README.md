# Unity Render Profiles, Unity package

Records which render profile a game is really using. It needs Unity 6000.3 and URP 17.3.

## Use

1. Add the package in `Packages/manifest.json`: `"com.trysac.unity-render-profiles": "file:<path to this folder>"`.
2. Put the profile files (`*.json`) in `Assets/Resources/RenderProfiles/`. The build must contain them.
3. Build and start the game. At the start, and after each quality level change, the package:
   - writes `<persistentDataPath>/RenderProfiles/active_profile.json`;
   - writes one log line: `render-profile name=... quality_level=... hdr=... shadows=... post_processing=...`.
4. If your options menu changes a value without changing the quality level, call `RenderProfileRecorder.Record()` after the change.

The package reads the live values and finds the profile that matches them. It does not trust the requested profile.

## Menu

`Tools > Render Profiles` only reads: it lists the profiles with their pending changes, or records the live values.
Use the `unity-render-profiles` command to apply or revert a profile. Close the editor first: an open editor can overwrite the settings files.

## Limits

- URP keeps post-processing on the camera, not in the URP asset. The package can record and check `urp.post_processing` for the main camera; the command cannot apply it.
- A profile value that Unity does not expose at run time cannot be checked. The log names it in a warning.

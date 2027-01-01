# Architecture

One set of sources serves the command and the Unity package (namespace `Trysac.UnityRenderProfiles`). The core lives in `unity/Runtime/Core` and `unity/Editor/Core` and has no UnityEngine reference; `src/Library.csproj` compiles those same files for `net10.0` and adds the command logic. Unity compiles them from source. See [ADR 0003](decisions/0003-one-source-for-command-and-unity-package.md).

## Parts

| Part | Role |
|---|---|
| `Json` | Small JSON reader (size and depth limits) and writer. |
| `ProfileSet`, `Profile` | Loads `*.json` profiles. A profile names its `parent`; child values win; cycles, unknown parents and duplicates are refused with a stable code. |
| `ProfileApplier` | Plans, applies and reverts changes on Unity text YAML assets. |
| `Checksum`, `C2Record` | The C2 `active-render-profile.v1` record and its canonical hash. |
| `RuntimeRecorder`, `IRenderStateSource` | Reads the live state on every call, writes the C2 record and one log line. |
| `Cli` | `list`, `diff`, `apply`, `revert`, `check`. |

## Profile file

```json
{"name":"high","parent":"base","qualityLevel":"High","urpAsset":"Assets/Settings/URP.asset",
 "quality":{"shadows":2},"urp":{"hdr":true}}
```

Flat field names are `quality.<key>` and `urp.<key>`. `qualityLevel` names an existing level in `ProjectSettings/QualitySettings.asset`; apply writes into that level and never adds one. URP keys are written as given, except the aliases `hdr` (`m_SupportsHDR`) and `render_scale` (`m_RenderScale`).

## Apply and revert

`apply` prints the changes and modifies nothing. With `--apply` the previous bytes of every touched file are copied to `.render-profiles/backups/NNNN/` together with their sha256 in `manifest.json`, then only the matching lines change. `revert` verifies each backup against its sha256 and restores the latest backup that was not reverted. Nothing is deleted.

## C2 record and canonical hash

The keys are `name`, `engine`, `platform`, `values`, `values_sha256`, `applied_at` and `source`. `values_sha256` is the SHA-256 of the UTF-8 bytes of the `values` list sorted by `name` (ordinal), as compact JSON with no spaces, entry keys in the order `name`, `value`, non-ASCII characters written as they are, and numbers in invariant culture. Tests pin the exact canonical string for a set with a non-ASCII name. The Unity path is `RenderProfiles/active_profile.json` inside `persistentDataPath`. The schema is in `docs/c2-active-render-profile.v1.schema.json`.

## Check

Exit 0 pass, 1 `profile-mismatch`, 2 usage or configuration, 3 `not_measured` (no record, an empty record, or a value missing from it; this wins over a mismatch).

## Unity side

- `unity/Runtime/LiveRenderState.cs` reads the live `QualitySettings` and the active URP asset.
- `unity/Runtime/RenderProfileRecorder.cs` writes the record and one log line when the game starts and again when the quality level changes.
- `unity/Editor/RenderProfilesMenu.cs` adds `Tools/Render Profiles`.

Post-processing belongs to each camera in URP, so it is recorded but cannot be applied from a profile. HDRP is not supported.

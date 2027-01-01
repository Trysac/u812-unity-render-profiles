# Architecture

A C# library (namespace `Trysac.UnityRenderProfiles`) with no UnityEngine reference. Unity loads it, so the code avoids APIs that exist only in newer .NET. It was only built and tested as `net10.0`; the `netstandard2.1` build was not run.

## Parts

| Part | Role |
|---|---|
| `Json` | Small JSON reader (size and depth limits) and writer. |
| `ProfileSet`, `Profile` | Loads `*.json` profiles. A profile names its `parent`; child values win; cycles, unknown parents and duplicates are refused with a stable code. |
| `ProfileApplier` | Plans, applies and reverts changes on Unity text YAML assets. |
| `Checksum`, `C2Record` | The C2 `active-render-profile.v1` record and its canonical hash. |
| `RuntimeRecorder`, `IRenderStateSource` | Reads the live state again on every call, writes the C2 record and one log line. |
| `Cli` | `list`, `diff`, `apply`, `revert`, `check`. |

## Profile file

```json
{"name":"high","parent":"base","qualityLevel":"High","urpAsset":"Assets/Settings/URP.asset",
 "quality":{"shadows":2},"urp":{"hdr":true}}
```

Flat field names are `quality.<key>` and `urp.<key>`. `qualityLevel` names an existing level in `ProjectSettings/QualitySettings.asset`. Apply writes into that level and never adds one. URP keys are written as given, except the aliases `hdr` (`m_SupportsHDR`) and `render_scale` (`m_RenderScale`). Unity's Quality settings already hold levels per platform and per build profile; profiles map onto those levels and never replace them. Assign platform defaults there.

## Apply and revert

`apply` prints the changes and modifies nothing. With `--apply` the previous bytes of every touched file are copied to `.render-profiles/backups/NNNN/` together with their sha256 in `manifest.json`, then only the matching lines change. `revert` verifies each backup against its sha256 and restores the latest backup that was not reverted. Nothing is deleted. Work on a copy or commit first: a URP asset changed in the editor is the file itself.

## C2 record and canonical hash

The keys are exactly `name`, `engine`, `platform`, `values`, `values_sha256`, `applied_at`, `source` (`docs/c2-active-render-profile.v1.schema.json`). `values_sha256` is the SHA-256 of the UTF-8 bytes of the `values` list sorted by `name` (ordinal), as compact JSON with no spaces, entry keys in the order `name`, `value`, non-ASCII characters written as they are, and numbers in invariant culture (whole numbers without a fraction). Escapes: `\"`, `\\`, `\n`, `\r`, `\t`, `\b`, `\f`, other control characters as `\u00xx`. Tests pin the exact canonical string for a set with a non-ASCII name. The Unity path is `RenderProfiles/active_profile.json` inside `persistentDataPath`.

## Check

Exit 0 pass, 1 `profile-mismatch`, 2 usage or configuration, 3 `not_measured` (no record, an empty record, or a value missing from it; this wins over a mismatch).

## Not included yet

The Unity package (`unity/`, with `.meta` files and assembly definitions), the console project `cli/` and the copy of the schema under `schemas/` are not in this change. The tool was not tested inside Unity.

# Engine evidence, 2027-01-01

- Level: **L2**
- Engine: Unity 6000.3.27f1 with URP 17.3.0
- System: Windows 11
- Tool commit: `1f659bcc`, or the last commit before it for the cases run earlier that day

The level holds only for this engine and version.

| Case | Expected | Observed |
|---|---|---|
| Profile chosen, game built, record written by the running game | record equals the profile, exit 0 | equal, exit 0 |
| Another level forced at start | the check notices, exit 1 | difference reported, exit 1 |
| No record to compare | not measured, exit 3 | exit 3 |
| Apply and then revert | settings files unchanged | same SHA-256 before and after |
| EditMode tests of the package | pass | 4 of 4 |

## Limits

- The raw records were not kept, so this folder holds the results only.
- `post_processing` belongs to each camera: it is recorded, not applied. URP ignores `quality.shadows`.
- Platform defaults are assigned in Unity Quality settings, not by this tool.
- Other Unity versions, other platforms and HDRP were not tested.

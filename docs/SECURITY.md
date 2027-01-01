# Security notes

## Threat model

`Trysac.UnityRenderProfiles` is a library with file I/O limited to the profile directory, the project root and the record file passed by the caller.

Defended:

- **Malformed or hostile JSON**: the reader enforces size and depth limits and throws explicit errors instead of recursing without bound.
- **Inheritance loops**: cycles and unknown parents are refused with stable codes.
- **Accidental edits**: nothing is modified without `--apply`; every touched file is backed up with its sha256 and `revert` verifies that hash before restoring.
- **False passes**: a missing record, an empty record or a missing value yields `not_measured`, never a pass.

Not defended:

- A malicious local user with write access to the project or the backup folder can replace backups; sha256 checks detect corruption, not forgery.
- The tool does not authenticate the C2 record; anyone who can write `active_profile.json` can alter it.
- Symbolic links and concurrent edits in the Unity project are not checked.
- Backups are kept indefinitely; the tool never deletes them.

## Supply chain

The library depends only on the base class library. Packages are pinned with committed lock files, and the gates run vulnerability and secret scanning.

To report a vulnerability, see [SECURITY.md](../SECURITY.md).

# unity-render-profiles

> **Status: L1. This tool has not been tested inside Unity.** The core runs under `dotnet test` only. The real build test is not done until it has run in a Unity test project. The Unity package (`unity/`) and the console project (`cli/`) are not part of this change.

Render profiles for Unity with inheritance, a mapping onto existing quality levels, list, diff, apply and revert, and a C2 record (`active-render-profile.v1`) of the values a build really runs.

Unity Quality settings already hold levels per platform and per build profile. Profiles map onto those levels and never replace them; assign platform defaults there.

## Install

From this repository until a package is published:

```
dotnet add reference path/to/src/Library.csproj
```

## Usage

```csharp
using Trysac.UnityRenderProfiles;

return Cli.Run(args, Console.Out, Console.Error);
```

Commands (exit codes: 0 pass, 1 findings, 2 usage or configuration, 3 not measured):

```
list --profiles DIR
diff A B --profiles DIR
apply NAME --profiles DIR --root PROJECT            # prints changes only
apply NAME --profiles DIR --root PROJECT --apply    # saves sha256 backups, then writes
revert --root PROJECT
check --profiles DIR --expected NAME --record FILE
```

See `docs/ARCHITECTURE.md` for the profile format, the canonical hash and the limits.

## Pitfalls

Changing a URP asset in the editor modifies the file itself, so commit or work on a copy first. In a build the quality level can change by platform or menu; the recorder reads the live state again on each call.

## Out of scope

Choosing the best profile and automatic hardware detection.

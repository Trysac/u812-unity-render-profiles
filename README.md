# unity-render-profiles

> **Level: L2.** Tested on 2027-01-01 with Unity 6000.3.27f1 with URP 17.3.0, on Windows. In a generated project 4 of 4 EditMode tests passed, and a built game wrote its record at start and again after a quality level change. Other Unity versions, other platforms and HDRP were not tested. CI does not run the engine. Cases, results and limits: [evidence/2027-01-01](evidence/2027-01-01/README.md).

Render profiles for Unity with inheritance, a mapping onto existing quality levels, list, diff, apply and revert, and a C2 record (`active-render-profile.v1`) of the values a build really runs.

Unity Quality settings already hold levels per platform and per build profile. Profiles map onto those levels and never replace them; assign platform defaults there.

## Install

The command (needs the .NET 10 SDK):

```
dotnet build cli/Cli.csproj -c Release
cli/bin/Release/net10.0/unity-render-profiles list --profiles path/to/profiles
```

The Unity package: in Package Manager choose *Install package from disk* and select `unity/package.json`. See [unity/README.md](unity/README.md) for where the profiles go and what the built game writes.

The library alone: `dotnet add reference path/to/src/Library.csproj`.

## Usage

```csharp
using Trysac.UnityRenderProfiles;

var set = ProfileSet.Load("profiles");
var high = set.Get("high");
Console.WriteLine(high.Name + " -> " + high.QualityLevel);
foreach (var c in ProfileSet.Diff(set.Get("low"), high))
{
    Console.WriteLine(c.Field + " old=" + c.Old?.Display() + " new=" + c.New?.Display());
}
```

## Commands

Exit codes: 0 pass, 1 findings, 2 usage or configuration, 3 not measured.

```
list --profiles DIR
diff A B --profiles DIR
apply NAME --profiles DIR --root PROJECT            # prints changes only
apply NAME --profiles DIR --root PROJECT --apply    # saves sha256 backups, then writes
revert --root PROJECT
check --profiles DIR --expected NAME --record FILE
```

The `unity-render-profiles` executable in `cli/` runs them through `Trysac.UnityRenderProfiles.Cli.Run(args, stdout, stderr)`.

## Errors and limits

- Profile loading refuses cycles (`inheritance-cycle`), unknown parents, duplicate names and oversized or deeply nested JSON with explicit error codes.
- `apply` without `--apply` modifies no file. `apply --apply` only changes matching lines and copies the previous bytes of each touched file to `.render-profiles/backups/`.
- `revert` verifies each backup against its sha256 before restoring it. Nothing is deleted.
- A missing measurement or an absent C2 record is reported as `not_measured` (exit 3), never as a pass.

## Options

- `--profiles DIR`: directory of `*.json` profiles.
- `--root PROJECT`: Unity project root; paths in output are relative to it.
- `--apply`: write changes instead of printing them.
- `--expected NAME` and `--record FILE`: profile name and C2 record to compare in `check`.

See `docs/ARCHITECTURE.md` for the profile format, the canonical hash and the record fields.

## Pitfalls

Changing a URP asset in the editor modifies the file itself, so commit or work on a copy first. In a build the quality level can change by platform or menu; the recorder reads the live state again on each call.

Security notes are in [docs/SECURITY.md](docs/SECURITY.md).

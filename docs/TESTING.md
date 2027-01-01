# Testing

## Running

```sh
dotnet test Library.sln
```

## Test files

Tests live in `tests/` in the namespace `Trysac.UnityRenderProfiles.Tests`. Each `*Tests.cs` file uses xUnit and starts with `using Xunit;`.

- `ProfileTests.cs`: profile loading, inheritance, cycle and unknown-parent refusal.
- `ApplierTests.cs`: plan, apply with backups, and revert with sha256 verification.
- `C2Tests.cs`: the canonical string with a non-ASCII name, the record schema keys and the hash.
- `CliTests.cs`: the `list`, `diff`, `apply`, `revert` and `check` commands and their exit codes.
- `RecorderTests.cs`: the runtime recorder reading the state again on each call.
- `AcceptanceNamesTests.cs`: checks that the acceptance test names exist.
- `TextTests.cs`, `TextPropertiesTests.cs`: JSON reader and writer, including a seeded randomized round-trip loop.
- `TextPropertiesTests.cs`, `TestData.cs`: shared helpers and property-style checks.

## Not covered

The check script does not start Unity. The EditMode tests in `unity/Tests/Editor` run from the Unity Test Runner after adding `com.trysac.unity-render-profiles` to `testables` in the project manifest. The run of 2027-01-01 on Unity 6000.3.27f1 passed 4 of 4, and these steps were done by hand with a built Windows game:

- Start at High: record and log line for `high`; `check --expected high` exits 0 and `--expected low` exits 1.
- Change to Low while running: second log line and a new record for `low`.
- No record: `check` exits 3.
- `apply --apply` changed three lines in two real project files, and `revert` restored the same sha256.

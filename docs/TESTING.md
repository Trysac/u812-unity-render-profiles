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

There are no tests inside Unity. The `netstandard2.1` build is not compiled by the test run.

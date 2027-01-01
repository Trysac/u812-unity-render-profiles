# 0003. One source for the command and the Unity package

- Status: accepted
- Date: 2027-01-01

## Context

The profile rules are needed in two places: a command that runs without Unity, and a package that Unity compiles. A prebuilt DLL in the package would have to be rebuilt and committed on every change, and two copies of the code would drift apart.

## Decision

The core sources live inside the Unity package, in `unity/Runtime/Core` and `unity/Editor/Core`. `src/Library.csproj` compiles those files by path. They use only APIs and language features that Unity 6000.3 accepts, and no UnityEngine type. No binary is committed.

The C2 schema in `docs/` is an exact copy of the shared contract `c2-active-render-profile.v1`, sha256 `8b00fdd82eea7779eea23f6070f87bacb40a10f3be597dfbbdb044ebf915f14e`.

## Consequences

- A core change reaches the command and the package together.
- The check script proves the core on .NET only. A change that Unity cannot compile is found in the Unity Test Runner, not in the check script.

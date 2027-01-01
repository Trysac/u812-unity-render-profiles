# Engine-free core with a text-asset editor and a canonical C2 hash

Status: accepted (generated, pending human review)

## Context

Unity Quality settings hold levels but give no inheritance, diff, revert or proof of the values a build runs. The core must compile without UnityEngine and run under dotnet test, with no dependencies allowed.

## Decision

Implement profiles, a small JSON parser, a line-based editor for Unity text YAML with sha256 backups, the C2 record with a fixed canonical byte form, a recorder behind an IRenderStateSource interface, and a Cli class, all in one library. Apply writes only existing fields of the existing quality level and saves a manifest with sha256 before any change.

## Consequences

The core is testable without Unity and keeps revert byte-exact. Asset editing supports only text-serialized YAML with the expected indentation and fails with a typed error otherwise. The Unity adapter, the console project and the schemas/ copy still have to be added outside this change.

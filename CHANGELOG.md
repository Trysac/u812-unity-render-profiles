# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Add the results of the engine run of 2027-01-01 in `evidence/`, and state the tested level and engine in the README.
- Added the `unity-render-profiles` executable and the Unity package in `unity/`, both built from one set of sources.
- Added render profiles with inheritance and cycle detection, list, diff, apply and revert with sha256 backups, the C2 active-render-profile.v1 record with a canonical hash, a runtime recorder and a `check` command.
- Initial project structure from the factory utility template.

### Fixed

- Write the command line output as UTF-8 on Windows when it is redirected to a file.
- The recorder named the parent profile when a child had the same values for the recorded fields.
- The bundled C2 schema is now an exact copy of the shared contract.

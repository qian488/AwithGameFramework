# Changelog

All notable changes to AwithGameFrame are documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- MIT `LICENSE` and unified package version (`AwithPackageVersion` in `Directory.Build.props`) validated across `.csproj` and UPM `package.json`.
- Standard NuGet packaging metadata (`PackageId`, `PackageLicenseExpression`, `PackageReadmeFile`, `RepositoryUrl`, `snupkg` symbols) and UPM metadata (`license`, `repository`, `keywords`) for `AwithGameFrame.{Core,Data,Gameplay,Networking}` and `AwithGameFrame.Godot`.
- `tools/pack-packages.ps1` and `tools/verify-packages.ps1` to pack NuGet `.nupkg` / `.snupkg`, validate UPM manifests, and verify external consumer compilation and runtime execution outside the framework repository.
- ADR 0004 defining the three-layer open-source packaging and AI-native engineering guardrail roadmap (`AwithGameFrame.Analyzers`, `com.awithgameframe.unity.verification`, and `awith` CLI).
- Multi-group configuration support (`game.json` `configurations`) and Unity `-CleanRelease` (`AWITH_STRIP_VERIFICATION`) verification assembly stripping.

### Changed
- Archived `DeterministicReplay` (`Core`) and `DurableSubmissionSync` (`Networking`) into `PublicAPI.Shipped.txt` for the `0.2.0` contract baseline.
- Enabled `CS1591` XML documentation comment enforcement across all four portable runtime packages and raised `AwithGameFrame.Data` minimum line coverage threshold to `80%`.
- Separated `main` (pure framework, adapters, tools, templates, shared samples) from `dev` (retaining `games/Test` integration playground).

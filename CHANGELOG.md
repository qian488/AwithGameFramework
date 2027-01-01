# Changelog

All notable changes to AwithGameFrame are documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed
- `awith skills init` requires explicit selection. Repeat `--skill <name>` or add `--all-skills` to scripts that previously installed the full bundle.

## [0.2.0] - 2026-12-17

### Added
- MIT `LICENSE` and unified package version (`AwithPackageVersion` in `Directory.Build.props`) validated across `.csproj` and UPM `package.json`.
- Standard NuGet packaging metadata (`PackageId`, `PackageLicenseExpression`, `PackageReadmeFile`, `RepositoryUrl`, `snupkg` symbols) and UPM metadata (`license`, `repository`, `keywords`) for `AwithGameFrame.{Core,Data,Gameplay,Networking}` and `AwithGameFrame.Godot`.
- `tools/pack-packages.ps1`, `tools/verify-packages.ps1`, and `tools/verify-external-dogfood.ps1` to pack NuGet `.nupkg` / `.snupkg`, validate UPM manifests, and verify standalone external game repositories (including real Unity UPM import and `AWITH_STRIP_VERIFICATION` clean release builds).
- `.github/workflows/release.yml` automated release workflow for `v*` Git tags (version alignment gate, full verification, GitHub Release asset publishing, and optional NuGet.org push via `NUGET_API_KEY`).
- ADR 0004 defining the three-layer open-source packaging and AI-native engineering guardrail roadmap (`AwithGameFrame.Analyzers`, `com.awithgameframe.unity.verification`, and `awith` CLI).
- Multi-group configuration support (`game.json` `configurations`) and Unity `-CleanRelease` (`AWITH_STRIP_VERIFICATION`) verification assembly stripping.
- `AwithGameFrame.Analyzers` Roslyn analyzer NuGet package enforcing compile-time architecture guardrails (`AWITH001` Domain purity, `AWITH002` Application/portable engine boundary, `AWITH003` `async void` avoidance, `AWITH004` Domain determinism).
- `AwithGameFrame.Cli` (`awith`) cross-platform .NET Tool providing standalone `check unity-meta`, `check docs`, `check domain`, `check coverage`, `skills list/init`, and `upm list/link` commands for any game repository.
- `com.awithgameframe.unity.verification` standalone zero-runtime-dependency Unity UPM package (`adapters/unity-verification/`) extracted from `adapters/unity/Editor/`, providing visual verification, resource/atlas audit, art import profiles, migration audit, and editor transaction automation without requiring AwithGameFrame runtime packages.
- Embedded portable low-token Agent Skills (`awith-architecture-guardrails`, `awith-unity-verification`, `awith-safe-delivery`, `awith-diagnose-repro`) inside `AwithGameFrame.Cli`, installable into any external repository via `awith skills init --target agents|claude|cursor|codex|all`.
- [External Adoption Guide](docs/getting-started/external-adoption.md) covering three-layer selective adoption, local `file:` UPM dev linking vs pinned Git tags, Unity 2022.3 / Unity 6 CLI & MCP synergy, and `AWITH_STRIP_VERIFICATION` clean releases.

### Changed
- Overhauled root [README.md](README.md) around the three-layer open-source package matrix and 30-second external adoption workflow.
- Slimmed `adapters/unity/Editor/` (`com.awithgameframe.unity`) to only runtime-dependent editor builders while preserving existing `AwithGameFrame.Unity.Editor*` namespaces and `.meta` GUIDs in `com.awithgameframe.unity.verification`.
- Extended `tools/pack-packages.ps1` and `tools/verify-packages.ps1` to pack and externally verify `AwithGameFrame.Analyzers` (confirming compile-time `AWITH001` rejection) and `AwithGameFrame.Cli` (`dotnet tool install`, `check`, `skills init`, and `upm link`).
- Archived `DeterministicReplay` (`Core`) and `DurableSubmissionSync` (`Networking`) into `PublicAPI.Shipped.txt` for the `0.2.0` contract baseline.
- Enabled `CS1591` XML documentation comment enforcement across all four portable runtime packages and raised `AwithGameFrame.Data` minimum line coverage threshold to `80%`.
- Separated `main` (pure framework, adapters, tools, templates, shared samples) from `dev` (retaining `games/Test` integration playground).

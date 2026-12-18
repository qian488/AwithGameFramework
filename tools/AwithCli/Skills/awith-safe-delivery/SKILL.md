---
name: awith-safe-delivery
description: Perform a two-pass spec and architecture review before finishing any game or framework change, separating static/unit checks from real-engine and Player verification evidence.
---

# Safe Delivery & Review Checklist

Before reporting a task done, perform two independent passes: **Spec** and **Standards**.

## 1. Spec Pass (Behavior & Scope)
- Trace every changed entry point from the caller's perspective against the requested outcome.
- Verify failure paths (cancellation, missing assets, invalid input, rollback) are handled explicitly rather than swallowed.
- Flag missing requirements or unrequested scope creep.

## 2. Standards Pass (Anti-Decay)
- **Dependency direction**: Domain has zero engine/IO dependencies; Application stays engine-agnostic; verification code stays isolated in `*.Verification.asmdef` or test assemblies.
- **Asset & metadata safety**: Every new Unity file/folder has a `.meta` file; moved files retain original `.meta` GUIDs; no build logs or `artifacts/` are staged for commit.
- **Determinism & lifecycle**: No stray `async void`, leaked subscriptions, uncancelled tasks, or unseeded `Random`/`DateTime.Now` in Domain logic.

## 3. Honest Verification Reporting
Report each verification tier separately—never claim a static check proves runtime behavior:
1. **Static & lint**: `awith check domain`, `awith check docs`, `awith check unity-meta`, analyzer build (`0 warnings`).
2. **Headless / .NET tests**: Exact `dotnet test` pass/fail counts and `awith check coverage` thresholds.
3. **Real engine / Player**: Exact Unity or Godot version, mode (`batchmode`, `EditMode`, `PlayMode`, `Mono`/`IL2CPP` Player), and artifact/log path. If not run, state explicitly what remains for human or engine verification.

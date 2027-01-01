---
name: awith-architecture-guardrails
description: Resolve a C# game-layer dependency, determinism, or AWITH analyzer diagnostic.
---

# Architecture Guardrails

Keep Domain rules deterministic and BCL-only. Pass time, random seeds and IDs in from the caller. Keep Application free of engine types and let the host own engine objects and effects.

Build or test the affected project with its configured analyzers. Read AWITH diagnostics, including warnings. For `MainThreadDispatcher`, pass asynchronous work to `InvokeTaskAsync`.

Use `awith check domain --path <project-directory>` when auditing source boundaries or changing a Domain project reference. Add `--require-projects` if the audit expects Domain code. Set up analyzers when adopting them.

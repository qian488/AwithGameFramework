---
name: awith-diagnose-repro
description: Reproduce and diagnose build, test, Unity editor, or gameplay failures from the affected entry point before editing code, then lock the fix with a regression test or guardrail.
---

# Reproducible Failure Diagnosis

Never guess a fix from symptoms alone. Reproduce first, isolate root cause, then lock in a regression check.

## Procedure
1. **Reproduce at the narrowest entry point**:
   - Compile / analyzer failure -> run `dotnet build` on the specific `.csproj`.
   - Rule / state failure -> run `dotnet test --filter <TestName>`.
   - Unity import / script / scene failure -> run batchmode or `EditMode`/`PlayMode` filtered to the failing fixture and read the exact compiler/editor log line.
   - Visual / layout failure -> inspect the actual PNG, diff PNG, and JSON assertion report before touching layout code.
2. **Classify the root cause**:
   - Contract/layer leak (fix boundary or add/adjust analyzer rule).
   - Missing `.meta` or duplicate GUID (verify via `awith check unity-meta`).
   - Non-determinism / race / lifecycle leak (reproduce deterministically with injected clock/seed or cancellation token).
   - Engine/platform quirk (isolate in adapter layer, never leak engine workarounds into Domain).
3. **Fix minimally and add a regression barrier**:
   - Add a failing-before / passing-after unit test (or Unity fixture/visual case) covering the exact root cause.
   - Re-run the narrow reproducer first, then run the full repository check (`dotnet test` + `awith check`).

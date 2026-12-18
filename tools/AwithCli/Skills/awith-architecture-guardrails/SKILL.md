---
name: awith-architecture-guardrails
description: Enforce clean-architecture layering, Domain purity, and automated guardrails in C# Unity or Godot game repositories using AwithGameFrame.Analyzers and the awith CLI.
---

# Architecture Guardrails

Keep game logic decoupled from engine APIs so rules remain deterministic, fast to test in `.NET`, and resistant to AI-driven architectural drift.

## Layer Boundaries
- **`*.Domain`**: Pure BCL (`netstandard2.1` / `net8.0`) only. Deterministic calculations, state transitions, and contracts. **Forbidden**: `UnityEngine`, `UnityEditor`, `Godot`, `System.IO`, `System.Net`, `System.Diagnostics.Process`, `DateTime.Now`, `Guid.NewGuid()`, `new Random()`. Pass clock, RNG seed, and IDs explicitly.
- **`*.Application`**: Engine-independent orchestration, use cases, persistence/network coordination. **Forbidden**: `UnityEngine`, `UnityEditor`, `Godot`. Interact with the engine through narrow interfaces.
- **Client (`Unity` / `Godot`)**: Thin engine binding, scenes, assets, input/audio/UI presentation. Never bury core gameplay math in `MonoBehaviour` or `Node` scripts.
- **Server (`.NET`)**: Process hosting, transport, authoritative storage, and deployment infrastructure.

## Compile-Time & CLI Checks
1. Add `<PackageReference Include="AwithGameFrame.Analyzers" Version="0.2.0" PrivateAssets="all" />` to Domain and Application projects.
   - `AWITH001` (Error): Domain purity violation.
   - `AWITH002` (Error): Engine reference inside Application/portable layer.
   - `AWITH003` (Warning): `async void` method (use `async Task` instead).
   - `AWITH004` (Warning): Non-deterministic wall-clock/RNG/GUID call inside Domain.
   - Override layer detection in `.editorconfig` with `awith_architecture_layer = domain | application | portable | none`.
2. Run before handing off any change:
   ```bash
   dotnet test
   awith check domain --path .
   awith check docs --root .
   ```
   For Unity projects also run:
   ```bash
   awith check unity-meta --assets <UnityProject>/Assets
   ```

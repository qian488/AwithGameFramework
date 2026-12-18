---
name: awith-unity-verification
description: Verify Unity projects using com.awithgameframe.unity.verification, Unity batchmode, or Unity 6 CLI/MCP tools for visual regression, resource/atlas audits, scene safety, and clean release builds.
---

# Unity Verification & Editor Workflow

Combine interactive editor tooling with deterministic batch verification instead of relying on ad-hoc manual inspection.

## Tool Synergy (Unity 2022.3 & Unity 6)
- **Interactive authoring & inspection (Unity 6 CLI / Unity MCP / running Editor)**: Use native Unity CLI or an active Unity MCP server for quick hierarchy queries, scene prototyping, and live PlayMode iteration when available.
- **Deterministic CI & regression gates (`com.awithgameframe.unity.verification` + `awith`)**: Use standalone `com.awithgameframe.unity.verification` (zero runtime dependencies) for repeatable batch checks that native MCP does not replace:
  1. **Offscreen visual regression** (`UnityVisualVerification`): uGUI layout assertions (offscreen, overlap, clipping, text overflow, magenta/black-frame detection) + pixel diff against golden PNGs.
  2. **Resource & SpriteAtlas audit** (`UnityResourceAudit`, `UnitySpriteAtlasAudit`): Verify configured asset keys, fallback types, and atlas memberships in batchmode.
  3. **Texture import governance** (`UnityArtImportProfileProcessor`): Preview/apply JSON texture profiles while preserving Sprite slice geometry and sub-asset GUIDs.
  4. **Transactional scene edits & checkpoints** (`EditorAutomation`): Preview `component.set`, execute multi-step `scene.transaction` with rollback, and capture `checkpoint.capture` before risky scene/prefab mutations.
  5. **Metadata integrity**: Always run `awith check unity-meta --assets <AssetsDir>` after creating, moving, or deleting Unity scripts/assets. Never delete or regenerate existing `.meta` GUIDs.

## Clean Release Stripping (`AWITH_STRIP_VERIFICATION`)
- Isolate all smoke tests, visual capture rigs, and debug/evidence harnesses in dedicated `*.Verification.asmdef` assemblies with:
  ```json
  "defineConstraints": ["!AWITH_STRIP_VERIFICATION"]
  ```
- Define `AWITH_STRIP_VERIFICATION` in release player builds and verify zero `*Verification*.dll` files remain in `*_Data/Managed/`.
- During local development, link UPM packages via `awith upm link --manifest <Packages/manifest.json> --framework <FrameworkPath>` (`file:` local source) and switch to pinned Git tags (`--mode git --ref v0.2.0`) before release.

---
name: awith-unity-verification
description: Run real Unity editor or Player checks for scene, UI, resource, or release changes.
---

# Unity Verification

Use the project's Unity version and its existing test or build command. Inspect the running editor for interactive work. In batch mode, verify changed native behavior with the relevant EditMode, PlayMode or Player case.

`com.awithgameframe.unity.verification` offers visual assertions and PNG diffs, resource/atlas audits, texture profiles, and transactional scene edits. Use the checks that exercise the change. Preserve .meta GUIDs and run `awith check unity-meta --assets <AssetsDir>` for added, moved or deleted assets.

For builds using `AWITH_STRIP_VERIFICATION`, isolate verification code in assemblies constrained by `!AWITH_STRIP_VERIFICATION`. Check the Player output for the actual stripped assemblies. Link packages via `awith upm link`; use `--mode git --ref <tag> --verify-tag` when preparing a Git-tag release.

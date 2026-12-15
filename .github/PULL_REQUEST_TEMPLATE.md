## 变更概述

<!-- 说明本次改动的目标、影响范围及解决的问题。 -->

## 模块边界与契约检查

- [ ] 公共包依赖满足 `Gameplay -> Data/Core`、`Data -> Core`、`Networking -> Core`，`Core` 仅使用 BCL
- [ ] `src/` 未引入任何引擎类型（`UnityEngine` / `UnityEditor` / `Godot` / `UniTask`），保持 `netstandard2.1` / `C# 9.0` 兼容
- [ ] 如修改了 `src/` 公共 API，已同步更新对应包的 `PublicApi~/PublicAPI.Unshipped.txt`（或 `PublicAPI.Shipped.txt`）及 XML/README 说明
- [ ] `main` 分支未引入具体游戏工程（如 `games/Test`，验证场保留在 `dev` 分支）
- [ ] 如修改了 Unity 资产或脚本，已保留或补齐对应 `.meta` 与 GUID

## 验证记录

- [ ] `pwsh -File tools/verify.ps1 -CheckFormat -CollectCoverage`（或在本地通过标准验证）
- [ ] 如涉及游戏工作区：`game.ps1 build -Name <Game>` 及对应测试
- [ ] 如涉及真实引擎行为：已附带实际引擎版本与验证结果（未执行引擎测试请注明原因）

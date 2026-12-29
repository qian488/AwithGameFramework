# Test 设计与验收文档索引

按能力领域归类 `games/Test/design/` 下的规格与复跑文档（保持既有子目录路径稳定以兼容历史验证记录链接）。

三条精品 Demo 的当前入口、公开调研及玩家验收路径见 [精品 Demo 试玩与验收](boutique-demo.md)，本轮打磨改造清单见 [精品 Demo 打磨计划](boutique-polish-plan.md)，三类玩法业界迭代方法调研与第 10 轮落地见 [业界迭代调研与落地记录](industry-iteration-notes.md)。

## 通用框架探针与基础架构

| 目录 | 主题 | 入口 |
| --- | --- | --- |
| `showcase-hub/` | 试玩大厅、多场景会话隔离与焦点恢复 | [verification.md](showcase-hub/verification.md) |
| `pvp-framework-validation/` | Rain Pass 帧同步、BBads 状态同步与确定性回放 | [integration.md](pvp-framework-validation/integration.md) · [determinism-replay.md](pvp-framework-validation/determinism-replay.md) · [replay-evidence.md](pvp-framework-validation/replay-evidence.md) |
| `pvp-network-chaos/` | 丢包、抖动、重复乱序与服务端重启故障注入 | [verification.md](pvp-network-chaos/verification.md) |
| `pvp-process-recovery/` | 进程退出、席位恢复窗口与主备存档恢复 | [verification.md](pvp-process-recovery/verification.md) |
| `contract-save-compatibility/` | 版本化存档历史迁移与损坏备份恢复 | [verification.md](contract-save-compatibility/verification.md) |
| `tournament-ui-pipeline/` | DevPanel UI 原型到 Unity uGUI Prefab 流水线 | [verification.md](tournament-ui-pipeline/verification.md) |

## 具体试点玩法（已冻结，历史参考）

| 目录 | 主题 | 入口 |
| --- | --- | --- |
| `trunk-reproduction/` | TrunkDuel (M001/M098) 对局、匹配、主线、幻境、活动与英雄图鉴 | [brief.md](trunk-reproduction/brief.md) · [verification.md](trunk-reproduction/verification.md) |
| `bbads-integration/` & `bbads-framework-validation/` | BBads 背包战斗、纹理/图集管线与资源审计 | [verification.md](bbads-integration/verification.md) |
| `dual-mode-tournament/` | Rain Pass + BBads 双玩法擂台赛 | [verification.md](dual-mode-tournament/verification.md) |
| `rain-pass-local-coop/` | Rain Pass 双人同屏讨伐 | [verification.md](rain-pass-local-coop/verification.md) |
| `expedition/` & `coop-expedition/` | 雨夜远征与双人远征 | [brief.md](expedition/brief.md) · [verification.md](coop-expedition/verification.md) |

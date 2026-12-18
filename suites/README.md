# Layer 4 商业重型扩展套件（`suites/`）

本目录按 [ADR 0005](../docs/architecture/decisions/0005-layer4-commercial-suites.md) 孵化面向中大型商业联机与重度模拟项目的独立可选 **Layer 4 套件**。

## 分层约束

- **严格单向依赖**：`suites/` 仅单向依赖 Layer 1（`src/`）与 Layer 3（`tools/Analyzers`）。`src/`、`adapters/`、`samples/` 与 `tools/` 绝不允许反向引用 `suites/`。
- **独立解决方案与独立门禁**：套件使用独立解决方案 [AwithGameFrame.Suites.sln](AwithGameFrame.Suites.sln) 与独立验证脚本 `tools/verify-suites.ps1`，不进入主基座解决方案 `AwithGameFrame.sln`，确保轻量用户零负担。
- **成熟后可独立拆仓**：若后续接入重型第三方生产中间件（Redis / YARP / Consul / Orleans 等）或需要独立发版节奏，可直接按包迁出为独立仓库，仅将 `ProjectReference` 替换为 `PackageReference`。

## 包含套件

| 套件 | 目标框架 | 定位与职责 | 文档 |
| --- | --- | --- | --- |
| `AwithGameFrame.Simulation` | `.NET Standard 2.1`（NuGet + UPM） | 客户端与权威战斗服共用的确定性 ECS / 固定步长模拟核心（`EntityId`、`SparseSet<T>`、阶段化系统管线、`SimulationCommandBuffer`、`DeterministicRng`、快照/恢复与 SHA-256 分歧校验、`FixedStepSimulationModule`） | [Simulation README](AwithGameFrame.Simulation/README.md) |
| `AwithGameFrame.Server.Cluster` | `.NET 8.0`（仅服务端 NuGet） | 基于标准 .NET 生态抽象的游戏集群拓扑套件（`IClusterRegistry`、`GatewayRouter` + 令牌桶限流、`IDistributedLockProvider` + `PlayerCommandPipeline` + 冷热存储、`TargetedPushDispatcher`、`BattleNodeCoordinator` + `ShardedBattleHostPool` + 幂等结算） | [Server.Cluster README](AwithGameFrame.Server.Cluster/README.md) |

## 本地验证

```powershell
# 完整验证（单向依赖、纯净边界、元数据、格式化、构建、单元与三节点闭环测试）
powershell -File tools/verify-suites.ps1 -CheckFormat
```

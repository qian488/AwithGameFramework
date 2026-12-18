# AwithGameFrame.Server.Cluster（Layer 4B）

面向中大型商业联机项目的**仅 `.NET 8+` 服务端商业集群套件**，依据 [ADR 0005](../../docs/architecture/decisions/0005-layer4-commercial-suites.md) 作为独立可选的 Layer 4 套件孵化。

## 定位与边界

- **仅服务端消费**：面向 `.NET 8.0+`，不提供 Unity `package.json` 或 `.asmdef`，绝不进入客户端包体。
- **单向依赖 Layer 1**：复用 `AwithGameFrame.Core`（`GameHost`、`HostSynchronizationContext`）、`AwithGameFrame.Data` 与 `AwithGameFrame.Networking`；绝不反向污染 `src/`。
- **不自研封闭基础设施**：只定义清晰的游戏集群语义接口与进程内参考实现（用于秒级本地三节点闭环验证）；生产环境对接标准 ASP.NET Core / YARP、Redis、Consul / K8s 等生态组件。

## 模块划分

| 命名空间 | 核心类型 | 职责 |
| --- | --- | --- |
| `Topology` | `ClusterNodeRole`、`ClusterNodeDescriptor`、`IClusterRegistry`、`InMemoryClusterRegistry` | 节点注册、心跳续约、过期摘除与最低负载选点 |
| `Gateway` | `GatewayRouter`、`IGatewayAuthenticator`、`TokenBucketRateLimiter`、`IClusterNodeInvoker` | 统一入口鉴权、令牌桶限流、按路由前缀转发至健康集群节点 |
| `Logic` | `IDistributedLockProvider`、`PlayerCommandPipeline<TState>`、`IHotColdPlayerStore<TState>`、`ISettlementLedger` | 带 Fencing Token 的分布式锁、按玩家串行化变更、冷热存储防脑裂与幂等结算账本 |
| `Presence` | `IPresenceDirectory`、`PlayerSessionRoute`、`TargetedPushDispatcher` | 在线路由登记、连接防误摘除迁移与单调序号定向推送 |
| `Battle` | `ClusterAdmissionToken`、`ShardedBattleHostPool`、`BattleNodeCoordinator` | 绑定目标战斗节点的 HMAC-SHA256 准入令牌、FNV-1a 分片无锁 `GameHost` 宿主池（单房熔断隔离）与集群协调 |

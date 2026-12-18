# ADR 0005：Layer 4 商业重型扩展套件与主仓孵化边界

日期：2026-12-18。状态：已采用（扩展 [ADR 0004](0004-layered-packaging-and-ai-guardrails.md) 的三层标准分包，保持 Layer 1–3 边界不变）。依据见[产品方向](../../product-direction.md)、[路线图](../../roadmap.md)与[商业联机架构对照与启发](../../research/commercial-online-architecture-notes.md)。

## 背景

[ADR 0004](0004-layered-packaging-and-ai-guardrails.md) 确立了“Layer 1 纯 C# 薄内核 + Layer 2 引擎适配 + Layer 3 AI 防腐化护栏”的三层分包形态，能够以极低心智负担与 AI 上下文成本支撑独立游戏、精品 Demo 与中小规模商业项目。

但随着团队同时面向**中大型重度商业联机项目**演进，出现了两类明显超出 Layer 1 轻量基座职责的真实需求：

1. **双端大规模确定性模拟**：当玩法进入同屏百级动态实体、复杂技能/Buff/AI/避障联动与双端帧/状态复算阶段时，常规面向对象状态集合的调度顺序、缓存局部性与 GC 压力开始成为瓶颈，需要纯 C#、引擎无关、客户端与权威战斗服直接共用的确定性 ECS / 固定步长模拟管线。
2. **多节点商业服务端集群拓扑**：当在线规模与业务复杂度超出单进程 `ASP.NET Core + ShardedGameHostPool` 上限时，需要网关鉴权限流路由、按玩家串行化的分布式锁与冷热存储分池、在线会话路由与定向推送、以及战斗服集群注册、开房调度与幂等结算骨架。

如果把这两类重型能力塞进 `src/`（Layer 1），会破坏轻量内核的零负担与按需挑包定位；如果不建立明确落位与契约边界，又容易在具体商业项目中演变成各写一套、难以复用的私有重型框架。

## 决定

在保持 Layer 1–3 绝对纯净的前提下，正式确立 **Layer 4（商业重型扩展套件）**，初期在主仓独立目录 `suites/` 下孵化，使用独立解决方案 [suites/AwithGameFrame.Suites.sln](../../../suites/AwithGameFrame.Suites.sln) 与独立验证脚本 `tools/verify-suites.ps1`；待外部项目验证成熟后，可无缝拆分为独立配套仓库并通过 NuGet / UPM 消费主仓 Layer 1–3。

```mermaid
graph TD
    subgraph Layer4["Layer 4 · 商业重型套件 (suites/, 独立可选)"]
        Sim["AwithGameFrame.Simulation<br/>(netstandard2.1, 双端确定性 ECS)"]
        Cluster["AwithGameFrame.Server.Cluster<br/>(net8.0, 仅服务端集群拓扑)"]
    end

    subgraph Layer1["Layer 1 · 纯 C# 跨引擎薄内核 (src/)"]
        Core["AwithGameFrame.Core"]
        Data["AwithGameFrame.Data"]
        Gameplay["AwithGameFrame.Gameplay"]
        Networking["AwithGameFrame.Networking"]
    end

    Sim --> Core
    Cluster --> Core
    Cluster --> Data
    Cluster --> Networking
```

### 1. Layer 4A：`AwithGameFrame.Simulation`（双端确定性重型模拟套件）

- **目标框架与分发**：`.NET Standard 2.1` / `C# 9.0`，同时提供 `.csproj`（NuGet）与 `noEngineReferences=true` 的 Unity `asmdef`（UPM），由客户端与权威战斗服直接共用唯一 `Runtime/` 源码。
- **核心职责**：代际句柄 `EntityId`、连续紧凑存储 `SparseSet<T>`、阶段化有序系统管线与延迟结构命令缓冲（`SimulationCommandBuffer`）、跨平台确定性随机数（`DeterministicRng`）、状态快照/恢复与 SHA-256 分歧校验（对接 `AwithGameFrame.Core.Replay`），以及面向 `GameHost` 的固定步长桥接模块 `FixedStepSimulationModule`。
- **绝对边界**：**不重写客户端基础框架**。UI（`ViewService`）、场景、资源租约、存档、输入与音频全部继续由 Layer 1 + Layer 2 负责；`AwithGameFrame.Simulation` 仅作为 `GameHost` 中的一个模块或 `IFeatureSessionDriver` 背后的模拟核心挂载。

### 2. Layer 4B：`AwithGameFrame.Server.Cluster`（服务端商业集群套件）

- **目标框架与分发**：仅面向 `.NET 8+` 服务端（NuGet），**绝不引入客户端工程或 UPM 包**。
- **核心职责**：站在标准 .NET 生态之上封装游戏集群语义与可替换接口，并提供进程内参考实现以支持秒级本地闭环测试：
  - **Topology**：节点角色（`Gateway` / `Logic` / `Presence` / `Battle`）、心跳租约、过期摘除与最低负载选点（`IClusterRegistry`）。
  - **Gateway**：令牌鉴权、按 Key 令牌桶限流与路由转发（`GatewayRouter`、`TokenBucketRateLimiter`）。
  - **Logic**：带 Fencing Token 租约的分布式锁（`IDistributedLockProvider`）、按玩家串行化的变更管道（`PlayerCommandPipeline`）、冷热分层存储契约（`IHotColdPlayerStore`）与幂等对局结算账本（`ISettlementLedger`）。
  - **Presence / Push**：在线路由登记、跨网关重连迁移与单调序号定向推送（`IPresenceDirectory`、`TargetedPushDispatcher`）。
  - **BattleNode**：面向集群节点的 HMAC-SHA256 准入令牌（`ClusterAdmissionToken`）、按 `roomId` FNV-1a 分片的无锁单线程 `GameHost` 宿主池（`ShardedBattleHostPool`，含单房异常熔断隔离）与集群协调器（`BattleNodeCoordinator`）。
- **绝对边界**：**不自研封闭底层轮子**。不重写网络底层（如自研 Netty）、不自研 IOC 容器、不绑定特定私有数据库或注册中心；生产环境通过实现上述接口对接 ASP.NET Core / YARP、Redis、Consul / K8s、关系型/文档数据库等标准基础设施。

## 硬约束与分层红线

1. **严格单向依赖**：`suites/` 仅允许单向依赖 `src/`（Layer 1）与 `tools/Analyzers`（Layer 3）；`src/`、`adapters/`、`samples/` 与 `tools/` **绝不允许反向引用** `suites/`，由 `tools/verify-suites.ps1` 自动校验。
2. **零额外负担**：不启用 Layer 4 的项目在编译产物、NuGet/UPM 体积、配置项和概念模型上完全不受影响；`tools/verify.ps1` 仍独立守护 Layer 1–3 基座。
3. **统一 AI 防腐化护栏**：Layer 3 的 `AwithGameFrame.Analyzers`、`PublicApiAnalyzers`、`CS1591` 与 `TreatWarningsAsErrors` 同样约束 Layer 4 源码，阻止重型套件演变为隐式全局单例或引擎耦合大泥球。
4. **拆仓触发条件**：当 `suites/` 中任一套件开始引入外部第三方重型依赖（例如 Redis / YARP / Orleans 生产适配器包）、独立发版节奏或跨团队独立维护需求时，可按包将其整体迁出为独立仓库，仅将 `ProjectReference` 替换为 `PackageReference` 消费主仓 Layer 1 包。

## 后果

- 仓库结构新增顶层目录 [suites/](../../../suites/README.md)，集中管理 Layer 4 套件与对应测试，不污染主解决方案 `AwithGameFrame.sln`。
- 文档、路线图与静态检查同步区分“基座门禁（`tools/verify.ps1`）”与“Layer 4 套件门禁（`tools/verify-suites.ps1`）”。
- 独立游戏与中小商业项目继续沿用 Layer 1–3 起步；当业务规模触及百级动态实体模拟或多节点集群扩容时，可在保留既有 `GameHost`、`*.Domain` 与客户端外围业务的前提下平滑叠加 Layer 4。

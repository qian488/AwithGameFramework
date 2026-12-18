# 商业联机项目架构对照与可沉淀启发

记录日期：2026-12-18。状态：第一批 6 项高价值工程启发已落地实现；全量扩展层 2 项已通过 [ADR 0005](../architecture/decisions/0005-layer4-commercial-suites.md) 确立为独立可选的 **Layer 4 商业重型扩展套件**，并在 [suites/](../../suites/README.md) 完成最小可运行骨架孵化。本文对照已上线体量的商业联机手游架构实践（如 [ADR 0001](../architecture/decisions/0001-engine-independent-runtime.md#本地参考项目) 提及的同源参考工程），梳理出已沉淀的工程能力、Layer 4 扩展定位以及保持不变的底层边界。

> [!NOTE]
> 第一节的 6 项能力已在 Layer 1–3 与模板中落地；第二节的 2 项已按 [ADR 0005](../architecture/decisions/0005-layer4-commercial-suites.md) 落位到独立可选的 `suites/` 目录并完成纯 .NET 闭环骨架（生产外部中间件适配待真实商业项目推进）。现行总体范围见 [架构总览](../architecture/overview.md) 与 [路线图](../roadmap.md)。

## 一、已落地的高价值工程启发（6 项）

以下 6 项均契合 [产品方向](../product-direction.md) 与 [ADR 0004](../architecture/decisions/0004-layered-packaging-and-ai-guardrails.md) 的三层分包定位，在不破坏薄内核与多实例边界的前提下已完成落地：

| 编号 | 启发项 | 落地位置与核心类型 | 验证状态 |
| --- | --- | --- | --- |
| 1 | **HTTP 请求策略分级、主备容灾与轻量 Pull/ACK 推送** | [Networking](../../src/AwithGameFrame.Networking/README.md)：`HttpRequestDispatcher` / `HttpCallOptions`、`FailoverHttpTransport`、`HttpPushPullCoordinator` / `IHttpPushFeed` | .NET 单元测试通过（`HttpResilienceTests`） |
| 2 | **核心玩法三态驱动适配器与发布宏隔离** | [portable-feature 模板](../../templates/portable-feature/README.md)：`IFeatureSessionDriver`、`OnlineFeatureSessionDriver`、`LocalSimulationFeatureSessionDriver`（`#if !AWITH_STRIP_VERIFICATION`）、`ReplayFeatureSessionDriver`、`FeatureDriverFactory` | 模板 NUnit 测试通过（`FeatureSessionDriverTests`） |
| 3 | **按房间/对局分片的单线程无锁 `GameHost` Worker 服务端模板** | [游戏工作区模板](../../templates/game-workspace/README.md) 服务端：`ShardedGameHostPool`（FNV-1a 分片、单房异常熔断回收）与 `RoomAdmissionToken`（HMAC-SHA256 准入令牌） | Roslyn 模板编译与运行时隔离测试通过（`ShardedServerTemplateTests`） |
| 4 | **AOT 启动壳到热更业务 `GameHost` 的端到端编排** | [HybridCLR 适配](../../adapters/unity-hybridclr/README.md)：`HybridClrBootstrap` / `HybridClrBootstrapOptions`（远端清单获取、依赖序校验、SHA-256 加载、失败回滚与反射移交） | 源码与 `.meta` 就绪；真机 IL2CPP 实测待跑 `tools/verify-unity-hybridclr.ps1` |
| 5 | **高频 UI 受控池化与配置时间/时区显式契约** | [Unity 适配](../../adapters/unity/README.md)：`UnityViewPoolOptions` + `UnityViewBehaviour.OnResetForPool()`；[Data](../../src/AwithGameFrame.Data/README.md)：`ConfigTimestamp`（显式 UTC/偏移解析与半开窗口判定） | `ConfigTimestamp` 已通过 .NET 测试；`UnityViewFactory` 池化待 Unity PlayMode 实测 |
| 6 | **冷热数据存储通道隔离与外部仓库 AI 避坑经验库（`notes`）** | [Data](../../src/AwithGameFrame.Data/README.md)：`StorageChannelLayout` / `StorageChannel`；[awith CLI](../../tools/AwithCli/README.md)：`awith skills init --with-notes` 生成 `.agents/notes/README.md` | .NET 单元测试通过（`ConfigTimeAndChannelTests`、`AwithCliTests`） |

## 二、已确立的 Layer 4 商业重型扩展套件（2 项）

以下两项能力**严格不绑入 Layer 1 轻量核心包**，已依据 [ADR 0005](../architecture/decisions/0005-layer4-commercial-suites.md) 在主仓独立目录 [suites/](../../suites/README.md) 下作为独立可选的 Layer 4 套件孵化，后续可按需独立拆仓：

1. **服务端商业集群套件（`AwithGameFrame.Server.Cluster`，仅 `.NET 8+` 服务端）**
   - **已落位骨架**：节点拓扑注册与最低负载选点（`IClusterRegistry`）、接入网关鉴权/限流/路由（`GatewayRouter`）、带 Fencing Token 的分布式锁与冷热玩家变更管道（`PlayerCommandPipeline`）、在线路由与单调定向推送（`TargetedPushDispatcher`）、分片无锁战斗服宿主池与幂等结算（`BattleNodeCoordinator`、`ShardedBattleHostPool`、`ClusterAdmissionToken`）。
   - **分层原则**：只定义游戏集群语义与进程内参考实现，不自研封闭网络/IOC 底座；生产环境对接标准 ASP.NET Core / YARP、Redis 与服务发现。
2. **双端确定性重型模拟套件（`AwithGameFrame.Simulation`，`.NET Standard 2.1`）**
   - **已落位骨架**：代际 `EntityId`、紧凑存储 `SparseSet<T>`、阶段化有序系统管线与延迟命令缓冲（`SimulationCommandBuffer`）、确定性随机数（`DeterministicRng`）、快照/恢复与 SHA-256 状态哈希（对接 `Core.Replay`），以及挂入 `GameHost` 的 `FixedStepSimulationModule`。
   - **分层原则**：不替代客户端 UI/场景/资源/存档等基础框架，仅在同屏百级实体与双端确定性复算场景下按需引入。

## 三、明确保留的底线约束（2 项）

1. **不重投重型 Excel + 批处理导表工具链**：遵循 [ADR 0004](../architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)，内置 `ConfigGen` 保持轻量维护；复杂商业数值表优先与 Luban 等成熟生态工具组合使用。
2. **不回退到全局静态单例架构**：坚持多实例 `GameHost`、引擎无关的 `*.Domain` 纯净边界与 [Analyzers](../../tools/Analyzers/README.md) 编译期规则（`AWITH001–004`），确保无引擎秒级单测、多会话并发模拟与 AI 长期协作不腐化。

## 相关入口

- 产品范围与商业化纯技术链路边界：[产品方向](../product-direction.md)
- 后续实施跟踪：[路线图](../roadmap.md)
- 三层分包决策：[ADR 0004](../architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)
- 资源与热更流水线：[内容流水线](../guides/content-pipeline.md)

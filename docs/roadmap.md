# 框架能力与后续方向

框架调整以[产品形态与方向](product-direction.md)为依据：克隆仓库开发具体游戏，业务代码尽量在引擎工程外，客户端与服务端均使用 C#；默认一游戏一仓库、一个主引擎。当前优先补齐技术基座和真实项目接入，再从实际开发沉淀业务模块。

当前实现的宿主为 Unity 与 Godot .NET。已有 Headless 与真实引擎样例及对应历史验证，下表描述实现范围，具体平台和源码状态以[验证基线](validation/latest.md)为准，不把可扩展边界当成所有引擎都已支持。

## 已有运行时基础

| 领域 | 当前能力 |
| --- | --- |
| 宿主与流程 | 实例 GameHost、独立服务/事件、显式异步模块依赖、启动回滚、取消、暂停恢复、主线程调度、FlowMachine 与导航 |
| 时间与对象池 | 缩放/未缩放游戏时间、一次/重复定时器、Delay、停止清理；普通 C# 对象池的预热、容量、借还所有权与租约 |
| 展示与交互 | 视图层级、模态、焦点、输入路由、显式属性绑定、Single/Additive 场景所有权和失败清理；Unity/Godot 后端 |
| 输入与音频 | 动作/上下文/重绑、按下/保持/释放、UI 优先消费、失焦释放；音量分组、并发/循环/暂停与资源回收 |
| 本地化与设置 | 实例语言/父语言/默认回退、文本绑定、统一语言/音量/按键恢复、设置保存竞态与关闭重试 |
| 数据与存档 | 持久化与真实编解码器契约、严格选项拒绝；版本化存档迁移链、原子封装、备份、checksum 与损坏恢复 |
| 配置与协议 | 可审查 schema、枚举/列表/嵌套结构、UTF-8 JSON/CSV、强类型生成、结构校验及兼容性基线 |
| 资源与内容 | 资源 scope/共享加载/取消清理、有限空闲 LRU/预加载；AssetBundle/PCK 构建、发布、HTTP 校验下载/续传与原子版本激活 |
| 可选网络 | HTTP 错误/超时/取消、正文大小限制与会话隔离；WebSocket 心跳/有限重连/显式连续推送恢复契约，localhost 真实连接测试 |
| 适配与演示 | Unity 与 Godot .NET 实例宿主、按需集成、两端和 Headless 共用的完整交互应用 |
| 可维护性 | 纯设置与布局规则、命令式应用服务、依赖边界检查、包元数据/GUID 检查、生成结果检查、结构化生命周期诊断、`.editorconfig`/PublicAPI/覆盖率 CI 门禁、按模块拆分的独立测试集、`DurableSubmissionSync` 持久提交协调与 `DeterministicTickVerifier` 确定性回放基座 |

Godot 宿主实现每树退出协调和启动期暂停回放。存储实例捕获配置，视图和场景服务负责原生对象清理。

这些能力有明确边界：缓存预算仅统计空闲资产的后端估算；Godot PCK 属于进程挂载，不能卸载或替换同 namespace；内容链分发原始文件和已构建引擎资源；推送恢复要求产品实现服务端补查契约。具体接入见各包 README 与[资源流水线](guides/content-pipeline.md)。

## 开发期工具与模板

Unity 工作区提供[画面自动验收](reference/unity-visual-verification.md)。项目可定义控件布局断言、画面异常阈值和基准图，后台输出实际画面、差异图和报告。

已有 Unity 工程可以在隔离副本运行迁移预检。游戏可登记动态 Resources 键与图集成员，并用纹理导入配置统一检查和重导入设置。已有 Windows Player 的项目冒烟可复用后台启动、超时和截图证据格式。 [迁移预检](reference/unity-migration-audit.md) · [资源与图集审计](reference/unity-resource-audit.md) · [纹理导入配置](reference/unity-art-import-profiles.md) · [Player 冒烟](reference/unity-player-smoke.md)

Unity 编辑器自动化还提供持久化操作审计和 `performance.inspect` 快照，可记录编辑器操作结果、对象/组件数量和 Profiler 内存计数。它们用于发现明显异常，不能替代目标设备上的持续性能和人工画面验收。

已有 [AgentKit](../agent/README.md)：任务读写范围与脏工作区基线、模块发现与按模块选择的有限上下文/预算、固定工具目录、具体计划与真实确认、执行日志/耗时、机器检查与人工评审分离、本地事件监看。提供任务/评审/交接模板及可编译的[Domain/Application 功能模板](../templates/portable-feature/README.md)，标准验证包含工具契约、文档本地链接、行为回归和模板。

仓库级技能覆盖框架维护、具体游戏开发和 Unity 编辑器操作。开发工作流包含设计澄清、规格、可复现诊断、工单分诊、限范围原型、架构改进和评审。AgentKit 保存工单依赖、执行证据与交接记录，并对照本地议题快照。Unity 工作区附带本地诊断与编辑命令，支持同场景事务、项目白名单和场景与 Prefab 检查点。工作流覆盖和边界见[编辑器自动化](reference/unity-editor-automation.md)，实测结果见[最近验证](validation/latest.md)。

开发控制台在本机浏览器中运行工作区构建、客户端同步、配置与协议生成、测试和仓库验证，展示命令输出和退出状态。 [开发控制台](../tools/DevPanel/README.md)

## 当前优先：技术基座与游戏工作区

游戏工作区提供外部代码骨架、Godot 起始工程和按需服务端。各游戏在目标引擎中验证导入、调试和发布流程。 [入门步骤](getting-started/game-workspace.md) · [架构决定](architecture/decisions/0002-game-workspace-and-binary-integration.md)

- [x] 定义 `games/<Name>` 的领域/应用、客户端、服务端、配置/协议源职责；公共框架保持独立，默认一游戏一仓库，保留多个游戏的组织能力。
- [x] 提供工程外 C# 构建及 Unity/Godot DLL/PDB 接入与更新命令。开发者在客户端工程内维护 Spine/TMP 等组件。
- [x] 提供 .NET 服务端模板，包含配置、日志、宿主驱动和正常退出；共享契约/规则与宿主基础设施分别维护。
- [x] 提供 `new`、`paths`、`new-module`、`build`、`sync`、`run-server` 命令。`new` 可创建带主场景的 Godot 项目，单机项目可省略服务端。
- [x] 开发检查统一编排生成校验、隔离构建、客户端同步、编辑器诊断及游戏测试，保留可交接的报告。 [开发检查](getting-started/game-workspace.md#日常开发检查)
- [x] 独立游戏通过 `playtest.json` 登记原生玩法验收。开发机和 CI 用同一入口检查实际流程、引擎日志和退出状态。 [自动化试玩](guides/automated-playtesting.md)
- [x] 通过 `game.ps1 config` 接入游戏级配置生成和产物检查，Test 使用 JSON 与 CSV 验证招式引用和 Unity 接入。
- [x] 为游戏工作区提供协议源、兼容性基线和 `game.ps1 protocol` 生成/检查入口；共享协议示例继续保留独立入口。
- [x] 在开发者创建的 Test Unity 客户端验证工作区导入、脚本编译及已记录的构建目标。 [验证记录](validation/latest.md)
- [ ] 在具体项目中验证调试和所选平台的实际发布流程，按项目需求选型服务端组件。

第一阶段的交付条件见[产品方向](product-direction.md)：能够建立游戏、在工程外开发、接入选定引擎、按需启动服务端，并完成对应调试与发布。每项完成状态须以实际产物和检查范围记录。

## 开发期玩法迭代

四条工作沿各自的 Test 入口并行推进。通用运行时维持引擎边界，场景和焦点的原生操作归 Unity 适配，回放规则与存档数据归 Test。

| 方向 | 首版 | 后续验收 |
| --- | --- | --- |
| 玩法会话与场景切换 | 大厅与雨夜委托复用场景会话，覆盖取消、初始化失败和关闭重试 | **已完成**：双人远征跨段恢复、取消/初始化失败/关闭重试与中途本地席位重连已纳入统一生命周期检查，反向修复 `GameHostBehaviour` 启动/停止竞态与 `ContentUpdateService` Windows 长路径问题 |
| 玩法故障复现 | Rain Pass 服务端权威输入可离线复算 | **已完成**：Unity 客户端与 `PvpClientSession` 接入 `ReplayLog` + `DeterministicTickVerifier` 录制实收帧与首个分歧并支持 JSON 导出离线复跑；反向增强 `Core.Replay`（`DroppedCount` / `FirstDivergence` / 诊断摘要） |
| 存档兼容 | 雨夜委托用历史写入器产物验证迁移与备份保全 | **已完成**：远征（`ExpeditionSession`）与擂台（`TournamentStore`）均升级至 Schema v2 迁移链并补齐旧档内容引用、主档损坏备份恢复、未来版本与非法迁移保护测试；反向为 `VersionedSaveService` 新增只读 `TryReadMetadataAsync` |
| UI 焦点与输入 | 擂台赛和模态视图恢复可用焦点 | **已完成**：大厅与双人副本均已接入键鼠失焦恢复、页面返回原入口焦点与双人席位（P1 独享共享菜单 + 键鼠/手柄中途切换）焦点隔离验证；反向增强 `UnitySelectionScope`（防重入保护、空焦点记忆锚点、`Current`/`Remember` API） |

## 按实际项目补充基础与平台能力

- [x] 独立 Unity Addressables 适配包接入 ResourceStore 与 SceneService，完成真实资源构建和 PlayMode 验证。
- [x] 外部 Addressables Catalog 使用独立资源存储与场景后端，通过两份 HTTP Catalog 验证版本隔离与回退。
- [x] 原始文件发布支持独立 RSA 签名，已验证公钥校验和 HTTP 安装。
- [x] HybridCLR 可选包通过 UPM 或 DLL 工作区接入，导出 AOT 元数据与更新程序集，两条入口均已运行 Windows IL2CPP Player。
- [x] 游戏工作区支持 WebGL 构建与无界面浏览器验证，以及微信小游戏 SDK 导出。
- [x] 配置编译支持 XLSX。Protobuf 模块使用 Buf 与 protoc 检查兼容并生成 C#。
- [x] Networking 提供有界 WebSocket 服务端连接和持久化收据的幂等提交契约。Test 的 Rain Pass、BBads、委托和远征成绩均已接入。
- [x] 游戏工作区生成版本化服务端包和签名内容目录。远端验收入口检查签名、缓存响应头和本机回滚。
- [ ] 在真实发布环境验证 Catalog 分发、CDN 缓存及回滚，并在目标客户端验证引擎 Catalog 加载。
- [x] 原始内容更新链路提供 hash 校验、续传、原子激活、回滚和显式历史版本清理；清理会保留当前版本、回滚版本和调用方指定的旧快照版本。
- [x] Data 的程序化资产 manifest 已接入 Test Rain Pass 的实际烘焙。旧清单可读，重烘焙保留 GUID，验证可区分参数过期和烘焙后的手工编辑。
- [x] 产品级转场协调/主题令牌基座与 3D 空间/淡变音频基座：`SceneTransitionCoordinator` + `UnityTransitionOverlay`、`UiThemeTokens`、`AudioService` 3D 空间定位（`ISpatialAudioVoice` / `SpatialAudioSettings`）与单轨 BGM 交叉淡变（`CrossfadeAsync` / `FadeVolume`）已落地并接入 `games/Test` Rain Pass 垂直切片及 Release Windows Player。
- [x] 全量玩法与表现通用基础设施（Phase 0）：`StatCollection`（属性与修饰器）、`StatusEffectContainer`（状态效果/叠层/标签驱散/属性同步）、`CooldownTracker`、`NotificationQueue`（去重提示队列）、`SafeAreaRules` + `UnitySafeAreaFitter`、`FrameBudgetMonitor` + `UnityPerformanceOverlay`（`F4` 实时帧率/P95/P99/堆/AudioSource 监控）、`UnityPrefabPool` 与 `UnityFeedbackRig` 已落地并完成 Unity 2022.3.16f1 实测。
- [x] 三条精品 Demo 路线（`BBads` / `Rain Pass` / `M001 TrunkDuel`）已全面打通“外围成长/构筑 ↔ 实景战斗”闭环并完成深度手感与反馈打磨（Rain Pass 弹反前摇分级/真实顿帧/多段刀光/防穿墙镜头/6 区域与三阶段 Boss；BBads 拖拽吸附幽灵/相邻充能脉冲/悬停详情/池化伤害跳字/5 词缀实接与限频音效；M001 1x–3x 战斗倍速与演出/实时 4×4 羁绊条/稀有度三选一遗物卡/单位战报与全量 UI 重叠修复；ShowcaseHub 门面与全路线 D3D11 视觉目检），通过 EditMode 16/16 + PlayMode 65/65、跨场景 3 轮 Soak 零泄漏（`meshes=4 / materials=15 / clips=0`）与 `verify-rain-pass.ps1` Release Player 实机冒烟。
- [ ] `dev` 持续开展三条 Demo 的实体键鼠/手柄 ≥ 2 小时完整人工试玩留痕、后期关卡数值微调与玩家体验复盘。 [持续目标和验收](../games/Test/design/boutique-demo.md#持续打磨目标) · [本轮打磨清单](../games/Test/design/boutique-polish-plan.md)
- [ ] 后续演进：3D 角色模型与骨骼动画美术替换、Addressables 真机远端 CDN 热更压测与移动端/WebGL 实机调优。
- [ ] 在真实预发布环境验证 HTTPS/WSS、双客户端连接与服务恢复。现有证据覆盖本机 HTTP、HTTPS/WSS 和 Windows Player。 [最近验证](validation/latest.md)
- [ ] 平台 SDK、分析、崩溃上报与云存储等基础设施接入；具体账号、支付、广告和存档业务在项目中实现并验证。
- [ ] 移动前后台、Web/其他导出目标的设备运行、具体 SDK/AOT 兼容性；Unity 许可证 CI 与 Godot Linux CI 的真实远端证据。
- [x] **商业联机工程韧性沉淀**（详见[商业联机架构对照与启发](research/commercial-online-architecture-notes.md)，.NET 纯 C# 契约、模板、CLI 与 `UnityViewFactory` 受控池化已完成单元/Unity 2022.3.16f1 PlayMode 实测，`HybridClrBootstrap` 已接入 IL2CPP 夹具待实机复跑）：
  - [x] `Networking` 可选扩展：`HttpRequestDispatcher` / `HttpCallOptions` 请求策略分级与 FIFO 调度、`FailoverHttpTransport` 主备端点故障转移装饰器，以及 `HttpPushPullCoordinator` 纯 HTTP 单调 ID Pull/ACK 推送协调器。
  - [x] 模板与范例：`templates/portable-feature` 三态会话驱动适配范例（`Online` / `LocalSimulation` / `Replay`，配合 `AWITH_STRIP_VERIFICATION` 发布宏剥离），以及 `templates/game-workspace/server` 分片无锁 `ShardedGameHostPool` 与 `RoomAdmissionToken` 模板。
  - [x] 热更、表现与工具补强：`HybridClrBootstrap` AOT 启动壳端到端编排、`UnityViewFactory` 可选受控池化（`UnityViewPoolOptions` + `OnResetForPool`）、`ConfigTimestamp` 显式 UTC/时区配置契约、`StorageChannelLayout` 冷热存储通道隔离，以及 `awith skills init --with-notes` 外部仓库 `notes` 避坑经验索引约定。

## 开源分包与 AI 工程护栏演进（ADR 0004）

依据 [ADR 0004](architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)，将框架按“纯 C# 标准包内核（Layer 1/2）+ 可独立安装的 AI 防腐化护栏与自动验收套件（Layer 3）”分四个里程碑演进：

- **M1 标准化分发基座**
  - [x] 添加 MIT `LICENSE`、`CHANGELOG.md` 与 `Directory.Build.props` 单一版本号源（与全部 `package.json` 一致性静态校验）。
  - [x] 补全 4 个核心包与 `AwithGameFrame.Godot` 的 NuGet（含 `.snupkg`）及 UPM 元数据，归档 `PublicAPI.Shipped.txt` 基线。
  - [x] 提供 `tools/pack-packages.ps1` 与 `tools/verify-packages.ps1`，在 CI 中实测仓库外独立消费者项目安装并运行打包产物。
- **M2 护栏与自动验收独立分包**
  - [x] 新建 `AwithGameFrame.Analyzers`（Roslyn Analyzer NuGet 包），在编译期与 IDE 中直接拦截 `*.Domain` 引擎/IO 越界、跨层依赖与生命周期常见缺陷。
  - [x] 将 `adapters/unity/Editor` 中的自动画面验收、资源/图集审计、纹理导入规范、迁移预检与编辑器事务自动化拆分为可脱离运行时独立安装的 `com.awithgameframe.unity.verification` UPM 包。
  - [x] 新建跨平台 .NET Tool `AwithGameFrame.Cli`（`awith`），承接元数据、文档、架构与覆盖率检查及引擎验证编排。
- **M3 AI-Native 开发体验打磨**
  - [x] 将 `.agents/skills/` 整理为可通过 `awith skills init` 安装到任意外部仓库的低 Token 技能包，兼容 Unity 2022.3 与 Unity 6 CLI/MCP 协同工作流。
  - [x] 优化开发期 UPM 本地 `file:` 源码直连体验与 `-CleanRelease` 干净发行包流程。
- **M4 外部独立仓库真实验证与 `v0.2.0` 发布**
  - [x] 在脱离本仓库的独立游戏仓库中，仅通过 NuGet / UPM / `awith` CLI / Skills 跑通开发、调试、升级与目标平台发布闭环（含真实 Unity 2022.3.16f1 `AWITH_STRIP_VERIFICATION` 干净发行包构建与剥离校验，见 `tools/verify-external-dogfood.ps1`）。
  - [x] 升级根 README 门面、完成 `CHANGELOG.md` `0.2.0` 归档并配置 `.github/workflows/release.yml` 自动发布流水线（推送 `v0.2.0` Git Tag 即可触发 GitHub Release；配置 `NUGET_API_KEY` 后同步推 NuGet.org）。

## 从真实游戏沉淀业务模块

以具体游戏工作区（及 `dev` 分支的 `games/Test` 验证场）的实际需求检验现有能力。先沿对应的领域规则、应用编排、Unity 接入或服务端入口实现并验收。遇到跨层问题时，核对现有公共契约和参考项目的职责分工，再判断是修正框架能力、更新接入工具，还是继续由游戏层负责。框架改动以触发它的回归路径作为依据。 [架构参考](architecture/decisions/0001-engine-independent-runtime.md#本地参考项目)

战斗、任务、背包、数值、活动、商店、商业化、登录/登出和具体推送补查等先在游戏区域实现。经过实际迭代后，再提取有复用价值的模块、契约与模板；当前阶段的基础交付围绕技术基座推进。

## 长期方向与待定事项

DevPanel 提供游戏范围内的 UI 原型编辑入口，支持版本化设计文件与 Unity uGUI 导入，验证布局、资源绑定和重复生成（试点工作区保留在 `dev` 分支 `games/Test`）。 [开发控制台](../tools/DevPanel/README.md)

H5、UE5 和更大规模游戏保留后续演进方向，需要独立的适配、构建与运行验证。框架升级与游戏独立演进的机制尚未确定，后续按维护者真实项目的同步需求决定。

面向中大型商业项目的 **Layer 4 商业重型扩展套件**（独立于 Layer 1–3，不反向污染轻量内核）已依据 [ADR 0005](architecture/decisions/0005-layer4-commercial-suites.md) 在 [suites/](../suites/README.md) 下确立边界并启动最小可运行骨架孵化：

- [x] `AwithGameFrame.Simulation`（双端确定性 ECS / 固定步长模拟核心）：代际句柄 `EntityId`、`SparseSet<T>`、阶段化系统管线与延迟命令缓冲、确定性 RNG、快照/恢复与 SHA-256 分歧校验、`GameHost` 桥接模块 `FixedStepSimulationModule`。
- [x] `AwithGameFrame.Server.Cluster`（仅 `.NET 8+` 服务端商业集群骨架）：节点注册与租约选点（`IClusterRegistry`）、网关鉴权/令牌桶限流/路由（`GatewayRouter`）、带 Fencing Token 的分布式锁与冷热玩家变更管道（`PlayerCommandPipeline`）、在线会话与定向推送（`TargetedPushDispatcher`）、分片无锁战斗服协调器与幂等结算（`BattleNodeCoordinator` + `ShardedBattleHostPool`），并已通过进程内三节点闭环验证。
- [ ] 后续演进：按真实上线项目需求补充生产外部基础设施适配器（Redis 分布式锁/缓存、ASP.NET Core / YARP 网关宿主、Consul / K8s 服务发现）与压测基线，成熟后按需独立拆仓。

新增工作先明确产品、服务端或目标平台约束和验收范围，再决定是否进入通用框架。涉及平台能力时记录真实构建与运行结果。其他语言优先复用数据、协议和兼容性规则，再选择独立桥接或实现。

# 最近验证

> 本页在 `main` 分支记录通用框架、引擎适配、开发工具与共享示例的实测证据；`games/Test` 试点工作区的完整玩法与专项验证记录保留在 `dev` 分支。

## 精品 Demo 交付审查版：三线实景深度打通、零泄漏音效与 Release Player 实测（2026-12-18）

- **框架新增适配（同步 `main`）**：[UnityUiSoundPlayer.cs](../../adapters/unity/Runtime/Features/Audio/UnityUiSoundPlayer.cs)（懒创建、支持 2D 一发音效与环境循环、提供 `ReleaseSources()` / `Dispose()` 确保场景返回零 `AudioSource` 残留）。
- **三线实景深度打通（`dev`）**：
  1. **BBads**：[BBadsCampaignHud.cs](../../games/Test/client/Unity/Assets/BBads/Runtime/UI/BBadsCampaignHud.cs) 绑定实景 [PlayerBase.cs](../../games/Test/client/Unity/Assets/BBads/Runtime/Combat/PlayerBase.cs)（基地血量按 `StatCollection` 缩放）、[BackpackController.cs](../../games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackController.cs)（购买/进化道具直接投放实景背包）、胜负自动发奖/发星/存档、AI 章节图与 `.wav` 音效反馈。
  2. **Rain Pass**：[CombatRun.cs](../../games/Test/src/Test.Application/Runtime/Combat/CombatRun.cs) 新增确定性 `ApplyPlayerTonic` / `ApplyPlayerTechniqueBurst`，[CombatShowcase.cs](../../games/Test/client/Unity/Assets/Scripts/Combat/Arena/CombatShowcase.cs) 与 [RainPassCombatUguiHud.cs](../../games/Test/client/Unity/Assets/Scripts/Combat/Arena/RainPassCombatUguiHud.cs) 实接 `[E]` 招式破势爆发、`[Q]` 篝火回血、6 区域实景切图、12 护符 AI 徽章图标与 `.wav` 反馈。
  3. **M001 TrunkDuel**：[DuelBoardUi.cs](../../games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs) 实景棋盘格子与出战单位全面渲染 AI 2D 英雄立绘 Sprite + 星级与血条；[TrunkDuelCampaignOverlay.cs](../../games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelCampaignOverlay.cs) 与 [TrunkDuelView.cs](../../games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.cs) 接入战报摘要、敌人立绘、串行存档与 `.wav` 音效。
  4. **ShowcaseHub 大厅门面升级**：[ShowcaseHubView.cs](../../games/Test/client/Unity/Assets/Scripts/Showcase/ShowcaseHubView.cs) 接入 `UnitySafeAreaFitter` 与 AI 卡片缩略图。
- **全量门禁与真机实测通过**：
  - `tools/verify.ps1 -CheckFormat -CollectCoverage`：框架/工具 **630/630** + 模板 **13/13**，`dotnet format` 0 告警，4 核心包覆盖率全达标（`Core` 89.3%、`Data` 85.0%、`Gameplay` 91.7%、`Networking` 93.5%）。
  - `Test.Domain.Tests` **96/96**、`Test.Application.Tests` **208/208** 全通过。
  - **Unity 2022.3.16f1**：`tools/verify-unity-minimal.ps1` 通过（`artifacts/UnityMinimalValidation/94c4f3050b354ef4a47cd7c099da54e6/Editor.log`）；`tools/verify-game-unity.ps1 -Name Test -RunTests -ReleasePlayer` 全量 **EditMode 16/16 + PlayMode 53/53 = 69/69** 全通过（含新增 [BoutiqueDemoSoakTests.cs](../../games/Test/client/Unity/Assets/Tests/PlayMode/BoutiqueDemoSoakTests.cs) 实测三线实景循环与跨场景 Soak 零泄漏，证据位于 `artifacts/game-unity/Test/20261218-160757-700c417c`）。
  - **Release Windows64 Player 实机冒烟通过**：运行构建出的 `artifacts/game-unity/Test/20261218-160757-700c417c/Player/Test.exe -batchmode -nographics -showcase-smoke` 退出码 `0`（`passed=true`、3 轮跨场景循环 `meshes=4 / materials=13 / clips=0` 完全持平零泄漏，报告位于 `artifacts/game-unity/Test/20261218-160757-700c417c/showcase-smoke-report.json`）。

## Phase 1：三条路线并行扩充至 ≥ 2 小时内容纵深与 AI 统一风格资产实测（2026-12-18）

- **三条玩法线并行扩充（全部复用 Phase 0 框架基座，零跨层越界）**：
  1. **`BBads` 2D 背包构筑战役线**：新增 [BBadsCampaignRules.cs](../../games/Test/src/Test.Domain/Runtime/BBads/BBadsCampaignRules.cs)（3 章 × 15 关 + 无尽模式、确定性 4 槽波间商店刷新/锁定/买卖/背包扩容、5 流派 2/4/6 羁绊与 3 阶进化、6 项局外天赋）、[BBadsCampaignSession.cs](../../games/Test/src/Test.Application/Runtime/BBads/BBadsCampaignSession.cs) 与 uGUI 商店/战役面板 [BBadsCampaignHud.cs](../../games/Test/client/Unity/Assets/BBads/Runtime/UI/BBadsCampaignHud.cs)。
  2. **`Rain Pass` 3D 动作冒险线**：新增 [RainPassAdventureRules.cs](../../games/Test/src/Test.Domain/Runtime/Combat/RainPassAdventureRules.cs)（6 区域 140 分钟递进战役、Boss 三阶段阈值、12 护符 + 6 武器招式、篝火升阶 + NG+ + 4 挑战词缀）、[RainPassAdventureSession.cs](../../games/Test/src/Test.Application/Runtime/Combat/RainPassAdventureSession.cs) 与正式 uGUI 战斗 HUD [RainPassCombatUguiHud.cs](../../games/Test/client/Unity/Assets/Scripts/Combat/Arena/RainPassCombatUguiHud.cs)（含 `Tab` 篝火护符面板、Boss 多阶段血/架势条与安全区适配）。
  3. **`M001 TrunkDuel` 策略合成线**：新增 [TrunkDuelExtendedCatalog.cs](../../games/Test/src/Test.Domain/Runtime/TrunkDuel/TrunkDuelExtendedCatalog.cs)（16 英雄 4 阵营 × 4 职业矩阵与 2/4 羁绊、24 遗物/赐福三选一抽卡、4 章 × 16 关递进战役 + 无尽塔）、[TrunkDuelCampaignSession.cs](../../games/Test/src/Test.Application/Runtime/TrunkDuel/TrunkDuelCampaignSession.cs) 与立绘/羁绊/战役面板 [TrunkDuelCampaignOverlay.cs](../../games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelCampaignOverlay.cs)。
  4. **统一风格 AI 2D 美术与标准音频资产**：通过 `gpt-image-2` 生成 6 张统一暮蓝金绿风格 1024×1024 原图并切片为 **16 张 512×512 英雄独立 Sprite**（`Resources/Art/Generated/Heroes/`）、**4 张护符 Sprite**（`Resources/Art/Generated/Charms/`）与 BBads 章节徽章；同步生成 **8 份 44.1kHz PCM `.wav` 音效与循环背景音**（`Resources/Audio/Generated/`）及全量 Unity `.meta`。
- **`.NET` 与静态检查全通过**：`tools/verify.ps1 -StaticOnly`（全部 Domain 纯度 / 172 篇文档 / 全部 `.meta` 唯一 GUID）通过；`Test.Domain.Tests` **96/96**、`Test.Application.Tests` **207/207** 全通过。
- **Unity 2022.3.16f1 实测与可试玩构建全通过**：`tools/verify-game-unity.ps1 -Name Test -RunTests -ReleasePlayer` 全量 **EditMode 16/16 + PlayMode 52/52 = 68/68** 全通过（含全部 16 英雄 Sprite、4 护符 Sprite、章节徽章、8 份 `.wav` 实载实播与零 `AudioSource` 泄漏校验），并构建完整 Release Windows64 Player（`artifacts/game-unity/Test/20261218-151326-0d920276/Player/Test.exe`，证据位于同目录 `EditMode.xml` / `PlayMode.xml` / `summary.json`）。

## Phase 0：全量玩法与表现通用基础设施落地与 Unity 2022.3.16f1 实测（2026-12-18）

- 产品标准升级（同步 `main`）：更新 [product-direction.md](../product-direction.md)，将精品 Demo 门槛上调至 ≥ 2 小时可玩完整度（Steam 退款线），明确框架全量玩法/表现基座职责与 AI 并行推进策略。
- 新增并同步回 `main` 的通用基座：
  1. 纯 C# 玩法基础设施（`src/AwithGameFrame.Gameplay` + `PublicAPI.Unshipped.txt`）：[StatCollection.cs](../../src/AwithGameFrame.Gameplay/Runtime/Stats/StatCollection.cs)、[StatusEffectContainer.cs](../../src/AwithGameFrame.Gameplay/Runtime/Effects/StatusEffectContainer.cs)、[CooldownTracker.cs](../../src/AwithGameFrame.Gameplay/Runtime/Effects/CooldownTracker.cs)、[NotificationAndDialog.cs](../../src/AwithGameFrame.Gameplay/Runtime/Presentation/NotificationAndDialog.cs)、[FrameBudgetMonitor.cs](../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/FrameBudgetMonitor.cs)。
  2. Unity 表现与诊断适配器（`adapters/unity`）：[UnityPrefabPool.cs](../../adapters/unity/Runtime/Engine/Pooling/UnityPrefabPool.cs)、[UnityFeedbackRig.cs](../../adapters/unity/Runtime/Features/Presentation/UnityFeedbackRig.cs)、[UnitySafeAreaFitter.cs](../../adapters/unity/Runtime/Features/Presentation/UnitySafeAreaFitter.cs)、[UnityPerformanceOverlay.cs](../../adapters/unity/Runtime/Features/Diagnostics/UnityPerformanceOverlay.cs)。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）全通过：框架/工具单测 **630/630**（`Core` 102、`Data` 132、`Gameplay` 138、`Networking` 105、`Tools` 153）、模板 **13/13**、`dotnet format` 0 告警；4 核心包覆盖率全达标（`Core` 89.3%、`Data` 85.0%、`Gameplay` 91.7%、`Networking` 93.5%）。
- Unity **2022.3.16f1** 实测全通过：
  - `tools/verify-unity-minimal.ps1` 无插件导入与模块生命周期通过（`artifacts/UnityMinimalValidation/324035c042e749e89f61d249521a5c13/Editor.log`）。
  - `tools/verify-game-unity.ps1 -Name Test -RunTests -TestMode PlayMode -TestFilter Test.Client.Tests.PresentationAndAudioIntegrationTests` **3/3** 全通过（实测 `UnityPrefabPool`、`UnityFeedbackRig`、`UnitySafeAreaFitter`、`UnityPerformanceOverlay`、`UnityTransitionOverlay` 与 3D/交叉淡变音频；证据位于 `artifacts/game-unity/Test/20261218-145142-dc839fc3/PlayMode.xml`）。

## Rain Pass 精品 Demo 标杆切片与表现/音频基座（2026-12-18）

- 产品方向与标准对齐（同步 `main`）：更新 [product-direction.md](../product-direction.md)，确立 AI 时代个人“精品 Demo”标准（可长期演进维护 + 体验完整可上手试玩）与“精品 Demo → 完整商业化游戏”的纯技术链路边界。
- 反向打磨并同步回 `main` 的框架新基座：
  1. 转场与 UI 主题基座：[SceneTransitionCoordinator.cs](../../src/AwithGameFrame.Gameplay/Runtime/Presentation/SceneTransitionCoordinator.cs)、[UiThemeTokens.cs](../../src/AwithGameFrame.Gameplay/Runtime/Presentation/UiThemeTokens.cs)、[UnityTransitionOverlay.cs](../../adapters/unity/Runtime/Features/Presentation/UnityTransitionOverlay.cs)、[UnityUiThemeExtensions.cs](../../adapters/unity/Runtime/Features/Presentation/UnityUiThemeExtensions.cs)（串行淡出/进度/必执行淡入保护 + 引擎无关 RGBA/主题色块映射）。
  2. 3D 空间音频与 BGM 交叉淡变：[AudioService.cs](../../src/AwithGameFrame.Gameplay/Runtime/Audio/AudioService.cs)（`AudioPosition`、`SpatialAudioSettings`、`ISpatialAudioVoice`、`AudioRequest.WithSpatial`、`AudioHandle.FadeVolume` / `SetSpatial`、`AudioService.Tick(double)`、`CrossfadeAsync`）与 [UnityAudioBackend.cs](../../adapters/unity/Runtime/Features/Audio/UnityAudioBackend.cs)（3D 对数衰减与实时坐标更新），同步更新 `PublicAPI.Unshipped.txt`。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）全通过：文档 172 篇 / 765 处本地目标、依赖/元数据/生成产物、AgentKit 契约、Release 0 警告 0 错误、`dotnet format` 0 告警、框架/工具单元测试 **625/625**（`Core` 102、`Data` 132、`Gameplay` 133、`Networking` 105、`Tools` 153）、模板 **13/13** 与 Headless 全部通过；4 核心包覆盖率达标（`Core` 89.3%、`Data` 85.0%、`Gameplay` 94.0%、`Networking` 93.5%）。
- Unity **2022.3.16f1** 实测全通过：
  - `tools/verify-unity-minimal.ps1` 无插件导入与模块生命周期验证通过（`artifacts/UnityMinimalValidation/c1dc82813e834d78b247163e9f6b4853/Editor.log`）。
  - `tools/verify-game-unity.ps1 -Name Test -RunTests -ReleasePlayer` 全量 EditMode **16/16** + PlayMode **50/50**（共 **66/66**，新增 `PresentationAndAudioIntegrationTests` 实测真实 Unity 淡入淡出异常恢复、3D `AudioSource` 空间坐标/衰减及单轨 BGM 交叉淡变零泄漏），并构建包含 `ShowcaseHub` 与 Rain Pass 全线场景的可试玩 Release Windows64 Player（`artifacts/game-unity/Test/20261218-141000-fa3235fe/Player/Test.exe`，证据位于同目录 `EditMode.xml` / `PlayMode.xml` / `summary.json`）。

## 主线 4：UI 焦点与输入切换、双人席位隔离与 `UnitySelectionScope` 增强（2026-12-18）

- 反向打磨并同步回 `main` 的框架增强（[UnitySelectionScope.cs](../../adapters/unity/Runtime/Features/Presentation/UnitySelectionScope.cs)）：在 `SetSelection()` 中增加 `EventSystem.alreadySelecting` 防重入保护；`Move()` 在鼠标点空白清焦（`currentSelectedGameObject == null`）后改以记忆控件 `previous` 为锚点续导；新增 `Current` 只读属性与 `Remember(Selectable)` 显式记忆入口。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）全通过：文档 172 篇 / 763 处本地目标、依赖/元数据/生成产物、AgentKit 契约、Release 0 警告 0 错误、`dotnet format` 0 告警、框架/工具单元测试 **619/619**（`Core` 102、`Data` 132、`Gameplay` 127、`Networking` 105、`Tools` 153）、模板 **13/13** 与 Headless 全部通过；4 个核心包行覆盖率全部达标（`Core` 89.3%、`Data` 85.0%、`Gameplay` 95.6%、`Networking` 93.5%）；`games/Test` 全量 .NET 单测 **298/298**（`Domain` 67、`Application` 197、`Server` 34）全通过。
- Unity **2022.3.16f1** 实测全通过：
  - `tools/verify-unity-minimal.ps1` 无插件导入与模块生命周期验证通过。
  - `tools/verify-game-unity.ps1 -Name Test -RunTests` 全量 EditMode **16/16** + PlayMode **48/48**（共 **64/64**，新增大厅键鼠/手柄失焦恢复与页面返回原卡片聚焦测试 `DeviceSwitchAndPageReturnRestoreUsableFocus`，以及双人副本 P1 键鼠→鼠标清焦→P2 手柄隔离→P1 切手柄续控并退回原卡片的 `TwoSeatFocusStaysOwnedByPlayerOneAcrossKeyboardMouseAndGamepadSwitch`；证据位于 `artifacts/game-unity/Test/20261218-123102-2047e724/EditMode.xml` 与 `PlayMode.xml`）。

## 主线 3：远征与擂台旧档迁移、备份恢复与 `VersionedSaveService` 增强（2026-12-18）

- 反向打磨并同步回 `main` 的框架增强（[VersionedSaveService.cs](../../src/AwithGameFrame.Gameplay/Runtime/GameSave/VersionedSaveService.cs) + [PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Gameplay/PublicApi~/PublicAPI.Unshipped.txt)）：新增只读非变更的 `TryReadMetadataAsync()`（校验 SHA-256 封包并支持主档损坏时只读回退 `.bak`，不触发迁移或改写磁盘）。
- `.NET` 与真实 `Test.Server` 回归通过：
  - `AwithGameFrame.Gameplay.Tests` **127/127**。
  - `ExpeditionSaveCompatibilityTests` **3/3**：覆盖远征 v1→v2 单次迁移、旧内容指纹（`salt-v1-legacy-fp`）保留与错版本拒绝、主档损坏从 v1 `.bak` 恢复、双损坏拒绝、未来 v3 拒绝（及 `TryReadMetadataAsync` 只读探测）与非法 v1 迁移拒绝。
  - `Test.Server.Tests` 定向擂台兼容与集成测试 **5/5**：真实 `Test.Server` 启动将 v1 擂台旧档（含可验证的 Rain Pass 回合帧）迁移至 v2、保留 `.bak` 原始字节、通过 `VerifyRainPass()` 并按原席位令牌恢复会话，同时验证未来 v3 与非法 v1 拒绝。
  - `dotnet format` 与 `verify.ps1 -StaticOnly`（172 篇文档 / 761 处目标）全过。

## 主线 2：双客户端帧录制、首分歧离线复跑与 `Core.Replay` 增强（2026-12-18）

- 反向打磨并同步回 `main` 的框架增强（[DeterministicReplay.cs](../../src/AwithGameFrame.Core/Runtime/Replay/DeterministicReplay.cs) + [PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Core/PublicApi~/PublicAPI.Unshipped.txt)）：`ReplayLog<TFrame>` 新增 `DroppedCount` / `IsTruncated` 截断计数，`DeterministicTickVerifier` 自动保留根因 `FirstDivergence`，`ReplayDivergence.ToString()` 提供单行结构化诊断摘要。
- `.NET` 回归通过：`AwithGameFrame.Core.Tests` **102/102**、`CombatDualControlTests` **7/7**（含双客户端实跑 Tick 23 分歧录制、断线后元数据保留、JSON 导出与 `RainPassReplayVerifier.VerifyTrace` 离线精准复跑），`dotnet format` 与 `verify.ps1 -StaticOnly` 全过。
- Unity **2022.3.16f1** 实测通过：`tools/verify-game-unity.ps1 -Name Test -RunTests -TestMode PlayMode -TestFilter Test.Client.Tests.PvpPresentationTests` **5/5** 全通过（含 Unity 客户端录制实收帧、实时捕获 Tick 18 `StateMismatch`、断线后导出并离线复现，同时修复 `PvpClientShowcase.Update` 在 `JoinAsync` 返回前未消费主线程分歧消息队列的问题；证据位于 `artifacts/game-unity/Test/20261218-115845-7a13b99e/PlayMode.xml`）。

## 主线 1：双人远征跨段恢复、席位重连与 `GameHostBehaviour` 生命周期回归（2026-12-18）

- 反向打磨并同步回 `main` 的 2 项框架修复：
  1. [GameHostBehaviour.cs](../../adapters/unity/Runtime/Engine/Hosting/GameHostBehaviour.cs)：新增 `ShutdownToken` 与 `OnClosing()`，并在 `ShutdownAsync()` 调用 `Host.StopAsync()` 前等待正在执行的 `OnStartedAsync()` 收尾，消除加载中途取消/关闭时的并发释放竞态。
  2. [ContentUpdateService.cs](../../src/AwithGameFrame.Networking/Runtime/Content/ContentUpdateService.cs)：将临时分片目录 `partials/<fp>/<hash>.part` 缩短为 16/24 位前缀，为 Unity Mono Windows `MAX_PATH` 释放 88 字符余量（保持完整 SHA-256 校验与已安装版本目录兼容）。
- `.NET` 回归通过：`AwithGameFrame.Networking.Tests` **105/105**、`CoopExpeditionSessionTests` **4/4**、`dotnet format` 与 `verify.ps1 -StaticOnly` 全过。
- Unity **2022.3.16f1** 实测通过：`tools/verify-unity-minimal.ps1` 无插件导入与生命周期通过（`artifacts/UnityMinimalValidation/371d3bc1f0d74d68899602e76fa9385e/Editor.log`）；`tools/verify-game-unity.ps1 -Name Test -RunTests` 全量 EditMode **16/16** + PlayMode **45/45**（含新增双人远征取消、初始化失败重试、关闭失败重试、跨段 Rest 恢复与中途 P2 断连重连用例，证据位于 `artifacts/game-unity/Test/20261218-114148-5f52c4c9/summary.json`）。

## `dev` 分支 `games/Test` 接入 M1–M4 护栏与 Unity 2022.3.16f1 回归（2026-12-18）

- 在 `dev` 分支合入 `main` 的 M1–M4 全部能力（保留 `games/Test`），并将 `AwithGameFrame.Analyzers` 编译期分析器直接接入 `Test.Domain`、`Test.Application` 与 `templates/game-workspace` 模板。
- 通过真实工程压测捕获并修复两处框架工具缺口（已同步回 `main`）：
  1. `tools/game.ps1`、`tools/verify.ps1` 与 `awith check domain` 支持 `OutputItemType="Analyzer" ReferenceOutputAssembly="false"` 形式的本地分析器项目引用。
  2. `tools/game.ps1` 改由 `Application` 独立输出目录收集便携产物再拷贝至 `stage`，避免 `dotnet build --output` 将分析器 DLL 与多语言卫星目录混入客户端 DLL 分发包。
- `awith check` 扫描 `games/Test` 全量通过：`domain`（1 项目 / 18 源文件）、`unity-meta`（1415 份 `.meta` / 1415 唯一 GUID）、`docs`（172 篇文档 / 757 处本地目标）；`Test.Domain.Tests` **67/67**、`Test.Application.Tests` **192/192**、`Test.Server.Tests` **32/32**（共 **291/291**）全通过。
- `tools/verify.ps1 -CheckFormat -CollectCoverage` 全通过（617/617 框架/工具单测 + 13/13 模板单测，`dotnet format` 0 告警，4 核心包覆盖率达标）。
- Unity **2022.3.16f1** 实测 `tools/verify-game-unity.ps1 -Name Test -RunTests` 通过：同步拆分后的 `com.awithgameframe.unity.verification` 与外部 DLL 后，EditMode **16/16**、PlayMode **44/44**（共 **60/60**）全通过（证据位于 `artifacts/game-unity/Test/20261218-103831-865eadb7/summary.json`）。

## M4 外部独立仓库全闭环狗食实测与 v0.2.0 发布准备（2026-12-17）

- 外部独立游戏仓库全闭环实测（`tools/verify-external-dogfood.ps1 -Configuration Release -EditorPath '<Unity 2022.3.16f1>'`）通过：
  - 在仓库外独立目录仅通过本地打包的 `0.2.0` NuGet 包完成 `AwithGameFrame.Cli`（`awith`）工具安装、`awith skills init --target all`（生成 12 份 `.agents`/`.claude`/`.cursor` 技能文件）、`DogfoodGame.Domain` 引入 `AwithGameFrame.Analyzers` 编译期拦截 `AWITH001`、纯规则 + `DogfoodGame.Application` 单元测试及 `awith check domain` / `docs` / `coverage`（Domain/Application 行覆盖率 100.0% >= 80.0%）全通过。
  - 实测期间定位并修复了两处真实外部消费边界：`awith check domain` / `verify.ps1` 允许 `*.Domain.csproj` 引用带 `PrivateAssets="all"` 的编译期分析器包 `AwithGameFrame.Analyzers`，以及 `awith check docs` 排除 `.nuget-packages`/`.tools`/`.godot`/`.vs` 等本地缓存目录。
  - 外部 Unity **2022.3.16f1** 客户端经 `awith upm link` 写入 5 个本地 `file:` UPM 包（`core`、`data`、`gameplay`、`unity`、`unity-verification`），`--mode git --ref v0.2.0 --dry-run` 预演通过，`awith check unity-meta`（10 份 `.meta` / 10 个唯一 GUID）通过，并在后台批处理完成 Windows x64 `AWITH_STRIP_VERIFICATION` 干净发行构建，确认 `DogfoodGame.Client.Runtime.dll` 存在且 `DogfoodGame.Client.Verification.dll` 已从 `Managed/` 彻底剥离（证据位于 `artifacts/ExternalDogfoodValidation/20261217-190247-1b9b964b/report.json` 与 `UnityCleanRelease.log`）。

## M3 AI-Native 开发体验与外部接入验证（2026-12-17）

- 仓库外 NuGet 打包与独立消费实测（`tools/verify-packages.ps1 -Configuration Release -IncludeGodot`）通过：除 M2 的 7 个 NuGet 包校验与 `AwithGameFrame.Analyzers` `AWITH001` 编译拦截外，新增验证了外部安装的 `awith` 全局工具执行 `awith skills list`、`awith skills init --target all`（在仓库外临时目录生成 12 份 `.agents`/`.claude`/`.cursor` 技能文件）及 `awith upm link --verification-only`（向外部 Unity `Packages/manifest.json` 注入 `com.awithgameframe.unity.verification` 本地 `file:` 依赖）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：文档 104 篇 / 462 处本地目标通过，Release 构建 0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过，分模块测试共 **617/617**（含 `Tools` 153 项），功能模板 **13/13**，AgentKit 契约与 Headless 通过；4 个核心包行覆盖率全部达标。

## M2 护栏与独立验收分包验证（2026-12-17）

- 仓库外 NuGet 打包与独立消费实测（`tools/verify-packages.ps1 -Configuration Release -IncludeGodot`）通过：打包全部 **7** 个 `0.2.0` NuGet 包（`Core`、`Data`、`Gameplay`、`Networking`、`Analyzers`、`Cli`、`Godot`），验证外部消费者编译运行（`PACKAGE_CONSUMER_PASSED`）、外部 `Sample.Domain` 引入 `AwithGameFrame.Analyzers` 后编译期拦截 `System.IO.File.Exists`（`AWITH001`）且纯净代码零警告通过，以及 `dotnet tool install AwithGameFrame.Cli` 安装并执行 `awith version`、`awith check unity-meta`（27 份 `.meta` / 27 个唯一 GUID）与 `awith check docs`（99 篇文档 / 457 处本地目标）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：Release 构建 0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过，分模块测试共 **615/615**（`Core` 101、`Data` 132、`Gameplay` 126、`Networking` 105、`Tools` 151 含 Roslyn Analyzer 与 `awith` CLI 单测），功能模板 **13/13**，AgentKit 契约与 Headless 通过；行覆盖率 `Core` **89.1%**、`Data` **85.0%**、`Gameplay` **95.6%**、`Networking` **93.5%** 全部达标。
- Unity **2022.3.16f1** 后台批处理实测通过：
  - 独立验证包 `com.awithgameframe.unity.verification`（零 AwithGameFrame 运行时包依赖）通过 `tools/verify-unity-editor-automation.ps1`，输出 `UNITY_EDITOR_AUTOMATION_BATCH_PASSED`（证据位于 `artifacts/UnityAutomationValidation/ccfce01bff5249feb620baf542968be8`）。
  - 瘦身后的 `com.awithgameframe.unity` 通过 `tools/verify-unity-minimal.ps1` 无插件导入与模块生命周期验证（日志位于 `artifacts/UnityMinimalValidation/f1b9deb897ce4860b83a085991f459c1/Editor.log`）。

## 框架质量收尾与 Unity 2022.3.16f1 回归（2026-12-14）

- Unity **2022.3.16f1** 后台批处理实测通过：无插件最小适配验证（`tools/verify-unity-minimal.ps1`）通过 UPM 导入与模块生命周期校验，实测同时定位并修复了 [UiPrototypeDocument.cs](../../adapters/unity/Editor/UiPrototype/UiPrototypeDocument.cs) 在无 `ImplicitUsings` 的 Unity 环境下缺少显式 `using` 的回归（日志位于 `artifacts/UnityMinimalValidation/fe867e9ceac345ba82810710b41f9ae5/Editor.log`）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：4 个核心包公开 API XML 文档注释补齐并正式启用 `CS1591` 编译错误门禁，Release 构建（含 `PublicApiAnalyzers`、`TreatWarningsAsErrors` 与 `DevPanel`）0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过；分模块单元测试共 **604/604**（`Core` 101、`Data` 132、`Gameplay` 126、`Networking` 105 含真实回环故障注入夹具、`Tools` 140），功能模板 **13/13**，AgentKit 契约与 Headless 通过；行覆盖率 `Core` **89.1%**、`Data` **85.0%**（门槛已由 55% 上调至 80%）、`Gameplay` **95.6%**、`Networking` **93.5%** 全部达标。 [验证命令与支持边界](../reference/verification.md)

## 通用旧入口清理与双引擎回归（2026-11-24）

- 标准验证通过框架 **575/575**、模板 **13/13**、AgentKit 契约和 Headless 共享应用。
- Unity **2022.3.16f1** 通过共享样例的后台导入、PlayMode、Windows x86_64 Mono 构建和 Player 运行。证据在 `artifacts/UnityValidation/6bcad226f365421f8d8a10fb05d213a1`。
- Godot **4.5.2 .NET** 通过 SDK 构建、后台导入、PCK 发布与 HTTP 安装及共享应用运行。证据在 `artifacts/GodotValidation/9fa620e96b934478a84a530136ecfc67`。

## Unity 工作区、可选适配与协议流水线（2026-11-24）

- Unity **2022.3.16f1** 后台验证了本地 UPM 方式单独接入版本化存档。隔离工程仅安装 Core、Data、Gameplay 和 Newtonsoft.Json，原有启动组件进入 `Stage`，通过新建存档服务写入并重开读回 `412`。日志与夹具位于 `artifacts/UnitySelectiveAdoption/c2443ae925b048519148b2ac854ec6f4`。
- Addressables **1.21.21** 在同版 Unity 验证了 DLL 工作区接入、两份 localhost HTTP Catalog、同地址版本隔离、旧租约保留，以及独立场景加载和卸载。证据在 `artifacts/UnityAddressablesValidation/018830992c1743df8dd2d5bf9326b76e/client/Fixture`。
- 编辑器自动化后台回归通过。新增断引用夹具验证了对象路径、字段、相机数和场景文件 SHA-256。证据在 `artifacts/UnityAutomationValidation/7b67888b7c3f4cc793ac7bf8109d3b8b`。
- HybridCLR **8.12.0** 的 Windows IL2CPP Player 完成 AOT 补充元数据、更新程序集执行、Player 身份不匹配及篡改拒绝检查。证据在 `artifacts/UnityHybridClrValidation/6c1280dddbc44cb988384ecbd97d2358`。
- 签名内容通过本机 HTTP 下载，使用固定公钥验证后安装，报告在 `artifacts/ContentSignatureValidation/103e84e0c13a4a9b9735831fe935507a/proof/Install-report.json`。
- Protobuf 使用 Buf **1.75.0** 与 Grpc.Tools **2.72.0** 内置 protoc，隔离工作区经 `game.ps1 protocol` 生成、`sync` 构建和分发后，在 Unity **2022.3.16f1** 执行生成类型的序列化与读回；新增消息未重新生成及破坏字段类型两种错误均在构建前检出。证据在 `artifacts/ProtobufWorkspace-78141ad016d24fcc827d193e0cbaadfd`。

## Unity 画面自动验收（2026-11-20）

- Unity **2022.3.16f1 / Direct3D11** 在隐藏的批处理进程离屏渲染 uGUI。正常场景与复拍基准的像素差异为 **0%**。故障夹具检出了出屏、控件重叠、矩形裁切、文字溢出和异常洋红，差异图标出了 **17.99%** 的变化像素。纯黑 PNG 触发了纯色和近黑比例检查。报告和图像在 `artifacts/UnityValidation/ab0de8a4d4674f108e7a60776ff611f0/VisualSmoke`。
- `tools/verify.ps1` 通过，框架 **640/640**、模板 **13/13**，Headless 和 AgentKit 契约通过。

## Unity 后台验证与编辑器自动化（2026-11-19）

- Unity **2022.3.16f1** 的 Windows Mono 样例通过仅构建与后台 Player 冒烟两条路径。`Build-report.json` 分别记录 `runtimeVerified: false` 和 `runtimeVerified: true`。证据在 `artifacts/UnityValidation/082d6a2424cb43fbab3d3fc652a04b9e` 与 `artifacts/UnityValidation/cd7aeabe78bf4d8888542bf3a288acf1`。
- 编辑器自动化默认路径输出 `UNITY_EDITOR_AUTOMATION_BATCH_PASSED`，覆盖独立 UPM 工程的事务预览、失败回滚、项目白名单、检查点恢复与诊断日志采集。证据位于 `artifacts/UnityAutomationValidation/990315cb9061448cac2a5308c2cc1a8c` 与 `artifacts/UnityAutomationValidation/e4179d6e1c7a4b4f87babdcdd34ac5a3`。 [编辑器自动化验证](../reference/unity-editor-automation.md#验证)
- 隔离 `SpecFixture` / `DiagnosticFixture` 工作区通过 `game.ps1 build`、`sync`、`editor.diagnostics` 与 AgentKit 工单交付检查。证据位于 `artifacts/AgentSpecValidation/P0` 与 `artifacts/UnityWorkspaceDiagnosticValidation/P0`。

## 游戏工作区与外部构建：2026-11-02

基于 `03d56ce` 的未提交工作区，公共解决方案与隔离游戏骨架 Release 编译通过，均为 0 警告、0 错误；静态检查、工具契约、外部构建更新与失败保护、模块发现和服务端生命周期的直接检查通过。Unity 分发生成器检查和真实 Godot SDK 编译通过，范围与证据见[本次记录](2026-11-02-game-workspace.md)。

本轮没有创建实际 Unity/Godot 游戏工程，没有执行新分发方式的引擎导入/原生运行、调试或导出；静态客户端标记与占位输入只用于工具分支检查。没有运行 NUnit 或 Demo；现有引擎证据仍保留原日期与范围。

## 代码审查与编译：2026-10-30

在 `5f14d1e` 的未提交工作区完成自有实现与构建清单的规范审查，并修复确认的问题。.NET Release、真实 Godot SDK 项目编译均为 0 警告/错误，Unity 2022.3.16f1 隔离导入与编译通过；依赖/元数据、生成产物与 AgentKit 契约检查通过。范围、修复及本地证据见[审查记录](2026-10-30-code-compliance.md)。

本轮按要求将自动测试专项留待后续，没有为修复增加或重跑 NUnit，也未运行 Demo、PlayMode、Player 或 Godot 场景/导出。下方既有行为验收保留各自日期和源码范围。

## 仓库与开发工具：2026-10-29

在 `e1fbb6b` 上的未提交工作区运行标准验证：Release 构建 0 警告/错误，框架 **638/638**、模板 **13/13**，Headless、文档本地链接、依赖/元数据、生成产物及 11 个模块契约通过。另通过真实 CLI 检查模块发现和按模块生成上下文。环境、命令与本地证据见 [本次记录](2026-10-29-repository-organization.md)。

这次修改涉及仓库文档与开发工具，没有重新执行 Unity/Godot、Player 构建或导出。文档与模块路径检查通过不能替代引擎导入和运行。

## 引擎运行时证据：2026-10-27

以下归纳既有框架与引擎证据，不能当作 2026-10-29 工作区的新引擎验收。

当时在 `c94cc9f` 基线上验证未提交工作区，报告记录工作区已修改；相关代码随后提交为 `e1fbb6b`。报告中的源码状态以原报告为准，不将其改写成对后续提交直接执行的结果。完整叙述及此前记录见[2026-10 历史](history/2026-10.md)。

| 范围 | 2026-10-27 实际结果 | 本地证据路径 |
| --- | --- | --- |
| 标准 verify | 依赖、实例/兼容边界、包元数据、生成检查通过；Release 0 警告/错误，框架 602/602、模板 13/13，Headless 通过 | `artifacts/verify-framework-refinement-final.log`（通用 TRX 已被后续运行覆盖） |
| Unity 2022.3.16f1 最小现代工程 | 无插件导入与真实模块生命周期通过；无 Legacy/Compatibility/DOTween/SQLite 程序集 | `artifacts/UnityMinimalValidation/37aaf600c12e41a38cff36826140c2aa`、`artifacts/verify-unity-minimal-refinement.log` |
| Unity 完整样例 / Windows IL2CPP | 29 项旧适配断言、共享 PlayMode、AssetBundle/HTTP 安装、Player 构建运行及可选提供者/SQLite 原生操作通过 | `artifacts/UnityValidation/33faae0c317f4d63ab5b8ff929aae8e9`、`artifacts/verify-unity-refinement-final.log` |
| Godot 4.5.2 .NET / Windows debug | SDK 构建、PCK/HTTP 安装、原生与导出运行通过，含最终生命周期同步重入回归 | `artifacts/GodotValidation/451e2d83f6364b3eb17e50ecb74d77a5`、`artifacts/verify-godot-refinement-final.log` |
| 元数据 | 63 份移动资源的 GUID 保持唯一对应 | `artifacts/framework-refinement-metadata.json` |

Godot 两份最终运行日志包含 `GODOT_HOST_LIFECYCLE_PASSED`，没有 ERROR、UID 或 ObjectDB 退出泄漏；生命周期覆盖多宿主退出、原退出策略恢复、启动失败、启动期暂停与恢复、离树和同步重入关闭。

Unity 示例记录版本仍为 2022.3.40f1c1，实测为 2022.3.16f1。该次未另跑 Mono、Android、WebGL 或移动设备；Godot 未跑其他平台，远端 CI 也不由本地记录证明通过。2026-10-19 的 Mono 等记录保留在历史中，不扩展为 2026-10-27 工作区的同等证据。

日志与产物位于忽略提交的本机 `artifacts/`，其他机器需按[验证命令](../reference/verification.md)重新执行。后续真正执行新检查时，记录日期、源码状态、命令、实际版本、结果及未执行范围，再更新本页。

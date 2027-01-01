# 最近验证

> 本页在 `main` 分支记录通用框架、引擎适配、开发工具与共享示例的实测证据；`games/Test` 试点工作区的完整玩法与专项验证记录保留在 `dev` 分支。

## 独立工作区开发与玩法验收（2027-01-01）

- `new -Engine godot -ClientOnly -CreateClient` 从空目录生成主场景与 C# 宿主。Windows Godot **4.5.2 .NET** 的 `dev` 完成程序集同步、导入、启动并打印 `AWITH_GODOT_STARTER_READY`，报告无服务端产物。Particle Lab 通过同一客户端构建入口运行 **4/4** 项公式测试和九个预设的原生冒烟。证据在 `artifacts/games/CodexGodotStarterProbe20270101/Debug/dev/20270101-040346-1ead349d` 及 `artifacts/games/ParticleLab/Playtest`。
- `playtest.ps1` 使用游戏内的场景声明。在本机通过 BBads **4/4**、TrunkDuel **2/2**、Particle Lab **1/1**，覆盖战役、重开、离线对局、临时回环服务、机器人与合作。Godot 准备阶段完成导入后，客户端由隔离场景启动。BBads、TrunkDuel 的玩法探针断言音效已播放且宿主关闭后资源已释放，进程退出码为 0，日志无对象泄漏。Linux CI 接入了同一命令，远端运行待验证。 [自动化试玩](../guides/automated-playtesting.md)
- Rain Pass 首次重跑复现环境烘焙克隆不可读天空纹理的错误。烘焙改为引用原导入纹理，动态生成纹理继续随烘焙保存。Unity **2022.3.16f1** EditMode **4/4**、PlayMode **26/26**，新建 Windows64 Player 后使用隔离的冒险、试炼和营地存档完成大厅往返。证据在 `artifacts/game-unity/RainPass/20270101-122335-f51ae913`。
- `verify.ps1 -CheckFormat -CollectCoverage` 通过 **690/690** 项框架及工具测试、**15/15** 项模板测试、覆盖率和 Headless 示例。工具回归覆盖退出时对象泄漏、超时、非零退出与缺少成功标记。另用夹具验证 Player 断言仅接受 JSON 布尔值 `true`。历史 Test 的 L1 入口仍通过 **9/9**。证据在 `artifacts/framework-workflow-usability-verify.log`、`artifacts/PlaytestContract-e9f67751` 及 `artifacts/PlaytestDigest/20270101-121937-5eae78b5`。

## Test 拆分与双引擎独立工作区验证（2026-12-31）

- **Rain Pass · Unity 2022.3.16f1**。迁入的 3D 资产沿用 **133** 个 Unity GUID，.NET Domain、Application、Server 共 **149/149**。真实 Unity EditMode **4/4**、PlayMode **26/26**。独立构建五场景 Windows64 Player，进入并退出冒险、试炼和营地。客户端启动、场景切换、输入所有权交接和音频释放均跑过。证据位于 `artifacts/game-unity/RainPass/20270101-002324-bd4b1002`。
- **BBads · Godot 4.5.2 .NET**。Domain 和 Application 通过 **96/96**。Godot 实测拖放鱼猫、三波打完、星级结算、重开第二关。另验证离线机器人的整局胜负、回环 HTTP 房间、Hard 机器人补位、双方召唤以及轮询时恢复原席位。便携用例覆盖所有战役关卡和无尽前几波。原生证据位于 `artifacts/games/BBads/migration-godot`，服务端探针位于 `artifacts/games/BBads/Online`。
- **TrunkDuel · Godot 4.5.2 .NET**。独立 .NET Domain、Application、Server 共 **119/119**。Godot 原生验证召唤、拖放合成、固定步结算、存档重开、重试、在线机器人和三棋盘合作开战。证据位于 `artifacts/games/TrunkDuel/native`。
- **Particle Lab · Godot 4.5.2 .NET**。原公式 **4/4**，Godot 冒烟访问九个预设，验证公式层、时间轴和 `GameHost` 三秒重播，再等待宿主关闭。证据位于 `artifacts/ParticleLabValidation`。
- 新下载的 Windows Godot .NET 通过官方发布 SHA-512 校验。框架共享 `verify-godot.ps1` 通过原生生命周期、UI/场景、输入、音频、PCK 构建与安装。证据位于 `artifacts/GodotValidation/b32380fcaac44d418c5a7878e6aca0c2`。完整 `verify.ps1 -CheckFormat -CollectCoverage` 通过 **680/680**、模板 **14/14** 和覆盖率门槛。
- 独立工程实测使用 Windows 本机引擎。Linux 的 CI 工作流已接入三个 Godot 项目的冒烟入口。历史 Test 保留跨玩法赛事及原 Unity 2D 专用美术工具。Godot 版的逐场景人工视觉对照、移动设备与独立导出待验收。 [工作区索引](../../games/README.md)

## 开发入口易用性回归（2026-12-31）

- CLI 回归 **16/16** 通过。拼错 UPM 选项或漏填 `--packages` 值均报错，原项目清单逐字保留。`check domain` 按文件生效的 `.editorconfig` 检查混合模块，`--require-projects` 在零匹配时返回失败。另用 `tools/verify-packages.ps1 -Configuration Release -IncludeGodot` 打包并验证全部 **7** 个 NuGet 包和独立消费者。
- 隔离工作区实测 `game.ps1 dev` 在 `client-preflight` 报出缺少 `ProjectSettings/ProjectVersion.txt`，`build` 阶段未执行。`new-module` 生成模块的直接和嵌套 Domain 源文件均由 `AWITH001` 拦截文件 IO。空改动执行两次 `sync` 后，客户端包的 **158** 个文件内容和时间戳一致。修改模块规则后再次同步，目标 DLL 的哈希随之更新。
- `InvokeTaskAsync` 和异步委托误用诊断在 Unity **2022.3.16f1** PlayMode、Windows64 Mono Player 和 Windows64 IL2CPP Player 均通过，日志包含 `UNITY_ASYNC_DISPATCH_PASSED`。证据分别位于 `artifacts/UnityValidation/f89bcbb44add4ef4b2d3261e1651570b` 和 `artifacts/UnityValidation/f612218087d7446a83c2343d8bd41751`。`InspectSlotsAsync` 回归验证空槽、损坏、有效主档、有效备份及旧档元信息，原文件字节保持一致。
- 试玩脚本专项 **7/7**，覆盖零测试、缺报告、保留旧摘要及场景路径检查。真实 `playtest.ps1 -Name Test -WithUnity` 使用 `AWITH_UNITY_EDITOR` 通过 L1 **9/9**、Unity **2022.3.16f1** PlayMode **3/3**。证据位于 `artifacts/PlaytestDigest/20261231-150319-ca39aba6`。使用中文主场景 `Assets/Scenes/入口.unity` 和 ASCII 附加场景的 Windows64 Player 构建通过，证据位于 `artifacts/UnityUnicodeValidation/20261231-145749-d4e8ac95`。该次构建只验证导入和产出。
- `tools/verify.ps1 -CheckFormat -CollectCoverage` 通过，五个框架与工具测试工程 **678/678**、功能模板 **14/14**，覆盖率门槛和 Headless 流程通过。本节 Unity 证据来自 `dev` 的 `09217d1` 未提交工作区，中文场景用独立副本验证。

## 外部接入、工作区同步与 Unity 宿主关闭（2026-12-31）

- 在 .NET SDK **9.0.318** 的临时外部游戏目录，按[外部接入指南](../getting-started/external-adoption.md)从相邻源码运行 CLI 并安装 Skills。隔离 NuGet 缓存后从本地源安装和还原 `awith 0.2.0`，五个本地 UPM 引用均解析到 `package.json`。公共远端缺少 `v0.2.0` 时，`--verify-tag` 返回失败且保留原 manifest。离线预览通过。
- `WorkspaceSyncTests` 的 Unity、Godot .NET 和隔离客户端三项回归均通过。工程缺项在创建构建产物前报告。另用 `game.ps1 sync -Name Test -ClientGameRoot <FixtureRoot> -ClientDirectory Fixture` 完成有效 Unity 工程结构的隔离同步，核对 Application DLL、构建清单和所有权清单。证据位于 `artifacts/WorkspaceSyncValidation/17d4430bce3d467ebba6992e5161bd09`。
- Unity **2022.3.16f1** 在 `dev` 的 `09217d1` 未提交工作区通过 `tools/verify-unity.ps1 -RunSmoke -BuildPlayer -RunPlayerSmoke`。PlayMode 和 Windows64 Mono Player 均输出 `UNITY_HOST_LIFECYCLE_PASSED` 及 `UNITY_SHARED_HOST_PASSED`，覆盖异步启动后主动关闭、并发外部关闭及外部关闭等待启动收尾。证据位于 `artifacts/UnityValidation/bbb6c74dd8bf4a1fbae08cd291448efa`。`tools/verify-unity-minimal.ps1` 的无插件导入与模块生命周期也通过，证据位于 `artifacts/UnityMinimalValidation/bcac9462bc4245b9a71f89e99c307267`。
- `tools/verify.ps1 -CheckFormat -CollectCoverage` 通过，五个测试工程 **658/658**、功能模板 **14/14**，核心包覆盖率门槛和 Headless 流程通过。

## 第 10 轮：三类玩法业界迭代方法调研与落地实测（2026-12-28）

- **业界方法论调研与通用沉淀（[industry-iteration-notes.md](../../games/Test/design/industry-iteration-notes.md)）**：
  - **Layer 1 通用平衡遥测分析器（`AwithGameFrame.Gameplay.Diagnostics`）**：新增零引擎依赖的 [BalanceTelemetryAnalyzer.cs](../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/BalanceTelemetryAnalyzer.cs)（配套 `.meta`、[PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Gameplay/PublicApi~/PublicAPI.Unshipped.txt)、[BalanceTelemetryAnalyzerTests.cs](../../tests/AwithGameFrame.Gameplay.Tests/BalanceTelemetryAnalyzerTests.cs)），落地对标 Riot TFT Balance Framework 与 *Slay the Spire* / *Backpack Battles* 的流派胜率差（Spread）、胜场标准化香农多样性（Normalized Shannon Diversity）及单件道具/遗物 Win-Rate Delta 门禁，`AwithGameFrame.Gameplay.Tests` 全量 **149/149** 通过。
- **三条玩法线落地**：
  - **Rain Pass（动作弹反 · 对标 *Sekiro* / *Sifu*）**：[CombatRun.cs](../../games/Test/src/Test.Application/Runtime/Combat/CombatRun.cs) 新增 `GuardBufferTicks = 6` 防御输入缓冲、`RecoveryGuardCancelTicks = 6` 轻击末段收招防御取消，以及 `RunEarlyGuardCount` / `RunLateGuardHitCount` / `RunBufferedActionCount` / `RunRecoveryCancelGuardCount` / `RunHitsTakenDuringRecovery` / `RunHitsTakenNormal|Heavy|Combo` 诊断计数，[CombatRunIndustryFeelTests.cs](../../games/Test/tests/Test.Application.Tests/CombatRunIndustryFeelTests.cs) **3/3** 通过。
  - **BBads（背包构筑 · 对标 *Backpack Battles* / *Slay the Spire*）**：[BBadsCampaignRules.cs](../../games/Test/src/Test.Domain/Runtime/BBads/BBadsCampaignRules.cs) 与 [BBadsCampaignSession.cs](../../games/Test/src/Test.Application/Runtime/BBads/BBadsCampaignSession.cs) 新增 `RollShopSmoothed`（同次刷新去重、2+ 级商店连续 4 次无 Rare+ 保底、2+ 次刷新主羁绊平滑补位，原 `RollShop` 保持 100% 确定性兼容）；[IndustryBalanceAuditTests.cs](../../games/Test/tests/Test.Application.Tests/IndustryBalanceAuditTests.cs) 40 局 5 羁绊流派审计通过（`Overall Win 92.5%`、`Diversity 0.99`、`Spread 37.5%`）。
  - **M001 TrunkDuel（自走棋 · 对标 *TFT* / *Super Auto Pets*）**：[IndustryBalanceAuditTests.cs](../../games/Test/tests/Test.Application.Tests/IndustryBalanceAuditTests.cs) 在真实固定步 `DuelSession` 完成 4 阵营 × 遗物 64 局后期生态审计（`Overall Win 98.4%`、`Diversity 1.00`、`Spread 6.3%`）。
  - **Unity PvP 等待房间零等待补位**：[PvpClientShowcase.cs](../../games/Test/client/Unity/Assets/Scripts/Combat/Pvp/PvpClientShowcase.cs)（Rain Pass / BBads）与 [TrunkDuelView.Online.cs](../../games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.Online.cs)（M001）均接入 `Bot: Easy / Normal / Hard` 一键服务端补位按钮。
- **四柱一体自动化总报与真实 Unity 2022.3.16f1 实测**：
  - [playtest.ps1](../../tools/playtest.ps1) 升级整合 L1 画像试玩（126 局）+ 业界流派/道具 Win-Rate Delta（104 局）+ PvP 三档天梯（780 局）+ Unity L2/L3 实机遥测；运行 `tools/playtest.ps1 -Name Test -WithUnity` 全绿（证据 `artifacts/PlaytestDigest/iteration-10/digest.md`）：BBads Frame P95 `0.31ms`、M001 Frame P95 `1.76ms`、Rain Pass Telegraph `383ms (N=3)` / 镜头遮挡 `0.0%` / 最大跳角 `1.3°`（14,521 帧） / Frame P95 `0.42ms`，退出码 `0`。
  - 仓库全量门禁：`tools/verify.ps1 -CheckFormat`、`tools/verify-suites.ps1 -CheckFormat`、`Test.Domain.Tests` **96/96**、`Test.Application.Tests` **266/266** 全绿。

## PvP 三档机器人难度梯度体系与服务端补位实测（2026-12-28）

- **Layer 1 通用 PvP 难度评估器（`AwithGameFrame.Gameplay.Diagnostics`）**：
  - 新增零引擎依赖的 [PvpLadderEvaluator.cs](../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/PvpLadderEvaluator.cs)（配套 `.meta` 与 [PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Gameplay/PublicApi~/PublicAPI.Unshipped.txt)），支持 `PvpBotDifficulty`（`Easy / Normal / Hard`）、席位互换循环赛（非镜像复用同种子消噪、镜像推进独立种子）、N×N 胜率/得分矩阵、Elo 评级迭代、先手偏差检测、焦灼率/软锁/平局门禁及 Markdown 战报导出。
  - 新增单元测试 [PvpLadderEvaluatorTests.cs](../../tests/AwithGameFrame.Gameplay.Tests/PvpLadderEvaluatorTests.cs)，`AwithGameFrame.Gameplay.Tests` 全量 **146/146** 通过。
- **三条 PvP 路线公平三档机器人（零属性作弊，纯公共规则/线协议操作）与 780 局循环赛实测（[PvpDifficultyLadderTests.cs](../../games/Test/tests/Test.Application.Tests/PvpDifficultyLadderTests.cs)）**：
  - **Rain Pass PvP**（[PvpBotControllers.cs](../../games/Test/src/Test.Application/Runtime/Combat/Pvp/PvpBotControllers.cs) `RainPassPvpBot`，按弹反/提前格挡帧窗、收招反击与近身间距分层；240 局）：Elo `Easy 630 < Normal 1059 < Hard 1311`，`Normal vs Easy 95.0%`、`Hard vs Normal 82.5%`、`Hard vs Easy 100.0%`，Seat0 偏差 `-1.3%`，平局 `0.0%`，软锁 `0.0%`，P50 `2.6–4.7s`。
  - **BBads PvP**（`BBadsPvpBot`，按双鱼夹心最优阵型概率分层；240 局）：Elo `Easy 846 < Normal 996 < Hard 1157`，`Normal vs Easy 67.5%`、`Hard vs Normal 68.7%`、`Hard vs Easy 88.7%`，Seat0 偏差 `-1.5%`，软锁 `0.0%`。
  - **M001 TrunkDuel PvP**（[DuelPvpBot.cs](../../games/Test/src/Test.Application/Runtime/TrunkDuel/DuelPvpBot.cs)，按随机合成 / 邻格扩散合成 / 满经济循环与空闲食物回收及最优赐福分层；300 局）：Elo `Easy 719 < Normal 1058 < Hard 1222`，`Normal vs Easy 94.0%`、`Hard vs Normal 78.0%`、`Hard vs Easy 90.0%`，Seat0 偏差 `-1.5%`，软锁 `0.0%`。
- **服务端单人 PvP 机器人补位闭环实测（[PvpBotBackfillTests.cs](../../games/Test/server/Test.Server.Tests/PvpBotBackfillTests.cs)）**：
  - [PvpRealtimeModule.cs](../../games/Test/server/Test.Server/Runtime/Pvp/PvpRealtimeModule.cs) 新增 WebSocket `addBot` 协议（配套 `PvpClientSession.AddBotAsync`），[DuelOnlineModule.cs](../../games/Test/server/Test.Server/Runtime/TrunkDuel/DuelOnlineModule.cs) 新增 `POST /trunk-duel/add-bot`（配套 `DuelOnlineClient.AddBotAsync`）。
  - 3 条路线单客户端加 Hard 服务端机器人实战完赛全部通过：Rain Pass 零分歧且生成有效回放证据、BBads 服务端 Hard 机器人 2 鱼阵击败 1 鱼人类并确认 `bot-hard` 身份、M001 服务端 Hard 机器人完整出兵合成并打完对局。
- **全量仓库与游戏门禁通过**：
  - `tools/verify.ps1 -CheckFormat`（`Core` 102、`Data` 136、`Gameplay` 146、`Networking` 111、`Tools` 156、`Template` 14 + 文档/格式/依赖/AgentKit/Headless 全部通过）。
  - `tools/verify-suites.ps1 -CheckFormat`（`Simulation` 6/6、`Server.Cluster` 6/6）。
  - `Test.Domain.Tests` **96/96**、`Test.Application.Tests` **260/260**、`Test.Server.Tests` **37/37** 全绿，已执行 `tools/game.ps1 sync -Name Test` 同步 Unity 工作区程序集。

## 第 9 轮自动化迭代、框架池化实测与 TMP 退出 SIGSEGV 根治（2026-12-28）

- **Unity PlayMode 退出偶发 SIGSEGV 根因定位与修复**：
  - 在隔离快照运行 `BBadsDragInputTests` 100% 复现测试写完 `PlayMode.xml` 后于 `Application::CoreShutdown` 触发的原生段错；对比前后资产发现 [CardDragInfoView.cs](../../games/Test/client/Unity/Assets/BBads/Runtime/Backpack/CardDragInfoView.cs)（`TextMeshProUGUI`）使用的 `→`（Unicode `8594`）缺失于静态主字体 `LiberationSans SDF.asset`，触发 TMP 动态写入 `LiberationSans SDF - Fallback.asset` 并在退出 PlayMode 瞬间引发资产重导入与 `-batchmode -nographics` 退出堆破坏。
  - 将 `CardDragInfoView.cs` 中 4 处 `→` 替换为静态字库原生支持的 `->` 后，定向与全量 PlayMode 均零重导入、零 SIGSEGV、一次干净退出（`Saving results to: ...PlayMode.xml` → `Cleanup mono`，退出码 `0`）。
- **框架技术项推进与 Unity 实测**：
  - `UnityViewFactory` 受控视图池化（`UnityViewPoolOptions` + `OnResetForPool` + `ClearIdlePoolAsync` / `DisposeAsync`）：新增 [PresentationAndAudioIntegrationTests.cs](../../games/Test/client/Unity/Assets/Tests/PlayMode/PresentationAndAudioIntegrationTests.cs) 用例 `UnityViewFactoryPoolingReusesViewsResetsHooksAndReleasesLeasesOnDispose`，在 Unity **2022.3.16f1** PlayMode 实测通过（12ms），验证池化复用同一 `GameObject`、回收回调、`maxIdlePerKey=2` 上限、非池化键直销毁与全部 `ResourceStore` 租约归零释放。
  - `HybridClrBootstrap`：在 [HybridSmoke.cs](../../tools/UnityFixtures/HybridCLR/HybridSmoke.cs) 夹具中接入 `ValidateLoadOrder` 与 `RunAsync` 失败回滚及启动移交校验（待下一轮 IL2CPP Player 夹具复跑实机覆盖）。
- **三条游戏线自动化迭代与全量验证**：
  - **BBads**：L1 Novice 模拟首关正常使用初始金币购买 2 件基础道具，首关首通率由 `2/15` 升至 `15/15`（分布 `7→2, 8→3, 9→1, 11→2, 13→1, 15→6`，总胜率 40%，Standard/Optimal 维持 100%，0% 死锁）。
  - **M001**：L1 Standard/Optimal 败局闭环接入 `EvaluateRosterSwaps` / `TrySwapRosterAndRetry`（Compare Squad）与 `EvaluateFormationMoves`；新增 [TrunkDuelCampaignSessionTests.cs](../../games/Test/tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs) 多流派回归测试 `LateCampaignStagesSupportMultipleDistinctFactionArchetypes`，验证两套零重叠英雄与阵营的 4 人流派（`Dawnwatch+Ironroot` vs `Stormspire+Voidlantern`）均可固定步实战通关第 3–4 章后期关（Stage 12 & 14）。
  - **Rain Pass**：L2/L3 真实引擎遥测（[BoutiqueGameFeelTelemetryTests.cs](../../games/Test/client/Unity/Assets/Tests/PlayMode/BoutiqueGameFeelTelemetryTests.cs)）将敌方真实前摇采样由 1 次扩充为连续 `>= 3` 次，实测 `383–384ms (N=3)`、镜头遮挡 `0.0%` / 最大跳角 `1.1°`（11,954 帧）、Frame P95 `0.48ms`。
- **完整门禁与证据**：
  - `.NET`：`Test.Domain.Tests` **96/96**、`Test.Application.Tests` **257/257**、`Test.Server.Tests` **34/34**、`tools/verify.ps1 -CheckFormat` 全绿（含 5 个主测试工程 + 模板 14/14 + Headless）、`tools/verify-suites.ps1 -CheckFormat` 全绿（`Simulation` 6/6、`Server.Cluster` 6/6）。
  - `tools/playtest.ps1 -Name Test -WithUnity`（证据 `artifacts/PlaytestDigest/iteration-9/digest.md`）：L1 126 局全绿、L2/L3 全绿（BBads P95 `0.29ms`、M001 P95 `1.95ms`、Rain Pass P95 `0.48ms`）。
  - Unity **2022.3.16f1** 全量测试（证据 `artifacts/game-unity/Test/20261228-141859-81b35d49`）：EditMode **16/16** + PlayMode **93/93** = **109/109** 一次全过，退出码 `0`。

## 第 8 轮精品 Demo 打磨（2026-12-20）

- **Rain Pass** 第五章首通前，持弓锁定 Cinder Smith 时可判断是否来得及射中重锤前摇。真实命中增加 18 架势伤害，命中反馈区分重锤被打断和仍会落下。 [第五章弓箭窗口](../../games/Test/design/rain-pass-adventure/verification.md)
- **BBads** 第 5、10 关新增攻击范围内的首领集火。守完原有波次后，若首领仍存活，最多延长 20 个战斗秒。未击杀时显示 **Boss Escaped**，当关星级和晋级不发放。 [首领集火与晋级](../../games/Test/design/bbads-integration/verification.md#首领集火与晋级)
- **M001** 在无待选遗物的败局可比较已解锁替补。2-4 保持默认站位和两次召唤时，原队败北，Vex 预计以 50% 队伍生命获胜，Kael 预计以 47% 获胜，选择 Kael 后实际结算与预测一致。重开可读取替换后的阵容与晋级记录。 [阵容对照](../../games/Test/design/trunk-reproduction/verification.md#精品战役实景)
- .NET Domain 96/96、Application 256/256、Server 34/34，格式和覆盖率门禁通过。126 局固定种子画像的逐局明细与第 7 轮一致，0 局卡死。这批画像沿用原脚本决策，首领集火和换阵从原生场景回归验证。报告和测试结果位于 `artifacts/PlaytestDigest/iteration-8`。
- Unity 2022.3.16f1 的 EditMode 16/16、PlayMode 92/92。第 5 关用实战鱼猫击杀首领并晋级，第 10 关通过原生单位验证随攻击范围切换目标以及首领存活时的超时结算。首次 PlayMode 写完报告后，编辑器退出时发生原生段错。同一快照全量复跑 92/92，退出码 0。原始日志和 `PlayMode-rerun.xml` 位于 `artifacts/game-unity/Test/20261220-170028-a6634b7c`。
- 同一隔离快照单独构建 Windows64 Release，`build-final.json` 记录退出码 0。D3D11 的大厅与双端擂台冒烟 `solo`、`showcase`、`showcase-forfeit` 均通过。1280×720 大厅、毒雾商店和 M001 战役入口截图已目检。试玩版和截图位于同一证据目录的 `Player/Test.exe` 和 `Showcase`。
- 独立战前存档已重新读取，分别停在 Rain Pass 第五章、BBads 第 5 和第 10 关战前商店、M001 的 2-4。两小时有效游玩、实体设备手感与完整人工通关仍待记录。 [战前存档试玩](../../games/Test/design/boutique-demo.md#第-8-轮战前存档)

## 第 7 轮精品 Demo 打磨（2026-12-20）

- **Rain Pass** 盐路首领的中段收招显示连招仍在继续，最后一次收招才显示反击计时。持剑、距离和出手时间合适时出现普通攻击提示。 [盐路复跑](../../games/Test/design/rain-pass-adventure/verification.md#盐路首通前的失败提示)
- **BBads** 第 8 关商店显示毒雾扣减和可买装备的开场攻击、生命、护甲预估。用同一鱼猫布置对照 Iron Bastion 的生存收益与 Alchemist Venom 的攻击收益。 [毒雾关复跑](../../games/Test/design/bbads-integration/verification.md#毒雾关的商店取舍)
- **M001** 战败时可比较现有草稿对同一阵容的影响。4-4 的各次单格换位仍败，在三件待选遗物中选 Grand Tactician’s Standard 后，固定步实战以 10% 队伍生命获胜。 [遗物复跑](../../games/Test/design/trunk-reproduction/verification.md#精品战役实景)
- .NET Domain 96/96、Application 255/255、Server 34/34，格式和覆盖率门禁通过。126 局画像逐种子结果与第 7 轮基线一致。新的 JSON 明细确认 5/6 Rain Pass 新手画像败在盐路首领战、1/6 败在第五章首领战。报告位于 `artifacts/PlaytestDigest/iteration-7`。
- Unity 2022.3.16f1 的 EditMode 16/16、PlayMode 88/88。早期复跑在 BBads 用例之间直接卸载原生场景时发生 Unity 段错，相关用例改用游戏的正常退出再进后，BBads 专项 19/19、全量 PlayMode 88/88，完整日志和结果位于 `artifacts/game-unity/Test/20261220-154212-d6bd6d16` 的 `BBads-fixture.xml` 与 `PlayMode-rerun.xml`。
- 同一快照 Windows64 Release 构建通过。D3D11 大厅与双端擂台的 `solo`、`showcase`、`showcase-forfeit` 均通过。1280×720 毒雾商店截图目检覆盖四张商店卡片、三项预测值和底部操作。试玩版与截图位于同一证据目录的 `Player/Test.exe` 和 `Showcase/bbads-venom-shop-1280x720.png`。
- 两小时有效游玩、实体设备手感与完整人工通关继续按持续目标记录。 [人工试玩入口](../../games/Test/design/boutique-demo.md#人工试玩留痕)

## 第 6 轮精品 Demo 打磨（2026-12-20）

- **Rain Pass** 从首次庭院和盐路的实战接触给出失败提示。PlayMode 覆盖破势后建议闪避、药剂未用完时提醒治疗，以及击中盐路 Boss 连招后段后的反击提示。重试分别恢复庭院和 Boss 检查点。 [Rain Pass 复跑](../../games/Test/design/rain-pass-adventure/verification.md)
- **BBads** 新档领补给后可在首波开始前练习相邻摆放鱼猫。PlayMode 通过正式拖拽先放出不连通的阵形，再修正并触发充能、召唤、完成三波防守。跳过时恢复普通部署，验证首波前鱼猫按原时间轴自动落格。 [BBads 复跑](../../games/Test/design/bbads-integration/verification.md#首次鱼猫连线)
- **M001** 在战役败后重试提供单次换位建议，手动改阵会清除建议。PlayMode 实测 2-4 首败后应用建议再开战获胜，队伍剩余 31% 生命，与固定步预测一致。 [M001 复跑](../../games/Test/design/trunk-reproduction/verification.md#精品战役实景)
- .NET Domain 96/96、Application 253/253、Server 34/34。格式、覆盖率与标准门禁通过。126 局无头画像均未卡死，前后使用同一批种子，通关进度分布一致。新手 BBads 首关通过 2/15，M001 全部打到第 8 关，Rain Pass 有 5/6 停在第 3 章。后两者首关或首章均为 6/6。报告位于 `artifacts/PlaytestDigest/iteration-6`。
- Unity 2022.3.16f1 最终快照 EditMode 16/16、PlayMode 86/86。编辑器在写完 PlayMode XML 后于原生退出阶段返回 SIGSEGV，保留了 `artifacts/game-unity/Test/20261220-140720-c562ad54/PlayMode.log`。此前相邻快照的同一组用例复跑可正常退出。
- 从最终隔离快照单独构建 Windows64 Release，产物在同一证据目录的 `Player/Test.exe`，构建日志为 `Player-build-rerun.log`。`Showcase/report.json` 的 `solo`、`showcase`、`showcase-forfeit` 全通过。D3D11 截图 `Showcase/bbads-starter-layout-1280x720.png` 经目检，首次布置提示可读，波次栏和离场按钮可见。
- 三条路线的实体设备手感和两小时有效游玩仍待人工验收。 [人工试玩入口](../../games/Test/design/boutique-demo.md#人工试玩留痕)

## 自动化试玩闭环（L1–L4）驱动的第 2–5 轮并行打磨与实测（2026-12-20）

- **通用能力反哺与稳定性修复**：
  - `main` 已落地 `PersonaPlaytestHarness`、`GameFeelTelemetry`、`UnityGameFeelProbe`、`tools/playtest.ps1`、`UnityUiSoundPlayer` 限频/混音与 `UnityFeedbackRig` 方向冲击/滚转角。
  - 修复 Windows 上 `JsonFileStorage` / `BinaryFileStorage` 并发写入替换期间因未加锁 `File.Exists` 触发的瞬态 `NotFound` 竞态（[FileStorageIO.cs](../../src/AwithGameFrame.Data/Runtime/Storage/FileStorageIO.cs) 将存在性检查与删除纳入路径锁内，`FileStorageReliabilityTests` 34/34 通过，CI Run `50571889439` 全 7 个任务绿灯）。
- **第 2–5 轮三线并行迭代成果（均在 `dev` 分支落地）**：
  - **Rain Pass（3D 动作弹反冒险）**：第 2 轮落地捷径穿门、弓箭打断敌方前摇 `+18` 架势、`S/A/B/C` 战绩评级与 `CanvasScaler.ScreenMatchMode.Expand`；第 3 轮落地冒险专属营火神龛/捷径提灯、连弹势能与后置 `Physics.Linecast` 防穿墙镜头；第 4 轮落地 **Shadow Step 完美闪避反击**（`+20%` 伤害 / `+25%` 架势）、低血量 `[Q]` 药剂脉冲提示与 **NG+ 晋升按钮**；第 5 轮落地营火一键配装预设（`ParryDuelist / ShadowSkirmisher / IronWarden` 及即时替换通知队列）、Boss 血条阶段指示点（`P1 / P2 / P3`）及玩家高架势（≥75%）预警徽章。
  - **BBads（2D 背包构筑塔防）**：第 2 轮落地关卡对策提示、`[REC]` 商店推荐与 `1x/2x` 战斗倍速；第 3 轮落地免费开局补给箱（L1 新手均存 `51.2s -> 149.3s`）、实时羁绊加成摘要条与战后横幅；第 4 轮彻底排查并消除 3 类运行时帧耗时瓶颈（每帧 Canvas 脏化/字典装箱、每帧 `StatusEffects.GetAll()` 分配与隐藏面板重建、`sortingLayerName` 原生查询与战中同步 `Resources.LoadAll`），新增左上角动态商店徽章（`Shop · 12g · [FREE]` / `[REC]`）、无尽每 5 关里程碑金币奖励与 `AutoPlaceReserveBtn`；第 5 轮修复商店顶栏尾部多余 `|`、新增“下一羁绊断点”顾问与 `[SYN]` 卡片徽章、一键出售仓库冗余道具（`SellReserveBtn`）与零分配 Boss 波横幅。
  - **M001 TrunkDuel（策略合成自走棋）**：第 2 轮落地一键自动排阵、章节对策/羁绊推荐与无尽连胜里程碑；第 3 轮落地第 3–4 章敌人梯度强化、一键最佳羁绊编队、实时琥珀色 Boss 规则药丸与三星清单；第 4 轮落地战后一键连战下一关/无尽 17+ 层按钮（`M001 Next Stage`）、4×4 棋盘格内阵营/职业微标与悬停敌方侦察、无尽每 5 层晋升 Boss；第 5 轮落地 Boss 战后棋盘一键直达遗物抽卡按钮（`M001 Draft Relic`）、羁绊徽章悬停/点选联动高亮场上单位及 16 英雄名册 5 阵营筛选胶囊（排位回放序列化与确定性 `Test.Domain` 保持 100% 逐字节不变）。
- **全量 `.NET`、L1–L4 自动化试玩与真实 Unity 2022.3.16f1 实测 100% 通过**：
  - `Test.Domain.Tests` **96/96**（纯 BCL，`AWITH001–004` 0 错误）、`Test.Application.Tests` **253/253**（较第 1 轮新增 31 项规则与回归单测）。
  - `tools/verify.ps1 -CheckFormat -CollectCoverage` **0 警告 0 错误**：文档 181 篇 / 883 处本地目标、`dotnet format`、框架/工具单测与 14/14 模板全过，4 核心包行覆盖率全达标（`Core` 89.3%、`Data` 84.8%、`Gameplay` 92.6%、`Networking` 92.1%）。
  - `tools/playtest.ps1 -Name Test -WithUnity`（报告 `artifacts/PlaytestDigest/20261220-110800-afc05875/digest.md` / `artifacts/PlaytestDigest/latest.md`）：
    - **L1 126 局画像试玩**（已覆盖一键配装预设、高架势闪避、羁绊断点与仓库清理）全绿且 `0.0%` 死锁：Rain Pass Standard 胜率由 `87.5%` 升至 **`100.0%`**（Optimal `100%`）；BBads Novice 均存 `149.3s`（Standard/Optimal `100%`）；M001 Optimal `47.9s` 快于 Standard `68.4s`。
    - **L2/L3 真实 Unity 引擎手感遥测**：**BBads 稳态帧耗时 P95 `0.47ms`**（由第 3 轮 `30.14ms` 降至亚毫秒级，峰值音频 `1`）；**Rain Pass 帧耗时 P95 `0.58ms`**、真实敌方前摇 `383ms`、镜头遮挡 `0.0%` / 最大跳角 `1.3°`（2913 帧采样）、峰值音频 `5`；**M001 帧耗时 P95 `4.83ms`**（峰值音频 `1`）。
  - **Unity 2022.3.16f1 全量测试与 Release Windows64 Player 实机视觉验收**（证据目录 `artifacts/game-unity/Test/20261220-111616-24e70d42`）：
    - EditMode **16/16** + PlayMode **81/81 = 97/97** 全部通过（较第 1 轮新增 16 项实机 PlayMode 用例），构建 9 场景 Release Player（`artifacts/game-unity/Test/20261220-111616-24e70d42/Player/Test.exe`）。
    - `verify-showcase.mjs`（D3D11 实机冒烟 + 3 轮跨场景 Soak + 双端 PvP `showcase` / `showcase-forfeit`）退出码 `0`：3 轮 Soak 资源持平零泄漏（`meshes=4 / materials=30 / clips=0`），已逐张目检 `showcase-smoke/` 下 D3D11 截图，确认 BBads 商店顶栏无多余 `|`、6 项底部操作按钮单行清晰排布、全部场景无洋红 Shader、无文字重叠截断。

## Test 精品 Demo 深度打磨与全链路实测（2026-12-19）

- **改造清单与三路并行打磨全部落地**（见 [精品 Demo 打磨计划](../../games/Test/design/boutique-polish-plan.md)）：
  - **Rain Pass（3D 动作弹反冒险）**：新增 `StrikeKind`（Normal/Heavy/Combo）与刀尖甜点闪光、甜点区进度刻度、起手金属音与连弹音高递增、`deflect_clang.wav` 叠加与破势冲击环；顿帧期间同步冻结角色姿势与刀光、震屏与方向冲击后置在 Follow-Lerp 之后、10 采样渐变弧形刀光与零分配受击闪白；防穿墙非对称阻尼镜头、平滑锁定与多目标切锁、菱形瞄准框与庭院小怪微型血条；6 区域氛围/地标与进场横幅、6 位 Boss 三阶段招式/演出对齐、`[E]` 招式视觉与音效；修复 Campfire 抽屉 28px 文本重叠并加固跨切图混音与音频清理。
  - **BBads（2D 背包构筑塔防）**：默认隐藏 `CombatBehaviorPanel`（按 `F1` 呼出）消除左上角遮挡，完善波间自动进店引导、打开商店自动暂停战斗时钟与横竖屏安全布局；拖拽预览置于物品下层并新增吸附半透明幽灵轮廓、扩容格脉冲提示、托盘合体高亮与非法落点抖动反馈；新增 `FishChargedCat` 结对事件、鱼→猫连线与充能脉冲光球、猫卡离散充能点与无鱼警示；接入悬停/点击完整信息卡（DPS/射程/AoE、鱼充能值、进化差值、词缀双色对比）；补齐池化伤害跳字、召唤环爆发、基地受击震动与限频音效（`BBadsBattleAudio`），将战役攻防护甲与 5 种词缀接入实景单位并修复商店 5 羁绊完整显示，缓存 SkeletonData/Sprite 并解除 24 格视图池上限。
  - **M001 TrunkDuel（策略合成自走棋）**：在保持排位回放序列化与确定性结算逐字节兼容前提下，新增只读 `DuelCombatEvent` 与每单位累计战报、`1x / 2x / 3x` 战斗倍速、棋子平滑位移/前冲/远程弹道/暴击与技能飘字/平滑扣血条；新增全盘可合成脉冲高亮、拖拽幽灵、升星与邻格 `+1 LV` 特效及 4★ 显示修复；新增主战场实时 4×4 羁绊侧栏与完整 2/4 档位详情、稀有度边框/图标/战力增量三选一遗物卡、可诊断战后每单位伤害条；修复全部 7 处已核实 UI 重叠/裁切，实现高星二段出售确认并统一单一零泄漏音频与立绘缓存。
  - **ShowcaseHub 统一门面**：首排精品卡片升级品类/体量徽章、动态焦点高光条、分区分割线与键鼠手柄指引，并在 `-showcase-capture yes` 扩展全路线 D3D11 合成截图与洋红像素自动断言。
- **`.NET` 与质量门禁 100% 通过**：
  - `Test.Domain.Tests` **96/96**（纯 BCL，`AWITH001–004` 0 错误）、`Test.Application.Tests` **222/222**、`Test.Server.Tests` **34/34**。
  - `tools/verify.ps1 -CheckFormat` **0 警告 0 错误**（`dotnet format` 通过、文档 180 篇 / 874 处本地目标、Domain 纯度与 Unity 元数据全过、框架/工具 **643/643**、模板 **14/14**、Headless 通过）。
  - `tools/verify-suites.ps1 -CheckFormat` **0 警告 0 错误**（`Simulation` 6/6、`Server.Cluster` 6/6）。
- **Unity 2022.3.16f1 编辑器测试与 Release Windows64 Player 实机冒烟 100% 通过**：
  - 本地 `games/Test/client/Unity` 已执行 `tools/game.ps1 build -Name Test` 与 `sync -Name Test`。
  - `tools/verify-game-unity.ps1 -Name Test -RunTests -ReleasePlayer`（`ShowcaseHub` + 全部 8 个玩法场景）：EditMode **16/16**、PlayMode **65/65**（含 `BoutiqueDemoSoakTests` 及本轮三路新增 PlayMode 回归用例）全部通过，构建产物位于 `artifacts/game-unity/Test/20261219-142957-04002b4a/Player/Test.exe`。
  - `verify-showcase.mjs`（`-showcase-smoke` + `-showcase-capture yes` + 双端擂台 PvP）：`solo`、`showcase`、`showcase-forfeit` 全通过（退出码 `0`）；3 轮跨场景 Soak 资源计数全程持平零泄漏（`meshes=4 / materials=15 / clips=0`），报告与 11 张 D3D11 截图位于 `artifacts/game-unity/Test/20261219-142957-04002b4a/Showcase/`。逐张目检确认 ShowcaseHub（720p/1080p/loading/error）、Rain Pass 实战、BBads 实景与商店、M001 棋盘与战役覆盖层均无洋红 Shader、无文字重叠截断、无死锁按钮、层级清晰。
  - `games/Test/scripts/verify/verify-rain-pass.ps1`（`CombatShowcase` Release Windows64 Player）：退出码 `0`、`passed=true`、`result=Victory`、`bowVerified=true`（`deflects=12`、`finishes=5`，Cedar Grove / Salt Causeway / Ember Foundry / Cedar Sentinel 四条路线全胜，报告位于 `artifacts/game-unity/Test/20261219-143455-179fe340/RainPassSmoke/result.json`）。
- **待人工试玩验收项**：实体键鼠/Xbox 手柄连续 ≥ 2 小时有效游玩手感、中后期数值曲线与完整通关留痕（启动入口见 [精品 Demo 试玩与验收](../../games/Test/design/boutique-demo.md#人工试玩留痕)）。

## Test 精品 Demo 持续打磨首轮（2026-12-19）

- Rain Pass 首章增加可跳过的无伤练习。Unity 以虚拟手柄正常输入实测格挡或弹反、闪避、进入三人庭院与重开。 [Rain Pass 首章练习](../../games/Test/design/rain-pass-adventure/verification.md)
- BBads 从第 6 关验证霜雾改变鱼的实际充能节奏，按战斗钟到期，暂停时停止计时。另用隔离档验证结算后立即重开、退出与重进，读回星级、第二关和库存。 [BBads 验收](../../games/Test/design/bbads-integration/verification.md)
- M001 在备战选中敌人显示实战属性，重试沿用站位、食物和召唤序列。2-4 的 .NET 实战回归验证只调整 Vespera Shroud 站位即可从败转胜。 [M001 战役实景](../../games/Test/design/trunk-reproduction/verification.md#精品战役实景)
- Unity 2022.3.16f1 EditMode 16/16、PlayMode 61/61，通过前台计时逻辑、真实场景输入和恢复用例。Windows64 Release 的 `solo`、`showcase` 与 `showcase-forfeit` 均通过，报告及 Player 位于 `artifacts/game-unity/Test/20261219-130032-695cae5c`。
- `tools/verify.ps1 -CheckFormat -CollectCoverage` 通过。Test.Domain 96/96、Application 216/216、Server 34/34，结果位于 `artifacts/TestResults/boutique-polish-*.trx`。本地 Test Unity 工程已通过 `game.ps1 sync -Name Test` 更新。
- 后续人工试玩按持续目标记录。`-boutique-playtest` 可选记录前台路线访问时长，人工记录还需扣除闲置和非战役操作。 [持续打磨目标和记录入口](../../games/Test/design/boutique-demo.md#持续打磨目标)

## Test 三条精品 Demo 试玩推进（2026-12-19）

- Rain Pass 从大厅直达战役。Unity 用预置的第三章存档验证恢复盐路、实战击败 Boss、通过结算进入第四章、重开保留新地区及只写入一次奖励。六章使用三套地图，第一、四、六章有独立 Boss 招式，来袭提示读取实际前摇。 [试玩路径与调研](../../games/Test/design/boutique-demo.md)
- BBads 用实际背包拖放验证合法格、拒绝落点、合并和鱼猫充能。商店购入可投放到托盘。Unity 实测首关三波共四名敌人，次关三波共五名敌人且应用更高属性，基地撑过时间轴后结算。 [BBads 验收](../../games/Test/design/bbads-integration/verification.md#战役首两关验收)
- M001 的战役备战使用实际棋盘，胜负与星级由终局决定。Unity 从大厅进入 1-1，调整站位、通关、放弃下一场并重开读档。独立的 .NET 实战打通战役 16 关与无尽第 17 层，排位回放规则序列化与 `075eafa` 基线逐字节一致。 [M001 验收](../../games/Test/design/trunk-reproduction/verification.md#精品战役实景)
- `tools/verify.ps1 -CheckFormat -CollectCoverage` 通过，框架和工具 643/643、模板 14/14，四个核心包覆盖率达标。Test.Domain 96/96、Application 212/212、Server 34/34。Unity 2022.3.16f1 的 EditMode 16/16 和 PlayMode 57/57 全通过，报告及 Release Windows64 Player 位于 `artifacts/game-unity/Test/20261219-102618-7bb20d52`。
- Release Player 实测大厅三轮进出、键盘导航、虚拟手柄进入 Rain Pass Adventure、取消加载、故障重试及旧委托损坏存档返回。每轮清理后网格 4、材质 14、音频剪辑 0，计数持平。截图覆盖 1280×720 和 1920×1080 的大厅、加载和错误画面，证据位于本次验证目录的 `Showcase/`。
- 12 月 18 日基线和本轮首个 Player 都复现了擂台冒烟探针提前检查 Ready 按钮的故障。探针改为等待原生按钮可用后，两个 Release Player 完成擂台赛并验证另一场中途弃权。`Showcase/report.json` 的 `solo`、`showcase`、`showcase-forfeit` 均通过。
- 两小时完整人工试玩、实体设备手感和后期关卡平衡仍待验收。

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

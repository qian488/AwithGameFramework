# 最近验证

> 本页在 `main` 分支记录通用框架、引擎适配、开发工具与共享示例的实测证据；`games/Test` 试点工作区的完整玩法与专项验证记录保留在 `dev` 分支。

## 自动化试玩闭环（L1–L4）驱动的第 2–4 轮并行打磨与实测（2026-12-20）

- **通用能力反哺与稳定性修复**：
  - `main` 已落地 `PersonaPlaytestHarness`、`GameFeelTelemetry`、`UnityGameFeelProbe`、`tools/playtest.ps1`、`UnityUiSoundPlayer` 限频/混音与 `UnityFeedbackRig` 方向冲击/滚转角。
  - 修复 Windows 上 `JsonFileStorage` / `BinaryFileStorage` 并发写入替换期间因未加锁 `File.Exists` 触发的瞬态 `NotFound` 竞态（[FileStorageIO.cs](../../src/AwithGameFrame.Data/Runtime/Storage/FileStorageIO.cs) 将存在性检查与删除纳入路径锁内，`FileStorageReliabilityTests` 34/34 稳定通过）。
- **第 2–4 轮三线并行迭代成果（均在 `dev` 分支落地）**：
  - **Rain Pass（3D 动作弹反冒险）**：第 2 轮落地捷径穿门（`EnterGateViaShortcut`）、弓箭打断敌方前摇 `+18` 架势、`S/A/B/C` 战绩评级与 `CanvasScaler.ScreenMatchMode.Expand` 防窄屏重叠；第 3 轮落地冒险模式专属营火神龛/捷径提灯、连弹势能（`HasDeflectMomentum`，≥3 连弹 `+20%` 剑架势）与后置 `Physics.Linecast` 防穿墙镜头；第 4 轮落地 **Shadow Step 完美闪避反击**（`PerfectDodgeCounterTicks = 120`，下一次近战斩击 `+20%` 伤害 / `+25%` 架势并纳入战绩评级）、低血量（≤40% 且有药剂）脉冲 `[Q]` 药剂提示，以及营火抽屉与第 6 章胜利面板的 **NG+ 晋升按钮**（`Rain Pass NG Plus Button`）。
  - **BBads（2D 背包构筑塔防）**：第 2 轮落地关卡对策提示、`[REC]` 商店推荐与 `1x/2x` 战斗倍速；第 3 轮落地免费开局补给箱（将 L1 新手均存从 `51.2s` 提升至 `149.3s`）、实时羁绊加成摘要条与战后总结横幅；第 4 轮彻底排查并消除 3 类运行时帧耗时瓶颈（`BackpackPresenter`/`ItemView` 每帧 Canvas 脏化与字典装箱、`BBadsCampaignSession`/`BBadsCampaignHud` 每帧 `StatusEffects.GetAll()` 分配与隐藏面板重建、`UnitView` 每帧 `sortingLayerName` 原生查询与战中同步 `Resources.LoadAll`），并新增左上角动态商店状态徽章（`Shop · 12g · [FREE]` / `[REC]`）、每 5 关无尽里程碑金币奖励（15/20/25 关起）及 `AutoPlaceReserveBtn` 仓库一键自动摆格。
  - **M001 TrunkDuel（策略合成自走棋）**：第 2 轮落地一键自动排阵（`Auto Arrange`）、章节对策/羁绊推荐与无尽连胜里程碑；第 3 轮落地第 3–4 章敌人梯度强化、一键最佳羁绊编队（`M001 Auto Build Squad`）、实时琥珀色 Boss 规则药丸与三星清单；第 4 轮落地战后一键连战下一关/无尽 17+ 层按钮（`M001 Next Stage`）、4×4 棋盘格内紧凑阵营/职业微标（`DW·VGD` 等）与悬停敌方侦察详情、无尽每 5 层（20/25/30…）晋升 Boss 规则药丸与金币奖励（排位回放序列化与确定性核心公式保持 100% 逐字节不变）。
- **全量 `.NET`、L1–L4 自动化试玩与真实 Unity 2022.3.16f1 实测 100% 通过**：
  - `Test.Domain.Tests` **96/96**（纯 BCL，`AWITH001–004` 0 错误）、`Test.Application.Tests` **247/247**（较第 1 轮新增 25 项规则与回归单测）。
  - `tools/verify.ps1 -CheckFormat -CollectCoverage` **0 警告 0 错误**：文档 181 篇 / 882 处本地目标、`dotnet format`、框架/工具单测与 14/14 模板全过，4 核心包行覆盖率全达标（`Core` 89.3%、`Data` 84.8%、`Gameplay` 92.6%、`Networking` 92.1%）。
  - `tools/playtest.ps1 -Name Test -WithUnity`（报告 `artifacts/PlaytestDigest/20261220-104116-1655c541/digest.md` / `artifacts/PlaytestDigest/latest.md`）：
    - **L1 126 局画像试玩**（`Novice / Standard / Optimal / Fuzzer`）全绿且 `0.0%` 死锁（BBads Novice 均存 `149.3s`，Standard/Optimal `100%`；M001 Optimal `47.9s` 快于 Standard `68.4s`；Rain Pass Standard `87.5%` / Optimal `100%`）。
    - **L2/L3 真实 Unity 引擎手感遥测**：**BBads 稳态帧耗时 P95 从 `30.14ms` 降至 `0.32ms`**（峰值音频 `1`）；**Rain Pass 帧耗时 P95 `0.52ms`**、真实敌方前摇 `383ms`、镜头遮挡 `0.0%` / 最大跳角 `1.3°`（3416 帧采样）、峰值音频 `5`；**M001 帧耗时 P95 `2.49ms`**（峰值音频 `1`）。
  - **Unity 2022.3.16f1 全量测试与 Release Windows64 Player 实机视觉验收**（证据目录 `artifacts/game-unity/Test/20261220-103440-012c3dd2`）：
    - EditMode **16/16** + PlayMode **78/78 = 94/94** 全部通过（较第 1 轮新增 13 项实机 PlayMode 用例），构建 9 场景 Release Player（`artifacts/game-unity/Test/20261220-103440-012c3dd2/Player/Test.exe`）。
    - `verify-showcase.mjs`（D3D11 实机冒烟 + 3 轮跨场景 Soak + 双端 PvP `showcase` / `showcase-forfeit`）退出码 `0`：3 轮 Soak 资源持平零泄漏（`meshes=4 / materials=30 / clips=0`），已逐张目检 `showcase-smoke/` 下 ShowcaseHub、Rain Pass 实景、BBads 实景与商店、M001 棋盘与战役界面共 6 张 D3D11 截图，确认无洋红 Shader、无文字重叠截断、新按钮与徽章层级清晰。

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

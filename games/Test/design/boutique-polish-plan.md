# Test 精品 Demo 打磨计划（Boutique Polish Plan）

> 目标：在 `dev` 分支将 `games/Test` 中的三条核心精品 Demo 路线（**Rain Pass**、**BBads**、**M001 TrunkDuel**）与统一入口 **ShowcaseHub**，从“功能闭环可用”提升至“对外可上手试玩的精品 Demo 水准（≥ 2 小时纵深、操作手感与视觉反馈扎实、零内存/音频泄漏、结构不腐化）”。
> 架构硬边界：`Test.Domain` 保持纯 BCL（`AWITH001–004` 零错误）、不引入氪金/支付/广告系统、所有新增 Unity 脚本/资源补齐唯一 GUID 的 `.meta`、不破坏 Layer 1–4 单向依赖，且保持 M001 排位回放规则序列化与 `075eafa` 基线兼容。

## 一、社区共识调研基线

1. **3D 动作弹反冒险（Rain Pass）**：参考类魂 / 只狼社区共识与 GDC 打击感总结（Masahiro Sakurai / Sekiro Parry & Telegraph 分析、Steamworks Demo 指南、Xbox XAG 103 跨感官提示）：
   - **前摇可读性**：招式分级（普通/重击/连段）需有差异化色标与刀尖闪光（进入弹反甜点窗口瞬间闪烁），配合起手金属拉刀音与甜点进度条刻度，不依赖纯文字阅读；
   - **真实顿帧与方向震屏**：命中/弹反/破势的顿帧须同步冻结角色姿势与刀光衰减；震屏须叠加在跟随插值之后并带方向性微冲击，而非被 Follow-Lerp 滤平；
   - **防穿墙与平滑锁定**：球形射线拉近采用“碰墙快拉近、离墙慢回退”的非对称阻尼并设置防穿头最小距离；锁定镜头平滑插值旋转与俯仰，支持多目标切锁与场内小怪微型血条；
   - **多阶段演出与区域节奏**：6 区域各具氛围灯/雾色/地标区分与进场标题横幅，Boss 转阶段（65% / 30%）伴随中心转阶段横幅、重音、光效与招式变化。
2. **2D 背包构筑塔防（BBads）**：参考 *Backpack Battles* / *Backpack Hero* 社区 UX 共识与放置工具分析：
   - **拖拽吸附与半透明幽灵预览**：拖拽时卡片抬升缩放，目标网格下方渲染对齐吸附的半透明轮廓幽灵；合体目标（含托盘合体）以金色高亮并预览进化前后属性差；非法落点给抖动与拒绝反馈；
   - **相邻充能连线与实时脉动**：拖拽预览与实战中直接绘制鱼→猫的方向连线/星标节点与充能脉冲光球，无鱼相邻的猫给出温和提示，猫卡显示离散充能格；
   - **悬停/点选可读性与波间节奏**：支持悬停/点击查看完整 DPS、充能值、合成配方与霜雾/雷暴等词缀加减速对比；胜负结算后主动引导波间商店并自动暂停战斗时钟，将战役攻防羁绊与词缀真正接入实战单位；
   - **战斗反馈与零遮挡**：关闭默认遮挡左上角的调试 IMGUI，补齐池化伤害跳字、基地受击震动与警报、召唤爆发与限频音效。
3. **策略合成自走棋（M001 TrunkDuel）**：参考 *Teamfight Tactics* / 自走棋社区 UX 最佳实践：
   - **合成高亮与升星反馈**：选中或拖拽棋子时全盘脉冲高亮所有可合成同类同星格，附跟随光标的拖拽幽灵；召唤与升星触发缩放弹跳与金环爆发，邻格友军升级显示 `+1 LV` 飘字，修复 4★ 徽章截断；
   - **4×4 羁绊实时可视化**：在主棋盘侧栏常驻 4 阵营 × 4 职业实时激活条（`当前/2/4`）与 2/4 档位悬浮/点击详情，合成/备战实时联动；
   - **三选一遗物与战后诊断**：遗物卡片按稀有度区分边框/徽章并展示预计战力增量，Boss 战后高亮提示待选遗物；结算战报提供每单位伤害/DPS 条、MVP 与胜负归因；
   - **战斗演出与节奏控制**：提供 `1x / 2x / 3x` 战斗倍速切换，补齐棋子位移插值、攻击前冲/远程弹道、暴击/技能/伤害飘字、受击闪白、平滑扣血条与音频统一管理；彻底消除既有 UI 重叠与截断。

---

## 二、三条路线与总控改造清单（严格文件归属隔离）

### 路线 A：Rain Pass（子 Agent A 专属）

| 优先级 | 打磨项 | 精确文件归属 | 状态 |
| --- | --- | --- | --- |
| A1 | **弹反前摇分级、刀尖闪光与分层音效**：在 `Strike`/`FighterView` 增加 `StrikeKind`（Normal/Heavy/Combo）；刀尖在进入弹反甜点窗口时触发闪光，`windupRoot` 标注甜点刻度与重击/连段标签；加入起手金属音效、连弹音高递增与 `deflect_clang.wav` 叠加；提升 `Break` 破势特效与冲击环强度。 | `games/Test/src/Test.Domain/Runtime/Combat/CombatRules.cs`<br>`games/Test/src/Test.Application/Runtime/Combat/CombatRun.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassFighter.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassEffects.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassAudio.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassSound.cs` | 已完成 |
| A2 | **真实顿帧冻结、后置方向震屏、多段刀光与受击闪白**：顿帧期间冻结角色 `Pose` 与 `effects.Advance` 并在子步循环触发顿帧时立即退出；震屏与方向冲击叠加在镜头 Follow-Lerp 之后；升级刀光为平滑多段弧带并重置 `oldTip` 消除重试拉丝；为角色增加 `MaterialPropertyBlock` 受击闪白/受击反馈及玩家受伤屏幕红边。 | `games/Test/client/Unity/Assets/Scripts/Combat/Arena/CombatShowcase.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassEffects.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassFighter.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassSpace.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/PassEffects.shader` | 已完成 |
| A3 | **防穿墙镜头阻尼、平滑锁定切锁与场内小怪血条**：`SphereCast` 采用“碰墙快拉近、离墙慢回退”与防穿头距离保护；平滑插值 `LookRotation` 与锁定俯仰，支持锁定中切锁；升级锁定准星并为未锁定的庭院小怪恢复世界投影微型血条/架势条。 | `games/Test/src/Test.Application/Runtime/Combat/CombatRun.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/CombatShowcase.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/RainPassCombatUguiHud.cs` | 已完成 |
| A4 | **6 区域视觉地标、进场横幅与 Boss 多阶段演出对齐**：按 `AdventureRegionId` 区分 6 章节光雾氛围与场景地标；补齐进区/入 Boss 门淡入横幅；统一 Boss Phase II/III 阈值与招式变化（为 6 位 Boss 补齐多阶段变招，隐藏小怪的伪阶段标签），转阶段触发中心横幅、重音、顿帧震屏与武器光效增强；招式 `[E]` 爆发补齐斩击/箭雨视觉表现。 | `games/Test/src/Test.Application/Runtime/Combat/CombatMap.cs`<br>`games/Test/src/Test.Application/Runtime/Combat/RainPassAdventureSession.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassWorld.Routes.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/CombatShowcase.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/RainPassCombatUguiHud.cs` | 已完成 |
| A5 | **HUD 重叠修复、字体对齐与音频/事件生命周期加固**：修复 Campfire 抽屉 `drawerHeaderMetaText` 与 `upgradeCampfireButton` 的 28px 重叠及窄屏顶栏间距；复用 `RainPassUI.ttf` 与脏标缓存降 GC；跨切图保留玩家音量设置、暂停时停掉 `spatialPool`、退出/销毁时完整解绑事件并清零 `AudioSource`。 | `games/Test/client/Unity/Assets/Scripts/Combat/Arena/RainPassCombatUguiHud.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/CombatShowcase.cs`<br>`games/Test/client/Unity/Assets/Scripts/Combat/Arena/PassAudio.cs` | 已完成 |
| A6 | **Rain Pass 规则与场景回归单测补齐**：为 `StrikeKind`、Boss 多阶段招式/切换、切锁与新反馈逻辑补齐 .NET 单测与 Unity PlayMode 用例。 | `games/Test/tests/Test.Application.Tests/RainPassAdventureSessionTests.cs`<br>`games/Test/client/Unity/Assets/Tests/PlayMode/CombatSceneTests.cs` | 已完成 |

### 路线 B：BBads（子 Agent B 专属）

| 优先级 | 打磨项 | 精确文件归属 | 状态 |
| --- | --- | --- | --- |
| B1 | **修复 HUD 重叠、分辨率适配与波间商店节奏**：将 `CombatBehaviorPanel` 默认设为隐藏（按 `F1` 开启）避免遮挡左上角入口；结算后自动弹出简明战后总结/进店引导，打开商店覆盖层时自动暂停 `BBadsBattleClock`；理顺顶栏、Toast 与词缀条布局避免碰撞。 | `games/Test/client/Unity/Assets/BBads/Runtime/Combat/Diagnostics/CombatBehaviorPanel.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/UI/BBadsCampaignHud.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/UI/BBadsSceneActions.cs` | 已完成 |
| B2 | **拖拽吸附幽灵轮廓、层级修复与托盘合体高亮**：修复预览块盖住拖拽卡的 sibling 层级；渲染对齐网格的半透明物品幽灵与拖拽抬升缩放；拖 `Slot` 扩容卡时显现可解锁邻格轮廓；支持托盘目标合体高亮与非法落点抖动/取消反馈。 | `games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackPresenter.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/ItemView.cs` | 已完成 |
| B3 | **相邻充能连线、实战能量脉冲与离散充能格**：在 `BackpackController.ActivateAdjacentCats` 新增 `FishChargedCat` 结对事件；拖拽/悬停时绘制鱼→猫连线与星标节点；实战充能触发鱼→猫能量脉冲光球；猫卡显示离散充能点与无鱼相连温和提示。 | `games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackController.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackPresenter.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/ItemView.cs` | 已完成 |
| B4 | **悬停/点选可读悬浮卡（DPS/进化差值/词缀加减速）**：为 `ItemView` 接入 `IPointerEnterHandler` / `IPointerExitHandler` / `IPointerClickHandler`；补齐猫的 DPS/射程/AoE、鱼的 `activationAmount`、合体下一阶属性差值预览，以及霜雾/雷暴的基准与修正周期双色对比。 | `games/Test/client/Unity/Assets/BBads/Runtime/Backpack/ItemView.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/CardDragInfoView.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackPresenter.cs` | 已完成 |
| B5 | **战局打击反馈（池化跳字/召唤爆发/基地受击震屏）与战役属性实接**：新增池化世界伤害跳字与召唤环爆发；`PlayerBase` 受击触发镜头微震、血条脉冲与警报；将战役 `AttackPower`/`MaxHealth`/`Armor` 与 5 种词缀接入实景召唤单位，常驻紧凑 2/4/6 羁绊条与带倒计时的词缀横幅，波次切换与 Boss 进场给横幅提示。 | `games/Test/client/Unity/Assets/BBads/Runtime/Combat/CombatPresentationPool.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/CombatActor.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/PlayerBase.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/BaseHealthBarView.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/UnitView.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Backpack/BackpackSummonBridge.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/CombatSpawner.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/UI/TimeWavePresenter.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/UI/BBadsCampaignHud.cs` | 已完成 |
| B6 | **限频战斗/背包音效与资源池零泄漏加固**：封装带冷却限频的 `BBadsBattleAudio`（复用 `UnityUiSoundPlayer` 并在销毁时彻底释放）；缓存 `UnitView` 的 `SkeletonDataAsset`/Sprite 与 `WorldHealthBar` 精灵消除每次刷怪卡顿；允许 `BackpackPresenter` 视图池弹性扩容突破 24 上限；补齐 .NET 与 PlayMode 回归测试。 | `games/Test/client/Unity/Assets/BBads/Runtime/Audio/BBadsBattleAudio.cs`（含 `.meta`）<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/UnitView.cs`<br>`games/Test/client/Unity/Assets/BBads/Runtime/Combat/WorldHealthBar.cs`<br>`games/Test/tests/Test.Application.Tests/BBadsCampaignSessionTests.cs`<br>`games/Test/client/Unity/Assets/Tests/PlayMode/BBadsDragInputTests.cs` | 已完成 |

### 路线 C：M001 TrunkDuel（子 Agent C 专属）

| 优先级 | 打磨项 | 精确文件归属 | 状态 |
| --- | --- | --- | --- |
| C1 | **战斗演出、只读战报事件流与 `1x/2x/3x` 倍速控制**：在 `DuelFight` 不改任何既有确定性结算数学与排位回放序列化的前提下，额外记录只读每帧战斗事件（攻击者/受击者/伤害/暴击/技能/击杀）与单位累计战报（`DamageDealt`/`DamageTaken`/`Kills`/`CritCount`/`SkillCasts`）；在 `TrunkDuelView` 与 `DuelBoardUi` 加入 `1x / 2x / 3x` 倍速切换、`DuelBoardUi.Tick(dt)` 驱动棋子位移插值、近战前冲/远程弹道、暴击/技能/伤害飘字、受击闪白与平滑扣血条。 | `games/Test/src/Test.Domain/Runtime/TrunkDuel/DuelFight.cs`<br>`games/Test/src/Test.Application/Runtime/TrunkDuel/DuelSnapshot.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs` | 已完成 |
| C2 | **合成高亮脉冲、拖拽幽灵、升星与邻格升级特效**：选中或拖拽棋子时全盘高亮脉冲所有 `CanMerge` 兼容格；拖拽时显示跟随指针的棋子幽灵；召唤/升星触发缩放弹跳与金色爆发环；邻格升级显示 `+1 LV` 飘字；修复 `FormatStarBadge` 支持显示 `★★★★`（4 星）。 | `games/Test/src/Test.Domain/Runtime/TrunkDuel/DuelBoard.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.Campaign.cs` | 已完成 |
| C3 | **4 阵营 × 4 职业主战场实时羁绊条与详情提示**：在 `DuelBoardUi` 增加紧凑实时羁绊栏（显示已激活/临近档位与 `当前/2/4` 进度），并支持悬停/点击查看 2/4 档位具体加成；在 `TrunkDuelCampaignOverlay` 编队页同样补全未激活/高阶羁绊加成说明，并让激活变动伴随高亮反馈。 | `games/Test/src/Test.Application/Runtime/TrunkDuel/TrunkDuelCampaignBattle.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.Campaign.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelCampaignOverlay.cs` | 已完成 |
| C4 | **三选一遗物卡视觉升级与可诊断战报面板**：按 Common/Rare/Mythic 给遗物卡添加彩色边框、顶部稀有度条、徽章图标与预计 `+Deck Power` 预览；Boss 关后给 Relics 标签加待选红点/引导；移除已装备遗物 6 个截断上限；基于 C1 战报统计渲染每单位伤害/DPS 条、MVP 与胜负原因诊断。 | `games/Test/src/Test.Domain/Runtime/TrunkDuel/TrunkDuelExtendedCatalog.cs`<br>`games/Test/src/Test.Application/Runtime/TrunkDuel/TrunkDuelCampaignSession.cs`<br>`games/Test/src/Test.Application/Runtime/TrunkDuel/TrunkDuelCampaignBattle.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelCampaignOverlay.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs` | 已完成 |
| C5 | **全量修复已核实 UI 重叠/截断、高星防误卖与音频统一**：重排底部栏消除 `SellButton` 与 `supplies`/`selectedHero` 重叠、修复辅助按钮槽 3 与 `timer` 重叠、清理 Campaign 切换键与 `header`、`blessingButtons` 与 `controls`、`toastRoot` 与 `hint`/Footer 的重叠；修复 `StageGrid` 底部裁切与英雄名 `BestFit`；2★+/升级棋子采用二段确认出售；统一 `TrunkDuelView` 与 `TrunkDuelCampaignOverlay` 共享单一 `UnityUiSoundPlayer` 并在暂停/退出时零泄漏释放。 | `games/Test/client/Unity/Assets/Scripts/TrunkDuel/DuelBoardUi.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelCampaignOverlay.cs`<br>`games/Test/client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.cs` | 已完成 |
| C6 | **M001 战报/倍速/合成与回放兼容性单测补齐**：验证战报伤害/击杀/暴击统计准确、确定性与排位回放逐字节兼容、倍速切换与 UI 防重叠/零音频泄漏。 | `games/Test/tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs`<br>`games/Test/client/Unity/Assets/Tests/PlayMode/TrunkDuelTests.cs` | 已完成 |

### 总控与统一门面（主协调器专属）

| 优先级 | 打磨项 | 精确文件归属 | 状态 |
| --- | --- | --- | --- |
| M1 | **ShowcaseHub 门面与跨场景转场一致性收口**：补全首排三条精品 Demo 卡片的视觉徽章/游玩指引/焦点高光与键鼠手柄提示，保证切入/返回转场淡入淡出、焦点恢复与 `AudioSource == 0` 严格一致。 | `games/Test/client/Unity/Assets/Scripts/Showcase/ShowcaseHub.cs`<br>`games/Test/client/Unity/Assets/Scripts/Showcase/ShowcaseHubView.cs` | 已完成 |
| M2 | **三路实景截图采集与全链路验收扩展**：扩展冒烟/PlayMode 与离屏截图采集覆盖 ShowcaseHub 及三条 Demo 关键战斗/商店/棋盘状态，逐张人工级目检确认无洋红 Shader、无文字重叠截断、无死锁按钮且视觉层级清晰。 | `games/Test/client/Unity/Assets/Scripts/Verification/ShowcasePlayerSmoke.cs`<br>`games/Test/client/Unity/Assets/Tests/PlayMode/BoutiqueDemoSoakTests.cs` | 已完成 |

---

## 三、全链路验收摘要（2026-12-19）

- **`.NET` 回归与格式/边界门禁**：`Test.Domain.Tests` 96/96（`AWITH001–004` 0 错误）、`Test.Application.Tests` 222/222、`Test.Server.Tests` 34/34、`tools/verify.ps1 -CheckFormat`（643/643 + 14/14 模板，0 警告 0 错误）、`tools/verify-suites.ps1 -CheckFormat`（12/12，0 警告 0 错误）。
- **Unity 2022.3.16f1 编辑器与 Release Player**：EditMode 16/16、PlayMode 65/65 全通过；ShowcaseHub Release Player（`artifacts/game-unity/Test/20261219-142957-04002b4a/Player/Test.exe`）通过 `verify-showcase.mjs`（`solo` / `showcase` / `showcase-forfeit`，3 轮跨场景 Soak `meshes=4 / materials=15 / clips=0` 零增长）；`CombatShowcase` Release Player 通过 `verify-rain-pass.ps1`（`passed=true`、`result=Victory`、`bowVerified=true`，四路线全胜）。
- **D3D11 截图人工级目检**：覆盖 ShowcaseHub（720p/1080p/loading/error）、Rain Pass 实战、BBads 实景与商店（含 5 羁绊完整显示修复）、M001 棋盘与战役覆盖层，全部零洋红 Shader、零重叠截断、零死锁按钮。详细记录见 [最近验证](../../../docs/validation/latest.md)。

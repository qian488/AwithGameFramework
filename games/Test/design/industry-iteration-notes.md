# 三类玩法业界迭代方法调研与第 10 轮落地记录

本笔记梳理 `games/Test` 三条玩法线对应品类的业界常规迭代方法，并将其中可量化、可自动化的核心工程手段直接落实到通用框架（Layer 1）、玩法规则与 Unity 实机入口中。

## 1. 动作弹反类（Rain Pass · 对标 *Sekiro* / *Sifu* / *Lies of P*）

### 业界迭代做法
1. **输入缓冲与晚收招防御取消**：动作游戏手感迭代的核心是消除“按键被吞”的挫败感。*Sekiro* / *Lies of P* 在闪避与招式末尾提供显式防御缓冲，并允许在轻击收招末段直接取消进格挡/弹反。
2. **帧窗级防御遥测（Early / Perfect / Late）与受击归因**：团队不只看总弹反数，而是细分“提前格挡（仅防御）”“完美弹反”“受击后 1–6 帧内按下格挡（迟按弹反）”以及“在自身收招期挨打 / 按招式类型（Normal / Heavy / Combo）统计受击”，用来定位 Boss 前摇是否反直觉。

### 本轮落地
- [CombatRun.cs](../src/Test.Application/Runtime/Combat/CombatRun.cs)：
  - 新增 `GuardBufferTicks = 6` 防御输入缓冲，闪避或动作尾段按下 `Guard` 会在首个可执行 tick 立刻盖章 `GuardPressed` 并计入 `RunBufferedActionCount`。
  - 新增 `RecoveryGuardCancelTicks = 6` 轻击末段收招防御取消，在剑击 `Recovery` 剩余 `<= 6` tick 时按下 `Guard` 立即取消收招进入完整弹反窗口，计入 `RunRecoveryCancelGuardCount`。
  - 新增动作诊断计数器：`RunEarlyGuardCount`、`RunLateGuardHitCount`、`RunHitsTakenDuringRecovery`、`RunHitsTakenNormal` / `RunHitsTakenHeavy` / `RunHitsTakenCombo`。
- 自动化校验：[CombatRunIndustryFeelTests.cs](../tests/Test.Application.Tests/CombatRunIndustryFeelTests.cs)（3/3 通过）。

## 2. 背包构筑 / Roguelike 塔防类（BBads · 对标 *Backpack Battles* / *Slay the Spire*）

### 业界迭代做法
1. **商店方差平滑与保底机制**：*Slay the Spire* 通过累计未出稀有牌的递进保底消除“连续空过”，*Backpack Battles* 通过同次刷新防重复与职业/羁绊倾向平滑避免玩家连刷商店仍看不到构筑件。
2. **构筑流派平衡与单件道具胜率增量（Pick-Rate & Win-Rate Delta）**：不只看全局胜率，而是统计每个羁绊流派的通关率/平均进度，以及“选了道具 X 相对未选 X 的胜率变化（Win-Rate Delta）”，识别死流派与必选数值怪物。

### 本轮落地
- [BBadsCampaignRules.cs](../src/Test.Domain/Runtime/BBads/BBadsCampaignRules.cs) 与 [BBadsCampaignSession.cs](../src/Test.Application/Runtime/BBads/BBadsCampaignSession.cs)：
  - 新增 `RollShopSmoothed(...)`（保留原 `RollShop(...)` 100% 确定性兼容）：实现单次刷新槽位内去重、2 级及以上商店连续 `>= 4` 次未出 Rare+ 时触发 Rare+ 保底、以及同间歇第 `2+` 次刷新时为主激活羁绊提供定向平滑补位。
  - `BBadsCampaignSession.TryRefreshShop` 自动维护 `NonRareShopRollStreak` 并传入当前最高活跃羁绊。
- 5 羁绊流派与道具 Delta 审计：[IndustryBalanceAuditTests.cs](../tests/Test.Application.Tests/IndustryBalanceAuditTests.cs)（40 局 15 关全流派实测，`Diversity = 0.99`，可直观观测 `Tide Charge` 单核构筑偏弱的 `-30.0%` 信号）。

## 3. 自走棋 / 合成策略类（M001 TrunkDuel · 对标 *Teamfight Tactics* / *Super Auto Pets*）

### 业界迭代做法
1. **Meta 多样性与胜率差门禁（Riot TFT Balance Framework）**：使用多阵营胜率差（Spread）、胜场香农多样性指数（Normalized Shannon Diversity）及遗物/装备胜率增量监控生态健康，防止单一阵容垄断或出现不可用阵营。
2. **零等待单人 PvP 机器人补位**：*Super Auto Pets* / *Clash Mini* / 格斗大厅均支持单人在等待房间直接拉入不同难度档位机器人开赛，同时保持权威结算与回放格式不变。

### 本轮落地
- 通用框架沉淀（Layer 1）：[BalanceTelemetryAnalyzer.cs](../../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/BalanceTelemetryAnalyzer.cs)（配套 [BalanceTelemetryAnalyzerTests.cs](../../../tests/AwithGameFrame.Gameplay.Tests/BalanceTelemetryAnalyzerTests.cs)），把流派胜率差、标准化香农多样性与道具/遗物 Win-Rate Delta 抽离为零引擎依赖的通用诊断器。
- 4 阵营 × 遗物生态审计：[IndustryBalanceAuditTests.cs](../tests/Test.Application.Tests/IndustryBalanceAuditTests.cs) 在真实固定步 `DuelSession` 中评估 4 大阵营（`Dawnwatch / Ironroot / Stormspire / Voidlantern`）共 64 局后期关卡及各遗物 Win-Rate Delta（`Spread = 6.3%`，`Diversity = 1.00`）。
- Unity PvP 等待房间一键添加三档机器人：
  - [PvpClientShowcase.cs](../client/Unity/Assets/Scripts/Combat/Pvp/PvpClientShowcase.cs)：Rain Pass / BBads 等待房间新增 `Bot: Easy / Normal / Hard` 按钮。
  - [TrunkDuelView.Online.cs](../client/Unity/Assets/Scripts/TrunkDuel/TrunkDuelView.Online.cs)：M001 联机等待房间新增 `Bot: Easy / Normal / Hard` 按钮。

## 4. 统一自动化迭代总报

- [playtest.ps1](../../../tools/playtest.ps1) 已整合 L1 画像试玩、业界流派/道具 Win-Rate Delta 审计、PvP 三档天梯循环赛与（可选 `-WithUnity`）L2/L3 实机手感遥测，单命令生成完整 `artifacts/PlaytestDigest/latest.md`。

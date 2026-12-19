# 三条精品 Demo 的试玩与验收

## 持续打磨目标

**进行中。** `dev` 的 Rain Pass、BBads 和 M001 各自交付可独立上手、具备多种有效决策、能完成并能重开的精品 Demo。每条路线按产品方向以至少两小时有实际内容的试玩为目标。2026-12-19 的 Windows Release 是对照版本，首局体验、中后期的决策变化和完整人工通关仍在打磨。 [产品方向](../../../docs/product-direction.md) · [基线实测](../../../docs/validation/latest.md)

| 路线 | 当前优先级 | 本轮玩家验收 |
| --- | --- | --- |
| Rain Pass | 从首次上手到能读懂并应对攻击 | 新档玩家能观察前摇并亲手做出架势应对和闪避，再进入第一章实战。有经验的玩家可直接跳过。 |
| BBads | 让关卡特性影响下一次摆放决策 | 玩家在部署前看到霜雾的影响，开战后能通过鱼猫布局或潮汐羁绊调整实际充能节奏。返回大厅后重进可从战役检查点继续。 |
| M001 | 让备战和复盘帮助玩家调整布阵 | 查看敌方实际属性与首领规则，战败后保留上次阵容重试。2-4 可用同一阵容仅调整 Vespera Shroud 的站位来验证。 |

每轮在 Windows Player 从新档完成首个实战闭环，再从中期存档完成一段有代表性的挑战。按实际发生的卡点选下一轮改动，同时保留一次退出重开和存档恢复记录。完整通关验收逐段记录版本、设备、实际有效游玩时长、卡点和备选打法，扣除挂机、长时间菜单停留和加载。数值加长带来的等待时间另记。自动冒烟持续检查入口、规则和恢复，真人体验记录用于判断手感、后期平衡与两小时目标。 [复跑入口](showcase-hub/verification.md)

当前后续优先项为 Rain Pass 六章的遭遇与区域连续性、BBads 后续关卡词缀和战役中后期平衡、M001 后期阵容多样性。每次处理一段可完整操作的小切片，再更新验收记录。

## 试玩入口

用 Unity 2022.3.16f1 打开 `Assets/Scenes/ShowcaseHub.unity` 后进入 Play，或启动从该场景构建的 Windows Player。首页首排支持鼠标、方向键和手柄方向键选择。初始焦点是 **Rain Pass Adventure**，返回大厅后焦点恢复到启动路线。

| 路线 | 首次试玩 | 回归边界 |
| --- | --- | --- |
| **Rain Pass Adventure** | 新档进入第一章，格挡或弹反一次、再闪避一次，通过 **Enter courtyard** 进入实战。胜利后通过结算进入下一地区，暂停时可用 **Back to Showcase** 返回。 | 重进检查已完成练习后的庭院或保存的地区。可在暂停页跳过练习。另从 **Rain Pass Contract** 接旧委托。 |
| **BBads Battle** | 进入 **Campaign / Shop**，买入道具，选择 **Shop Items: Tray** 后部署。把道具拖到格子上，在落点预览中看放置、合并与相邻充能。 | 观察第 6 关霜雾如何改变充能速度。返回大厅后用原存档重进，检查星级、关卡和库存。 |
| **M001 Duel** | 进入 **Campaign & Roster**，在 1-1 选择 **Prepare Battle**。选中敌人查看属性，在棋盘准备、合成并点击 **Ready**，结算后用 **Retry** 或 **Rematch** 沿用阵容。 | 通关记录和星级在重开后保留。**First Match**、本地练习和联机继续从各自入口进入。 |

## 公开资料

- Steamworks 把 Demo 看作展示核心机制且能代表正式体验的可玩部分。首页因此用操作动词介绍三条路线。项目的两小时目标沿用产品方向，时长需要另做完整试玩计时。 [Steamworks Demos](https://partner.steamgames.com/doc/store/application/demos) · [产品方向](../../../docs/product-direction.md)
- Xbox XAG 112 建议让焦点顺序与视觉顺序一致。首页沿从左到右、从上到下排列，验收覆盖键盘、虚拟手柄及返回焦点。 [Xbox Accessibility Guideline 112](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/112)
- Rain Pass 从大厅直达战役，并以文字和进度条提示敌人出招。交叉参考了缩短开玩路径、让信息跨感官可辨识，以及游戏社区的出招预警做法。 [Game Accessibility Guidelines](https://gameaccessibilityguidelines.com/allow-the-game-to-be-started-without-the-need-to-navigate-through-multiple-levels-of-menus/) · [Xbox Accessibility Guideline 103](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/103) · [Crimson Echo](https://github.com/Sumilys/CrimsonEcho) · [Arena Combat Battlegrounds](https://github.com/gregoresnanos/arena-combat-battlegrounds)
- Backpack Battles 和 Backpack Hero 都将物品位置作为构筑选择。BBads 在实际背包格子上给出预览，并提示实际受影响的道具。 [Backpack Battles](https://store.steampowered.com/app/2427700/Backpack_Battles/) · [Backpack Hero](https://store.steampowered.com/app/1970580/Backpack_Hero/) · [社区放置工具](https://github.com/ottoblep/backpack-battles-solver)
- TFT 社区的阵容工具和模拟器可以先排阵，再观察自动战斗。M001 战役使用可操作的棋盘接收准备动作，并以实战结果更新进度。 [TFTactics Team Builder](https://tftactics.gg/team-builder/) · [Tacticians Academy Simulator](https://github.com/tacticians-academy/teamfight-simulator)

## 运行检查

`BoutiqueDemoSoakTests` 从实际大厅启动三条路线并检查回到大厅时的场景、音频与焦点。Windows Player 的 `-showcase-smoke` 配合 `-showcase-capture yes` 验证键盘、手柄导航和两种分辨率下的界面。实体设备手感、音画观感和逐条通关时长用上面的路径做人工验收。 [大厅复跑与构建命令](showcase-hub/verification.md) · [Rain Pass 防御练习](rain-pass-adventure/verification.md) · [BBads 验收](bbads-integration/verification.md) · [M001 战役实景](trunk-reproduction/verification.md#精品战役实景) · [最近验证](../../../docs/validation/latest.md)

### 人工试玩留痕

从仓库根目录用下述命令启动常规 Windows Player。每次新档验收使用新的目录，重开验收沿用相同的存档子目录与新的记录文件名。需要保留验证程序集，使用正常 Release 构建。

```powershell
$player = '<本轮构建的 Player/Test.exe>'
$run = Join-Path (Resolve-Path artifacts) ('playtest-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $run | Out-Null
& $player -boutique-playtest "$run/visits.jsonl" -adventure-data "$run/rain-pass" `
    -bbads-campaign-data "$run/bbads" -trunk-duel-campaign-data "$run/m001"
```

返回大厅或正常退出时写入该次路线访问的 JSON 行。记录包含 Unity 版本、构建 GUID、路线名、实际经过秒数和前台计时秒数。切到其他窗口自动暂停计时。按 `F8` 可主动暂停与恢复计时，用于休息及非游戏操作。前台计时作为有效游玩时长的上限，游玩者另记长时间暂停、练习或联机及菜单闲置段落。

| 版本 / 路线 / 输入设备 | 起止关卡 | 前台时长 | 扣除等待后的游玩时长 | 实际决策、卡点与下一轮修改 | 重开结果 |
| --- | --- | --- | --- | --- | --- | --- |
| 待本轮真实试玩填入 | | | | | |

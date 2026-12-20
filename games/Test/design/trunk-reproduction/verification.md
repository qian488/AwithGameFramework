# M001 人机对局验收

## 复跑

从仓库根目录运行以下命令。`$unityEditor` 指向本机 Unity 2022.3.16f1 的可执行文件。

```powershell
powershell -File tools/game.ps1 dev -Name Test -SkipEditor -RunServerSmoke
powershell -File tools/unity-editor.ps1 -Name Test -Action editor.diagnostics -EditorPath $unityEditor
powershell -File tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -RunTests
```

打开 `Assets/Scenes/ShowcaseHub.unity` 并选择 **M001 Duel**。准备时点击 **Summon**，把同类同星的英雄拖到一起，对照高亮邻格与合成后的战斗等级。点击 **Ready**，核对回合胜负和生命变化，结束后重开或返回大厅。人工试玩可检查拖拽反馈、临近时间截止时的表现和战斗节奏。

## 结果

| 检查 | 结果 |
| --- | --- |
| Test 开发检查 | .NET 8 下 Domain 65/65、Application 124/124、Server 16/16，本机服务端冒烟通过。固定输入的两种合成落点强化不同友军并产生相反结果。开发报告为 `artifacts/games/Test/Debug/dev/20261201-123300-f67b1260/dev-report.json`。 |
| 实际 Unity 工程 | 同步后用 Unity 2022.3.16f1 对当前 Test 工程后台编译成功。报告保留已有 Spine 与 CombatShowcase 警告。 |
| Unity 编辑器回归 | EditMode 16/16，PlayMode 41/41。真实大厅与场景覆盖指针召唤和拖拽、扩散预览、完整胜负、重开、重复进出和现有特效入口。报告为 `artifacts/game-unity/Test/20261201-203630-7938590f/summary.json`。 |
| Windows Release Player | 包含 M001 的九场景构建成功。现有大厅后台冒烟完成三轮，M001 全局路线由上述 PlayMode 验证。构建及冒烟报告位于 `artifacts/game-unity/Test/20261201-205100-24504630`。 |
| 仓库标准检查 | 框架 587/587、模板 13/13、Headless 和 AgentKit 契约通过。 |

首版使用 4×3 棋盘、三种自建英雄、十字扩散、固定种子以及程序化 uGUI。对局界面沿用 Unity 自带字体，棋盘和英雄标记由 Test 客户端运行时绘制。英雄和时限可以从 [配置源](../../configuration/Data/TrunkDuel.json) 调整。

## 精品战役实景

阵容规划与逐步战斗参考了 TFTactics 的交互式 Team Builder，以及 Tacticians Academy 对双边摆位、寻路、自动攻击和可读战斗时间轴的拆分。M001 的备战直接显示本关敌阵，战报来自同一场棋盘战斗的实际状态。 [TFTactics Team Builder](https://tftactics.gg/team-builder/) · [Tacticians Academy](https://github.com/tacticians-academy/teamfight-simulator)

1. 从 **ShowcaseHub → M001 Duel → Campaign & Roster** 打开战役。新档在 **1-1 Outpost Scouts → Prepare Battle** 进入备战。棋盘左侧是当前六人阵容，右侧是三名守军。
2. 用鼠标点选右侧敌格，或用键盘／手柄移动焦点后确认。查看职业、星级、开战生命、攻击、射程和护甲。首领关还会显示生效条件。将近战放在中线前，远程留在后方。可拖动或点选两个己方格交换位置，空格可直接移入。同英雄、同星级相遇时使用既有合成与邻格等级提升规则。初始食物够召唤两次，点击 **Ready** 开战。
3. 看英雄走位、攻击和血条变化。战役带入当前羁绊和遗物提供的属性及限时开场增益。章节首领的特殊规则会影响护甲、最大生命、攻速或技能伤害。
4. 在终局核对双方存活、剩余队伍生命比例、用时、星级和碎片。如果敌方仍有单位存活，会显示剩余生命最多的敌人。用 **Retry** 或 **Rematch** 回到同一关，核对上一场的站位、合成、剩余食物和敌人侦察选择。可继续调整，也可在备战中用 **Reset** 恢复初始阵容。
5. 胜利后生命比例至少 30% 可得两星，至少 60% 且在关卡目标时间内可得三星。点 **Back to Campaign**，检查战报、下一关解锁和本关可重玩状态。进入 1-2 后在备战点 **Back to Campaign**，1-3 仍锁定。退出并重新进入 M001，1-1 保留最佳星级，1-2 仍可选择。

Windows Player 可使用 `-trunk-duel-campaign-data <目录>` 为新手或中期试玩指定独立的存档目录。

中期策略复跑可用默认六人队，每关召唤两次，1-4 胜利后选择 **Runic Chalk**。2-4 **Heartwood Sovereign** 沿用默认站位会败北，剩下两名敌人。点 **Retry**，只把 **Vespera Shroud** 从左侧第 2 排第 1 格移到第 3 排第 4 格，再开战即可获胜。内部固定步复跑剩余队伍生命 31%，敌方全灭。 [回归用例](../../tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs)

同一败局可以用 **Retry → Suggest Move** 比较当前阵容与一次换位。建议给出起点、落点及预计结果，**Apply Suggested Move** 只摆这一处，随后仍需点 **Ready** 开战。也可按标记手动摆放。手动移动、召唤、合成、出售或重排后，旧建议会清除，可计算当前阵容的新建议。没有单次移动能改善结果时，提示改用召唤、合成或换阵。Unity 路径由 `CampaignDefeatOffersAProjectedMoveThatCanWinTheRetry` 覆盖。 [PlayMode 回归](../../client/Unity/Assets/Tests/PlayMode/TrunkDuelTests.cs)

后期构筑复跑选择 4-4 **Sovereign of Eclipse**。保留默认六人队，已装备 **Runic Chalk** 与 **Thunderhead Drum**，将 **Solen Aegis**、**Lyra Sunbow**、**Bram Oakshield** 升至二星，保留 3-4 首领胜利后待选的遗物。4-4 召唤两次、沿用站位后败北；固定步枚举同一阵容的一次换位仍无法取胜。终局点 **Compare Relics**，三张卡各显示加入该遗物后的预测。**Amber Focus Lens** 和 **Gale Feather Pin** 均预测败北，**Grand Tactician's Standard** 预测以 10% 队伍生命获胜。点该卡的 **Draft & Retry**，检查开战前站位及食物保持，再点 **Ready**，实战剩余生命与预测一致。重新进入只保留已选遗物和本次通关。比较入口仅在已有待选草稿的败局出现。 [固定步回归](../../tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs) · [PlayMode 回归](../../client/Unity/Assets/Tests/PlayMode/TrunkDuelTests.cs)

没有待选遗物时，败局可选择 **Compare Squad**，比较已解锁的场外英雄替换一名队员后的结果，最多公开两种各用不同职业的替补方案。双方按相同的默认布阵与两次召唤比较，预测完成后才由玩家决定是否换人。2-4 使用默认六人、**Runic Chalk**，且已解锁 **Kael Voltguard** 和 **Vex Railshot** 时，原队败北且余两敌。以远程 **Vex Railshot** 替换 **Vespera Shroud** 预测余 50% 生命获胜，以前排 **Kael Voltguard** 替换则预测余 47%。选择 Kael 后重新进入备战，默认部署和两次召唤已经布好，点 **Ready** 实测与预测一致。重开保留选定队员和关卡结果。 [固定步回归](../../tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs) · [PlayMode 回归](../../client/Unity/Assets/Tests/PlayMode/TrunkDuelTests.cs)

专项 Unity 回归为 `Test.Client.Tests.TrunkDuelTests.CampaignDeploysOnTheLiveBoardAndSavesAfterVictory`。领域与应用路径从同一真实棋盘结果结算，覆盖锁定关、提前退出、重复结算、失败不发奖及重开读回。 [PlayMode](../../client/Unity/Assets/Tests/PlayMode/TrunkDuelTests.cs) · [.NET](../../tests/Test.Application.Tests/TrunkDuelCampaignSessionTests.cs)

2026-12-19 用 .NET 从新档打通 16 关和无尽第 17 层。每关召唤两次，章节首领胜利后领取一个遗物。第 8、12、15、16 关首战失败后，各升星一名队员并重试通过。每场自动战斗用时按固定步计算，首关为 3 秒。

同日用 Unity 2022.3.16f1 运行全量 PlayMode 57/57，战役专项通过大厅进出、棋盘拖放、通关、放弃未开战的 1-2 并重开读档。证据位于 `artifacts/game-unity/Test/20261219-101648-cfc7c6fa/PlayMode.xml`。Test.Server.Tests 34/34 通过，排位回放的规则序列化与 `075eafa` 基线逐字节相同。证据位于 `artifacts/trunk-campaign-balance`。

2026-12-20 的 Unity 2022.3.16f1 PlayMode 86/86 通过，覆盖 2-4 实战败北、建议失效、重新应用和反胜，证据位于 `artifacts/game-unity/Test/20261220-135011-24b48569/PlayMode.xml`。TrunkDuel 应用专项 51/51 通过，证据位于 `artifacts/trunk-campaign-tactics/m001-formation-advice.trx`。

同日的 Unity 2022.3.16f1 PlayMode 92/92 通过，覆盖无待选遗物的 2-4 败局、两职业替补比较、选择前排方案、重战获胜和存档读回，证据位于 `artifacts/game-unity/Test/20261220-170028-a6634b7c/PlayMode.xml`。TrunkDuel 应用专项 53/53、联机回放专项 2/2 通过，证据位于 `artifacts/trunk-campaign-tactics`。

## 本机双人、档案与 PvE 试炼

启动服务端和手动试玩步骤见 [工作区入口](../../README.md#m001-对局与试炼) 和 [服务端配置](../../server/Test.Server/README.md#m001-本机双人)。后台构建包含试玩大厅和 M001 场景。`$server` 指向本次 `game.ps1 build -Name Test` 生成的 `Test.Server.dll`，`$player` 指向本次 Windows Player，`$report` 是一个待创建的证据目录。

```powershell
& tools/game.ps1 build -Name Test
$scenes = @(
    'Assets/Scenes/SampleScene.unity',
    'Assets/Scenes/EffectShowcase.unity',
    'Assets/Scenes/CombatShowcase.unity',
    'Assets/Scenes/RainPassCamp.unity',
    'Assets/BBads/Scenes/BBadsBattle.unity',
    'Assets/Scenes/RainPassRaid.unity',
    'Assets/Scenes/RainPassCoopExpedition.unity',
    'Assets/Scenes/TrunkDuel.unity'
)
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -RunTests -BuildScene Assets/Scenes/ShowcaseHub.unity -AdditionalBuildScenes $scenes -ReleasePlayer
node games/Test/verify-trunk-duel.mjs $server $player $report
```

| 检查 | 证据 |
| --- | --- |
| 实际 Unity 工程编译 | Unity 2022.3.16f1 后台检查通过，编辑器日志为 `games/Test/client/Unity/Library/AwithGameFrameAutomation/f8d1f07af0e04c45b659b1a6fb18ae4a.log`。 |
| Test 开发检查 | .NET 8 下 Domain 65/65、Application 138/138、Server 19/19，本机服务端冒烟通过。报告为 `artifacts/games/Test/Debug/dev/20261202-064334-1d60e94d/dev-report.json`。 |
| 试炼入口与窗口 | Unity 2022.3.16f1 的 EditMode 16/16、PlayMode 42/42。通过 **Trials** 进入首关，结算评星和重新打开后解锁第二关，并验证两关的自制配色和缺失配色键诊断。报告为 `artifacts/game-unity/Test/20261202-143550-1667a5d6/summary.json`。 |
| 双 Windows Release Player | 两个 Player 经本机服务进房，执行召唤、合成与开战。对局中暂停其中一侧的轮询，恢复后核对双方棋盘与终局。重启服务后旧房间结束，两端能重新建房。Player 同时验证档案结算、升级与首局邮件。证据为 `artifacts/game-unity/Test/20261202-144704-adb8222b/TrunkDuelPvP/report.json`，对应试玩程序为同级构建目录下的 `Player/Test.exe`。 |
| 档案与活动 | 档案测试覆盖单次奖励、存档迁移、升级和下一局战斗数据。本机 HTTP 用例确认服务重启后能读回阵容、余额和邮件状态。固定时钟用例验证重复领取、活动关闭后仍能完成普通对局，以及下周重置时仍能查询历史领奖记录。 [档案规则](../../tests/Test.Application.Tests/TrunkDuel/DuelProfileTests.cs) · [固定时钟](../../tests/Test.Application.Tests/TrunkDuel/DuelProfileGoalTests.cs) · [本机 HTTP](../../server/Test.Server.Tests/TrunkDuel/DuelLoopbackTests.cs) |

本地 AgentKit 整合任务为 `artifacts/agent/tasks/trunk-m001-local-cycle/task.json`。该任务绑定当前源码和文档，录入开发检查、Unity 测试和文档检查。 [分期工单](board.json) 的依赖状态由独立评审和交接推进。

## 本机 WebGL 与快捷匹配

使用 Unity 2022.3.16f1 的 WebGL 模块。`$player` 指向本次构建的 `WebGL` 目录，`$server` 指向 `game.ps1 build` 生成的 `Test.Server.dll`，`$report` 是待创建的证据目录。`$chrome` 指向本机 Chromium 或 Chrome。

```powershell
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -BuildScene Assets/Scenes/ShowcaseHub.unity `
    -AdditionalBuildScenes Assets/Scenes/TrunkDuel.unity -PlayerTarget WebGL -ReleasePlayer
npm install --prefix artifacts/UnityWebGLTools --no-save playwright-core@1.65.1
node games/Test/verify-trunk-duel-webgl.mjs --player $player --server $server --browser $chrome --output $report
```

手动试玩时，将 `--browser $chrome` 换成 `--serve` 并指定新的输出目录。脚本只监听本机回环，打开它打印的 `M001_WEBGL_URL`。两个客户端可在大厅用 **Find Match** 和不同昵称排队，终局保存后在 **Profile → Match history** 看战绩。大厅的 **M001 Duel** 可单独练习。 [验收规格](webgl-matchmaking.md)

| 检查 | 结果与证据 |
| --- | --- |
| Chromium 快捷匹配 | Unity 2022.3.16f1 WebGL Release 与 Chrome 158.0.8127.38。鼠标召唤并拖拽合成人机完赛，两页从大厅取消、重进队列并自动配对。双方同局四回合完赛，战绩记录对应同一对局 ID，两边各重试结算后余额不变。证据为 `artifacts/game-unity/Test/20261202-174229-5557dee6/M001BrowserFinal/report.json`。 |
| 房间码兼容 | 浏览器用 `--rooms` 建房、入房和双方手动领奖，结果位于同一 WebGL 构建的 `M001BrowserRoomsFinal/report.json`。Windows Player 回归含断线恢复和服务重启重新建房，报告为 `artifacts/game-unity/Test/20261202-155613-edc87e96/M001Windows-Retry/report.json`。 |
| 服务端 | M001 HTTP 专项 6/6，报告为 `artifacts/m001-match-recovery-check/duel-server.trx`。验证正常完赛、重复请求、取消和过期，以及待结算记录已保存、一方写入失败且服务进程被终止时，重启只为缺少收据的一方补发。 |

AgentKit 本地任务位于 `artifacts/agent/tasks/trunk-m001-webgl-match`，其中记录开发与 Unity 验证。浏览器报告另外保存两端控件操作、对局终局与战绩截图。

# M001 竞技运营验收

## 本机复跑

从 **ShowcaseHub** 选择 **Find Match**，使用两个不同昵称入队并正常完成整局。终局核对双方的分数变化。打开 **Profile → Leaderboard** 核对分数及个人名次，并在 **Profile → Season tasks** 领取已完成的任务奖励。使用第三个昵称参与后续对局即可对照排名。启动和房间码回归见 [M001 验证](verification.md)。

以下命令从仓库根目录运行。`$unityEditor` 和 `$chrome` 分别指向 Unity 2022.3.16f1 与 Chromium 可执行文件。`$server` 指向构建生成的 `Test.Server.dll`，`$player` 和 `$webgl` 分别指向本次构建的 `Test.exe` 与 WebGL 目录。两个报告目录需各自指定。

```powershell
& tools/game.ps1 dev -Name Test -SkipEditor -RunServerSmoke
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -RunTests
$scenes = @('Assets/Scenes/TrunkDuel.unity')
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -BuildScene Assets/Scenes/ShowcaseHub.unity -AdditionalBuildScenes $scenes -ReleasePlayer
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -BuildScene Assets/Scenes/ShowcaseHub.unity -AdditionalBuildScenes $scenes -PlayerTarget WebGL -ReleasePlayer
npm install --prefix artifacts/UnityWebGLTools --no-save playwright-core@1.65.1
node games/Test/verify-trunk-duel.mjs $server $player $windowsReport --competitive
node games/Test/verify-trunk-duel-webgl.mjs --player $webgl --server $server --browser $chrome --output $browserReport --competitive
& tools/verify.ps1
```

本机快捷匹配正常完赛后，服务端将收据、分数和任务进度写进同一档案。部分写入失败时客户端显示等待或重试状态，双方等本局保存后可再排队。迟到的上一赛季结果更新该赛季快照，超过保留期的比赛仍保有旧版战绩与对局奖励。

## 工单与证据

AgentKit 初版看板 `test-trunk-competitive-ops` 保留规格、竞技规则和档案的交接。服务端单票与并行的 Application、UI 改动发生写入范围冲突，跨层整合任务在隔离检出中验收，报告位于 `artifacts/worktrees/competitive/artifacts/agent/tasks/trunk-m001-competitive-integration/report.md`。修订看板 `test-trunk-competitive-ops-r2` 记录 12 张工单的范围和依赖。 [看板规格](competitive-ops-board.json)

| 检查 | 结果与证据 |
| --- | --- |
| .NET 和本机服务 | Domain 65/65、Application 146/146、Server 25/25，本机服务端冒烟通过。固定 UTC 时钟覆盖过期领取、赛季重置及上一赛季快照。部分写入用例核对阻止提前重排、重启后只补发失败一侧的分数与任务进度。开发报告位于 `artifacts/worktrees/competitive/artifacts/games/Test/Debug/dev/20261205-085913-44c6c684/dev-report.json`。 |
| Unity 原生测试 | Unity 2022.3.16f1，EditMode 16/16、PlayMode 42/42。报告位于 `artifacts/game-unity/Test/20261205-115247-2a883bbd/summary.json`。同步后的 Test 原工程通过后台编译。 |
| Windows Release Player | 三个本机档案完成三场竞技，实测积分变动和终局进度，两项任务通过实际按钮领取。服务重启后读回排名、战绩与领奖状态。竞技和原有房间恢复报告位于 `artifacts/game-unity/Test/20261205-170453-df2dba7a`。 |
| Chromium WebGL | Chrome 158.0.8127.38 上运行 Unity 2022.3.16f1 的 WebGL Release。三场竞技观察双方终局进度，排名依次为 1075、985、970。两项任务领取后余额为 14 金币、5 碎片，重复结算和领取保持原值。人机鼠标召唤、拖拽合成和房间码领奖也通过。报告及截图位于 `artifacts/game-unity/Test/20261205-170453-26276faa`。 |
| 仓库标准检查 | 框架 587/587、模板 13/13、Headless、生成产物和 AgentKit 契约通过。 |

| 工单 | 验收依据 |
| --- | --- |
| `competitive-spec`、`competitive-domain`、`competitive-profile` | 规格、固定积分规则、存档迁移和跨季补发。 [规格](competitive-ops.md) · [积分测试](../../tests/Test.Application.Tests/TrunkDuel/DuelCompetitiveTests.cs) · [档案测试](../../tests/Test.Application.Tests/TrunkDuel/DuelCompetitiveProfileTests.cs) |
| `competitive-server`、`competitive-settlement-recovery`、`season-tasks` | 匹配完赛、榜外名次、结算重启补发、领取幂等与过期领取。 [匹配测试](../../server/Test.Server.Tests/TrunkDuel/DuelMatchmakingTests.cs) · [排行测试](../../server/Test.Server.Tests/TrunkDuel/DuelCompetitiveServerTests.cs) · [任务测试](../../server/Test.Server.Tests/TrunkDuel/DuelSeasonTaskTests.cs) |
| `competitive-profile-ui`、`competitive-leaderboard-ui`、`competitive-result-ui` | 双端运行报告核对实际按钮、排名和终局分数。Chromium 用本机 HTTP 固定响应验证空榜、加载失败后重试、榜外第 21 名和滚动。 |
| `competitive-windows-smoke`、`competitive-webgl-smoke`、`competitive-integration` | 上表已记录原生版、浏览器版与既有 M001 回归。跨层任务关联当前工作区范围及机器检查。 |

人工体验可从 **ShowcaseHub → Find Match** 开始，重点检查窄窗口中的排行榜滚动、结算文字与任务领奖反馈。

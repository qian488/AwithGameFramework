# M098 Test 新手首局

## 固定流程

M098 使用固定种子 `2` 和当前 Test 的 M001 规则。两回合使用 Guard、Ranger 和 Spark，食物沿用 M001 每回合配置，至少可召唤两次。第一回合在己方第二排第 1、2 格摆放 Ranger 和 Spark，右侧敌方放置一个 Spark。种子保证召唤的两个 Guard 会落在己方第一排第 1、2 格。拖动其中一个合并后，相邻英雄升一级。点击就绪进入自动战斗，回合结果显示损失的一点生命。

第一回合结束时写入检查点。第二回合预置己方两个 Guard 和一个 Ranger，敌方一个 Spark。玩家先出售一名英雄、补召，再从 M001 规则提供的两个赐福中选择一项，最后就绪。打赢第二回合后，可进入正常 M001 练习或重玩教程。失利时，重试恢复该回合的预设棋盘和已配置的候选。

教程只接受当前步骤需要的命令。非法合成、错误出售位置、超出教学要求的重复提交和战斗阶段命令均保持当前步骤。等待玩家完成教学动作时暂停备战计时。玩家可返回大厅并进入其他模式。重玩从头开始，保留已完成标记。Windows 通过框架存档服务保存进度。WebGL 将进度写入浏览器的同源存储，刷新或重开相同地址可恢复。

## 验收

空档案从大厅 **First Match** 进入后完成两回合，核对每一步提示对应的命令。第一回合结束后退出并重开，从第二回合检查点继续。完成后再次进入教程可选择重玩，也可直接进入普通 M001 练习。 [需求草案](next-milestones.md) · [工单](m098-board.json)

在仓库根目录运行。为 `$unityEditor` 和 `$chromium` 指定本机可执行文件，为 `$player`、`$webgl` 和 `$server` 指定对应构建产物。Windows 和浏览器分别使用新的报告目录。 [本机服务端构建](verification.md#本机-webgl-与快捷匹配)

```powershell
$scenes = @('Assets/Scenes/TrunkDuel.unity')
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -RunTests -BuildScene Assets/Scenes/ShowcaseHub.unity -AdditionalBuildScenes $scenes -ReleasePlayer
& tools/verify-game-unity.ps1 -Name Test -EditorPath $unityEditor -BuildScene Assets/Scenes/ShowcaseHub.unity -AdditionalBuildScenes $scenes -PlayerTarget WebGL -ReleasePlayer
npm install --prefix artifacts/UnityWebGLTools --no-save playwright-core@1.65.1
node games/Test/verify-m098.mjs $player $windowsReport
node games/Test/verify-trunk-duel-webgl.mjs --player $webgl --server $server --browser $chromium --output $browserReport --tutorial
```

教程规则与存档测试 2/2 通过，覆盖错误操作、重复提交、回合重试和重新读取。Unity 2022.3.16f1 的 EditMode 16/16、PlayMode 44/44 通过，包括大厅进入、回合清理后继续和练习入口。报告位于 `artifacts/m098/m098-latest.trx` 和 `artifacts/game-unity/Test/20261206-163506-781895e0/summary.json`。

Windows Release Player 分两次启动，通过 Unity 的按钮和拖拽事件执行玩法，共用同一空白进度目录，验证第二回合检查点读回、选择 Balance 赐福、进入 M001 第一回合和返回大厅。报告位于 `artifacts/m098/windows-164355/report.json`。

Chrome 158.0.8127.38 运行 Unity 2022.3.16f1 的 WebGL Release。实测鼠标拖拽预览、合成、刷新同源页面后从第二回合继续、选择赐福、完成后进入 M001 练习并返回大厅。再次进入教程后读到完成标记，重玩回到第一回合。报告与三张截图位于 `artifacts/m098/webgl-164114`。

首次体验者可从 **ShowcaseHub → First Match** 试玩，检查两回合提示能否指出下一步、合成前是否容易识别受影响的相邻格，以及完成后是否能独立选择练习或重玩。人工试玩反馈待记录。

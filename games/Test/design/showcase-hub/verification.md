# Test 统一试玩大厅验证

在 Unity 2022.3.16f1 打开 `Assets/Scenes/ShowcaseHub.unity` 后进入 Play。也可以启动从该场景构建的 Windows Player。用键盘方向键或手柄方向键移动焦点，以 Enter 或 A 确认。

- **Effect Library** 打开九个粒子预设。右下 **Back to Showcase** 返回。
- **Rain Pass Adventure** 打开保存的冒险区域。暂停或结算后可用 **Back to Showcase** 返回。
- **Rain Pass Contract** 从营地接取委托。战斗暂停后撤退，或完成结算后回营地，再用 **Back to Showcase** 返回。
- **BBads Battle** 使用战斗顶部的 **Restart** 和 **Exit**。从大厅进入时，重开仍属于同一试玩路线，退出后返回大厅。
- **M001 Duel** 打开合成练习和 **Campaign & Roster** 战役入口。使用画面上的返回按钮回到大厅。
- **Dual-Mode Tournament** 进入擂台赛建房界面。两端连接同一个 Test.Server，用相同房间码和不同用户名加入。战报页使用 **Back** 返回。赛程中点 **Back to Showcase**，选择 **Stay** 继续当前赛程，或 **Forfeit and Leave** 弃权回大厅。

## 后台复跑

开发期间可用 `tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -RunTests -TestMode PlayMode -TestFilter Test.Client.Tests.ShowcaseHubTests` 检查迟到场景的子宿主释放、初始化失败后的重试、卸载前回调失败后的所有权，以及连续三次进入和退出 BBads 后的场景、音频和焦点。`Test.Client.Tests.RainPassContractTests` 检查独立营地取消加载、连续进出和原生资源清理。

大厅和雨夜委托都使用 `GameplaySceneSession` 管理附加场景。客户端等待玩法就绪后才交接大厅输入，退出时先停止子宿主，再卸载场景并释放租约。雨夜委托的内置场景和 bundle 场景复用同一会话流程。

从仓库根目录在 PowerShell 执行。使用本机 Unity 可执行文件路径，选择新的证据目录。

```powershell
$editor = '<Unity.exe>'
$scenes = @(
    'Assets/Scenes/RainPassRaid.unity'
    'Assets/Scenes/RainPassCoopExpedition.unity'
    'Assets/Scenes/EffectShowcase.unity'
    'Assets/Scenes/RainPassCamp.unity'
    'Assets/BBads/Scenes/BBadsBattle.unity'
    'Assets/Scenes/CombatShowcase.unity'
    'Assets/Scenes/SampleScene.unity'
    'Assets/Scenes/TrunkDuel.unity'
)
& tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -RunTests -ReleasePlayer `
    -BuildScene 'Assets/Scenes/ShowcaseHub.unity' -AdditionalBuildScenes $scenes
$summary = Get-Content -Raw '<本次 Unity 验证目录>/summary.json' | ConvertFrom-Json
dotnet build games/Test/server/Test.Server/Test.Server.csproj
node games/Test/scripts/verify/verify-showcase.mjs 'artifacts/bin/Test.Server/Debug/net8.0/Test.Server.dll' `
    $summary.player 'artifacts/ShowcaseHub'
```

汇总报告为证据目录下的 `report.json`。单机用例记录三轮进出、焦点、场景与资源计数、存档损坏时的返回路径，以及两种分辨率的大厅、加载和错误截图。两组联机用例使用本机 Test.Server，分别检查完赛和主动弃权。隔离工程由构建命令清理，Player 只供本次复跑使用。复跑完成后清理同批次的 Player，保留报告、日志和截图。 [仓库验证命令](../../../../docs/reference/verification.md) · [实测记录](../../../../docs/validation/latest.md)

## 人工体验

从大厅场景启动 Play。用实体手柄沿首排进入三条路线，检查退出后焦点、转场时的画面与音频。联机体验按上面的双人入口操作。 [三条路线的验收](../boutique-demo.md) · [大厅首版需求](brief.md)

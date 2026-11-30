# Test 联机进程与存档恢复验证

本切片复用 Test 的 Rain Pass、BBads 和双玩法擂台赛，验证客户端进程退出、服务端重启、版本化存档恢复、存档损坏和多房间隔离。

## 已实现的后台检查

| 检查 | 入口 | 验证内容 |
| --- | --- | --- |
| 客户端进程退出 | `verify-pvp.mjs ... tournament client-exit` | 一个 Windows Player 退出后，另一席收到 `PlayerDisconnected`，胜者为存活席位，未生成虚假局结果 |
| 慢恢复与先结束 | `verify-pvp.mjs ... rain-pass rain-loss` | 恢复席位较慢、另一席先完成并退出时，服务端在席位恢复窗口内保留已结束房间，迟到恢复不会错误得到 `MatchExpired` |
| 主存档损坏 | `PvpServerIntegrationTests.TournamentStartsAfterRecoveringACorruptPrimarySave` | Test.Server 启动时用 `.bak` 修复主存档，读回备份中的赛程版本，原席位可以加入 |
| 主备份同时损坏 | `PvpServerIntegrationTests.BothTournamentSaveCopiesBeingCorruptAreReportedAsStorageFailure` | 通过 `VersionedSaveService.LoadAsync` 读取时得到 `SaveCorruptedException` |
| 多房间隔离 | `PvpServerIntegrationTests.RoomsRemainIsolatedWhenOnePlayerDisconnects` | 四个房间同时运行时，一个席位退出只影响自己的房间，各房间的客户端按本房间对局更新连接状态 |
| 擂台服务端重启 | 既有 `verify-pvp.mjs ... tournament split-restart` | 已确认局保留，BBads 重赛使用新对局 ID，回放和战报仍可复算 |

## 客户端进程退出复跑

```powershell
$editor = '<Unity.exe>'
$scenes = @(
    'Assets/Scenes/CombatShowcase.unity'
    'Assets/BBads/Scenes/BBadsBattle.unity'
)
& tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -RunTests -ReleasePlayer `
    -BuildScene 'Assets/Scenes/ShowcaseHub.unity' -AdditionalBuildScenes $scenes
$summary = Get-Content -Raw '<本次 Unity 验证目录>/summary.json' | ConvertFrom-Json
$server = 'artifacts/bin/Test.Server/Debug/net8.0/Test.Server.dll'
node games/Test/verify-pvp.mjs $server $summary.player '<证据目录>/ClientExit' tournament client-exit
```

脚本启动两个隐藏 Player。Alpha 进入 Rain Pass 后被终止，Beta 继续运行并等待服务端在恢复窗口结束后给出权威断线结算。报告保存两个进程退出码、存活 Player 报告、服务端日志和对局 ID。

## 存档故障夹具

服务端测试直接创建 `VersionedSaveService` 的主文件和 `.bak`，再从真实 `Test.Server` 入口启动。夹具结束后删除临时目录，不修改 Test 的正式存档。

## 边界

- 进程故障和存档故障配置属于 Test 验证代码，公共框架不增加具体 PvP 业务接口。
- `VersionedSaveService` 已提供主文件、备份和 checksum 恢复。Test.Server 负责决定恢复失败时进入 `StorageError` 或拒绝启动。
- 本切片使用本机 Windows Player 和本机 Test.Server。目标设备断电、真实磁盘错误和公网部署环境需要独立验证。

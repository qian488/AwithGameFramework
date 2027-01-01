# M001 TrunkDuel

2D 合成自走棋，主客户端为 Godot 4.5.2 .NET。准备阶段花食物召唤，把同类同星英雄拖到一起合成，亮起的邻格获得战斗等级。Ready 开始固定步战斗，败方扣除一点生命。支持人机练习、M098 两回合教学、两关试炼与 16 关战役。

## 启动

从仓库根执行。准备 Godot 4.5.2 .NET 和 .NET 9 SDK，`$godot` 指向 Godot 的控制台可执行文件。

```powershell
powershell -File tools/game.ps1 sync -Name TrunkDuel
dotnet build games/TrunkDuel/client/Godot/TrunkDuel.Godot.csproj
& $godot --editor --path games/TrunkDuel/client/Godot
```

在 Godot 中按 F5 进入整个工程。战役提供阵容、升星、遗物、编队建议、战报、失败重试和继续下一关。试炼保留最佳星级，教学在第二回合恢复。已有 Unity 本地存档可用 Godot 的用户参数 `-- --save-directory '<旧 persistentDataPath>'` 显式载入。建议迁移前先复制原目录，用副本验证读回。

## 联机

```powershell
powershell -File tools/game.ps1 run-server -Name TrunkDuel
```

默认 HTTP 监听 `127.0.0.1:17850`。两个客户端打开 **Local Multiplayer**，一端创建房间，另一端输入房间码加入。房间也可用 Easy、Normal 或 Hard 机器人补位。加载不同的本机昵称后，可以快捷匹配、领取比赛奖励、升级英雄、查看历史和回放。档案中还可打开竞技榜单和赛季任务、活动、主线与邮箱、英雄图鉴、异域幻境和合作守关。切换端口时用 `run-server -ServerConfig <路径>` 加载自己的配置，客户端传 `-- --port <端口>`。

独立服务继续使用原 M001 的本机 HTTP 数据契约。战役、教学、试炼保存由客户端维护，联机档案与回放由服务端维护。要继续使用旧服务端档案，可在独立配置中设置 `DuelProfileDirectory` 指向旧档案的副本。

## 验证

```powershell
./tools/playtest.ps1 -Name TrunkDuel -EditorPath $godot
```

入口运行 .NET 测试和原生玩法，自动使用隔离存档与临时回环服务。原生冒烟验证召唤、拖放合成、自动战斗到终局、战役存档读回及重试。用例在胜利音效播放中关闭宿主，确认播放器与音轨副本释放后打印 `TRUNKDUEL_GODOT_PASSED` 和 `audio=played-and-drained`。通过还要求进程正常退出，日志里没有脚本错误或 Godot 对象泄漏。可用 `-Scenario online-client` 单独复跑在线机器人房间和合作三棋盘开战。服务端测试覆盖无头建房、重连、档案、回放和赛季规则等路径。 [自动化试玩](../../docs/guides/automated-playtesting.md#独立游戏原生冒烟)

Godot 当前验证目标为桌面 .NET。原有 Unity WebGL 验收记录保留在历史工作区，Godot Web 导出还没有验证。

| 区域 | 职责 |
| --- | --- |
| [Domain](src/TrunkDuel.Domain/README.md) | 棋盘、召唤合成、固定步战斗、英雄和关卡 |
| [Application](src/TrunkDuel.Application/README.md) | 练习、教学、试炼、战役、档案和联机接口 |
| [Server](server/TrunkDuel.Server/README.md) | 本机 HTTP、房间调度和数据持久化 |
| [Godot 工程](client/Godot/project.godot) | 原生棋盘、交互及已迁移的模式入口 |

Godot 客户端沿用 Test 中的原始英雄头像、遗物图标和程序化音效。历史 Unity 的场景与验收记录仍可在 [Test M001 设计记录](../Test/design/trunk-reproduction/verification.md) 核对。

# BBads 背包战斗

BBads 是可独立启动的 Godot .NET 2D 背包塔防。商店管理道具、金币、天赋和战役进度。把鱼和猫放在背包相邻格，鱼周期性给猫充能，猫召唤单位保护基地。

## 启动

在仓库根目录运行。使用 .NET 9 SDK、.NET 8 Runtime 和 Godot **4.5.2 .NET**。

```powershell
powershell -File tools/game.ps1 sync -Name BBads
dotnet build games/BBads/client/Godot/BBads.Client.csproj
& $godot --editor --path games/BBads/client/Godot
```

在 Godot 中运行主场景。新档依次点击 **Claim Free Starter** 和 **Arrange Pair**，拖动鱼和猫使其相邻，点击 **Start Waves**。也可从商店直接部署已选关卡，或选择 **Free Battle** 跑原始刷怪演示。三波结束后回商店，检查首关星级、下一关和金币。通过第 15 关解锁无尽波次。

商店和结算写入 Godot 的 `user://campaign`。战斗中回商店或重开会恢复部署前的检查点。

## 单玩法对战

从商店打开 **Backpack Duel**。选择 Easy、Normal 或 Hard 后点击 **Practice vs Bot** 可离线练习。选择猫并点下排第二列，再将鱼放在它的左侧。右侧可再添一条备用鱼。点击 **Ready** 后双方就绪倒计时 3 秒，先摧毁对方基地获胜。

联机时先启动服务端，再用两个客户端输入同一房间码和不同玩家名，点击 **Join / Resume**。本机服务默认地址为 `http://127.0.0.1:17851`。也可选择难度后点击 **Add Bot** 补位。客户端仍在运行时，可以用同一地址、房间和玩家名复接原席位。服务端通过 `resumeToken` 恢复席位，并返回完整对局状态。主动离开真人对局会判负。

```powershell
powershell -File tools/game.ps1 run-server -Name BBads
```

## 验证

```powershell
./tools/playtest.ps1 -Name BBads -EditorPath $godot
```

入口运行 .NET 测试和四条玩法验证，临时联机服务会自动选择回环端口。可用 `-Scenario online-client` 单独复跑 Godot 联机流程。三条客户端用例使用临时档案，在胜利音轨播放中关闭宿主，并检查播放器与音轨副本已释放。通过时输出 `audio=played-and-drained`，退出码须为 `0`，日志也须通过泄漏检查。`$godot` 为本机 Godot .NET 可执行文件路径。 [自动化试玩](../../docs/guides/automated-playtesting.md#独立游戏原生冒烟)

- `BBADS_GODOT_SMOKE_PASSED` 经原生拖放回调摆放鱼猫，验证召唤、第一关三波的四个敌人、胜利星级和重新读取第二关。
- `BBADS_GODOT_PVP_SMOKE_PASSED` 验证离线双背包的就绪、双方召唤、命中基地和胜负。
- `BBADS_GODOT_ONLINE_SMOKE_PASSED` 验证加入房间、请求 Hard 机器人、摆放就绪、双方召唤和恢复原席位。
- `BBADS_HTTP_ROOM_PASSED` 运行隔离服务端，验证恢复原席位、机器人补位、真人双席和离场判负。

## 迁移范围

- 领域层保存背包占位、相邻关系、合并和战役规则。关卡、商店、天赋、无尽进度及版本化存档继续使用原 BBads 应用规则。 [领域层](src/BBads.Domain/README.md) · [应用层](src/BBads.Application/README.md)
- 原六张 CSV 和转换后的槽形坐标随应用程序集打包。Godot 客户端提供二维战场、背包、商店、波次和原生鼠标输入。 [配置](configuration/README.md)
- Godot 战斗使用原道具和投射物贴图、从原图集提取的单位静态图、原始音效和轻量二维表现。Unity 的 Spine 骨骼、Renderer2D 材质、贴图分档和图集自动验收仍使用旧工程入口。已用 Godot 验证首关闭环，并在 .NET 以固定步战斗通关全部 15 关及首个无尽关。后续关卡的手感、移动设备和独立导出仍需分别验收。
- 原 Test 的跨玩法擂台赛仍是旧 Unity 验证入口。BBads 单玩法规则在独立工作区维护。

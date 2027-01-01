# Rain Pass

Rain Pass 是独立的 Unity 2022.3.16f1 三维动作游戏。原有 3D 场景、角色、环境资产和 Unity 资源 GUID 从 Test 工作区迁入。启动场景是 `Assets/Scenes/ShowcaseHub.unity`。

## 启动

从仓库根目录同步外部程序集，再用 Unity Hub 打开 `games/RainPass/client/Unity`。

```powershell
./tools/game.ps1 sync -Name RainPass
```

| 大厅入口 | 体验与场景 |
| --- | --- |
| **Rain Pass Adventure** | `CombatShowcase.unity`，开放六个区域的冒险路线。 |
| **Routes and Trials** | `CombatShowcase.unity`，原版三段关卡、雨夜试炼、三张路线地图和 Cedar Sentinel 配置 Boss。 |
| **Rain Pass Contract** | `RainPassCamp.unity`，接受杉林委托、挑战 Boss、查看本机记录，下载合同时可进入单人远征。 |
| **Rain Pass Co-op** | `RainPassRaid.unity`，键盘和手柄或两个手柄控制两名角色挑战 Boss。 |
| **Co-op Expedition** | `RainPassCoopExpedition.unity`，在奋战、休整与第二段战斗之间保留合作进度。 |
| **Online PvP** | `CombatShowcase.unity`，同房间两名玩家实时对局，或在等待房间选择 Easy、Normal、Hard 机器人。 |

战斗使用 WASD 移动、鼠标转向，中键锁定，左键攻击，右键弹反或按住格挡，空格闪避。数字键 1、2 装剑或弓，Esc 暂停。手柄可用左摇杆移动、右摇杆转向、RB 攻击、LB 弹反、X 闪避、Menu 暂停。用暂停菜单退回营地或大厅。

## 联机与内容

```powershell
./tools/game.ps1 run-server -Name RainPass
```

PvP 默认监听 `http://127.0.0.1:17840`。打开两个客户端，在 Online PvP 输入相同的房间 ID 和不同的玩家 ID。匹配中断时客户端尝试恢复原房间并追上输入帧。服务端也支持保存和复算权威输入。可通过自定义 `server.json` 启用成绩服务，需要配置 `ScorePort` 与 `ScoreDirectory`。从营地打开委托时可传入 `-contract-scores http://127.0.0.1:<端口>/`。

配置源包括 [Boss 表](configuration/schema.json)、[试炼对手](configuration/rain-pass-opponents.json)、[合作参数](configuration/rain-pass-coop.json)、[远征](configuration/expedition.json)和[下载委托](configuration/contracts.json)。修改配置或 [线协议](protocol/schema.json) 后运行对应生成命令，再执行同步。

```powershell
./tools/game.ps1 config -Name RainPass
./tools/game.ps1 protocol -Name RainPass
./tools/game.ps1 sync -Name RainPass
```

使用隔离验证工程发布盐风堤与余烬铸造厂委托。发布命令需要上一轮结果中 `-KeepProject` 保留的工程。

```powershell
./tools/verify-game-unity.ps1 -Name RainPass -EditorPath $unity -KeepProject
./games/RainPass/scripts/publish-contracts.ps1 -EditorPath $unity -VerificationSummary $summary -OutputDirectory $publication
```

大厅与营地界面会在 Unity 的 `Application.persistentDataPath` 管理存档。Rain Pass 使用自己的产品数据目录。旧 Test 档案没有自动导入。调试可用 `-adventure-data`、`-contract-data` 和 `-trial-data` 指向独立位置。

## 验收

```powershell
dotnet test games/RainPass/tests/RainPass.Domain.Tests/RainPass.Domain.Tests.csproj
dotnet test games/RainPass/tests/RainPass.Application.Tests/RainPass.Application.Tests.csproj
dotnet test games/RainPass/server/RainPass.Server.Tests/RainPass.Server.Tests.csproj
./tools/playtest.ps1 -Name RainPass -EditorPath $unity
```

统一入口运行 EditMode 和 PlayMode 测试，构建五场景 Windows Player，再检查冒险、试炼选关和营地的进入与返回。打开报告里的 Windows Player 默认进入大厅。可用 `-PlayerPath <RainPass.exe>` 复用现有 Player。验证 Boss、弓箭与各地图时另以 `CombatShowcase.unity` 为首场景构建，运行 [Windows 战斗脚本](scripts/verify/verify-rain-pass.ps1)。[合作](scripts/verify/verify-rain-pass-coop.mjs)、[合作远征](scripts/verify/verify-coop-expedition.mjs)、[下载委托](scripts/verify/verify-contract-downloads.mjs)和[单人远征](scripts/verify/verify-expedition.mjs)各有独立脚本。

Rain Pass 的独立服务端只接受 `rain-pass` PvP 模式。原先包含 BBads 和 Rain Pass 的 Tournament 仍可从 [Test 工作区](../Test/README.md)运行。该混合赛事的跨引擎连接尚未迁移。

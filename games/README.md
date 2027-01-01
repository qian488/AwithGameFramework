# 具体游戏工作区

同仓可以维护多个独立游戏，每个游戏有自己的客户端、外部 C# 代码、数据和验证入口。公共框架在 `src`，`samples` 用于共享接入示例。

## 从 Test 拆出的项目

| 项目 | 引擎 | 入口与验证范围 |
| --- | --- | --- |
| [Rain Pass](RainPass/README.md) | Unity 2022.3.16f1 | 独立 3D 客户端与服务端。大厅连接冒险、试炼、雨夜委托、双人 Boss、合作远征和 Rain Pass PvP。 |
| [BBads](BBads/README.md) | Godot 4.5.2 .NET | 独立 2D 客户端与服务端。验证布阵、波次、结算、档案恢复和 BBads 对局。 |
| [TrunkDuel](TrunkDuel/README.md) | Godot 4.5.2 .NET | M001 的独立 2D 客户端与服务端。验证棋盘合成、战役存档和对局服务。 |
| [Particle Lab](ParticleLab/README.md) | Godot 4.5.2 .NET | 独立 2D 特效库。验证公式、资源导入、时间轴和框架定时重播。 |

[Test](Test/README.md) 是拆分前的历史对照。旧混合大厅、跨玩法 Tournament、Unity 版 2D 客户端及其既有验证入口仍可复查。独立项目从各自的 `game.json` 和 README 启动，它们各自同步框架程序集。

三个 Godot 工程使用 **Godot 4.5.2 .NET**。可从官方 Release 下载同平台的 `mono` 包。首次使用前，需要 .NET 9 SDK、.NET 8 运行时及 ASP.NET Core 8。 [Godot 4.5.2 下载](https://github.com/godotengine/godot/releases/tag/4.5.2-stable)

从仓库根目录任选一个工程。以 BBads 为例，执行以下命令会同步外部程序集、编译客户端和运行测试。开发报告保存在 `artifacts/games/BBads/Debug/dev`。

```powershell
$godot = (Resolve-Path 'artifacts/tools/godot/Godot_v4.5.2-stable_mono_win64/Godot_v4.5.2-stable_mono_win64_console.exe').Path
$name = 'BBads'  # 或 TrunkDuel / ParticleLab
./tools/game.ps1 dev -Name $name -EditorPath $godot
& $godot --path "games/$name/client/Godot"
```

示例采用本机下载位置。其他安装位置可直接将 `$godot` 设为编辑器的完整路径。编辑客户端时在命令中加入 `--editor`。

Rain Pass 从仓库根运行 `./tools/game.ps1 sync -Name RainPass`，随后用 Unity Hub 打开 `games/RainPass/client/Unity`，运行 `Assets/Scenes/ShowcaseHub.unity`。 [五场景 Player 构建](RainPass/README.md#验收)

运行游戏登记的原生玩法验收时，将 `dev` 命令换成 `./tools/playtest.ps1 -Name $name -EditorPath $godot`。Rain Pass 传入 Unity 的 `-EditorPath` 或已构建 Player 的 `-PlayerPath`。 [自动化试玩指南](../docs/guides/automated-playtesting.md)

## 创建新工作区

```powershell
# 2D 单机 Godot，含可运行的起始场景
powershell -File tools/game.ps1 new -Name MyGame2D -Engine godot -ClientOnly -CreateClient
powershell -File tools/game.ps1 dev -Name MyGame2D -EditorPath $godot

# 3D Unity，含 .NET 服务端骨架
powershell -File tools/game.ps1 new -Name MyGame -Engine unity
```

Godot 起始场景位于 `games/MyGame2D/client/Godot`。Unity 用 Unity Hub 在 `games/MyGame/client/Unity` 创建项目，再运行 `game.ps1 sync -Name MyGame`。两个引擎都可以添加 `-ClientOnly` 跳过服务端骨架。

游戏规则放在 `games/MyGame/src`，服务端入口放在 `games/MyGame/server`。配置和协议源分别放在 `configuration`、`protocol`；Spine、TMP 等引擎组件由开发者在客户端工程中安装。

创建、构建、客户端接入、调试及服务端启动的完整步骤见[游戏工作区入门](../docs/getting-started/game-workspace.md)。目录和产物边界的原因见[工作区架构决定](../docs/architecture/decisions/0002-game-workspace-and-binary-integration.md)。

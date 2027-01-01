# Particle Lab

从 Test 拆出的二维特效预览工程，使用 Godot **4.5.2 .NET**。九个预设覆盖星环、组合公式、螺旋、抛射扇、雨、雪、火焰、星光和闪电。粒子公式沿用原 C# 规则，二维绘制和操作控件由 Godot 实现。

Particle Lab 是纯客户端工作区。从仓库根目录同步并构建客户端。

```powershell
powershell -File tools/game.ps1 sync -Name ParticleLab
dotnet build games/ParticleLab/client/Godot/ParticleLab.Client.csproj
```

用 Godot .NET 打开 [project.godot](client/Godot/project.godot)，按 F5 运行项目。要使用 F6，先打开 [Main.tscn](client/Godot/Main.tscn)。选择左侧预设，使用 **Replay**、**Pause** 和时间轴查看效果。连续天气、火焰和星光循环播放，其余预设可用 **Repeat every 3 s** 验证框架定时器。

在 Inspector 中编辑 `Presets/*.tres`。公式预设的 `EffectLayer` 保存半径、圈数、角度、数量、寿命、延迟和颜色。在其他 Godot Control 场景可加入 `EffectPreview` 并指定 `StartingPreset`。原 Unity 专用的 Prefab 编辑器、预览窗口和场景事务可由历史 Test 工程复查。

## 验证

```powershell
$editor = '<Godot .NET console executable>'
./tools/playtest.ps1 -Name ParticleLab -EditorPath $editor
```

检查标记 `PARTICLE_LAB_PASSED`。引擎用例依次切换九个预设、读取分层资源、拖动预览时间轴、等待 `GameHost` 定时重播并等待宿主停止。公式用例在 `tests/ParticleLab.Domain.Tests`，无需启动引擎。

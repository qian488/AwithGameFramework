# Rain Pass 双人讨伐验证

从 `Assets/Scenes/ShowcaseHub.unity` 或 Windows Player 进入 **Rain Pass Co-op**。也可以在 Unity 直接打开 `Assets/Scenes/RainPassRaid.unity`。两名玩家依次按 Enter 或 A 认领席位，再分别按一次就绪。第一席持刀，第二席持弓。

| 操作 | 键鼠 | Xbox 布局手柄 |
| --- | --- | --- |
| 加入、就绪 | Enter | A |
| 取消就绪或释放席位 | Backspace | B |
| 移动 | WASD | 左摇杆 |
| 攻击 | 鼠标左键或 J | RB |
| 防御 | 鼠标右键或 K | LB |
| 闪避 | 空格 | X |
| 救援 | 靠近队友按住 R | 靠近队友按住 Y |
| 暂停或恢复 | Esc | Menu |
| 选择菜单按钮 | 方向键或 Tab | 方向键 |

Boss 每招锁定一次目标。刀手可在挥击前弹反，弓手可抓收招加快破势。队伍每局有一次救援。在十秒内靠近倒地队友并持续按住两秒。任一设备断开时，战斗与救援计时暂停。用可用设备按确认键认领缺席席位，再松开战斗按键继续。第一席操作共用菜单。对局结算可以重试或返回大厅。

## 后台复跑

```powershell
$editor = '<Unity.exe>'
$scenes = @(
    'Assets/Scenes/RainPassRaid.unity'
    'Assets/Scenes/EffectShowcase.unity'
    'Assets/Scenes/RainPassCamp.unity'
    'Assets/BBads/Scenes/BBadsBattle.unity'
    'Assets/Scenes/CombatShowcase.unity'
    'Assets/Scenes/SampleScene.unity'
)
& tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -RunTests -ReleasePlayer `
    -BuildScene 'Assets/Scenes/ShowcaseHub.unity' -AdditionalBuildScenes $scenes
$summary = Get-Content -Raw '<本次 Unity 验证目录>/summary.json' | ConvertFrom-Json
dotnet test games/Test/tests/Test.Application.Tests/Test.Application.Tests.csproj
node games/Test/verify-rain-pass-coop.mjs $summary.player 'artifacts/RainPassCoop'
```

Player 使用虚拟键盘与手柄值驱动正式入口，保存运行日志、确认结果和两种分辨率的界面截图。第二次启动读取相同测试档案验证最佳成绩，随后清理临时测试档案。验证结束后清理该批次的 Player 构建。 [需求与验收](brief.md) · [仓库验证命令](../../../../docs/reference/verification.md)

实体手柄验收从大厅开始，用两个同型号手柄交换入场顺序，分别在移动时和救援中拔插设备，并观察共享镜头、招式落点、救援节奏和声音。

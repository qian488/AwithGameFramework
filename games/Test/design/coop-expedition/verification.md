# Rain Pass 双人远征验证

从 `Assets/Scenes/ShowcaseHub.unity` 的 **Co-op Expedition** 进入。两名玩家可用两个手柄或键鼠加手柄，按 A 或 Enter 加入并再次确认就绪。第一席用 **Change Route** 选择盐风堤或余烬铸造厂，用 Y 或 G 切换装备。双方就绪后打开已安装路线，首次进入前从委托发布源下载。

在远征场景的 **Expedition Contract Feed** 和 **Expedition Score Url** 字段设置发布源和成绩服务。Windows Player 也可用 `-contract-feed <发布源 URL>` 和 `-contract-scores <成绩服务 URL>` 配置。已安装路线和休整进度可以离线使用。

| 操作 | 结果 |
| --- | --- |
| 两个设备加入并准备 | 两席进入首段战斗，输入互不影响。 |
| 完成首段 | 保存原内容指纹、战斗时间、两席状态和回放，进入休整。 |
| 休整确认 | 第一席选择补箭或清架势，两席各自确认。决战继承生命和按补给规则计算的箭量与架势。 |
| 完成决战 | 显示两段用时、装备、救援次数和总成绩，可分别回看首段与决战。离线成绩保存在待提交队列。 |
| 任一段失败后重试 | 从该段原始战斗状态重新开始。决战重试继承同一休整点。 |
| 休整时关闭并重启 | 重新认领两席，按休整点指纹核对保留版本后进入决战。 |
| 成绩服务恢复与重启 | 补交离线成绩，重启服务后仍可读取双人榜。再次提交同一成绩保持名次、时间和存档一致，单人榜不显示该成绩。 |

## 后台复跑

```powershell
$editor = '<Unity.exe>'
$scenes = @(
    'Assets/Scenes/RainPassCoopExpedition.unity'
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
dotnet build games/Test/server/Test.Server/Test.Server.csproj
$server = 'artifacts/bin/Test.Server/Debug/net8.0/Test.Server.dll'
node games/Test/verify-coop-expedition.mjs $summary.player '<委托发布目录>' '<新证据目录>' $server salt-causeway
node games/Test/verify-coop-expedition.mjs $summary.player '<委托发布目录>' '<另一个新证据目录>' $server ember-foundry
```

委托发布目录按 Test README 的下载委托步骤生成。脚本启动隐藏 Player，用虚拟手柄验证断开重连、两段失败重试、离线重开、两段回放入口及成绩补交。盐风堤选择清架势，休整后安装 v2，续玩引用保留的 v1。余烬铸造厂用默认的补箭。脚本重启成绩服务，核对两条路线的榜单及重复提交结果，并清理隔离档案和临时成绩库。验证结束后清理同批次的 Player 构建。 [委托发布](../../README.md#下载委托) · [双人讨伐](../rain-pass-local-coop/verification.md) · [验证参考](../../../../docs/reference/verification.md)

## 人工试玩

从同一大厅入口用键鼠加实体手柄或双实体手柄进入。检查战斗中拔插后两席能否正确认领、协作与救援的节奏，以及首段和决战的音效与混音。

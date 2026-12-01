# Test PvP 网络故障注入验证

本切片使用 Test 现有的 Rain Pass 帧同步、BBads 状态同步和双玩法擂台赛。验证脚本在 Player 与本机 Test.Server 之间建立 WebSocket 消息级代理，在完成握手后对完整二进制消息施加有限次数的延迟、抖动、丢弃、重复和乱序。

## 验收范围

| 用例 | 故障条件 | 观察结果 |
| --- | --- | --- |
| Rain Pass 丢包 | 服务端到客户端丢弃 2 条战斗消息，并施加小幅延迟 | 帧同步客户端重连并从服务端帧历史继续，双方最终状态哈希、终局步和胜者一致 |
| Rain Pass 抖动乱序 | 延迟和抖动，有限窗口内交换 2 组消息 | 客户端恢复连接，双方完成同一场战斗，最终状态一致 |
| BBads 丢包 | 丢弃 1 条状态消息后关闭代理连接 | 客户端重新加入原房间，读取当前权威快照，双方完成同一场战斗，单位和投射物结果一致 |
| BBads 重复乱序 | 重复 94 条状态消息，交换 3 组消息 | 快照序号过滤重复和过期内容，表现对象与服务器终局状态一致 |
| 擂台赛服务端重启 | 第二局 BBads 开始后重启 Test.Server，同时施加有界延迟 | 两席恢复原赛程，已确认的 Rain Pass 比分保留，BBads 使用新的对局 ID 重赛，战报和离线回放一致 |

代理只修改验证过程中的本地连接。真实玩家输入、玩法规则、服务端固定步和协议内容仍由 Test 正式入口提供。

## 后台复跑

```powershell
$editor = 'E:/software/UnityVersion/Unity 2022.3.16f1/Editor/Unity.exe'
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
$server = 'artifacts/bin/Test.Server/Debug/net8.0/Test.Server.dll'
$player = $summary.player

node games/Test/verify-pvp.mjs $server $player '<证据目录>/Chaos-Rain-Loss' rain-pass rain-loss
node games/Test/verify-pvp.mjs $server $player '<证据目录>/Chaos-Rain-Jitter' rain-pass rain-jitter
node games/Test/verify-pvp.mjs $server $player '<证据目录>/Chaos-BBads-Loss' bbads bbads-loss
node games/Test/verify-pvp.mjs $server $player '<证据目录>/Chaos-BBads-Reorder' bbads bbads-reorder
node games/Test/verify-pvp.mjs $server $player '<证据目录>/Chaos-Tournament-Restart' tournament split-restart tournament-restart
```

每个报告保存故障配置、代理计数、两个 Player 报告、客户端日志和服务端日志。验证过程结束后清理 Player、隔离服务端存档和临时运行目录，只保留报告及日志。

## 实现边界

- 故障代理位于 `games/Test/verify-pvp.mjs`。仅延迟和抖动的场景按原消息顺序交付，乱序场景通过指定交换规则改变交付顺序。
- Rain Pass 和 BBads 的同步策略继续由 Test.Application 与 Test.Server 负责。
- Test 的 PvP 冒烟在擂台赛中等待赛程结束和所有局终局快照同时到达，再验证完整战报，避免网络延迟造成过早验收。
- BBads 丢包用例在丢弃状态消息后主动断开代理连接，验证现有重连和权威快照恢复路径。
- 当前验证使用本机回环连接和 Windows Player。公网链路、移动网络、真实路由器缓冲和目标设备网络栈仍需目标环境单独验证。

# Rain Pass 联机复算证据

调试 Rain Pass 帧同步时，在本地 Test.Server 的配置中指定 `PvpReplayEvidenceDirectory`。相对路径以该配置文件所在目录为准。下面的例子使用一个专用目录运行服务端。

```powershell
New-Item -ItemType Directory -Force artifacts/TestPvpReplay | Out-Null
@'
{
  "PvpPort": 17840,
  "PvpTournamentDirectory": "artifacts/TestPvpReplay/tournaments",
  "PvpReplayEvidenceDirectory": "evidence"
}
'@ | Set-Content -Encoding ascii artifacts/TestPvpReplay/server.json

dotnet '<Test.Server.dll>' --config artifacts/TestPvpReplay/server.json
```

两个客户端加入同一个 Rain Pass 房间。服务端消费第一步输入后，输出 `pvp_replay_recording`，其中包括对局 ID 和记录路径。可以正常完成对局，也可以在故障发生后停止服务端，再把对应文件交给复算命令。

```powershell
dotnet '<Test.Server.dll>' --verify-pvp-replay 'artifacts/TestPvpReplay/evidence/<match-id>.jsonl'
```

| 输出事件 | 结果 |
| --- | --- |
| `pvp_replay_verified` | 校验通过，输出复算到的 Tick、状态哈希、服务端结束原因与胜者 |
| `pvp_replay_prefix_verified` | 校验通过，记录缺少结束行。报告给出可复算的最后一个 Tick，并标记有无未写完的尾行 |
| `pvp_replay_diverged` | 返回 1，报告首个出问题的 Tick、记录的 Tick、实际演算到的 Tick、双席控制和预期、实际状态哈希 |
| `pvp_replay_incompatible` | 返回 1，报告证据格式、协议或规则指纹差异 |
| `pvp_replay_invalid` | 返回 1，报告损坏行、非法结束状态或文件读取错误 |

记录使用逐行追加的 JSONL，包含对局 ID、协议版本、规则指纹、构建程序集标识和从 Tick 1 起实际消费的双席输入。每步写入后的数据会刷新至操作系统。采集覆盖单场 Rain Pass 和擂台赛中的 Rain Pass 局。复算在同一规则上重新演算权威输入，离开房间等外部结束原因由服务端另行写入。构建标识用于对照生成证据和运行复算的程序集。客户端当时收到的帧及 Unity 端观察到的状态需另取日志。

使用后可清理本次证据目录。两个真实本机客户端、正常终局、服务端强制停止、尾行中断和篡改输入的回归由下列入口执行。

```powershell
dotnet test games/Test/server/Test.Server.Tests/Test.Server.Tests.csproj --filter ReplaysAuthoritativeInputsAfterTheServerStops
```

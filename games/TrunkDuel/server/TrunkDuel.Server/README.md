# TrunkDuel.Server

独立 .NET 8 进程。默认 `127.0.0.1:17850`，只启动原 M001 对局服务。包括房间、匹配、重连、机器人、活动、合作守关、异域幻境、主线及回放的原 HTTP 端点。接入路径见 [TrunkDuel](../../README.md#联机)。

可用 `powershell -File tools/game.ps1 run-server -Name TrunkDuel -ServerConfig <配置路径>` 指定独立配置。配置项为 `DuelPort`、`DuelProfileDirectory`、`TickRate` 和 `DispatchBudgetPerTick`。默认档案目录为系统本地应用数据下的 `AwithGameFrame/TrunkDuel/DuelProfiles`。

已有比赛回放可与当前规则重新复算。直接调用已构建的 `TrunkDuel.Server.dll`，传入 `--verify-trunk-duel-replay <档案目录> <昵称> <比赛 ID>`。

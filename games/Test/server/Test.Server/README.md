# Test.Server

.NET 8 进程入口，组合本游戏的 Application 与 `GameHost`。提供 JSON 配置、标准输出 JSONL 日志、固定步长 Tick、Ctrl+C 关闭；Linux/macOS 另外处理 SIGTERM。按配置开放本机探针或委托成绩服务。

`PvpPort` 默认配置为 `17840`，启动后在回环地址提供 `/pvp/session` 和 `/pvp/status`。设为 `0` 可关闭。这条入口支持 Rain Pass、BBads 和双玩法擂台赛。擂台赛使用 `PvpTournamentDirectory` 保存席位和已确认结果。默认位于当前用户本地应用数据目录下的 `AwithGameFrame/Test/PvpTournaments`。 [单场 PvP](../../design/pvp-framework-validation/integration.md) · [擂台赛与离线复算](../../design/dual-mode-tournament/verification.md)

启动时读取输出目录的 `server.json`，`TickRate` 范围为 1–240，`DispatchBudgetPerTick` 范围为 1–65536。可用 `--config <路径>` 指定其他文件，路径相对当前工作目录；`--run-for-seconds <正数>` 在指定秒数后正常关闭，便于本地检查。未知参数和非法配置以非零退出码结束。

`Program` 在同一线程创建并驱动宿主，通过同步上下文泵送异步生命周期和 Dispatcher；启动、关闭期间仍持续驱动清理。普通 `await` 回到宿主线程，后台任务需要使用 Dispatcher；不要在模块中用 `ConfigureAwait(false)` 后直接访问线程绑定资源，也不要同步阻塞等待排队工作。

Tick 使用固定秒数并有限追赶；严重卡顿时丢弃积压并写警告，避免无限追赶阻塞关闭。这是进程技术骨架，不是确定性实时联机模拟器。模块必须响应取消并完成清理；进程不会强杀忽略取消的模块。

`TestModule` 是共享组合入口。服务端自己的模块和基础设施写在本项目 `Runtime`，启动前注册；不要把数据库或部署实现反向放入 Domain/Application。生命周期日志含宿主、模块和耗时，外部日志采集与服务管理按实际部署需求接入。

本机联调使用 `OnlineProbePort` 启用探针。`/healthz` 返回进程健康状态，`/readyz` 在全部宿主模块启动后返回 200，启动或停止期间返回 503。`/status` 返回相同状态字段。验证脚本启动进程，检查健康、就绪、心跳、命令、按序推送和断线后补查。使用 Node 22+，传入已构建的 Test.Server DLL 和新报告目录。

```powershell
node games/Test/scripts/verify/verify-online.mjs artifacts/bin/Test.Server/Debug/net8.0/Test.Server.dll artifacts/TestOnlineCheck
```

## M001 本机双人

从仓库根目录执行 `powershell -File tools/game.ps1 run-server -Name Test`。随工作区提供的 `server.json` 在 `127.0.0.1:17850` 启用 M001 HTTP 服务。自定义配置可通过 `-ServerConfig '<配置路径>'` 传入。`DuelPort` 为 `0` 时关闭 M001，改用其他端口时需避开同进程的 PvP、成绩和探针端口，并给 Windows Player 传入 `-trunk-duel-port <端口>`。

M001 使用内存房间和每席凭证。双方入座后由 Test.Server 推进准备和战斗，客户端发送召唤、合成或就绪命令并读取快照。短时掉线会暂停推进，客户端恢复轮询后继续。单方超时或主动离场按弃权结算。重启服务端会清空当前房间，已领取的奖励和档案可以读回。

`DuelProfileDirectory` 默认为当前用户本地应用数据下的 `AwithGameFrame/Test/DuelProfiles`。相对目录以服务端配置文件所在目录为基准。昵称使用 1–24 个 ASCII 字母、数字、连字符或下划线，开头为字母或数字，按小写归一化。建房和加入时可选用档案。终局时服务端用对局 ID 保存收据与余额，胜利给 3 金币和 1 碎片，平局给 2 金币，战败给 1 金币。档案、候选顺序和英雄等级在下一次入座时重新读取。

快捷匹配按入队顺序配对，要求两个不同的本机昵称。排队期间客户端用同一票据轮询，双方确认收到席位后才开始准备。正常完赛时，服务端先在档案目录的 `pending-matches` 保存待结算记录，再向双方档案发放奖励。下次启动会在服务就绪前补写缺失的收据，每个档案按对局 ID 去重。战绩面板可查最近 20 条。快捷匹配的弃权和未开局配对结束不计作正常完赛，排队和当前房间随进程结束。

首次结算后可领取一封 2 金币的邮件。周活动从周一 00:00 UTC 开放至周日 00:00 UTC，按服务端记录的完赛时间计算已领取结算的对局。同一开放期完成两局可领 3 金币。下一周独立计数，历史奖励保留。 [玩家入口](../../README.md#m001-对局与试炼) · [复跑与结果](../../design/trunk-reproduction/verification.md)

正常完成的快捷匹配同时结算竞技分、赛季胜负场次和任务进度。`POST /trunk-duel/profile` 返回当前竞技状态及上一赛季快照。`POST /trunk-duel/leaderboard` 接收 `{ "profile": "pilot" }`，返回当前赛季、前 20 名及该昵称的个人名次。榜单只收录本赛季至少正常完赛一次的档案。赛季以 2026-01-05 00:00 UTC 为起点，每 28 天切换。

`POST /trunk-duel/claim-season-task` 接收昵称 `profile`、任务 `task` 和当前赛季 `seasonId`。任务 `0` 为完赛三场，奖励 5 金币。任务 `1` 为获胜一场，奖励 2 碎片。重复领取返回已保存的档案，旧赛季请求返回 409。 [竞技运营规则](../../design/trunk-reproduction/competitive-ops.md)

`POST /trunk-duel/activities` 按 `profile` 查询活动列表、进度、周期和余额。`POST /trunk-duel/activities/claim` 接收 `profile`、`activityId` 和查询返回的 `periodKey`。服务端按 UTC 和已保存的玩法结果核对资格，活动收据与余额一同保存。当前周期内重复提交返回已领取状态，过期周期和条件不足返回 409。 [本机限时活动](../../design/trunk-reproduction/local-activities.md)

`POST /trunk-duel/realm` 按 `profile` 查询异域幻境进度。`realm/formation` 保存三人阵容，`realm/start` 按 `stageId` 和 `fingerprint` 锁定挑战，`realm/settle` 按挑战 `id` 和 `commands` 复算终局，`realm/claim` 接收奖励的 `stars` 节点。五个入口均使用相同的本机档案昵称。档案 v6 同时保存幻境进度和最近结算，重启后可重新查询。 [异域幻境](../../design/trunk-reproduction/alien-realm.md)

`POST /trunk-duel/journey` 按 `profile` 查询常驻章节、邮箱与未读数。`journey/complete`、`journey/read` 和 `journey/claim` 另接收 `chapterId`，分别完成章节并发放邮件、标记已读和领取附件。档案 v7 将附件领取状态与余额原子保存。 [主线与邮箱](../../design/trunk-reproduction/main-journey.md)

## HTTPS 联调

Test.Server 的探针、PvP 和成绩服务分别在各自端口监听 IPv4 回环地址。为联调主机提供带私钥的 PKCS#12 证书，并在启动进程的环境中设置证书密码和联调令牌。证书路径相对于配置文件目录解析。启用令牌验证时需要 TLS。HTTP 请求和 WebSocket 握手均使用 `Authorization: Bearer <token>`，状态、健康和就绪端点允许匿名访问。`MaxConcurrentWebSockets` 控制每个监听端口同时升级的 WebSocket 连接数量，默认为 128。

```json
{
  "OnlineProbePort": 17820,
  "PvpPort": 17840,
  "PvpTournamentDirectory": "artifacts/TestStaging/Tournaments",
  "TlsCertificatePath": "staging.pfx",
  "TlsCertificatePasswordEnvironmentVariable": "AWITH_TEST_STAGING_CERT_PASSWORD",
  "AuthTokenEnvironmentVariable": "AWITH_TEST_STAGING_TOKEN"
}
```

在联调主机启动服务，再从 Node 22+ 运行探针。内部 CA 可通过 `NODE_EXTRA_CA_CERTS` 接入，需要使用与证书匹配的主机名。两次验证使用各自的新证据目录。WebSocket 验证会提交一条探测命令并读取确认，应使用独立的探测端口。

```powershell
dotnet '<Test.Server.dll>' --config '<staging.json>'
node games/Test/scripts/verify/verify-online.mjs --url 'https://127.0.0.1:17820/' '<新证据目录>'
node games/Test/scripts/verify/verify-pvp.mjs --url 'https://127.0.0.1:17840/' '<Windows Release Player>' '<新证据目录>' rain-pass
```

探针报告记录 Node 版本、目标地址、宿主实例、无效凭据的 401、WSS 心跳和断线后的补查结果。PvP 报告保存两个客户端的对局结果。来自其他主机的请求可以通过配置了 HTTPS 上游的反向代理进入，代理负责转发 WebSocket 升级和授权头。

## 委托成绩

设置 `ScorePort` 启用回环监听，并为 `ScoreDirectory` 指定独立存档目录。配置可通过 `--config` 传给 Test.Server。

```json
{
  "ScorePort": 17830,
  "ScoreDirectory": "artifacts/TestScoreLedger"
}
```

客户端经 `/contract-scores/session` 提交成绩，在 `/contract-scores/recovery?after=<序号>` 补查确认。HTTP POST `/contract-scores/submissions` 接受同一协议。每次写盘提交成绩及其确认序号。同一个提交 ID 和相同内容返回原确认，改用该 ID 提交不同成绩时返回冲突。重启后从原存档目录恢复账本。

`DropFirstScoreConfirmation` 是后台验收专用的故障注入开关。它在首次 WebSocket 提交写盘后断开连接，并在该进程退出前暂停补查。正常运行时保持默认值 false。

`POST /contract-scores/leaderboard` 从成绩账本按委托和内容版本计算榜单。每个匿名玩家显示最快一次，平分时按玩家 ID 排序。响应还返回查询者的最佳成绩和全榜排名，包括榜外玩家。服务重启后从原账本重算。
## M001 回放

本机服务随正常竞技结算保存最近五场回放。战绩按原上限保留，回放按两席的档案分别读取。记录包含固定种子、开局阵容、接受的命令、应用 Tick 及展示快照。复算时使用本机当前规则指纹。

```powershell
dotnet $server --verify-trunk-duel-replay $profilesDirectory $profile $matchId
```

命令成功输出 `trunk_duel_replay_verified`。规则变化或首次状态差异会返回具体诊断。客户端可通过历史快照浏览原记录。 [玩家入口](../../README.md#合作守关英雄图鉴与回放)

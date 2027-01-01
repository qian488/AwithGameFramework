# BBads.Server

.NET 8 进程入口，组合本游戏的 Application 与 `GameHost`。提供 JSON 配置、标准输出 JSONL 日志、固定步长 Tick 和 Ctrl+C 关闭。Linux/macOS 另外处理 SIGTERM。运行服务端需要 ASP.NET Core 8 Runtime。

启动时读取输出目录的 `server.json`，`TickRate` 范围为 1–240，`DispatchBudgetPerTick` 范围为 1–65536。可用 `--config <路径>` 指定其他文件，路径相对当前工作目录；`--run-for-seconds <正数>` 在指定秒数后正常关闭，便于本地检查。未知参数和非法配置以非零退出码结束。

随项目提供的 `server.json` 使用 `HealthPort = 17851` 和每秒 60 步。在 `127.0.0.1` 上提供 BBads 对局与两个 JSON 探针。设为 0 会关闭 HTTP 服务。`GET /healthz` 在探针运行期间返回 200。`GET /readyz` 在游戏宿主启动完成后返回 200，启动和清理期间返回 503。监听失败使进程以非零退出码退出。

## 双人背包对局

每个房间有两个席位，单个服务进程最多维护 32 个房间。五分钟内没有操作或状态读取的房间会释放。重启进程会清空房间。玩家使用相同房间号和不同的玩家名加入，单人也可以请求三档机器人补位。

| 路径 | 请求与行为 |
| --- | --- |
| `POST /bbads/join` | 提交 `roomId`、`playerId`。成功后返回 `seat` 和 `token`。再次加入时可用 `resumeToken` 找回同一席位。 |
| `POST /bbads/bot` | 提交 `roomId`、`token` 和 `difficulty`，难度为 Easy、Normal 或 Hard。 |
| `POST /bbads/input` | 提交 `roomId`、`token`、`buttons` 和千分制格坐标 `x`、`y`。每席按顺序排队，最多 24 项。 |
| `GET /bbads/room/{roomId}?token=…` | 返回权威帧号、双方背包、战线、阶段、倒计时与结算结果。 |
| `POST /bbads/leave` | 提交 `roomId` 和 `token`。两名真人对战时主动离场判负。 |

在仓库根目录执行以下命令，验证同席重连、机器人开战、两名玩家加入和离场判负。脚本使用独立回环端口和临时配置。

```powershell
./tools/game.ps1 build -Name BBads
./games/BBads/scripts/verify/verify-online.ps1 -ServerAssembly artifacts/bin/BBads.Server/Debug/net8.0/BBads.Server.dll
```

`Program` 在同一线程创建并驱动宿主，通过同步上下文泵送异步生命周期和 Dispatcher；启动、关闭期间仍持续驱动清理。普通 `await` 回到宿主线程，后台任务需要使用 Dispatcher；不要在模块中用 `ConfigureAwait(false)` 后直接访问线程绑定资源，也不要同步阻塞等待排队工作。

Tick 使用固定秒数并有限追赶。严重卡顿时丢弃积压并写警告。房间模块基于宿主的未缩放时间，以每秒 60 步推进背包对局。模块必须响应取消并完成清理。

`BBadsModule` 是共享组合入口。服务端自己的模块和基础设施写在本项目 `Runtime`，启动前注册；不要把数据库或部署实现反向放入 Domain/Application。生命周期日志含宿主、模块和耗时，外部日志采集与服务管理按实际部署需求接入。

## 多房间分片宿主池与准入令牌（可选）

对于多房间/对局实时服务端，`Runtime` 内置两个可直接组合的轻量骨架：

- `ShardedGameHostPool`：按固定分片数（1–64）创建专用 Worker 线程，房间 ID 通过 FNV-1a 哈希确定性映射到单一分片；同一房间的 `GameHost` 创建、固定步长 `Tick`、入队命令（`EnqueueAsync`）与停机均在同一线程无锁执行。内置单房连续异常熔断（`maxConsecutiveFaults`）与最大存活时长淘汰（`maxRoomDuration`），单局故障只隔离回收该房间并通过 `RoomEvicted` 上报，不影响同分片的其他房间。
- `RoomAdmissionToken`：纯 BCL HMAC-SHA256 房间准入令牌签发（`Issue`）与常量时间校验（`TryVerify`），用于在消息进入分片池前核验房间号、玩家 ID、席位与过期时间。

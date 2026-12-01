# 游戏工作区的联机服务与发布

状态为已采用。Windows Test 工作区作为首个联调目标。 [产品方向](../../product-direction.md) · [验证记录](../../validation/latest.md)

## 会话与状态所有权

Rain Pass 和 BBads 使用相同的 WebSocket 分帧、心跳、主动推送和队列限制。`RealtimeServerConnection` 在现有 Networking 包里提供这些能力，服务端宿主接收连接并传入已经接受的 WebSocket。ASP.NET Core 监听、证书、凭据、探针和进程生命周期由 Server 工程组合。这个划分沿用 `Networking → Core` 的依赖方向。 [实时会话](../../../src/AwithGameFrame.Networking/Runtime/Realtime/README.md)

Test 为每个房间维护席位、连接代次、恢复窗口与玩法游标。Rain Pass 同步输入帧，BBads 同步服务端快照。擂台持久化席位和已确认结果，重启后用新的对局 ID 重赛被中断的局。成绩以提交 ID 去重，收据和序号随业务记录一起提交。业务调用方根据收据或恢复查询决定是否再次提交。 [Test 联机入口](../../../games/Test/server/Test.Server/README.md) · [接口实测](../../../games/Test/design/pvp-process-recovery/verification.md)

## 发布与运行证据

工作区命令生成独立服务端包与已签名的内容版本目录。内容清单对引擎 Catalog 和资源文件的哈希一并签名。客户端先验签，再安装和激活固定快照，调用方通过既有回滚接口选择上一个本机已安装版本。远端验收读取发布目录及缓存头，部署端可使用 HTTPS 源站或 CDN 提供这些版本。 [发布步骤](../../getting-started/game-workspace.md#发布服务端和内容) · [内容流水线](../../guides/content-pipeline.md)

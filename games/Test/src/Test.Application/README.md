# Test.Application

`Combat/Pvp/PvpClientSession` 组合公共实时客户端与 Test 协议，向 Unity 提供房间、权威快照、战斗事件和重连结果。服务端通过 `IPvpNetworkMatch` 推进 Rain Pass 和 BBads 对战。 [会话设计](../../design/pvp-framework-validation/client-session.md)

`PvpTournament` 将逐局结果转换为可恢复的赛程状态与战报。客户端通过同一会话接收阶段切换，按对局标识重置本地演算和输入游标。 [擂台赛](../../design/dual-mode-tournament/verification.md)

`ShowcaseNavigation` 管理试玩路线、取消、返回和失败重试。它用 `NavigationStack` 提交进入成功的路线，等待旧请求和场景清理完成后再启动下一条路线。客户端提供原生场景打开与关闭操作。 [统一试玩大厅](../../design/showcase-hub/brief.md)

`RaidSession` 管理同屏讨伐席位、就绪、固定步、设备暂停和独立成绩存档。两套动作上下文在一个 `InputService` 中使用带席位的控件名，Unity 经普通数据传入各席位的设备读数。 [同屏讨伐](../../design/rain-pass-local-coop/verification.md)

`CoopExpeditionSession` 组合现有远征会话和双人讨伐会话，负责首段路线、休整、内容版本锁定、杉林续战和分段结算。它不复制远征存档规则，休整点与成绩继续由 `ExpeditionSession` 保存。 [双人远征](../../design/coop-expedition/verification.md)

本游戏的命令式应用层，目标为 .NET Standard 2.1 / C# 9。依赖 Domain 和公共框架。当前客户端接入保留 Core、Data、Gameplay 作为现代适配器的构建基线；Networking 是可选能力，可按需求同时调整项目引用和游戏 `module.json` 的模块依赖。

`Runtime` 是唯一源码目录。应用层负责采集事实、调用领域规则、提交状态以及执行显式效果。接口使用普通 C# 数据和 `Task`，不要引入 Unity、Godot 或服务端基础设施类型。

`TestModule` 是客户端与服务端可组合的基础模块入口。`ParticleDemoModule` 由 Unity 客户端注册，使用宿主计时器在首帧请求播放，并按指定间隔重播。它只接收间隔与普通 C# 回调。粒子图层、生成和渲染位于 Unity 工程。

`CombatRun` 在 60 Hz 下消费输入、处理进攻名额并推进关卡和检查点。`ICombatSpace` 接收移动与扫掠请求，通过 `System.Numerics.Vector3` 和参与者编号返回空间事实。`FighterView` 提供快照，`CombatCue` 提供一次性表现事件。

`CombatRun` 持有当前武器、剩余箭数与飞行中的箭。`ICombatSpace.TraceArrow` 返回最先遇到的角色或场景遮挡，命中角色时沿用同一套战斗结算。`AirborneArrows` 提供当前步的只读视图供客户端渲染。

`ContractReplayRecorder` 在每次成功推进战斗步后保存角色、飞行箭和表现状态，并记录弹反、处决发生的步数。`ContractReplayStore` 以委托与内容版本为键，用版本化存档保存最近一次成功回放。播放请求通过回放内的内容指纹取回保留版本，再由 Unity 应用记录的姿态。

`TrialCatalog` 读取试炼对手配置并映射成 Domain 数据。`TrialSession` 启动和结算单场试炼，使用框架版本化存档按对手 ID 保存最佳步进数。Unity 提供存档目录，应用层等待写入成功后发布纪录。

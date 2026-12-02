# trunk 玩法拆解与 Test 复现计划

## 目标与范围

在 `games/Test` 用 AwithGameFrame 逐步重建 `E:/projects/trunk` 的玩家流程。本轮盘点使用 SVN 工作副本根修订 **58491** 的早期策划、当前客户端入口、共享战斗规则和地图表。首先复现大厅主入口对应的多回合 1v1，再沿玩家数据、联机和玩法扩展逐步验证框架。参考项目只读，Test 构建和运行所需的规则、配置、协议、素材和服务均由本工作区提供。

服务端用 `Test.Server` 重建，客户端、内容分发和联调服务均使用本机回环地址和独立测试档案。埋点、第三方平台 SDK 和真实支付暂缓。素材仅使用来源明确的 Test 现有资源、原创占位或新生成资产。新烘焙结果记录生成参数和产物指纹。已有 BBads 素材源自另一工程，复用前核对所选素材的来源。 [程序化资产工作流](../../../../docs/reference/unity-procedural-assets.md) · [BBads 来源记录](../bbads-integration/source-baseline.md)

## 核心 MVP

核心玩法是多回合 1v1 合成自走棋。正式大厅的 `CWLobbyPageBattle.OnBtnPVPClicked` 用 `M001` 发起匹配。`TableMapInfo.xlsx` 把 `M001` 和新手首局 `M098` 都标为 `PVP_1V1`。早期 DEMO 的四份对战策划覆盖匹配、回合准备、自动战斗与整局结算。本地测试入口 `UILobbyMainTest` 可选地图开局，`BattleJoinManager.StartLocalBattle` 用机器人补齐席位。Test 第一版沿用这种方式验证核心规则。

| 环节 | 首版应保留的玩家行为 | trunk 依据 |
| --- | --- | --- |
| 开局 | 从 Test 大厅进入一张 1v1 棋盘。双方使用固定候选英雄池和基础属性，对手采用可复跑的机器人策略。 | 大厅入口 `Program/Client/GameApp/UI/Lobby/CWLobbyPageBattle.cs` 的 `OnBtnPVPClicked`。地图表 `ClientPublish/Excel/Xlsx/TableMapInfo.xlsx`。本地入口 `Program/Client/GameApp/GameManager/BattleJoin/BattleJoinManager.cs` 的 `StartLocalBattle`。 |
| 回合准备 | 回合发放食物。玩家花食物从候选池召唤英雄到空格，拖动同类同星英雄合成。合成位置决定扩散命中的友军，命中的英雄在本局获得战斗等级。首版保留至少一种可预览的扩散形状，覆盖食物不足、满格和非法合成。 | `Program/Client/GameLogic/battlelogic/system/SystemMatchPrepare.cs` 的 `GetPlayerBaseFood`、`SummonHero`、`MergeHero`，以及 `Program/Client/GameApp/UI/Battle/UIBattleDesktop.Drag.cs` 的扩散预览和拖放。 |
| 自动交战 | 就绪或准备超时后开始交战。英雄自动索敌、移动、攻击和释放代表性技能。单位被清空或达到战斗时限后产生回合结果。 | `SystemMatchPrepare.ReadyStart`、`SystemMatchMgr` 的战斗步进，以及 `Program/Client/GameLogic/battlelogic/map/MatchMapRulePVP.cs` 的 `CheckMatchOver`。当前默认超时路径先比剩余单位总星级，再比剩余总生命，特定地图属性可覆盖。 |
| 整局结算 | 败方扣除对局血量。双方仍能继续时进入下一回合准备，已有布阵影响后续回合。对局血量耗尽或达到回合上限时结束，显示最终结果并允许重开或回大厅。 | `SystemMatchMgr.MatchEnd`、`SystemMatchMapRule.CheckoutMatchFinished` 和 `SystemBattleMgr.CheckGameOver`。早期 DEMO《对战-对局结算》在对局结果之后另列杯数和掉落。 |

第一期优先缩减地图、英雄种类和数值规模。合成升星、扩散增益、食物和对局血量组成局内决策，按一整局管理。准备阶段的赐福也是局内构筑，和出售、障碍物扩散、复杂战斗统计一起列为核心玩法的后续增强。具体棋盘尺寸、英雄数量和选型在首局工单确定，Test 自行配置数值。

## 局外业务与其他玩法

| 能力 | trunk 中的实际职责 | 接入时机与依赖 |
| --- | --- | --- |
| 联机竞技 | 房间、邀请、匹配、就绪、断线续局、观战。奖杯、段位和排行榜在战后评价玩家。 | 先做两客户端的本机 1v1，复用单局规则。匹配、奖杯和榜单随本机账号及结果历史扩展。入口见 `GameManager/Match/MatchManager.cs` 和 `GameManager/Legency/LegencyManager.cs`。 |
| 局外养成与资源 | 英雄收集、金币和碎片升级、招募、刻痕、回响、皮肤、背包与多套英雄方案。持久的属性和方案可进入下一局。 | 先做本机档案、阵容保存、发一份奖励和升级一名英雄，让变化在下一局可观察。入口见 `GameManager/Hero/HeroManager.cs`、`HeroManager.Plan.cs`、`GameManager/Recruit` 和 `GameManager/Rune`。 |
| 其他战斗模式 | 合作 PvE、生态穹顶、异域幻境、四方派对、双王乱斗等可复用备战与战斗，每个模式有自己的队伍、波次或胜负规则。 | 第二种模式用于检验对局能力复用。异域幻境是带独立阵容、星级和关卡解锁的 PvE 内容，适合在主对战成立后验证。参考 `SystemMatchMapRule`、`GameManager/GameSelect/GameSelectConfig.cs` 和 `openspec/specs/shenzhou-realm-dungeon/spec.md`。 |
| 常驻进度与社交 | 主线、常驻任务、新手引导、功能解锁、邮件、好友、聊天和公会。 | 在本机档案、对局结果和奖励到账稳定后扩展。有战斗的公会玩法再接相应战斗模式。入口见 `GameManager/MainPlot`、`Task`、`Guide`、`Mail`、`Friend`、`Chat` 和 `Guild`。 |
| 运营与商业化 | 活动日程、签到、兑换、活动任务、限时招募、战令和礼包，使用既有玩家、进度及奖励数据。玩法可以挂在活动入口下。 | 先验证玩法或奖励逻辑，再接活动开放、到期和重置。比如异域幻境的关卡胜负和星级由玩法处理，神州活动入口的开放时间和奖励领取由业务处理。入口见 `GameManager/ShenZhou`、`OperatingActivity`、`WarOrder` 和 `Shop`。 |
| 平台接入 | 渠道登录、分享、广告、支付、埋点。 | 当前开发期使用本机档案和服务。真实 SDK 与埋点留待后续。入口见 `GameManager/ChannelSDK`。 |

以上 `GameManager` 路径均相对 `Program/Client/GameApp`。早期对战策划位于 `PublicDoc/玩法文档/DEMO初版功能/局内系统`，使用当前源码和地图配置核对实际规则。

## 复现顺序与验收

首轮使用 Test 当前的 Unity **2022.3.16f1** 和 Windows Player。核心流程稳定后再用本机 WebGL 验证启动和玩法联调。 [引擎验证入口](../../../../docs/reference/verification.md#unity)

| 阶段 | 玩家路径 | 框架验收 |
| --- | --- | --- |
| 1. 1v1 核心单局 | 同一开局用两个不同的合成落点，观察扩散到不同友军及战斗结果。打完多回合，覆盖胜、负和重开。 | 从干净检出 `game.ps1 sync -Name Test` 后打开实际 Test 工程并通过编译。从真实大厅操作。固定配置和种子的纯 C# 规则可复算，记录多轮退出后的活动场景、单位和资源。 |
| 2. 本机双人 1v1 | 两个客户端经本机服务建房、入房、就绪，打一整局并得到一致的结果。 | 经真实客户端断开再连验证状态恢复。对局终止与服务重启有可复跑结果。固定输入对照首阶段规则。 |
| 3. 持久档案与最小养成 | 结算获得资源，保存阵容，升级一名英雄，下次开局使用新属性。 | 重复结算只入账一次，服务重启后阵容、资源和等级一致。保留旧档验证格式升级。 |
| 4. 增加一个模式 | 接入一种有独立目标的 PvE。以异域幻境为候选，按回合评星和用前关星级解锁后一关。 | 用第二关检验同类内容可由配置和素材新增，验证无效表引用及资源键的诊断。记录复用的战斗、场景、配置与结算契约。 |
| 5. 扩展局外业务和活动 | 扩充养成与模式内容，再接任务、社交和活动。 | 用本机时间和档案复跑领取、到期、重置和历史数据升级。 |

沿用 BBads 和 Rain Pass 的 Unity 验收入口、故障复跑和证据格式。 [BBads 集成验收](../bbads-framework-validation/integration.md) · [本机联机故障复跑](../pvp-network-chaos/verification.md) · [Test 原工程编译](../../../../docs/validation/latest.md)

## 实施与记录

- [AgentKit 工单看板](board.json) 保存切片依赖、读写范围和验收条件。使用 `powershell -File tools/agent.ps1 board-show --board test-trunk-reproduction` 查看本机状态。首次接手可从 `board.json` 导入。
- 以 `M001` 为主规则基线，`M098` 用于参考降低内容复杂度的新手局。首局工单固定棋盘、候选英雄、扩散形状和可重复验证的输入。功能工单记录参考入口、Test 入口、目标阶段和验证状态。
- 游戏规则写入 `Test.Domain`，会话与进度编排写入 `Test.Application`，客户端场景、UI 和素材在 Test 的 Unity 工程维护，进程、网络接线及持久化在 `Test.Server` 维护。配置和协议进入 Test 的对应源目录。预期写入范围为 `games/Test` 下与当期切片有关的源文件、资源和设计记录。
- 公共模块改动由实际复现触发。能在当前契约下完成的场景接线和游戏规则留在 Test。框架缺口按调用入口写成独立工单，附最小复现与回归。
- 已有工作区修改纳入任务基线。每个切片记录入口、版本、配置、检查结果与证据路径。Unity 和真实客户端验收随相应工单保留命令和结果。 [工单与交接流程](../../../../agent/README.md#工单分诊与接手)

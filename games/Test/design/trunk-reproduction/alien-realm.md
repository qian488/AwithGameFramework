# M001 异域幻境

玩家从 **M001 Duel → Profile → Alien Realm** 进入已载入的本机档案。首版提供两个原创关卡，沿用 M001 的棋盘、备战命令和自动战斗。trunk 工作副本修订 59073 的 `openspec/specs/shenzhou-realm-dungeon/spec.md` 提供独立数据源、备战目标、回合评星和累计星级奖励的玩法依据。运行使用 Test 自己的配置、资源和本机回环服务。 [玩法拆解](brief.md) · [AgentKit 工单](alien-realm-board.json)

## 玩家流程

- 关卡列表显示 **Moonlit Causeway** 和 **Hollow Observatory** 的最佳星级和解锁条件。第一关默认开放，第一关获得至少一星后解锁第二关。
- 备战页显示击败敌阵的目标。玩家从档案已拥有的英雄中选择三名不同英雄，保存幻境专用阵容。按本次开局锁定的顺序召唤，使用英雄的基础属性。首次打开时以三个初始英雄填充阵容。
- 每关最多三回合。第一、第二、第三回合获胜分别得 3、2、1 星。失败或平局得 0 星。结算后可重试或返回关卡列表，最佳星级取历史最高。
- 累计星数由两关的最佳星数相加，上限 6 星。满 2 星可领取 4 金币，满 5 星可领取 2 碎片。在奖励入口查看进度和领取状态，主动领取后余额随服务端结果刷新。

## 本机结算与档案

开局时 Test.Server 检查关卡解锁和规则指纹，为档案分配一个当前挑战 ID，保存关卡与本次阵容。再次开局会替换未结算的挑战。客户端用共享规则推进战斗并记录有效命令与 Tick。结算时服务器按锁定的关卡、阵容和版本复算命令，依据终局更新最佳星级。客户端的显示状态可先反映战斗结果，星数与解锁进度以服务端确认结果为准。

服务端保留最近一次结算结果，重启后可重试同一结算请求。新的挑战结算成功后替换该结果。累计奖励的领取记录与新增余额写入同一次档案保存，重复领取返回已领取状态。框架版本化存档在载入时把 v5 迁移到 v6，新增幻境阵容、关卡进度、挑战和奖励记录。

关卡配置记录敌方阵容、位置、种子和主题键。配置与规则指纹用于匹配客户端和服务端，载入时给出无效敌人、格位和前置关卡的诊断。客户端展示使用 Test 的棋盘资源与原创配色。 [工作区开发](../../../../docs/getting-started/game-workspace.md)

## 验收

| 编号 | 检查路径 | 可观察结果 |
| --- | --- | --- |
| A1 | 新档案打开幻境，尝试开启第二关。第一关通关后重试开启第二关 | 第一关可进入，第二关首进锁定并在获得至少一星后开放 |
| A2 | 编辑幻境阵容，重开档案和挑战。另查普通对局阵容 | 三名已拥有英雄按保存顺序进入挑战，普通阵容保留原值。重复或未拥有的英雄保存请求被拒绝 |
| A3 | 固定种子复跑三种获胜回合、失败与平局，并提交错误指纹、无效命令和已替换的挑战 | 结算为 3、2、1 或 0 星且只提高最佳值。服务端拒绝不符合挑战约束的提交 |
| A4 | 两关累计达到 2 星、5 星。查看后主动领取，重试领取并重启服务 | 查询无余额变化，两个奖励各到账一次。重启后读回阵容、进度、领用记录及可重试的最近结果 |
| A5 | 载入实际 v5 格式档案并重新打开 | v6 档案包含幻境初始数据，已有余额、英雄、常规阵容、竞技赛季和活动收据读回一致 |
| A6 | Windows Release Player 与 Chromium WebGL 从游戏入口进行与结算，可从结果页重试或返回 | 端到端实测覆盖锁关、阵容、评星、奖励和返回。记录 Unity 版本、浏览器版本及使用的本机档案 |

配置与模拟、档案、HTTP、Unity 和回环测试按接口并行开发。先联通一关并复跑结算，再接入第二关和累计奖励，最后对集成版本跑双端验收。机器结果写入工单交接，维护者据实测结果完成评审。 [验证入口](../../../../docs/reference/verification.md) · [工单流程](../../../../agent/README.md#工单分诊与接手)

## 生成和实测命令

从仓库根目录生成幻境配置。重复执行时在命令末尾加 `--check` 可核对已生成文件。Windows 使用 **ShowcaseHub** Player，WebGL 使用构建目录，两个冒烟分别传入本机 Test.Server DLL 和新的报告目录。 [Test 构建与运行](../../README.md#m001-对局与试炼)

```powershell
dotnet run --project tools/ConfigGen --configuration Release -- games/Test/configuration/Realm/schema.json games/Test/configuration/Realm/Data games/Test/src/Test.Application/Runtime/Generated/Realm
Copy-Item -LiteralPath games/Test/src/Test.Application/Runtime/Generated/Realm/RealmChapter.json -Destination games/Test/configuration/Realm/Generated/RealmChapter.json
node games/Test/verify-trunk-duel.mjs $server $windowsPlayer $windowsReport --realm
node games/Test/verify-trunk-duel-webgl.mjs --player $webgl --server $server --browser $chrome --output $browserReport --realm
```

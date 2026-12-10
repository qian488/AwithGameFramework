# M001 常驻主线与奖励邮箱

从 **M001 Duel → Profile → Main Journey** 查看常驻目标，再打开 **Inbox** 读信和领取奖励。首版借鉴 trunk `MainPlotManager` 的章节推进、`TaskManager` 的任务状态和 `MailManager` 的分步已读与领取。玩家使用 Test 的本机档案和现有玩法。 [复现计划](brief.md) · [AgentKit 工单](main-journey-board.json)

## 章节与奖励

| 章节 | 完成条件 | 邮件附件 |
| --- | --- | --- |
| First Steps | 正常完成 1 场本机快捷匹配 | 4 金币 |
| Hold the Line | 合作守关获得首次通关 | 2 碎片 |
| Into the Realm | 异域幻境累计 3 个最佳星级 | 6 金币和 1 碎片 |

第一章随档案开放。达成当前章节目标后，玩家点击章节的完成按钮，服务端发送一封奖励邮件并开放下一章。已有的竞技结算、合作首通和幻境成绩会按档案计入。从前已满足后续条件时，开放后即可完成相应章节。房间码、取消匹配、弃权和未结算对局不计入竞技目标。 [竞技](competitive-ops.md) · [幻境](alien-realm.md)

邮箱显示未读数量、附件和领取状态。选中邮件写入已读，点击领取才将附件记入余额。直接领取时同时标为已读。邮件保存发送时的附件，已领取后仍能查阅。重复完成同一章返回已有邮件，并发或重试领取只记账一次。

## 服务端与档案

本机 Test.Server 依据已结算竞技收据、合作首通记录和已验证幻境最佳星级计算进度。查询返回章节及邮箱状态。完成、已读、领取分别由当前档案发起。邮件和余额由同一次版本化档案写入保障一致性，重启后可读回。v6 档案迁移到 v7 后初始化邮箱状态，并保留玩家余额、阵容、竞技、活动和幻境记录。

章节内容由 `games/Test/configuration/Journey` 下的源表维护。行中的章节 ID 对应持久化邮件。调换顺序或复用已经发放的 ID 会改变老档案中的章节解释，已发布章节应保留 ID。修改源表后运行配置生成器。

```powershell
dotnet run --project tools/ConfigGen --configuration Release -- games/Test/configuration/Journey/schema.json games/Test/configuration/Journey/Data games/Test/src/Test.Application/Runtime/Generated/Journey
```

## 验收

| 项目 | 路径 | 预期 |
| --- | --- | --- |
| A1 | 查看新档案。先获得第二、三章所需事实，再完成第一章 | 第一章开放，后续章节仍须顺序开放，已达成事实在开放后可用 |
| A2 | 正常竞技完赛并完成章节，重复发起完成请求 | 未读增加一封，余额保持发送前的值，重复请求返回同一封邮件 |
| A3 | 打开邮件后重开，再点击领取并并发重试 | 已读状态可读回，附件仅入账一次，已领取的邮件仍保留 |
| A4 | 合作守关首通，异域幻境累计三颗最佳星，完成并领取三章邮件 | 邮箱依次发放 4 金币、2 碎片、6 金币和 1 碎片，三个章节与邮件均可查 |
| A5 | 载入历史 v6 档案后重启服务 | 读回原余额、阵容、竞技、活动和幻境进度，新邮箱可完成发放与领取 |
| A6 | Windows Player 与 Chromium WebGL 从游戏档案完成章节、读信、领奖 | 验证主线和邮件的不同状态、请求重试、余额刷新及返回档案，保存双端报告 |

Windows 和 WebGL 复跑使用 Test.Server 的独立档案目录，两个命令分别指定新的报告目录。规则、档案、HTTP、Unity 与回环测试按接口并行实施。跨端工单在其前置工单评审后进入维护者验收。 [Test 运行入口](../../README.md#m001-对局与试炼) · [工单分诊与接手](../../../../agent/README.md#工单分诊与接手)

```powershell
node games/Test/verify-trunk-duel.mjs $server $windowsPlayer $windowsReport --journey
node games/Test/verify-trunk-duel-webgl.mjs --player $webgl --server $server --browser $chrome --output $browserReport --journey
```

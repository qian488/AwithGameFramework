# TrunkDuel 配置

`schema.json` 对应 `Data/TrunkDuel.json` 棋盘规则和 `Data/TrunkDuelTrial.json` 试炼。活动、主线和幻境各自维护 schema 与源数据。已有的合作关卡和英雄收集配置作为 JSON 嵌入应用程序集。

从仓库根执行 `powershell -File tools/game.ps1 config -Name TrunkDuel`，生成的类型与数据位于 Application 的 `Runtime/Generated`。追加 `-Check` 校验。

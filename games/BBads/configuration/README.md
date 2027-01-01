# BBads 配置

`attack_profile.csv`、`unit.csv`、`item.csv`、`encounter.csv`、`item_spawn.csv` 和 `summon_position.csv` 从 Test 的 BBads 配置逐字复制。原数据包含 96 个敌方刷出事件、32 个道具事件和 3 个召唤位置。`shapes.csv` 的 `shape,x,y` 从原 Unity `SlotShapes` 资产转换，坐标保持左下角锚点和向上的 Y 轴。

表嵌入 `BBads.Application`，打包时 Godot 与服务端读取同一份数据。修改后执行 `tools/game.ps1 sync -Name BBads` 并重跑 Application 测试。

[配置读取](../src/BBads.Application/Runtime/Configuration/BBadsContent.cs) · [工作区启动](../README.md)

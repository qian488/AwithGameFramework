# BBads 对战协议

`schema.json` 描述双背包战线的单位、投射物、基地伤害和统计计数。`baseline.json` 固定兼容基线。改动后从仓库根运行生成和检查。

```powershell
powershell -File tools/game.ps1 protocol -Name BBads
powershell -File tools/game.ps1 protocol -Name BBads -Check
```

生成的 `GameProtocol.cs` 位于 `BBads.Application/Runtime/Generated/Protocol`。HTTP 房间流程和验收见 [工作区入口](../README.md)。

# 雨夜委托历史存档回归

在仓库根目录运行以下命令。测试把历史文件复制到每个用例独立的临时目录，再用当前 `ContractSession.OpenAsync` 打开。

```powershell
dotnet test games/Test/tests/Test.Application.Tests/Test.Application.Tests.csproj --filter FullyQualifiedName~ContractSaveCompatibilityTests
```

| 输入 | 验收结果 |
| --- | --- |
| v1 杉林完成档 | 升级为 v3，保留完成状态，最佳用时为空 |
| v2 下载委托成绩档 | 升级为 v3，保留完成状态和按内容版本记录的最佳用时，待同步数与确认游标均为零 |
| v2 主档损坏且备份可读 | 从历史备份恢复进度，主档升级到 v3，备份字节保留 |
| 主档和备份均损坏 | 报告槽位损坏并保留两个文件 |
| 主档为更高版本且备份可读 | 报告实际版本与支持版本并保留两个文件 |
| v2 主档有有效校验和但完成时间无效 | 迁移提交前报错并保留主档和健康备份 |

正常升级还核对原保存时间、说明和迁移前的主档字节。再次打开使用升级后的数据，主档和备份都保留此次升级结束时的字节。

## 历史夹具来源

在隔离目录使用对应历史提交的 `Test.Application.csproj` 和框架源码。通过 .NET 8 控制台项目引用旧应用程序集，对新的存档目录调用历史 `ContractSession`，依次执行 `OpenAsync`、`TryAccept`、`TryBeginBattle`、`TryRecordVictory` 和 `SaveResultAsync`。v2 的 `TryAccept` 传入委托 ID 和版本，`TryRecordVictory` 传入胜利和用时步数，每局保存后执行 `TryReturn` 和 `FinishReturn`。

| 夹具 | 历史提交 | 合成进度 | SHA-256 |
| --- | --- | --- | --- |
| `v1.save` | `eead02c` | 以默认委托完成杉林，对应原 `slot-1.save` | `9f9ba0dd166bf8c6a3d3fa175c2f1ba95804bc3fbcc5415b09855d4e415ce4a4` |
| `v2.save` | `ec2a90a` | 依次完成 `salt-causeway/v1` 300 步、`salt-causeway/v2` 412 步和 `ember-foundry/v1` 581 步，对应原 `slot-1.save` | `5f86774d8084c445f72dd1aabe6f83527b1624e30319fbbffdf17bda6dba5aa2` |
| `v2.previous.save` | `ec2a90a` | 含盐风堤两版成绩，对应第三局保存后留存的 `slot-1.save.bak` | `39eeaffd3ab343edf8b29b10d18f250004344f237e26082e8d15ee2d288c4a27` |

生成过程使用合成进度，存档内含写入时间。重跑历史写入器时，比较表中进度和按版本读取结果。调整存档结构时，可用同一路径从上一版应用捕获新夹具，并将已有历史夹具一起纳入回归。 [夹具目录](../../tests/Test.Application.Tests/Fixtures/ContractSaves) · [回归用例](../../tests/Test.Application.Tests/ContractSaveCompatibilityTests.cs)

## 实测

.NET SDK 9.0.318 运行 Test.Application 测试 121/121 通过，含本专项的六个用例。修复前，完成时间无效的 v2 主档在拒绝加载前被改写成 v3，并覆盖了健康备份。修复后，同一用例验证两个文件都保留原字节，并通过 `SaveVersionException` 报告迁移失败。TRX 位于 `artifacts/contract-save-compatibility/before.trx` 和 `artifacts/contract-save-compatibility/after.trx`。

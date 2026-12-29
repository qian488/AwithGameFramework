# 最近验证

> 本页在 `main` 分支记录通用框架、引擎适配、开发工具与共享示例的实测证据；`games/Test` 试点工作区的完整玩法与专项验证记录保留在 `dev` 分支。

## 通用平衡遥测分析器与四柱统一试玩总报更新（2026-12-29）

- **Layer 1 通用平衡遥测分析器（`AwithGameFrame.Gameplay.Diagnostics`）**：
  - 新增零引擎依赖的 [BalanceTelemetryAnalyzer.cs](../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/BalanceTelemetryAnalyzer.cs)（配套 `.meta`、[PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Gameplay/PublicApi~/PublicAPI.Unshipped.txt)、[README.md](../../src/AwithGameFrame.Gameplay/README.md)），提供流派/阵营胜率差（Spread）、胜场标准化香农多样性指数（Normalized Shannon Diversity）及单件道具/遗物 Win-Rate Delta / Progress Delta 门禁与 Markdown 战报导出。
  - 新增单元测试 [BalanceTelemetryAnalyzerTests.cs](../../tests/AwithGameFrame.Gameplay.Tests/BalanceTelemetryAnalyzerTests.cs)，`AwithGameFrame.Gameplay.Tests` 全量 **149/149** 通过。
- **统一自动化试玩总报工具（`tools/playtest.ps1`）**：
  - 升级 [playtest.ps1](../../tools/playtest.ps1) 支持单命令聚合 L1 画像试玩、流派/道具 Win-Rate Delta 审计、PvP 三档天梯循环赛与可选 Unity 实机 L2/L3 手感遥测总报。
- **主分支质量门禁**：`tools/verify.ps1 -CheckFormat`（`Core` 102、`Data` 136、`Gameplay` 149、`Networking` 111、`Tools` 156、`Template` 14 + 文档/格式/依赖/AgentKit/Headless）与 `tools/verify-suites.ps1 -CheckFormat`（`Simulation` 6/6、`Server.Cluster` 6/6）全部通过。

## PvP 机器人难度评估器与商业韧性适配工具更新（2026-12-28）

- **Layer 1 通用 PvP 难度评估器（`AwithGameFrame.Gameplay.Diagnostics`）**：
  - 新增零引擎依赖的 [PvpLadderEvaluator.cs](../../src/AwithGameFrame.Gameplay/Runtime/Diagnostics/PvpLadderEvaluator.cs)（配套 `.meta` 与 [PublicAPI.Unshipped.txt](../../src/AwithGameFrame.Gameplay/PublicApi~/PublicAPI.Unshipped.txt)），提供 `PvpBotDifficulty`、固定种子循环赛 + 先后手互换（非镜像复用同种子消噪、镜像推进独立种子）、Elo 评级迭代、Seat0 先手偏差检测、软锁/平局/焦灼率门禁及 Markdown 战报导出。
  - 新增单元测试 [PvpLadderEvaluatorTests.cs](../../tests/AwithGameFrame.Gameplay.Tests/PvpLadderEvaluatorTests.cs)，`AwithGameFrame.Gameplay.Tests` 全量 **146/146** 通过。
- **引擎适配与工具夹具同步**：
  - `HybridClrBootstrap` 接入 [HybridSmoke.cs](../../tools/UnityFixtures/HybridCLR/HybridSmoke.cs) 夹具的加载顺序校验、失败回滚与启动移交路径；同步 `tools/playtest.ps1` 与 `tools/workspace-dev.ps1` 辅助脚本。
  - `UnityViewFactory` 受控池化（`UnityViewPoolOptions` + `OnResetForPool` + `ClearIdlePoolAsync` / `DisposeAsync`）已在 `dev` 分支 Unity **2022.3.16f1** PlayMode 实测通过。
- **主分支质量门禁**：`tools/verify.ps1 -CheckFormat`（`Core` 102、`Data` 136、`Gameplay` 146、`Networking` 111、`Tools` 156、`Template` 14 + 文档/格式/依赖/AgentKit/Headless）与 `tools/verify-suites.ps1 -CheckFormat`（`Simulation` 6/6、`Server.Cluster` 6/6）全部通过。

## M4 外部独立仓库全闭环狗食实测与 v0.2.0 发布准备（2026-12-17）

- 外部独立游戏仓库全闭环实测（`tools/verify-external-dogfood.ps1 -Configuration Release -EditorPath '<Unity 2022.3.16f1>'`）通过：
  - 在仓库外独立目录仅通过本地打包的 `0.2.0` NuGet 包完成 `AwithGameFrame.Cli`（`awith`）工具安装、`awith skills init --target all`（生成 12 份 `.agents`/`.claude`/`.cursor` 技能文件）、`DogfoodGame.Domain` 引入 `AwithGameFrame.Analyzers` 编译期拦截 `AWITH001`、纯规则 + `DogfoodGame.Application` 单元测试及 `awith check domain` / `docs` / `coverage`（Domain/Application 行覆盖率 100.0% >= 80.0%）全通过。
  - 实测期间定位并修复了两处真实外部消费边界：`awith check domain` / `verify.ps1` 允许 `*.Domain.csproj` 引用带 `PrivateAssets="all"` 的编译期分析器包 `AwithGameFrame.Analyzers`，以及 `awith check docs` 排除 `.nuget-packages`/`.tools`/`.godot`/`.vs` 等本地缓存目录。
  - 外部 Unity **2022.3.16f1** 客户端经 `awith upm link` 写入 5 个本地 `file:` UPM 包（`core`、`data`、`gameplay`、`unity`、`unity-verification`），`--mode git --ref v0.2.0 --dry-run` 预演通过，`awith check unity-meta`（10 份 `.meta` / 10 个唯一 GUID）通过，并在后台批处理完成 Windows x64 `AWITH_STRIP_VERIFICATION` 干净发行构建，确认 `DogfoodGame.Client.Runtime.dll` 存在且 `DogfoodGame.Client.Verification.dll` 已从 `Managed/` 彻底剥离（证据位于 `artifacts/ExternalDogfoodValidation/20261217-190247-1b9b964b/report.json` 与 `UnityCleanRelease.log`）。

## M3 AI-Native 开发体验与外部接入验证（2026-12-17）

- 仓库外 NuGet 打包与独立消费实测（`tools/verify-packages.ps1 -Configuration Release -IncludeGodot`）通过：除 M2 的 7 个 NuGet 包校验与 `AwithGameFrame.Analyzers` `AWITH001` 编译拦截外，新增验证了外部安装的 `awith` 全局工具执行 `awith skills list`、`awith skills init --target all`（在仓库外临时目录生成 12 份 `.agents`/`.claude`/`.cursor` 技能文件）及 `awith upm link --verification-only`（向外部 Unity `Packages/manifest.json` 注入 `com.awithgameframe.unity.verification` 本地 `file:` 依赖）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：文档 104 篇 / 462 处本地目标通过，Release 构建 0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过，分模块测试共 **617/617**（含 `Tools` 153 项），功能模板 **13/13**，AgentKit 契约与 Headless 通过；4 个核心包行覆盖率全部达标。

## M2 护栏与独立验收分包验证（2026-12-17）

- 仓库外 NuGet 打包与独立消费实测（`tools/verify-packages.ps1 -Configuration Release -IncludeGodot`）通过：打包全部 **7** 个 `0.2.0` NuGet 包（`Core`、`Data`、`Gameplay`、`Networking`、`Analyzers`、`Cli`、`Godot`），验证外部消费者编译运行（`PACKAGE_CONSUMER_PASSED`）、外部 `Sample.Domain` 引入 `AwithGameFrame.Analyzers` 后编译期拦截 `System.IO.File.Exists`（`AWITH001`）且纯净代码零警告通过，以及 `dotnet tool install AwithGameFrame.Cli` 安装并执行 `awith version`、`awith check unity-meta`（27 份 `.meta` / 27 个唯一 GUID）与 `awith check docs`（99 篇文档 / 457 处本地目标）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：Release 构建 0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过，分模块测试共 **615/615**（`Core` 101、`Data` 132、`Gameplay` 126、`Networking` 105、`Tools` 151 含 Roslyn Analyzer 与 `awith` CLI 单测），功能模板 **13/13**，AgentKit 契约与 Headless 通过；行覆盖率 `Core` **89.1%**、`Data` **85.0%**、`Gameplay` **95.6%**、`Networking` **93.5%** 全部达标。
- Unity **2022.3.16f1** 后台批处理实测通过：
  - 独立验证包 `com.awithgameframe.unity.verification`（零 AwithGameFrame 运行时包依赖）通过 `tools/verify-unity-editor-automation.ps1`，输出 `UNITY_EDITOR_AUTOMATION_BATCH_PASSED`（证据位于 `artifacts/UnityAutomationValidation/ccfce01bff5249feb620baf542968be8`）。
  - 瘦身后的 `com.awithgameframe.unity` 通过 `tools/verify-unity-minimal.ps1` 无插件导入与模块生命周期验证（日志位于 `artifacts/UnityMinimalValidation/f1b9deb897ce4860b83a085991f459c1/Editor.log`）。

## 框架质量收尾与 Unity 2022.3.16f1 回归（2026-12-14）

- Unity **2022.3.16f1** 后台批处理实测通过：无插件最小适配验证（`tools/verify-unity-minimal.ps1`）通过 UPM 导入与模块生命周期校验，实测同时定位并修复了 [UiPrototypeDocument.cs](../../adapters/unity/Editor/UiPrototype/UiPrototypeDocument.cs) 在无 `ImplicitUsings` 的 Unity 环境下缺少显式 `using` 的回归（日志位于 `artifacts/UnityMinimalValidation/fe867e9ceac345ba82810710b41f9ae5/Editor.log`）。
- 仓库完整质量门禁（`tools/verify.ps1 -CheckFormat -CollectCoverage`）通过：4 个核心包公开 API XML 文档注释补齐并正式启用 `CS1591` 编译错误门禁，Release 构建（含 `PublicApiAnalyzers`、`TreatWarningsAsErrors` 与 `DevPanel`）0 警告 0 错误，`dotnet format --verify-no-changes --severity warn` 通过；分模块单元测试共 **604/604**（`Core` 101、`Data` 132、`Gameplay` 126、`Networking` 105 含真实回环故障注入夹具、`Tools` 140），功能模板 **13/13**，AgentKit 契约与 Headless 通过；行覆盖率 `Core` **89.1%**、`Data` **85.0%**（门槛已由 55% 上调至 80%）、`Gameplay` **95.6%**、`Networking` **93.5%** 全部达标。 [验证命令与支持边界](../reference/verification.md)

## 通用旧入口清理与双引擎回归（2026-11-24）

- 标准验证通过框架 **575/575**、模板 **13/13**、AgentKit 契约和 Headless 共享应用。
- Unity **2022.3.16f1** 通过共享样例的后台导入、PlayMode、Windows x86_64 Mono 构建和 Player 运行。证据在 `artifacts/UnityValidation/6bcad226f365421f8d8a10fb05d213a1`。
- Godot **4.5.2 .NET** 通过 SDK 构建、后台导入、PCK 发布与 HTTP 安装及共享应用运行。证据在 `artifacts/GodotValidation/9fa620e96b934478a84a530136ecfc67`。

## Unity 工作区、可选适配与协议流水线（2026-11-24）

- Unity **2022.3.16f1** 后台验证了本地 UPM 方式单独接入版本化存档。隔离工程仅安装 Core、Data、Gameplay 和 Newtonsoft.Json，原有启动组件进入 `Stage`，通过新建存档服务写入并重开读回 `412`。日志与夹具位于 `artifacts/UnitySelectiveAdoption/c2443ae925b048519148b2ac854ec6f4`。
- Addressables **1.21.21** 在同版 Unity 验证了 DLL 工作区接入、两份 localhost HTTP Catalog、同地址版本隔离、旧租约保留，以及独立场景加载和卸载。证据在 `artifacts/UnityAddressablesValidation/018830992c1743df8dd2d5bf9326b76e/client/Fixture`。
- 编辑器自动化后台回归通过。新增断引用夹具验证了对象路径、字段、相机数和场景文件 SHA-256。证据在 `artifacts/UnityAutomationValidation/7b67888b7c3f4cc793ac7bf8109d3b8b`。
- HybridCLR **8.12.0** 的 Windows IL2CPP Player 完成 AOT 补充元数据、更新程序集执行、Player 身份不匹配及篡改拒绝检查。证据在 `artifacts/UnityHybridClrValidation/6c1280dddbc44cb988384ecbd97d2358`。
- 签名内容通过本机 HTTP 下载，使用固定公钥验证后安装，报告在 `artifacts/ContentSignatureValidation/103e84e0c13a4a9b9735831fe935507a/proof/Install-report.json`。
- Protobuf 使用 Buf **1.75.0** 与 Grpc.Tools **2.72.0** 内置 protoc，隔离工作区经 `game.ps1 protocol` 生成、`sync` 构建和分发后，在 Unity **2022.3.16f1** 执行生成类型的序列化与读回；新增消息未重新生成及破坏字段类型两种错误均在构建前检出。证据在 `artifacts/ProtobufWorkspace-78141ad016d24fcc827d193e0cbaadfd`。

## Unity 画面自动验收（2026-11-20）

- Unity **2022.3.16f1 / Direct3D11** 在隐藏的批处理进程离屏渲染 uGUI。正常场景与复拍基准的像素差异为 **0%**。故障夹具检出了出屏、控件重叠、矩形裁切、文字溢出和异常洋红，差异图标出了 **17.99%** 的变化像素。纯黑 PNG 触发了纯色和近黑比例检查。报告和图像在 `artifacts/UnityValidation/ab0de8a4d4674f108e7a60776ff611f0/VisualSmoke`。
- `tools/verify.ps1` 通过，框架 **640/640**、模板 **13/13**，Headless 和 AgentKit 契约通过。

## Unity 后台验证与编辑器自动化（2026-11-19）

- Unity **2022.3.16f1** 的 Windows Mono 样例通过仅构建与后台 Player 冒烟两条路径。`Build-report.json` 分别记录 `runtimeVerified: false` 和 `runtimeVerified: true`。证据在 `artifacts/UnityValidation/082d6a2424cb43fbab3d3fc652a04b9e` 与 `artifacts/UnityValidation/cd7aeabe78bf4d8888542bf3a288acf1`。
- 编辑器自动化默认路径输出 `UNITY_EDITOR_AUTOMATION_BATCH_PASSED`，覆盖独立 UPM 工程的事务预览、失败回滚、项目白名单、检查点恢复与诊断日志采集。证据位于 `artifacts/UnityAutomationValidation/990315cb9061448cac2a5308c2cc1a8c` 与 `artifacts/UnityAutomationValidation/e4179d6e1c7a4b4f87babdcdd34ac5a3`。 [编辑器自动化验证](../reference/unity-editor-automation.md#验证)
- 隔离 `SpecFixture` / `DiagnosticFixture` 工作区通过 `game.ps1 build`、`sync`、`editor.diagnostics` 与 AgentKit 工单交付检查。证据位于 `artifacts/AgentSpecValidation/P0` 与 `artifacts/UnityWorkspaceDiagnosticValidation/P0`。

## 游戏工作区与外部构建：2026-11-02

基于 `03d56ce` 的未提交工作区，公共解决方案与隔离游戏骨架 Release 编译通过，均为 0 警告、0 错误；静态检查、工具契约、外部构建更新与失败保护、模块发现和服务端生命周期的直接检查通过。Unity 分发生成器检查和真实 Godot SDK 编译通过，范围与证据见[本次记录](2026-11-02-game-workspace.md)。

本轮没有创建实际 Unity/Godot 游戏工程，没有执行新分发方式的引擎导入/原生运行、调试或导出；静态客户端标记与占位输入只用于工具分支检查。没有运行 NUnit 或 Demo；现有引擎证据仍保留原日期与范围。

## 代码审查与编译：2026-10-30

在 `5f14d1e` 的未提交工作区完成自有实现与构建清单的规范审查，并修复确认的问题。.NET Release、真实 Godot SDK 项目编译均为 0 警告/错误，Unity 2022.3.16f1 隔离导入与编译通过；依赖/元数据、生成产物与 AgentKit 契约检查通过。范围、修复及本地证据见[审查记录](2026-10-30-code-compliance.md)。

本轮按要求将自动测试专项留待后续，没有为修复增加或重跑 NUnit，也未运行 Demo、PlayMode、Player 或 Godot 场景/导出。下方既有行为验收保留各自日期和源码范围。

## 仓库与开发工具：2026-10-29

在 `e1fbb6b` 上的未提交工作区运行标准验证：Release 构建 0 警告/错误，框架 **638/638**、模板 **13/13**，Headless、文档本地链接、依赖/元数据、生成产物及 11 个模块契约通过。另通过真实 CLI 检查模块发现和按模块生成上下文。环境、命令与本地证据见 [本次记录](2026-10-29-repository-organization.md)。

这次修改涉及仓库文档与开发工具，没有重新执行 Unity/Godot、Player 构建或导出。文档与模块路径检查通过不能替代引擎导入和运行。

## 引擎运行时证据：2026-10-27

以下归纳既有框架与引擎证据，不能当作 2026-10-29 工作区的新引擎验收。

当时在 `c94cc9f` 基线上验证未提交工作区，报告记录工作区已修改；相关代码随后提交为 `e1fbb6b`。报告中的源码状态以原报告为准，不将其改写成对后续提交直接执行的结果。完整叙述及此前记录见[2026-10 历史](history/2026-10.md)。

| 范围 | 2026-10-27 实际结果 | 本地证据路径 |
| --- | --- | --- |
| 标准 verify | 依赖、实例/兼容边界、包元数据、生成检查通过；Release 0 警告/错误，框架 602/602、模板 13/13，Headless 通过 | `artifacts/verify-framework-refinement-final.log`（通用 TRX 已被后续运行覆盖） |
| Unity 2022.3.16f1 最小现代工程 | 无插件导入与真实模块生命周期通过；无 Legacy/Compatibility/DOTween/SQLite 程序集 | `artifacts/UnityMinimalValidation/37aaf600c12e41a38cff36826140c2aa`、`artifacts/verify-unity-minimal-refinement.log` |
| Unity 完整样例 / Windows IL2CPP | 29 项旧适配断言、共享 PlayMode、AssetBundle/HTTP 安装、Player 构建运行及可选提供者/SQLite 原生操作通过 | `artifacts/UnityValidation/33faae0c317f4d63ab5b8ff929aae8e9`、`artifacts/verify-unity-refinement-final.log` |
| Godot 4.5.2 .NET / Windows debug | SDK 构建、PCK/HTTP 安装、原生与导出运行通过，含最终生命周期同步重入回归 | `artifacts/GodotValidation/451e2d83f6364b3eb17e50ecb74d77a5`、`artifacts/verify-godot-refinement-final.log` |
| 元数据 | 63 份移动资源的 GUID 保持唯一对应 | `artifacts/framework-refinement-metadata.json` |

Godot 两份最终运行日志包含 `GODOT_HOST_LIFECYCLE_PASSED`，没有 ERROR、UID 或 ObjectDB 退出泄漏；生命周期覆盖多宿主退出、原退出策略恢复、启动失败、启动期暂停与恢复、离树和同步重入关闭。

Unity 示例记录版本仍为 2022.3.40f1c1，实测为 2022.3.16f1。该次未另跑 Mono、Android、WebGL 或移动设备；Godot 未跑其他平台，远端 CI 也不由本地记录证明通过。2026-10-19 的 Mono 等记录保留在历史中，不扩展为 2026-10-27 工作区的同等证据。

日志与产物位于忽略提交的本机 `artifacts/`，其他机器需按[验证命令](../reference/verification.md)重新执行。后续真正执行新检查时，记录日期、源码状态、命令、实际版本、结果及未执行范围，再更新本页。

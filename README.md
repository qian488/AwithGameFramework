# AwithGameFrame

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

面向 Unity 与 Godot .NET 的**纯 C# 跨引擎运行时**与 **AI 时代防腐化工程护栏套件**。

核心目标很简单：**让核心玩法与业务规则彻底脱离引擎保持确定性与可测性，并通过编译期分析器、跨平台 CLI、独立 Unity 自动验收包与低 Token Agent Skills，在长期人机协作中阻止架构腐化。**

所有层级均可按需独立采用，无需整套绑定；可与 VContainer、R3、Luban、YooAsset、Unity 6 CLI / MCP 等生态工具自由组合。详见 [产品方向](docs/product-direction.md) 与 [ADR 0004](docs/architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)。

## 架构总览

![AwithGameFramework 架构全景](docs/architecture/assets/architecture.png)

> 浏览器交互版（支持悬停查看模块路径与依赖规则、切换视图与导出矢量图）位于 [architecture.html](docs/architecture/assets/architecture.html)；完整边界契约与宿主生命周期说明见 [架构概览](docs/architecture/overview.md)。

## 分层独立分包

| 层级 | 包名 | 分发形式 | 职责与独立性 |
| --- | --- | --- | --- |
| **Layer 1 · 纯 C# 内核** | `AwithGameFrame.Core` / `Data` / `Gameplay` / `Networking` | NuGet + UPM | `.NET Standard 2.1`、零引擎依赖、完整 `CS1591` 文档注释与 `PublicAPI.Shipped.txt` 契约保护（宿主、版本化存档、确定性回放、幂等收据同步、有界网络） |
| **Layer 2 · 引擎适配** | `com.awithgameframe.unity`（+ `addressables` / `hybridclr` / `sqlite`）<br>`AwithGameFrame.Godot` | UPM / NuGet | 极薄引擎接线层，不绑架业务状态 |
| **Layer 3 · AI 防腐化护栏** | `AwithGameFrame.Analyzers`<br>`AwithGameFrame.Cli`（`awith`）<br>`com.awithgameframe.unity.verification` | NuGet<br>.NET Tool<br>UPM | **可脱离 Layer 1/2 独立安装到任意现有游戏仓库**：Roslyn 编译期拦截 `*.Domain` 引擎/IO 越界（`AWITH001–004`）、跨平台 CLI 护栏与 Skills 安装、零运行时依赖的 Unity 离屏视觉/资源/图集/事务验收 |
| **Layer 4 · 商业重型套件（可选孵化）** | `AwithGameFrame.Simulation`<br>`AwithGameFrame.Server.Cluster` | NuGet / UPM<br>仅服务端 NuGet | 位于独立目录 [suites/](suites/README.md)（详见 [ADR 0005](docs/architecture/decisions/0005-layer4-commercial-suites.md)）：双端确定性 ECS 固定步长模拟与 `.NET 8+` 多节点集群拓扑（网关/逻辑锁/推送/分片战斗服），严格单向依赖 Layer 1，零反向污染 |

## 30 秒上手

### 方式 A：在已有游戏仓库单独引入护栏与 AI Skills（推荐起步）

需要 .NET 9 SDK 与 .NET 8 Runtime。在游戏仓库根目录运行。已有相邻的框架源码目录时，可跳过 `git clone`。

```powershell
git clone https://github.com/qian488/AwithGameFramework.git ../AwithGameFramework
$gameRoot = (Get-Location).Path
$cli = '../AwithGameFramework/tools/AwithCli/AwithGameFrame.Cli.csproj'
dotnet run --project $cli -- skills init --target agents --skill awith-diagnose-repro --root $gameRoot
dotnet run --project $cli -- check domain --path $gameRoot
```

空游戏会提示跳过 Domain 检查。游戏已有 Domain 项目时，CI 可加 `--require-projects`，使零匹配返回失败。

已有 Unity 工程时，可以直接从本地源码接入独立验证包。

```powershell
dotnet run --project $cli -- upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework --verification-only
```

`0.2.0` 已验证从源码打包与本地安装。公开安装需要目标版本已推送至包源，Git UPM 引用需要远端已有对应标签。编译期分析器、仓库本地工具与固定版本流程见 [外部接入与发行指南](docs/getting-started/external-adoption.md)。

### 方式 B：无需安装引擎，直接运行 Headless 示例

需要 .NET 9 SDK 与 .NET 8 Runtime：

```powershell
dotnet run --project samples/Headless/AwithGameFrame.Headless.csproj
```

成功输出包含 `SHARED_SCENARIO_PASSED`。详见 [Headless 入门](docs/getting-started/headless.md)。

### 方式 C：同仓工作区开发（框架共研 / 内置脚手架）

```powershell
powershell -File tools/game.ps1 new -Name MyGame -Engine unity   # 或 -Engine godot
```

详见 [游戏工作区入门](docs/getting-started/game-workspace.md)。共享双引擎示例位于 [Unity 示例](samples/Unity/README.md)（实测 Unity **2022.3.16f1**）与 [Godot 示例](samples/Godot/README.md)（实测 Godot **4.5.2 .NET**）。

`dev` 分支的独立客户端包括 Unity 的 Rain Pass，以及 Godot .NET 的 BBads、TrunkDuel 和 Particle Lab。原 Test 作为混合玩法的回归对照保留。 [工程入口和启动命令](games/README.md)

## 按任务查找

| 要做什么 | 入口 |
| --- | --- |
| 在外部独立仓库按需接入包、护栏、Skills 与干净发行 | [外部接入与发行指南](docs/getting-started/external-adoption.md) |
| 了解产品定位、三层分包决策与后续演进 | [产品方向](docs/product-direction.md)、[ADR 0004](docs/architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)、[路线图](docs/roadmap.md) |
| 查阅核心运行时、引擎适配与护栏工具文档 | [通用运行时](src/README.md)、[引擎适配](adapters/README.md)、[Analyzers](tools/Analyzers/README.md)、[awith CLI](tools/AwithCli/README.md)、[商业重型套件](suites/README.md) |
| 在同仓工作区开发自己的游戏与服务端 | [游戏工作区](games/README.md)、[创建与接入步骤](docs/getting-started/game-workspace.md) |
| 了解架构依赖、贡献代码或查看变更记录 | [架构概览](docs/architecture/overview.md)、[开发指引](GUIDE.md)、[CHANGELOG](CHANGELOG.md) |
| 生成配置/协议、构建资源、执行验证 | [开发工具](tools/README.md)、[验证参考](docs/reference/verification.md) |
| 与 AI 协作并保存任务上下文和验证证据 | [AgentKit](agent/README.md)、[协作约定](AGENTS.md) |
| 查看全部文档与真实引擎实测记录 | [文档索引](docs/README.md)、[最近验证](docs/validation/latest.md) |

## 验证门禁

```powershell
# 标准交付检查
powershell -File tools/verify.ps1
# 完整质量门禁（含 dotnet format 与核心包 Cobertura 覆盖率门槛）
powershell -File tools/verify.ps1 -CheckFormat -CollectCoverage
# Layer 4 商业重型套件独立门禁（依赖方向、格式化、构建与模拟/集群闭环测试）
powershell -File tools/verify-suites.ps1 -CheckFormat
# 打包全部 NuGet 分发包并验证仓库外独立消费者、Analyzers 拦截与 awith CLI
powershell -File tools/verify-packages.ps1 -Configuration Release -IncludeGodot
# 外部独立游戏仓库全闭环验证（可选加 -EditorPath '<Unity.exe>' 实测 Unity 干净发行剥离）
powershell -File tools/verify-external-dogfood.ps1 -Configuration Release
```

分层 [CI 流水线](.github/workflows/verify.yml) 与 [发布流水线](.github/workflows/release.yml) 覆盖静态架构与元数据、格式化、`PublicApiAnalyzers` / `CS1591`、按模块拆分的 5 个测试工程、覆盖率门槛（`Core >= 80%`、`Data >= 80%`、`Gameplay >= 85%`、`Networking >= 85%`）、仓库外打包消费验证与 Godot .NET 真实宿主。

## 许可协议

本项目基于 [MIT License](LICENSE) 开源。

# ADR 0004：三层标准分包与 AI 时代防腐化工程护栏定位

日期：2026-12-17。状态：已采用（补充 [ADR 0001](0001-engine-independent-runtime.md) 与 [ADR 0002](0002-game-workspace-and-binary-integration.md)）。依据见[产品方向](../../product-direction.md)与[路线图](../../roadmap.md)。

## 背景

ADR 0001 与 ADR 0002 确立了“引擎无关 C# 运行时”与“克隆仓库在 `games/<Name>` 下开发并通过 DLL 同步接入引擎”的工作流。经过实践与生态调研，发现以下限制：

1. **外部消费摩擦大**：将整个仓库克隆并执行 `game.ps1 sync` 拷贝 DLL 适合框架与试点同仓联调，但不适合外部独立游戏项目消费与版本升级，且在 Unity 开发期牺牲了原生源码跳转与条件编译便利。
2. **定位需更聚焦**：通用游戏运行时与外部工具生态（如 VContainer、R3、YooAsset、Luban、Unity CLI/MCP）已高度分化；单靠自研边缘工具难以竞争，而仓库最独特、最难替代的资产是“纯 C# 引擎无关核心 + 面向 AI 长期协作的防腐化架构护栏与自动验收闭环”。
3. **护栏绑定本仓库脚本**：依赖边界、`*.Domain` 纯净性、Unity `.meta`/GUID 与画面/资源审计目前封装在本仓库 PowerShell 脚本及 `adapters/unity/Editor` 内，无法独立安装到已有外部游戏工程。

## 决定

采用 MIT 开源协议，以**“内核为标准分包的纯 C# 跨引擎运行时，整体为 AI 时代防腐化架构护栏与自动验收套件”**为对外形态，按三层解耦分包，每层均可独立采用：

1. **Layer 1：纯 C# 跨引擎核心包（NuGet + UPM 双发）**
   - `AwithGameFrame.Core` / `com.awithgameframe.core`
   - `AwithGameFrame.Data` / `com.awithgameframe.data`
   - `AwithGameFrame.Gameplay` / `com.awithgameframe.gameplay`
   - `AwithGameFrame.Networking` / `com.awithgameframe.networking`
   - 保持 `.NET Standard 2.1` / `C# 9.0`、零引擎引用、`PublicAPI.Shipped.txt` 契约守护与 `CS1591` XML 文档注释，与第三方库（VContainer、R3、Luban、YooAsset 等）保持开放兼容，不强制整套绑定。
2. **Layer 2：极薄引擎适配包（UPM / NuGet）**
   - `com.awithgameframe.unity`（逐步瘦身为纯运行时适配）及可选桥接包（`addressables`、`hybridclr`、`sqlite`）。
   - `AwithGameFrame.Godot`（面向 Godot 4.5+ .NET 的 NuGet 包）。
3. **Layer 3：AI 工程护栏与自动验收套件（可脱离 Layer 1 独立安装）**
   - **`AwithGameFrame.Analyzers`**（Roslyn Analyzer NuGet 包）：在编译期与 IDE 中直接拦截 `*.Domain` 引擎/IO 越界与分层依赖违规。
   - **`AwithGameFrame.Cli`（`dotnet tool`，命令 `awith`）**：跨平台 C# CLI，承接架构/元数据/文档/覆盖率校验与引擎验收编排，替代绑定仓库路径的脚本。
   - **`com.awithgameframe.unity.verification`**（独立 UPM Editor 包）：拆出离屏画面自动验收、资源/图集审计、编辑器事务自动化与迁移预检，供任意 Unity 项目独立采用。
   - **低 Token Agent Skills**：面向主流 AI 编程工具的按需加载技能包，与 Unity CLI/MCP 协同而非重复造轮子。

## 分发、升级与边界取舍

- **推荐消费方式**：外部独立游戏仓库通过 NuGet + UPM（开发期支持本地 `file:` 源码直连，发布期使用版本化包或 Git Tag）与 `awith` CLI 消费框架；不再强制克隆整仓。
- **保留工作区模式**：`tools/game.ps1` 与 `games/<Name>` 工作区机制继续保留为框架同仓共研与验证场（`dev` 分支 `games/Test`）的可选模式。
- **止投范围**：内置 `ConfigGen`、`DevPanel` 与传统工单表单保持轻量维护，不再扩张为重型通用配表/原型平台；优先投入 Layer 1 核心质量与 Layer 3 防腐化护栏和自动验收能力。

## 后果

- 仓库版本号以根 `Directory.Build.props` 的 `AwithPackageVersion` 为单一事实源，由静态检查强制与全部 `package.json` 保持一致。
- CI 新增独立打包与外部消费者验证（`tools/pack-packages.ps1` / `tools/verify-packages.ps1`），确保核心包在脱离本仓库源码树的情况下可正常安装、编译与运行。
- M1 先完成 Layer 1/2 标准化打包与契约归档；M2/M3 陆续拆分 `AwithGameFrame.Analyzers`、`com.awithgameframe.unity.verification` 与 `awith` CLI；M4 以独立外部游戏仓库完成真实狗食验收。

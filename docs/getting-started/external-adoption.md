# 外部独立仓库接入与发行指南

本指南面向**独立游戏仓库**（不克隆整套框架源码树），说明如何按需接入 `AwithGameFrame` 的三层标准包、AI 工程护栏与干净发行流程。架构依据见 [ADR 0004](../architecture/decisions/0004-layered-packaging-and-ai-guardrails.md)。

## 1. 按需选择接入层级

每一层均可独立采用，无需整套绑定：

| 模式 | 适合场景 | 安装内容 |
| --- | --- | --- |
| **仅护栏（Layer 3）** | 已有 Unity / Godot 项目，希望防止 AI 编程引入架构腐化与资源损坏 | `AwithGameFrame.Analyzers` + `AwithGameFrame.Cli`（`awith`）+ 可选 `com.awithgameframe.unity.verification` |
| **纯 C# 内核（Layer 1）** | 跨引擎或独立 .NET 服务端/领域层，需要宿主、版本化存档、确定性回放或幂等收据 | `AwithGameFrame.Core` / `Data` / `Gameplay` / `Networking`（NuGet） |
| **完整栈（Layer 1–3）** | 新建 Unity 或 Godot .NET 游戏，同时采用运行时适配与自动验收闭环 | 上述包 + `com.awithgameframe.unity`（UPM）或 `AwithGameFrame.Godot`（NuGet） |

## 2. 安装护栏与低 Token Agent Skills

### 编译期 Roslyn 分析器

在 `*.Domain.csproj` 与 `*.Application.csproj` 中引用分析器（仅开发期生效，不带入运行时产物）：

```xml
<ItemGroup>
  <PackageReference Include="AwithGameFrame.Analyzers" Version="0.2.0" PrivateAssets="all" />
</ItemGroup>
```

分析器默认按项目名识别层级（`*.Domain` 启用 `AWITH001` 引擎/IO/网络禁令与 `AWITH004` 非确定性警告；`*.Application` 启用 `AWITH002` 引擎禁令；全项目启用 `AWITH003` `async void` 警告）。若项目命名不同，可在 `.editorconfig` 中显式指定：

```ini
[src/MyBattleRules/**/*.cs]
awith_architecture_layer = domain
```

### 跨平台 `awith` CLI 与 Agent Skills

```powershell
dotnet tool install --global AwithGameFrame.Cli
# 或作为仓库本地工具固定版本
dotnet tool install --local AwithGameFrame.Cli

# 安装低 Token 通用技能包到当前外部仓库
awith skills list
awith skills init --target agents   # .agents/skills/*/SKILL.md (Antigravity / 通用)
awith skills init --target claude   # .claude/skills/*/SKILL.md (Claude Code)
awith skills init --target cursor   # .cursor/rules/*.mdc (Cursor)
awith skills init --target all      # 同时写入 agents / claude / cursor
```

日常 CI / 提交前检查：

```powershell
awith check domain --path .
awith check docs --root .
awith check unity-meta --assets client/Unity/Assets
awith check coverage --results artifacts/TestResults --threshold MyGame.Domain=0.85
```

## 3. Unity 开发期本地 `file:` 源码直连与发布期固定版本

外部 Unity 工程不必把框架编译成静态 DLL 再拷贝，可按开发阶段切换 `Packages/manifest.json`：

### 开发期（本地 `file:` 源码直连）

适合同时阅读/调试框架源码、随时断点与快速修改：

```powershell
# 完整接入（core, data, gameplay, unity, unity-verification）
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework

# 仅接入零运行时依赖的独立验证与自动化包
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework --verification-only
```

命令会计算从 `Packages/` 到框架各子目录的正斜线相对路径（例如 `"file:../../../AwithGameFramework/adapters/unity-verification"`），并保留 `manifest.json` 内原有的 Unity 包。追加 `--dry-run` 可先预览不落盘。

### 发布与 CI 期（固定 Git Tag）

在提测、打发行包或配置远端 CI 前，一键切换为不可变 Git Tag 引用：

```powershell
awith upm link --manifest client/Unity/Packages/manifest.json --mode git --ref v0.2.0 --packages core,data,gameplay,unity,unity-verification
```

## 4. Unity 2022.3 与 Unity 6 CLI / MCP 协同边界

`com.awithgameframe.unity.verification` 与 Unity 6 原生 CLI / 社区 Unity MCP 并非互斥，建议按职责协同：

| 场景 | 推荐入口 | 原因 |
| --- | --- | --- |
| 实时编辑器交互探索、临时原型搭建、快速查询当前 Hierarchy | Unity 6 CLI / Unity MCP（或本包 `EditorAutomation`） | 交互快，适合开放式探索与实时迭代 |
| 离屏 uGUI 画面自动验收（出屏、重叠、裁切、文字溢出、洋红/黑帧与基准图像素 diff） | `com.awithgameframe.unity.verification` | 确定性批处理产出 PNG 差异图与 JSON 报告，可直接作为 CI 门禁 |
| 配置资源键审计、SpriteAtlas 成员审计、纹理导入 Profile 校验与 Sprite 几何保护 | `com.awithgameframe.unity.verification` | 批量校验真实导入结果并在失败时回滚 `.meta` |
| 仓库级 `.meta`/GUID 完整性、`*.Domain` 纯净性、文档断链与覆盖率门槛 | `awith` CLI + `AwithGameFrame.Analyzers` | 无需启动 Unity 编辑器，秒级拦截 AI 漂移 |

## 5. 干净发行包与验证代码剥离（`AWITH_STRIP_VERIFICATION`）

为了确保测试、离屏截图、调试面板和证据采集代码**零残留**进入最终 Player 发行包，推荐所有项目遵守以下约定：

1. 将所有冒烟测试、视觉验收、调试与证据脚本归入独立的验证程序集（如 `MyGame.Client.Verification.asmdef`），并在 `.asmdef` 中声明条件编译约束：

   ```json
   {
     "name": "MyGame.Client.Verification",
     "defineConstraints": [
       "!AWITH_STRIP_VERIFICATION"
     ]
   }
   ```

2. 开发与测试构建不定义该宏，所有验证入口正常运行；发行构建时为目标平台追加 `AWITH_STRIP_VERIFICATION` 宏（使用本仓脚本时直接传 `tools/verify-game-unity.ps1 -CleanRelease`），Unity 编译器会整包跳过 `*.Verification` 程序集。
3. 发行构建完成后，检查输出目录 `<PlayerName>_Data/Managed/` 中不存在 `*Verification*.dll`（`verify-game-unity.ps1 -CleanRelease` 会自动执行此断言）。

详细验证命令与支持边界见 [验证命令参考](../reference/verification.md) 与 [AwithGameFrame.Cli README](../../tools/AwithCli/README.md)。

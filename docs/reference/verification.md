# 验证命令与支持边界

脚本根据自身位置定位仓库，可从任意工作目录调用；下面的相对路径示例从仓库根执行。安装 .NET 9 SDK 与 .NET 8 Runtime。构建、测试结果和日志写入 `artifacts/`，不提交源码仓库。

## 通用运行时与开发工具

```powershell
powershell -File tools/verify.ps1
# 完整质量门禁（含格式校验与覆盖率门槛检查）
powershell -File tools/verify.ps1 -CheckFormat -CollectCoverage
# PowerShell 7 / CI
pwsh -File tools/verify.ps1 -CheckFormat -CollectCoverage
# 只检查文档、依赖边界、Domain 纯净性与包元数据
powershell -File tools/verify.ps1 -StaticOnly
# 只检查代码格式与分析器规范
dotnet format AwithGameFrame.sln --verify-no-changes --severity warn
# 打包 NuGet 分发包并验证仓库外独立项目安装运行
powershell -File tools/verify-packages.ps1 -Configuration Release -IncludeGodot
# 定位行为问题时按模块单独运行
dotnet test tests/AwithGameFrame.Core.Tests/AwithGameFrame.Core.Tests.csproj
dotnet test tests/AwithGameFrame.Data.Tests/AwithGameFrame.Data.Tests.csproj
dotnet test tests/AwithGameFrame.Gameplay.Tests/AwithGameFrame.Gameplay.Tests.csproj
dotnet test tests/AwithGameFrame.Networking.Tests/AwithGameFrame.Networking.Tests.csproj
dotnet test tests/AwithGameFrame.Tools.Tests/AwithGameFrame.Tools.Tests.csproj
```

标准检查校验文档本地链接、源码与程序集依赖、`*.Domain` 纯净性（仅 BCL，禁止引擎/网络/IO 副作用引用）、包元数据、GUID 与生成产物（含配置与游戏协议 `-Check`），随后在 `TreatWarningsAsErrors`、`CS1591`（核心包公开 API 文档注释）与 `PublicApiAnalyzers` 约束下构建 Release（含 `DevPanel`），运行按模块拆分的 5 个 NUnit 测试工程、AgentKit 契约、功能模板测试和 Headless 共享流程。TRX 与 Cobertura 覆盖率位于 `artifacts/TestResults/`；追加 `-CollectCoverage` 时由 [覆盖率脚本](../../tools/verify-coverage.ps1) 检查各核心包最低行覆盖率基线（`Core >= 80%`、`Data >= 80%`、`Gameplay >= 85%`、`Networking >= 85%`）。

### CI 流水线分层与分支保护建议

[.github/workflows/verify.yml](../../.github/workflows/verify.yml) 将门禁拆分为 5 个分层 Job（启用 `concurrency` 自动取消同分支旧运行）：

1. **`quality-gate`（Ubuntu，前置必跑）**：执行 `./tools/verify.ps1 -StaticOnly`、`dotnet format --verify-no-changes --severity warn`、配置/协议 `-Check` 与 `AgentKit contracts`。
2. **`framework-core`（Ubuntu + Windows 矩阵）**：构建 `AwithGameFrame.sln`（含 `PublicApiAnalyzers`），运行 5 个拆分测试工程并采集/校验 Cobertura 覆盖率，运行功能模板与 `Headless`，并执行 `tools/verify-packages.ps1 -IncludeGodot` 验证全部 NuGet 打包产物（核心运行时、`AwithGameFrame.Analyzers` 编译拦截、`AwithGameFrame.Cli` 工具安装执行与 `AwithGameFrame.Godot`）在仓库外的独立使用。
3. **`workspace-template-probe`（Windows）** 检查 Unity 骨架与服务端发布包、Godot 纯客户端起步工程和程序集同步。存在 Rain Pass 时执行工作区的构建、同步和 .NET 测试。
4. **`godot-runtime`（Ubuntu）** 下载并校验 Godot 4.5.2 .NET，验证共享宿主，并通过 `playtest.ps1` 执行已登记的 Godot 游戏玩法验收。报告包含原生断言、退出码和日志。 [自动化试玩指南](../guides/automated-playtesting.md)
5. **`test-integration`（Windows，条件触发）**：仅当当前分支包含 `games/Test/game.json`（如 `dev` 分支）且改动涉及框架/工作区/Test 或直接推送时触发，运行 `games/Test` 的 Domain/Application/Server 测试与 `verify-online.mjs`；不含 `games/Test` 的精简 `main` 分支自动跳过。

建议在 GitHub Branch Protection 中将 **`quality-gate`**、**`framework-core (ubuntu-latest)`**、**`framework-core (windows-latest)`**、**`workspace-template-probe`** 与 **`godot-runtime`** 设为 Required Checks。

只检查文档目标时可运行：

```powershell
powershell -File tools/verify-docs.ps1
```

对应工具目录中的 `docs-verify`。检查 Markdown 行内链接与引用定义所指向的本地文件/目录，排除 legacy、第三方目录、缓存和代码块/行内代码；不联网，不校验锚点或 HTML 链接。它可以发现目录移动造成的本地断链，不能证明外部网站或内容本身正确。

游戏配置和协议通过 `game.ps1 config` 与 `game.ps1 protocol` 生成并随游戏构建检查。共享示例使用 `generate-config.ps1` 和 `generate-protocol.ps1`。标准验证检查共享示例的配置和协议，以及已配置 schema 的游戏配置。 [游戏工作区构建](../getting-started/game-workspace.md#构建外部代码) · [ConfigGen](../../tools/ConfigGen/README.md)

## Unity

`-BuildScene` 和 `-AdditionalBuildScenes` 接受项目 `Assets/` 下的现有场景路径，支持中文文件名和空格。路径含空格时，在 PowerShell 中用引号传入整条路径。

```powershell
powershell -File tools/verify-unity.ps1 -EditorPath '<Unity.exe>' -RunSmoke -BuildPlayer
powershell -File tools/verify-unity.ps1 -EditorPath '<Unity.exe>' -BuildPlayer -RunPlayerSmoke
powershell -File tools/verify-unity.ps1 -EditorPath '<Unity.exe>' -BuildPlayer -ScriptingBackend IL2CPP
powershell -File tools/verify-unity-minimal.ps1 -EditorPath '<Unity.exe>'
powershell -File tools/verify-unity-editor-automation.ps1 -EditorPath '<Unity.exe>'
powershell -File tools/verify-game-unity.ps1 -Name Test -EditorPath '<Unity.exe>' -RunTests -BuildScene Assets/Scenes/CombatShowcase.unity
```

编辑器、许可证、目标平台构建模块与原生工具链须在本机可用。示例记录版本为 **2022.3.40f1c1**，最近历史验收实际使用 **2022.3.16f1**；不要将这两个版本混为同一实测版本。

完整脚本在隔离工程导入样例。`-RunSmoke` 启用 PlayMode 冒烟测试，以及测试所需的 AssetBundle 构建、发布和 HTTP 安装。`-BuildPlayer` 生成 Player 产物。追加 `-RunPlayerSmoke` 可用 `-batchmode -nographics` 运行 Windows x86_64 Player 冒烟测试。默认 Mono，IL2CPP 通过 `-ScriptingBackend IL2CPP` 选择。构建报告保存实际编辑器版本、后端、是否运行、源码 commit、工作区修改状态与产物 SHA-256。

成功日志包含 `FOUNDATION_CORE_PASSED`、`SHARED_SCENARIO_PASSED`、`COMPOSED_APPLICATION_PASSED`、`UNITY_PRESENTATION_SCENES_PASSED`、`UNITY_INPUT_AUDIO_PASSED`、`UNITY_ASSET_BUNDLE_PASSED`、`UNITY_SHARED_HOST_PASSED` 和 `UNITY_SQLITE_PROVIDER_PASSED`，运行以 0 退出。SQLite 验证在编辑器与 Player 中检查提供者注册、内存数据库建表和查询。

最小脚本在只安装基础适配和所需通用包的新工程验证模块生命周期，成功标记为 `UNITY_MINIMAL_ADAPTER_PASSED`。

编辑器自动化脚本在独立工程导入现代 UPM 包，生成验证 Prefab 和序列化组件。默认用批处理通过公共 CLI 验证查找与放置、字段读写与预览、白名单、原生粒子字段落盘，以及场景与 Prefab 的重启恢复。成功标记为 `UNITY_EDITOR_AUTOMATION_BATCH_PASSED`。

`verify-game-unity.ps1` 在 `<Game>-Unity-Verification` 隔离工作区构建和同步 DLL，使用 Unity 后台导入并编译客户端。加 `-RunTests` 才运行 EditMode 和 PlayMode，加 `-BuildScene` 才构建 Player。追加 `-CleanRelease` 会以 Release 模式构建并注入 `AWITH_STRIP_VERIFICATION` 宏，将声明了 `"defineConstraints": ["!AWITH_STRIP_VERIFICATION"]` 的验证程序集（如 `*.Verification.asmdef`）彻底剥离出发行包并校验 `Managed/` 无残留；也可通过 `-ExtraScriptingDefines` 传入自定义构建宏。脚本退出时默认清理验证副本，保留 `summary.json`、日志、报告和 Player。使用 `-KeepProject` 可以保留供后续步骤使用的工程副本。使用结束后可清理 `verificationProject` 指向的目录。游戏可另设后台 Player 冒烟入口（参考 `dev` 分支 `games/Test`）。

共享示例、最小适配、编辑器自动化、迁移预检、Addressables 和 HybridCLR 命令退出时也会清理各自的临时工程文件与 Unity 缓存。日志、截图、报告和构建产物仍位于验证输出目录。编辑器自动化将操作证据移至 `AutomationEvidence`。

用 `-RunTests -TestMode PlayMode -TestFilter Test.Client.Tests.BBadsTimingTests` 后台复跑单个测试夹具。导入、测试或后续校验失败时，`summary.json` 包含失败阶段、错误和已知的报告路径。AgentKit 可用 `game-unity-tests` 配方运行指定游戏的两套测试，任务参数填写 `gameName` 和本机 `editorPath`。

同一仓库可以同时启动多个游戏 Unity 验证。外部构建和程序集同步按仓库检出目录依次运行，复制完成后，各任务在自己的工程副本中运行 Unity。每次验收保留 `portable-build.json`，可核对客户端实际接收的源码指纹和 DLL/PDB 哈希。

追加 `-VisualSpec '<visual-cases.json>'` 可执行[画面自动验收](unity-visual-verification.md)。用例支持后台离屏截图和已有 PNG 检查，并保存实际画面、差异图与逐项报告。

`verify-unity.ps1` 可用 `-PlayerTarget Android` 或 `WebGL` 构建示例。WebGL 使用 IL2CPP。验证具体游戏时，为 `verify-game-unity.ps1` 添加 `-BuildScene <Assets/...unity> -PlayerTarget WebGL`。已配置 Android JDK 和 SDK 的编辑器可使用 `-PlayerTarget Android` 构建 APK。`summary.json` 记录 Player 路径。

```powershell
npm install --prefix artifacts/UnityWebGLTools --no-save playwright-core@1.65.1
node tools/verify-unity-webgl.mjs --player '<WebGL 输出目录>' --browser '<Chromium 可执行文件>' --output '<新的证据目录>' --ready-log 'Rain Pass stage=selection-ready'
```

浏览器检查使用本机 HTTP 服务与无界面 Chromium。报告保存启动结果、日志、错误和截图。对其他游戏，传入它自己的启动标记。命令适用于带 Unity 默认加载进度元素的 WebGL 模板。

### 桌面会话与人工验收

需要桌面会话的自动化检查在约定好时段后执行。`-RunLiveEditor` 启用实时事务回滚、Undo 和未保存状态检查，完整流程通过后输出 `UNITY_EDITOR_AUTOMATION_PASSED`。组合 `-RunLiveEditor -DiagnosticsOnly` 验证实时日志、编译状态、脚本重载与会话清理，成功标记为 `UNITY_EDITOR_DIAGNOSTICS_PASSED`。两种调用都启动非批处理 Unity 编辑器，可能占用桌面。

人工验收由体验者选择时段，从报告记录的 Player 路径或项目场景入口启动。交接时写明启动方式、要观察的现象和预期结果，保留 `manualReview: not-run` 直到获得实际体验反馈。

## Godot .NET

```powershell
powershell -File tools/verify-godot.ps1 -EditorPath '<Godot .NET console executable>'
powershell -File tools/verify-godot.ps1 -EditorPath '<Godot .NET console executable>' -Export -TemplatePath '<windows_debug_x86_64.exe>'
```

基线为 **Godot 4.5.2 .NET / .NET 8**。默认编译真实 Godot SDK、导入资源、构建独立 PCK、发布并通过 HTTP 安装，再运行资源、Control/场景、逻辑输入、音频、时钟与共享应用断言。`-Export` 使用 Windows Desktop 预设发布并运行独立 exe；模板须与编辑器匹配，可省略参数使用已安装模板。脚本只在导出期间设置自定义模板，结束后恢复预设；自动生成的本地 `.sln` 忽略提交。

使用 `tools/game.ps1 dev -Name <工作区> -EditorPath <Godot>` 可验证独立客户端、DLL 分发和测试。各游戏 README 列出用于验证真实玩家流程的 Godot 用户参数和成功标记。 [独立工作区](../../games/README.md#从-test-拆出的项目)

要求共享基础标记以及 `GODOT_PRESENTATION_SCENES_PASSED`、`GODOT_INPUT_AUDIO_PASSED`、`GODOT_RESOURCE_PACK_PASSED`、`GODOT_HOST_PASSED`、`GODOT_UNSCALED_CLOCK_PASSED`、`GODOT_HOST_LIFECYCLE_PASSED`。普通与导出运行均检查退出码及 ERROR、无效 UID、`ObjectDB instances leaked at exit`，不能仅凭行为标记判定通过。

编辑器/模板从官方 release 获取。当前历史原生与导出证据为 Windows x86_64 .NET debug，其他目标独立验证。CI 包含固定版本 Godot Linux 下载、SHA-512 校验及编译运行入口，远端结果以实际流水线为准；本地 Windows 记录不能证明 Linux CI 已通过。

## 如何解释结果

报告必须区分“命令存在”“静态检查通过”“真实引擎运行”“构建成功”和“目标程序已运行”。最近已有结果与来源见[最近验证基线](../validation/latest.md)，逐次历史见[2026-10 归档](../validation/history/2026-10.md)。此次文档目录重组不产生新的引擎验收记录。

无图形检查不能代替画面、实际声音、物理键布局、桌面焦点、手柄/触屏或移动前后台验证。普通后端测试不替代引擎适配；引擎样例也不证明任意项目 DTO、反射插件或平台 SDK 的 AOT 兼容性。

原始内容清单可通过独立 RSA 签名验证发布者。Addressables 使用独立的 Catalog 回归，HybridCLR 使用 Windows IL2CPP Player 回归。版本和实际结果见各适配包和验证记录。 [Addressables](../../adapters/unity-addressables/README.md) · [HybridCLR](../../adapters/unity-hybridclr/README.md) · [最近验证](../validation/latest.md)

# AwithGameFrame.Cli (`awith`)

面向 Unity / Godot / .NET 游戏仓库的跨平台工程护栏 .NET Tool，可独立安装，无需依赖 `AwithGameFrame` 运行时或仓库脚本。

## 运行与安装

在游戏根目录直接运行相邻源码。示例需要 .NET 9 SDK 与 .NET 8 Runtime。

```powershell
dotnet run --project ../AwithGameFramework/tools/AwithCli/AwithGameFrame.Cli.csproj -- version
```

`0.2.0` 可以从源码打包，再通过本地源安装。目标包已发布到所用 NuGet 源时，可直接安装该版本。 [外部接入与发行指南](../../docs/getting-started/external-adoption.md)

以下示例用 `awith` 表示 CLI。全局安装后可直接运行 `awith`，仓库本地工具使用 `dotnet tool run awith --`，源码使用 `dotnet run --project <CLI 项目路径> --`。

## 常用命令

### 1. 工程护栏检查（`check`）

```powershell
# 校验 Unity Assets 或 UPM 包内 .meta 完整性与 GUID 唯一性
awith check unity-meta --assets client/Unity/Assets

# 校验仓库 Markdown / MDC 文档本地链接（忽略代码块与缓存目录）
awith check docs --root .

# 审计 Domain 项目与通过 .editorconfig 标记的源文件，CI 要求至少匹配一个项目
awith check domain --path . --require-projects

# 校验 Cobertura 覆盖率门槛
awith check coverage --results artifacts/TestResults --threshold MyGame.Domain=0.85 --threshold MyGame.Application=0.80
```

空工作区可使用 `awith check domain --path .`。零匹配时普通模式提示跳过，`--require-projects` 则返回失败。

Domain 检查使用源码语法和项目文件中声明的引用。它会读取源码的 `#define` 与项目内无条件的 `DefineConstants`，不执行 MSBuild 的导入或条件求值。全 Domain 工程的条件引用同样接受声明级检查。仅用于编排构建的项目引用可声明 `ReferenceOutputAssembly="false"`。依赖 SDK 隐式符号、导入或目标配置的规则，使用实际项目构建和分析器验证。

### 2. 低 Token Agent Skills 安装（`skills`）

```powershell
# 查看内置的便携技能包
awith skills list

# 安装当前确实需要的技能（默认保留已存在的文件）
awith skills init --target agents --skill awith-diagnose-repro --root .
awith skills init --target agents --skill awith-unity-verification --root .
# 追加 --with-notes 同时初始化 .agents/notes/README.md 低 Token 踩坑经验库索引
awith skills init --target agents --skill awith-diagnose-repro --with-notes --root .
```

`--skill` 可重复指定。原来省略 `--skill` 安装整套的脚本需要加 `--all-skills`。`--target all` 选择写入位置。已有技能只有在使用 `--force` 时才会刷新，先核对本地自定义内容。

纯业务改动先运行受影响项目的测试。审计项目引用可直接用 `awith check domain`，检查 Unity 资源可直接用 `awith check unity-meta`。需要复现故障或审查交付时再选择对应技能。

### 3. Unity UPM 本地 `file:` 源码直连与 Git Tag 切换（`upm`）

```powershell
# 查看支持的 UPM 包别名
awith upm list

# 开发期：写入指向本地框架仓库的 file: 相对路径（支持 --dry-run 预览）
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework

# 仅接入零运行时依赖的独立验证与自动化包
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework --verification-only

# 发布/CI 期：先检查对应的远端标签，再更新 manifest
awith upm link --manifest client/Unity/Packages/manifest.json --mode git --ref '<已发布标签>' --verify-tag
```

`--verify-tag` 使用 PATH 中的 Git 查询默认远端或 `--repo` 指定的仓库。找不到标签、选项未知或缺少选项值时，命令报错并保留原 manifest。`--dry-run` 可与 `--verify-tag` 一起使用。单独使用 `--dry-run` 只离线展示生成的引用。

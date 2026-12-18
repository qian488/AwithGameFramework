# AwithGameFrame.Cli (`awith`)

面向 Unity / Godot / .NET 游戏仓库的跨平台工程护栏 .NET Tool，可独立安装，无需依赖 `AwithGameFrame` 运行时或仓库脚本。

## 安装

```powershell
dotnet tool install --global AwithGameFrame.Cli
# 或作为本地工具安装到项目 .config/dotnet-tools.json
dotnet tool install --local AwithGameFrame.Cli
```

## 常用命令

### 1. 工程护栏检查（`check`）

```powershell
# 校验 Unity Assets 或 UPM 包内 .meta 完整性与 GUID 唯一性
awith check unity-meta --assets client/Unity/Assets

# 校验仓库 Markdown / MDC 文档本地链接（忽略代码块与缓存目录）
awith check docs --root .

# 审计 *.Domain.csproj 与源码是否存在引擎/网络/IO 越界依赖
awith check domain --path .

# 校验 Cobertura 覆盖率门槛
awith check coverage --results artifacts/TestResults --threshold MyGame.Domain=0.85 --threshold MyGame.Application=0.80
```

### 2. 低 Token Agent Skills 安装（`skills`）

```powershell
# 查看内置的便携技能包
awith skills list

# 安装到外部游戏仓库（支持 agents / claude / cursor / codex / all；默认不覆盖已有自定义文件，加 --force 强制覆盖）
awith skills init --target agents --root .
awith skills init --target all --root .
# 追加 --with-notes 同时初始化 .agents/notes/README.md 低 Token 踩坑经验库索引
awith skills init --target all --with-notes --root .
```

### 3. Unity UPM 本地 `file:` 源码直连与 Git Tag 切换（`upm`）

```powershell
# 查看支持的 UPM 包别名
awith upm list

# 开发期：写入指向本地框架仓库的 file: 相对路径（支持 --dry-run 预览）
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework

# 仅接入零运行时依赖的独立验证与自动化包
awith upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework --verification-only

# 发布/CI 期：一键切换为固定 Git Tag
awith upm link --manifest client/Unity/Packages/manifest.json --mode git --ref v0.2.0 --packages core,data,gameplay,unity,unity-verification
```

# AwithGameFrame.Cli (`awith`)

面向 Unity / Godot / .NET 游戏仓库的跨平台工程护栏 .NET Tool，可独立安装，无需依赖 `AwithGameFrame` 运行时或仓库脚本。

## 安装

```powershell
dotnet tool install --global AwithGameFrame.Cli
# 或作为本地工具安装到项目 .config/dotnet-tools.json
dotnet tool install --local AwithGameFrame.Cli
```

## 常用命令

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

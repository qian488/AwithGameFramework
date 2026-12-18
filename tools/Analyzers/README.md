# AwithGameFrame.Analyzers

面向 C# 游戏工程（Unity / Godot / .NET 服务端）的 Roslyn 编译期架构护栏包，可独立安装，不要求项目使用 `AwithGameFrame` 运行时。

## 规则一览

| 规则 ID | 默认级别 | 生效范围 | 说明 |
| --- | --- | --- | --- |
| `AWITH001` | Error | `*.Domain` 程序集或 `.editorconfig` 配置 `awith_architecture_layer = domain` | 禁止 Domain 引用 Unity/Godot/UniTask、`System.IO`、`System.Net`、`System.Diagnostics.Process`、`System.Environment` 与 `Microsoft.AspNetCore` |
| `AWITH002` | Error | `*.Application` 程序集或 `.editorconfig` 配置 `awith_architecture_layer = application` / `portable` | 禁止 Application/通用层引用 Unity/Godot/UniTask 与 `Microsoft.AspNetCore` |
| `AWITH003` | Warning | 全部项目 | 禁止 `async void` 方法与局部函数，避免宿主生命周期与异常处理逃逸 |
| `AWITH004` | Warning | Domain 层 | 提示避免 `DateTime.Now`/`UtcNow`、`DateTimeOffset.Now`/`UtcNow`、无参 `new Random()`/`Random.Shared` 与 `Guid.NewGuid()`，保持确定性回放与可单测性 |

## 安装与配置

```xml
<PackageReference Include="AwithGameFrame.Analyzers" Version="0.2.0" PrivateAssets="all" />
```

若程序集名称未采用 `.Domain` / `.Application` 后缀，可在对应目录的 `.editorconfig` 中显式声明层级：

```ini
[*.cs]
awith_architecture_layer = domain
```

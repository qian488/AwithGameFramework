# 在框架内开发游戏

克隆完整仓库，在 `games/<游戏名>` 开发自己的游戏；框架代码、游戏的独立 C# 代码和引擎工程分别维护。以下命令从仓库根执行，Windows PowerShell 使用 `powershell`，PowerShell 7 可改成 `pwsh`。脚本根据自身位置定位仓库，也可从其他工作目录通过脚本绝对路径执行。

安装 .NET 9 SDK 和 .NET 8 Runtime。运行模板生成的服务端还需要 ASP.NET Core 8 Runtime。外部游戏代码使用 .NET Standard 2.1 / C# 9。客户端选择 Unity 2022.3 LTS 或 Godot **4.5.2 .NET**，引擎平台构建要求由对应编辑器决定。

## 创建外部代码骨架

```powershell
powershell -File tools/game.ps1 new -Name MyGame -Engine unity
# 使用 Godot 时将 unity 改为 godot
powershell -File tools/game.ps1 paths -Name MyGame
```

`MyGame` 是目录和程序集名称的一部分。名称限制为 1–40 个 ASCII 字符，以字母开头，后接字母、数字或下划线，不能使用 C# 关键字或 Windows 设备保留名。模块名称采用相同要求。命令不覆盖已有同名游戏。

```text
games/MyGame/
  game.json
  src/
    MyGame.Domain/           # 纯规则、普通数据，无引擎依赖
    MyGame.Application/      # 应用编排与 GameModule 组合入口
  server/                   # 配置服务端的项目
    MyGame.Server/           # .NET 服务端入口及进程配置
  configuration/            # 本游戏配置源
  protocol/                 # 本游戏协议源和兼容性基线
  client/                   # 开发者在此创建选定引擎工程
```

`game.json` 记录 `schemaVersion`、`name`、`engine` 和 `applicationProject`，是命令定位本游戏的入口。联网项目另用 `serverProject` 指定本游戏的服务端。纯客户端项目可在创建时加 `-ClientOnly`，生成的清单省略这个字段。默认一游戏一份克隆，同仓库多个游戏使用不同名称与独立目录。框架包不引用任何具体游戏。

领域代码通过显式输入和输出计算结果；应用层负责状态提交、外部效果与模块组合。空模板不预置战斗、背包或其他玩法。新增独立模块可执行：

```powershell
powershell -File tools/game.ps1 new-module -Name MyGame -Module MyFeature
```

命令创建 `src/MyGame.MyFeature` 空库并将它加入主 Application 的项目引用。生成的分析器引用和 `.editorconfig` 会对 `Runtime/Domain` 下的规则执行 Domain 检查，对模块其余源码执行可移植层检查。模块名称不能与服务端、框架或已有依赖的程序集重名，例如 `MyGame.Server`。

已有模块若也采用这两个目录，可参考新模块的项目文件和 `.editorconfig` 补上分析器引用与目录规则。

模板的使用边界与依赖说明保存在生成的游戏 README、AGENTS 和项目文件中。不要把引擎表现或服务端专用依赖加入客户端和服务端共享的领域项目。

## 创建客户端工程

Godot 2D 项目可同时生成外部 C# 工作区和可运行的客户端起点：

```powershell
powershell -File tools/game.ps1 new -Name MyGame -Engine godot -ClientOnly -CreateClient
powershell -File tools/game.ps1 dev -Name MyGame -EditorPath '<Godot .NET console executable>'
```

`-CreateClient` 生成 `project.godot`、带工作区程序集导入的 C# 项目，以及注册游戏 Application 模块的主场景。`dev` 同步 DLL 后导入并启动场景。日志中的 `AWITH_GODOT_STARTER_READY` 表示应用宿主已启动。随后在 Godot 中打开 `games/MyGame/client/Godot/project.godot` 并按 F5 进入主场景。

使用 Unity 或自行维护 Godot 工程设置时，可在外部代码骨架下用编辑器创建客户端：

| 引擎 | 创建目录 | 必要设置 |
| --- | --- | --- |
| Unity | `games/MyGame/client/Unity` | Unity 2022.3 LTS，API Compatibility Level 选择 .NET Standard 2.1 |
| Godot | `games/MyGame/client/Godot` | Godot 4.5.2 **.NET**，创建 C# 工程，目标框架 net8.0 |

避免编辑器在目标路径下再次创建一层同名目录。`paths` 命令显示本机完整路径。场景、Prefab、Control、资源、原生表现和必要接线放在客户端；Spine、TMP 等组件在该工程中自行安装。

## 构建外部代码

需要生成配置时，在游戏的 `configuration` 目录添加 `schema.json` 和平铺的 `Data`。表源支持 JSON 与 UTF-8 CSV，字段定义和引用规则见 [ConfigGen](../../tools/ConfigGen/README.md)。

```powershell
powershell -File tools/game.ps1 config -Name MyGame
powershell -File tools/game.ps1 config -Name MyGame -Check
powershell -File tools/game.ps1 protocol -Name MyGame
powershell -File tools/game.ps1 protocol -Name MyGame -Check
```

生成的 C# DTO 与 JSON 默认位于 Application 的 `Runtime/Generated/Configuration`，也可在 `game.json` 的 `configurations` 数组声明额外子域配置组（`schema`、`data`、`output` 指向 `Runtime/Generated/<Group>`），随游戏源码提交并由生成命令统一维护。存在 `configuration/schema.json`、`configuration/copies.json` 或 `configurations` 时，`build`、`run-server` 和仓库标准验证会只读检查全部产物；`unityConfiguration` 可直接绑定 `configuration/` 或 `src/<App>/Runtime/Generated/` 下任意生成的 JSON。协议继续使用显式输入和输出。

已有场景或 Prefab 通过 GUID 引用 CSV 或 JSON 时，可在 `configuration/copies.json` 登记 `source` 和 `destination`。源路径位于 `configuration/`，目标位于本游戏客户端。运行 `game.ps1 config -Name <Game>` 更新文件字节并保留同路径的 Unity `.meta`。检查模式定位到缺失文件或首个差异行，构建和客户端同步会执行同一检查。

```powershell
powershell -File tools/game.ps1 build -Name MyGame -Configuration Debug
```

命令编译游戏 Application 及其依赖。工作区已声明服务端时同轮编译服务端。便携 DLL 与 PDB 集中输出到 `artifacts/games/MyGame/Debug/portable`，Release 使用相应的 `Release` 目录。客户端和服务端共享代码通过项目引用形成依赖。

模板的项目引用指向当前克隆中的框架。新增依赖必须同时满足目标引擎的 API、AOT 和平台要求；可在 .NET 编译不代表已在所有客户端平台可用。

当前客户端分发支持平铺的托管 DLL/PDB 依赖。带 native runtimes、语言卫星资源或额外内容文件的依赖会在构建收集阶段被拒绝，需要显式的引擎接入方案。Core、Data、Gameplay 是现代适配器的构建基线；Networking 可以按实际需求移除。

## 将产物接入 Unity

首次接入或修改外部代码后，从仓库根目录执行同步：

```powershell
powershell -File tools/game.ps1 sync -Name MyGame -Configuration Debug
```

`build` 将外部程序集写到 `artifacts`。`sync` 先检查目标引擎工程及包配置。检查通过后，它执行同一配置的 `build`，核对 `build.json` 的源码指纹、引擎版本与 DLL/PDB hash。只有文件内容发生变化时，才替换已验证的 Unity 工作区包。也可以在开发控制台选「构建并同步客户端」。同步后由 Unity 导入 DLL 和配置，再编译客户端脚本。 [开发控制台](../../tools/DevPanel/README.md)

工具要求目标位置已有完整 Unity 工程，然后写入嵌入式 UPM 包 `Packages/com.awithgameframe.workspace`。其中包括游戏与框架 DLL/PDB、现代 Unity 适配源码及其元数据。Unity 原生适配仍由编辑器编译；生成的 asmdef 使用 DLL 引用，不再引用同名便携源码程序集。

该包使用 Unity 官方 `com.unity.ugui` 和 `com.unity.nuget.newtonsoft-json`。同一个客户端应选择源码包或 DLL 工作区，确保每个框架程序集只导入一次。项目可选的自带 SDK 和适配入口见 [可选集成](../../adapters/README.md#unity-项目可选集成)。

在 Unity 工程的 `Assets/Scripts/Bootstrap` 下添加接线程序集 `MyGame.Client.asmdef`；适配程序集关闭了自动引用，因此接线需要显式引用：

```json
{
  "name": "MyGame.Client",
  "references": ["AwithGameFrame.Unity"],
  "overrideReferences": true,
  "precompiledReferences": ["AwithGameFrame.Core.dll", "MyGame.Application.dll"]
}
```

在同目录添加最小接线脚本，将组件挂在启动场景的 GameObject 上：

```csharp
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Unity.Hosting;
using MyGame.Application;

public sealed class GameBootstrap : GameHostBehaviour
{
    protected override void ConfigureHost(GameHost host)
    {
        host.AddModule(new MyGameModule());
    }
}
```

需要其他模块时继续增加相应程序集引用。设备、资源、视图等后端按[Unity 适配说明](../../adapters/unity/README.md)注册。销毁宿主对象前等待 `ShutdownAsync`，不要绕过宿主异步清理。

Unity 游戏可在 `game.json` 的 `unityConfiguration` 中将逻辑名称映射到 `configuration/` 的 JSON 或外部 Application 的 `Runtime/Generated/Configuration/` 产物。同步将相同字节接入生成包。客户端通过 `Resources.Load<TextAsset>("AwithConfiguration/<Game>/<Key>")` 读取配置并把字节交给 Application。

## 已有 Unity 工程渐进接入

将 `Assets`、`Packages` 和 `ProjectSettings` 保持为一个完整 Unity 工程，保留场景、Prefab 和脚本的 `.meta`。项目可以先在原工程用本地 UPM 包验证单项能力，也可在加入工作区后采用相同方式。开始前在工程记录的 Unity 版本上保存一条可复跑的原有游戏流程。

| 本次采用范围 | 接入入口 |
| --- | --- |
| 只采用存档或其他独立 C# 服务 | 添加所需的本地 UPM 包与其依赖，由原游戏入口创建服务。例如版本化存档使用 Gameplay、Data、Core，调用方传入存档目录和序列化器 |
| 采用 AwithGameFrame 的宿主或 Unity 原生后端 | 添加现代 Unity 包，由游戏客户端在需要接管的功能入口组合宿主和具体后端 |
| 外部游戏代码由框架工具构建并分发 | 使用 `game.ps1 sync` 接入 DLL 工作区。现有命令构建 Application 和 Server，并同步便携程序集与现代 Unity 适配，而单项采用可直接用本地 UPM |

使用本地 UPM 时，在调用代码所属的 `.asmdef` 中显式引用所用程序集。若项目原先使用 Unity 默认程序集，可以先为本游戏新增的接入脚本建立独立 `.asmdef`，对该程序集公开所需入口，再从默认程序集调用。版本化存档的接入脚本可引用 `AwithGameFrame.Gameplay`、`AwithGameFrame.Data` 和 `AwithGameFrame.Core`。

迁移一个已有服务时，在本游戏目录实现衔接，由客户端的启动入口选定该服务的实现。场景、输入和资源等有生命周期的子系统，每一项都由一个入口负责实例创建、事件订阅和释放。存档替换时，先把旧格式读取和新格式写入接通，核对同一份玩家数据，再切换写入方。

## 将产物接入 Godot

在创建 Godot .NET 工程后执行相同的 `sync` 命令。命令会先确认客户端目录内有 `project.godot` 和一个根目录 `.csproj`，再用 Godot .NET SDK 编译适配项目，将游戏、框架及适配 DLL 与 PDB 放入 `client/Godot/Framework`，同时生成 `AwithGameFrame.Workspace.props`。

手动创建的 Godot 客户端在根目录的 `.csproj` 中添加一次导入，放在 `</Project>` 前。`new -CreateClient` 生成的项目已包含这一行：

```xml
<Import Project="Framework/AwithGameFrame.Workspace.props" />
```

导入文件为各程序集设置 `HintPath` 与 `Private=true`。不要同时为相同程序集添加框架或适配源码的 `ProjectReference`。在客户端创建一个 C# Node 脚本并挂到启动场景：

```csharp
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Godot;
using MyGame.Application;

public partial class GameBootstrap : GameHostNode
{
    protected override void ConfigureHost(GameHost host)
    {
        host.AddModule(new MyGameModule());
    }
}
```

重新构建 Godot 客户端。资源和原生后端按[Godot 适配说明](../../adapters/godot/README.md)接入；删除宿主 Node 或直接退出场景树前等待 `ShutdownAsync`。SDK 编译与 DLL 接入不等于完成目标设备导出验证。

## 更新、调试与服务端

### 日常开发检查

```powershell
powershell -File tools/game.ps1 dev -Name Test -EditorPath '<Unity.exe>' -RunServerSmoke
powershell -File tools/game.ps1 dev -Name Test -SkipEditor -SkipTests
```

开发检查先预检已有的客户端工程，然后校验配置和协议，隔离编译游戏代码与已声明的服务端，同步客户端并运行游戏的 .NET 测试。已有客户端目录缺少必要文件时，报告会定位到 `client-preflight`，无需等编译结束。尚未创建客户端目录或没有测试项目时，报告会标注跳过对应步骤。修改配置源后可加 `-GenerateConfiguration` 更新生成文件，协议由 `game.ps1 protocol` 更新。

Unity 可以读取已启用自动化的编辑器编译结果。指定 `-EditorPath` 或设置 `AWITH_UNITY_EDITOR` 后，可以用临时工程执行后台诊断。Godot 会检查工作区程序集引用和 SDK 编译。提供 Godot .NET 可执行文件或设置 `AWITH_GODOT_EDITOR` 后，还会执行原生导入及主场景启动检查。准备隔离玩法测试时可加 `-SkipClientStartup`，保留导入，由玩法测试启动场景。开发报告记录诊断模式、已观察到的版本和编译错误。

`-RunServerSmoke` 从本次隔离输出运行服务端，检查启动、健康与就绪以及正常退出。默认给 Test 和启用模板探针的游戏分配本地临时配置与回环端口。使用 `-ServerConfig` 可检查指定配置。纯客户端项目跳过服务端冒烟，报告中的 `serverAssembly` 为 `null`。Test 可加 `-PlayerPath '<已构建的 Windows Player>'` 执行 Rain Pass 后台冒烟，报告会标明所用 Player。需要验证本次源码的 Player 行为时，先用当前源码构建 Player。 [Windows Player 验证](../reference/verification.md#unity)

每次运行将中间文件、构建产物、日志和 `dev-report.json` 保存到 `artifacts/games/<Name>/<Configuration>/dev/<runId>`。构建失败时保留先前产物。工作区同步串行替换工具管理的客户端文件，Windows 同步失败时会尝试记录被占用的 DLL/PDB 与进程。终端、DevPanel 和 AgentKit 日志用 `DEVELOPMENT_REPORT` 标记报告路径。

Unity 的游戏工作区同步也包含[编辑器自动化](../reference/unity-editor-automation.md)。仓库自带 [awith-game-development](../../.agents/skills/awith-game-development/SKILL.md)，用于定位规则、应用和引擎的职责与验证入口。

修改外部代码后运行 `sync`，再让编辑器编译客户端。如果 Unity 报缺少刚新增的方法或重载，先核对工作区包内的 DLL 是否已同步，然后查看编辑器导入和编译结果。同步目录由工具维护。客户端接线和自有资源放在客户端的 `Assets` 下。

Debug 同步包含 PDB，调试器可用当前仓库源码定位外部程序集。断点、符号加载、引擎热重载和平台发布仍需在实际客户端检查；程序集更新后必要时停止运行或重启编辑器。

```powershell
powershell -File tools/game.ps1 run-server -Name MyGame
# 有限时长启动，便于确认进程能正常启动和关闭
powershell -File tools/game.ps1 run-server -Name MyGame -RunForSeconds 3
# 使用本游戏自行维护的服务端配置文件
powershell -File tools/game.ps1 run-server -Name MyGame -ServerConfig games/MyGame/server/MyGame.Server/server.json
```

服务端默认读取程序输出目录中的 `server.json`。`-ServerConfig` 将路径传给进程的 `--config` 参数；直接启动服务端时可使用 `--run-for-seconds` 设置有限运行时长。

服务端骨架提供进程配置、日志、单线程宿主驱动和正常退出。主循环在 GameHost 创建线程泵送异步延续与 Dispatcher，停止时等待模块清理。设置 `HealthPort` 可在回环地址启用 `/healthz` 和 `/readyz`，默认关闭。账号、战斗同步、数据库接入和生产部署按游戏需求实现。

修改游戏配置或协议源后，分别运行 `game.ps1 config` 或 `game.ps1 protocol` 更新产物。`build` 在对应源存在时使用检查模式。配置产物位于 Application 的 `Runtime/Generated/Configuration`，JSON 协议产物位于 `Runtime/Generated/Protocol`，Protobuf 产物位于 `Runtime/Generated/Protobuf`。共享示例使用独立的生成入口。 [开发工具](../../tools/README.md)

实际检查范围见[验证记录](../validation/latest.md)。客户端工程由开发者创建后，还需在选定编辑器中完成导入、启动、调试与目标平台发布验证；H5、UE5 不属于当前接入实现。

## 发布服务端和内容

```powershell
powershell -File tools/game.ps1 publish-server -Name MyGame -Configuration Release -Version 1.0.0
dotnet artifacts/games/MyGame/Release/server/1.0.0/MyGame.Server.dll --run-for-seconds 3
powershell -File tools/game.ps1 publish-content -Name MyGame -Configuration Release -Version 1.0.0 `
    -ContentSourceDirectory '<资源构建目录>' -SigningKeyPath '<私钥文件>'
```

服务端发布会检查配置和协议产物，然后生成依赖目标机器 .NET 运行时的目录。`server-package.json` 记录入口、目标框架、源码提交、框架与游戏构建源码指纹及包内各文件的 SHA-256。运行环境配置可用 `--config` 从包外传入。服务端和签名内容分别发布到 `artifacts/games/<Name>/<Configuration>/server/<Version>` 和 `content/<Version>`。命令在输出完整后公布版本目录，已存在的版本目录由调用方保留。

将内容版本目录发布到 HTTPS 源站后，可用 `tools/verify-content.ps1` 验签、下载安装、检查缓存响应头并验证回滚。完整联机与 HTTPS/Bearer 演示工作区保留在 `dev` 分支的 `games/Test`。 [发布内容](../guides/content-pipeline.md)

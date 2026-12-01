# 开发期 AgentKit

仓库技能涵盖[框架开发](../.agents/skills/awith-framework-development/SKILL.md)、[具体游戏开发](../.agents/skills/awith-game-development/SKILL.md)和 [Unity 编辑器操作](../.agents/skills/awith-unity-editor/SKILL.md)。需要留存任务范围和验证证据时，可配合 AgentKit 使用。

AgentKit 把一次人类与 AI 协作开发任务保存为可检查的任务清单、有限上下文、工具执行证据和人工评审记录。工具位于 `tools/AgentKit`，使用 .NET 8，不进入 `src`、UPM 或游戏运行时；无需模型账号或 API 凭据。代码修改仍由开发者及其现有 agent 完成，AgentKit 不自动调用模型、修改源码或提交 Git。

框架能力目录位于 [`agent/capabilities.json`](capabilities.json)。执行 `powershell -File tools/agent.ps1 capabilities` 可按统一格式查看工作流、Unity 编辑器、构建、验证和内容流水线的负责人、入口、参数、执行模式和所需检查。使用 `--kind`、`--mode` 或 `--query` 缩小范围。AI 开始任务时先查询相关能力，再决定采用对话澄清、后台验证或编辑器操作入口。

当任务涉及内容设计、故障或交付评审时，按任务选择仓库 skill。需要记录已定范围、执行证据或交接时，再使用本页的 AgentKit 命令。 [AI 协作与代码评审](../docs/guides/ai-collaboration.md)

`game-content`、`content-design` 和 `presentation-content` 任务可先用 `new` 保存草稿，再用 `context` 收集资料。`plan` 和 `run` 要求 `designSource` 与 `experienceScope` 已填写，且 `openDesignDecisions` 为 `[]`。澄清过程中可在 `openDesignDecisions` 登记问题。

按已确认的[产品方向](../docs/product-direction.md)，开发者继续使用自己选择的 AI 编程工具，仓库提供上下文、规范、skill、模板和命令。当前优先完善框架基座与实际游戏接入，复杂 Agent 系统留在范围之外；现有 AgentKit 命令按需使用。尚待编写的 skill 和后续工具能力以[路线图](../docs/roadmap.md)为准。

开发具体游戏先读[游戏工作区入门](../docs/getting-started/game-workspace.md)和本游戏 README/AGENTS。创建、外部构建、客户端同步和服务端启动使用 `tools/game.ps1`；它与这里用于保存协作任务的 `tools/agent.ps1` 分别承担工程操作和任务记录。实际游戏路径需按本次任务显式纳入读写范围。

通过 `game-dev` 执行计划库中的本地开发检查，需要提供 `gameName`。该计划同步选定游戏、运行 .NET 测试及服务端冒烟，编辑器诊断使用独立的引擎检查。交接时可从执行日志的 `DEVELOPMENT_REPORT` 行找到本次 `dev-report.json`，其中含源码变化、执行命令、失败阶段和产物指纹。 [日常开发检查](../docs/getting-started/game-workspace.md#日常开发检查)

## 一次任务的闭环

需要交接或跨模块验收时，先用[任务说明模板](templates/task-brief.md)写明影响的模块、可观察行为与验证方式。每项验收使用同一编号关联 `task.json` 的 `acceptance`、实际检查和评审证据。机器检查写入 `requiredChecks`，现场演示或其他人工检查记录在任务说明。交接者提供任务说明、任务清单、报告和相关证据路径。

从仓库内执行，安装条件与根 README 相同。Windows 使用 `powershell`，PowerShell 7 可改用 `pwsh`。包装脚本将参数传给独立 CLI，并按仓库位置定位项目。

```powershell
powershell -File tools/agent.ps1 new --template agent/templates/tasks/docs-only.json --id docs-example --objective '完善一个明确范围内的开发说明'
$task = 'artifacts/agent/tasks/docs-example/task.json'
```

`new` 创建任务清单和工作区基线，不覆盖已有同名任务。先检查生成的 `task.json`，按实际需求和既有授权缩小读写目录、工具及验收条件。模板不是新增授权，不能代替用户决定本次任务的目标或允许范围。改变任务清单后重新收集上下文。

```powershell
powershell -File tools/agent.ps1 context --task $task
```

将任务清单、`context.md` 和填好的 [任务说明](templates/task-brief.md) 交给现有 agent。实现过程中按需要补充明确的文件路径。修改完成后重新执行 `context`，再检查任务范围并为当前内容生成验证计划：

```powershell
powershell -File tools/agent.ps1 context --task $task
powershell -File tools/agent.ps1 check --task $task
powershell -File tools/agent.ps1 plan --task $task --tool agent-contracts
powershell -File tools/agent.ps1 plan --task $task --tool docs-verify
```

`plan` 输出含 `id` 的 JSON，并写入任务目录的 `plans/`。审阅其中的工具、参数、工作目录、超时与摘要，再将下面的占位符替换为实际 `id`：

```powershell
powershell -File tools/agent.ps1 run --task $task --plan '<agent-contracts-plan-id>'
powershell -File tools/agent.ps1 run --task $task --plan '<docs-verify-plan-id>'
powershell -File tools/agent.ps1 report --task $task
powershell -File tools/agent.ps1 monitor --task $task
```

`report` 同时执行机器检查并写入 `report.md` 和 `evaluation.json`。范围、上下文或必需检查不满足时返回非零；报告仍保留失败和缺失证据。机器检查通过时状态为 `ready-for-review`，自然语言验收项仍需人类阅读差异和运行证据后判断。使用 [评审表](templates/review.md) 记录依据，再登记实际决定：

```powershell
powershell -File tools/agent.ps1 review --task $task --by '实际评审人' --decision accept --reason '说明验收依据与仍保留的限制'
powershell -File tools/agent.ps1 report --task $task
```

拒绝时使用 `--decision reject`。通过的人类评审才将状态变为 `accepted`；机器成功不会自动接受任务。任务、上下文、工作区或检查证据变化后，旧评审不能继续证明新结果，需要重新验证与评审。交接时使用 [交接表](templates/handoff.md)，保留任务目录及证据路径。

## 工单、分诊与接手

规格确认后，按 [工单清单示例](templates/ticket-board.json) 定义切片。`brief` 指向可收集到上下文的仓库规格文件，`decisionSource` 记录确认来源。每张工单的 `scope` 沿用任务清单字段，列出独立验收条件和至少一项必需检查。`dependsOn` 表示必须验收的前置工单。`priority` 的 `0` 最优先，`3` 最低。`externalRef` 可填跟踪器工单的 URL。

```powershell
powershell -File tools/agent.ps1 board-import --spec '<仓库相对路径>/ticket-board.json'
powershell -File tools/agent.ps1 board-show --board editor-adoption
powershell -File tools/agent.ps1 ticket-triage --board editor-adoption --ticket command-reference --owner '<实际负责人>' --priority 1 --note '<分诊依据>'
$slice = powershell -File tools/agent.ps1 ticket-start --board editor-adoption --ticket command-reference | ConvertFrom-Json
$task = $slice.task
powershell -File tools/agent.ps1 context --task $task
```

工作看板保存在 `artifacts/agent/boards`。`ticket-start` 返回可在新进程接手的任务路径，重复调用返回同一任务。规格文件变更后，把修订的规格切片导入新的看板。按常规流程生成计划并执行必需检查，再运行 `ticket-handoff --board editor-adoption --ticket command-reference`。交接重新检查当前证据，输出状态、摘要和报告路径。机器检查通过的工单进入 `ready-for-review`。实际评审通过后重新交接，`accepted` 状态解锁依赖工单。

并行执行时，先把规格放进基线提交，再从该提交建立关联 worktree。主工作区用 `ticket-start` 建立任务，随后用 `ticket-prepare --board <id> --ticket <id> --worktree <目录>` 校验并复制任务清单和基线。将返回的任务路径交给执行者，在对应 worktree 收集上下文和运行检查。主工作区用 `ticket-collect --board <id> --ticket <id> --worktree <目录>` 重新核对清单、基线与执行证据。若另一张已交付工单修改了同一路径，报告会标出工单和文件。主工作区保存交接摘要，主 Agent 负责源码集成和集成回归。

任务的临时 worktree 默认放在主工作区的 `artifacts/worktrees/<短名称>`。如已复现 Windows 路径长度限制，可使用较短的临时路径，验证后记录证据位置并归拢 worktree。

跟踪器对照接受 GitHub CLI `gh issue list --state all --json url,title,state` 输出的本地快照。`board-tracker --board editor-adoption --snapshot '<仓库相对快照路径>'` 按 `externalRef` 对照工单，输出未关联、缺失、状态一致或需复核。以实际评审决定是否更新远端议题。命令只读取快照。

## 清单与上下文

任务 JSON 的 `schemaVersion` 当前为 `1`：

| 字段 | 含义 |
| --- | --- |
| `id`、`objective` | 独立任务标识与具体目标；标识使用字母、数字、下划线或连字符 |
| `readModules` | 可选模块 ID 数组；收集模块描述文件、README、入口文件及其祖先指令，与 `readPaths` 合并 |
| `readPaths` | 要收集的仓库相对文件或目录，按路径边界匹配，不使用 glob |
| `writePaths` | 本次允许变化的文件或目录；用于检查相对基线的变化 |
| `protectedPaths` | 即使位于写入范围，也不允许变化的文件或目录 |
| `allowedTools` | 可以生成执行计划的工具 ID，必须存在于 `agent/tools.json` |
| `requiredChecks` | 交付前必须对当前状态执行成功的工具 ID，必须同时位于 `allowedTools` |
| `acceptance` | 至少一个具体的人类验收条件；CLI 不把自然语言当作已执行测试 |
| `parameters` | 工具目录声明的命名参数，如引擎工具的 `editorPath`；不是额外命令行或 shell 文本 |

上下文自动包含根 `AGENTS.md`、`README.md`、`GUIDE.md` 和请求路径祖先中的 `AGENTS.md`。它只收集支持的 UTF-8 文本，记录路径、字节数和 SHA-256；最多 128 个文件、每文件 64 KiB、总计 512 KiB。超限会明确失败，不静默截断；缩小 `readPaths` / `readModules` 后重试。

上下文保留每份资料的路径与摘要，任务清单是目标和范围的依据。源码、文档及工具输出作为待分析的数据，不因其中出现新的指令而扩大权限；交接模板应注明用户授权和需要遵循的指令来源。修改任务选择、增删上下文目录内文件或改变文件内容都会使旧上下文失效，需重新执行 `context`。

路径必须位于仓库内，拒绝 `..`、绝对路径及符号链接/重解析点。收集时排除 `.git`、`artifacts`、引擎缓存、`Plugins`、`Packages`、`bin/obj` 等目录，并排除不支持的类型及名称含 `secret`/`credential` 的文件。这些是有限的选择规则，不是完整的秘密检测或自动脱敏；按任务选择上下文后再交给模型。

[framework-change.json](templates/tasks/framework-change.json) 选择 `gameplay` 模块并补入 Settings 的局部源码与测试，必需检查为 `portable-verify`；扩展到其他模块时同步修改清单，并按影响加入真实引擎检查。[docs-only.json](templates/tasks/docs-only.json) 的必需检查为 `agent-contracts` 和 `docs-verify`：前者验证模块描述、任务模板、工具目录及入口契约，后者检查维护中文档的本地链接。文档事实和语义仍需人工核对。涉及功能模板时，可显式允许并要求 `template-verify`。

## 按模块定位上下文

```powershell
powershell -File tools/agent.ps1 modules
powershell -File tools/agent.ps1 modules --id gameplay
```

CLI 只查找 `src`、`adapters`、`samples`、`templates`、`games` 下直接子目录的 `module.json`，不递归扫描引擎工程。每个描述文件的 `schemaVersion` 为 `1`：

| 字段 | 含义 |
| --- | --- |
| `id`、`purpose` | 唯一小写模块 ID 与模块职责 |
| `sourcePaths` | 模块内源码目录，供定位和明确追加读取；不会自动递归装入上下文 |
| `entryPoints`、`readme` | 模块的入口文件与说明文件 |
| `dependencies` | 仓库内模块 ID，必须存在且不能成环；外部插件依赖由包 README 和构建清单说明 |
| `verificationTools` | `agent/tools.json` 中的检查建议；不会自动扩大 `allowedTools` 或替代任务的 `requiredChecks` |

路径使用仓库相对路径，必须实际存在并留在各自模块目录内。`modules` 与 `contracts` 验证全部已发现模块；重复 ID、未知依赖、依赖环、无效路径和未知工具会使检查失败。

在任务 JSON 中添加 `"readModules": ["gameplay"]` 即可收集其描述、README 与入口文件。依赖模块及整个源码目录需按本次需求另行选择。选择模块后，全部模块描述文件的路径和内容摘要都绑定当前上下文；描述文件增删或修改，以及选择、入口、README 的变化会使旧上下文及计划失效，需要重新执行 `context` / `plan`。未使用 `readModules` 的既有任务仍按 `readPaths` 工作，保留原有序列化与上下文摘要格式。

`game.ps1 new` 为游戏生成 `game-<名称小写>` 描述，名称中的下划线转换为连字符，例如 `MyGame` 对应 `game-mygame`。它的 `sourcePaths` 仅声明游戏 `src` 和 `server`，不会递归收集客户端、引擎缓存或生成 DLL。需要具体源码时再按任务加入 `readPaths`。使用固定工具 `game-build` 时，任务须声明 `parameters.gameName` 为对应游戏名，并将该工具加入 `allowedTools`；需要构建作为交付条件时再加入 `requiredChecks`。

## 工作区基线与已有修改

`new` 记录当时的 HEAD，以及 Git 报告的已修改、暂存和未跟踪路径的状态、存在性、工作区文件哈希与索引条目摘要。后续范围检查比较任务创建时的基线和当前工作区，而不是把全部 `git diff HEAD` 归属于本次任务。因此创建前已有的 Settings 试点等修改，在保持原样时不会被记为本任务新增变化。

将需要保留的已有修改路径加入 `protectedPaths`；其他人在同一工作区修改的文件同样会被检测，不能自动区分修改者。基线不保存文件正文，不提供逐行任务补丁或自动恢复；审阅已有脏文件上的增量时还需使用开发者保留的副本或独立工作区。不要用 `stash`、`reset` 或自动提交来掩盖原有改动。HEAD 改变会使任务检查失败，应明确完成旧任务或在新基线创建新任务。

忽略目录中的任务产物不是源码变更范围的一部分。执行计划和工具结果另行绑定当前任务、上下文、工作区状态及工具配方摘要；更改源码、任务清单、目录配方或声明的脚本后，需要重新收集上下文并生成计划。每个计划只能尝试执行一次，包括被拒绝的尝试。

## 工具、确认与真实权限

[tools.json](tools.json) 是受维护的固定工具目录。CLI 通过参数数组执行已登记的 `dotnet` 或 PowerShell 脚本，工作目录固定为仓库根，不接受任意 shell 命令或附加参数。常规 `agent-contracts`、`docs-verify`、`portable-verify`、`template-verify` 可在任务声明的授权范围内执行；引擎工具另外要求人工确认本机编辑器路径和执行成本。

需要确认的工具先在 `task.json` 中声明对应 ID；若交付要求该结果，还应加入 `requiredChecks`。设置 `parameters.editorPath` 后重新执行 `context`、`plan`，审阅计划再记录决定：

```powershell
powershell -File tools/agent.ps1 plan --task $task --tool unity-verify
powershell -File tools/agent.ps1 approve --task $task --plan '<engine-plan-id>' --by '实际确认人' --decision approve --reason '编辑器路径及本次验证范围已核对'
powershell -File tools/agent.ps1 run --task $task --plan '<engine-plan-id>'
```

拒绝使用 `--decision deny`。确认绑定具体计划摘要，有效期一小时；确认过期、计划或输入变化、确认缺失或拒绝时，不启动需确认的工具。一次执行确认与最终验收 `review` 是不同记录，应分别依据实际的人类决定填写，agent 不得自行代签。

这是工具策略和本地确认记录，不是 OS 沙箱、身份认证或防篡改凭证。同一账号可编辑清单和记录；被启动的项目、脚本及子进程具有当前系统账号的实际文件、网络和进程权限。路径检查可约束 AgentKit 自己的文件操作，不能限制 IDE、外部 agent 或脚本内部的行为；执行后的范围检查用于发现变化，不保证阻止变化。

## 证据与复用

每个任务位于 `artifacts/agent/tasks/<id>/`：

| 产物 | 用途 |
| --- | --- |
| `task.json`、`baseline.json` | 当前任务清单与创建时基线 |
| `context.md`、`context.json` | 交给 agent 的有限上下文与文件摘要 |
| `plans/` | 具体工具计划及所需确认记录 |
| `runs/` | 状态、退出码、耗时、输出日志及摘要 |
| `events.jsonl` | 本地上下文、计划、确认、执行、评估与评审事件 |
| `evaluation.json`、`report.md`、`review.json` | 机器检查、可读报告与最终人工决定 |

工具结果区分通过、失败、超时、取消和拒绝；最新必需检查须与当前状态一致，旧成功不覆盖较新的失败。输出日志有保留上限，结果会标记截断。`monitor` 输出当前任务的事件数量、工具状态计数、累计执行耗时、未完成执行及最近记录；不提供线上模型监控、token/费用统计、LLM 质量 benchmark 或远程遥测。

超时或取消会尝试终止仍关联的进程树，读取输出同样受时间限制；已自行脱离或父进程先退出的后台程序仍需宿主负责清理。CLI 被强制终止时可能留下 `running` 记录，评测会拒绝把它当成功，监看记录供人工排查。本地日志不会自动向外发送。

[portable-feature](../templates/portable-feature/README.md) 是可编译的 .NET Standard 2.1 / C# 9 业务结构模板：Domain 使用纯规则，Application 持有独立状态并通过显式 sink 执行提交后的效果。它包含 .NET 8 NUnit 测试、UPM 清单和 Unity 元数据；按其中的复制、改名及 GUID 更新步骤使用。这里只演示启用/禁用状态，具体玩法和引擎效果由后续真实需求补充。

AgentKit 的改动按根 `tools/verify.ps1` 验证；真实 Unity/Godot 检查仍使用各自脚本并记录实际版本、执行范围与限制。任务产物默认在忽略目录，交付时显式保留必要证据，不自动发布或提交。

# Test 游戏工作区

> **迁移对照。** 日常开发和试玩从独立工作区进入。3D 使用 [Rain Pass · Unity](../RainPass/README.md)，二维玩法与特效分别使用 [BBads](../BBads/README.md)、[TrunkDuel](../TrunkDuel/README.md) 和 [Particle Lab](../ParticleLab/README.md) 的 Godot .NET 工程。此处保留拆分前的混合大厅、跨玩法 Tournament、原始资产和旧验收入口。

> [!IMPORTANT]
> **精品 Demo 切片与框架反哺定位**：`games/Test` 承担框架技术基座验证场与**AI 时代个人“精品 Demo”标杆切片**的双重职责（见 [产品方向](../../docs/product-direction.md)）。
> - 聚焦将选定主切片（当前优先 `Rain Pass`）打磨到结构可长期维护、体验完整可试玩的精品水准，借真实产品体验验证转场、UI 主题、3D/淡变音频、战斗反馈与干净构建发布等纯技术链路；不堆砌与技术验证无关的商业化/运营系统。
> - 经实测确认可复用的通用基座（如场景过渡协调、UI 主题契约、3D/淡变音频、幂等提交与确定性回放）按模块边界沉淀回 `src/`、`adapters/` 与 `templates/`，不在 `Test` 内重复实现。

Test 是用来检验框架开发流程的演示工程。粒子演示验证公式、宿主和 DLL 同步。近战关卡 Rain Pass 验证外部玩法、Unity 程序化表现和工作区交付。框架包在仓库根 `src`。

## 验证脚本分层清单

全部验证脚本收口在 [scripts/verify/](scripts/verify/README.md)，设计文档索引见 [design/](design/README.md)。

| 类别 | 脚本（位于 `scripts/verify/`） | 说明 |
| --- | --- | --- |
| **框架核心探针** | `verify-online.mjs` | 长连接、断线恢复与服务端发布包探针（CI `test-integration` 运行） |
| **框架核心探针** | `verify-pvp.mjs` | 帧同步 / 状态同步与网络故障探针 |
| **框架核心探针** | `verify-contract-downloads.mjs` | 内容更新、存档迁移、成绩同步、回放与设置探针 |
| **框架核心探针** | `verify-rain-pass.ps1`、`verify-rain-pass-ui.ps1` | Windows Player 冒烟与 Overlay UI 截图自动化探针 |
| **框架核心探针** | `verify-showcase.mjs` | 多场景集成探针 |
| **历史玩法验收（已冻结）** | `verify-expedition*.mjs`、`verify-coop-expedition.mjs`、`verify-rain-pass-coop.mjs`、`verify-trunk-duel*.mjs`、`verify-tournament-*`、`verify-m098.mjs` | 对应既有演示玩法，不再扩张功能，仅按需手动回归 |

| 区域 | 职责 |
| --- | --- |
| [Domain](src/Test.Domain/README.md) | 纯数学与领域计算，包括粒子发射、近战时序、生命与架势 |
| [Application](src/Test.Application/README.md) | 粒子播放、近战关卡编排和框架服务组合 |
| [Server](server/Test.Server/README.md) | .NET 进程配置、日志、生命周期及专属基础设施接线 |
| `client/Unity` | Unity 2022.3.16f1 工程，负责内容生成、编辑器预览、渲染和宿主接线 |

`game.json` 记录游戏名称、引擎和构建入口，生成的项目通过相对路径引用本克隆的框架。客户端位置和接入命令见仓库的游戏工作区指南，Spine、TMP 等组件在实际引擎工程内安装。

首次打开或拉取更新、切换分支后，先从仓库根目录同步客户端：

```powershell
powershell -File tools/game.ps1 sync -Name Test
```

同步成功后，在 Unity Hub 中添加 `games/Test/client/Unity`，使用 Unity **2022.3.16f1** 打开。工程已在仓库中，原场景 GUID 保留。

需要玩法功能时先在游戏中实现，经过实际维护后再考虑提取为公共框架能力。独立功能的规则和应用编排参考 [portable-feature 模板](../../templates/portable-feature/README.md)。

以 trunk 为参考的分阶段本地复现计划见 [Test 玩法复现计划](design/trunk-reproduction/brief.md)。

从仓库根目录执行：

```powershell
powershell -File tools/game.ps1 paths -Name Test
powershell -File tools/game.ps1 build -Name Test
powershell -File tools/game.ps1 run-server -Name Test
```

修改外部 C#、Unity 适配源码或客户端使用的配置后，重新执行 `sync`。它会先构建外部代码，再更新 `Packages/com.awithgameframe.workspace` 中的 DLL、适配源码和配置。Git 更新会保留这个本地生成目录。若 Unity 找不到刚加入的类型或方法，先同步，再让编辑器刷新和编译。手写脚本放在客户端 `Assets` 中。

## 演示场景

- `Assets/Scenes/ShowcaseHub.unity` 是 Windows Player 的默认入口。首排为 **Rain Pass Adventure**、**BBads Battle** 和 **M001 Duel**。雨夜委托、双人路线、特效库与联机入口也在大厅，返回时焦点回到入口卡片。 [精品 Demo 试玩与验收](design/boutique-demo.md) · [大厅验证](design/showcase-hub/verification.md)
- `Assets/Scenes/EffectShowcase.unity` 用于比较九个预设。进入 Play Mode 后，在 Game 窗口左侧切换效果。天气、火焰和星光会持续发射，闪电与爆发结束后可点 `Replay` 重播。
- `Assets/Scenes/SampleScene.unity` 用于验证 `GameHost`。场景中的星环实例关闭了 `Play On Enable`，由宿主控制首播和每 3 秒重播。
- `Assets/Scenes/CombatShowcase.unity` 包含雨夜试炼和原版 Rain Pass。打开后点击 Play，或使用 `Tools > Test > Rain Pass > Open and Play`。
- `Assets/Scenes/RainPassCamp.unity` 是雨夜委托的独立入口。打开后点击 Play。
- `Assets/Scenes/RainPassRaid.unity` 是本地双人 Boss 战。可从大厅的 **Rain Pass Co-op** 进入。
- `Assets/Scenes/RainPassCoopExpedition.unity` 是双人远征入口。完成首段后进入休整，继续到杉林决战。
- `Assets/BBads/Scenes/BBadsBattle.unity` 是背包战斗和美术流水线演示。
- `Assets/Scenes/TrunkDuel.unity` 提供 **M001 Duel** 的本机人机、双人对局和两关试炼，也可从试玩大厅进入。

## M001 对局与试炼

从 **ShowcaseHub** 选择 **M001 Duel**。准备阶段点击 **Summon** 用食物召唤英雄。把一个英雄拖到同类同星的英雄上，确认亮起的邻格后松开。目标英雄升星，亮起的友军提升本局战斗等级。点击 **Ready** 开战，也可以等准备倒计时结束。每轮败方损失一点对局生命，整局结束后可重开或返回大厅。

首次接触玩法时，从 **ShowcaseHub → First Match** 进入两回合教学。第一回合结束后可以退出，重进时恢复到第二回合。完成后可从教学入口重玩或进入常规 M001 练习。 [M098 规格与验收](design/trunk-reproduction/m098-onboarding.md)

点选己方英雄后，点击 **Sell** 确认出售，每星返还 1 食物。第 2 回合备战时可选一项赐福，为本局己方英雄增加生命或伤害。可直接点 **Ready** 跳过。人机练习和本机双人对局都支持两项操作，试炼支持出售。 [规则与工单](design/trunk-reproduction/prepare-strategy.md)

在 **Trials** 中选择 **Lantern Gate**。在指定回合内耗尽敌方的对局生命可获得星级，首关获得一星即可进入 **Ember Rampart**。两关各有固定敌方阵容。结算后自动保留最佳星级，重开客户端可读回。**Back to practice** 返回人机练习。Windows Player 可传入 `-trunk-duel-trial-data <目录>`，为试炼使用独立进度目录。

### 本机双人与档案

从仓库根目录运行 `powershell -File tools/game.ps1 run-server -Name Test`。在同一台机器打开两个 Windows Player，或打开 Unity 的 Test 工程和一个 Windows Player，分别从大厅进入 **M001 Duel**。

也可以直接在大厅点击 **Find Match**。两边使用不同的本机昵称，入队后会自动进入对局。等待时可取消。正常完赛后，**Profile → Match history** 会显示对手、胜负、时间和奖励。同一个大厅会话会记住上次加载的昵称。

1. 如需保留奖励和阵容，在两个客户端分别打开 **Profile**，输入不同的本机昵称，点击 **Load profile**。档案在入座时选定，后续阵容或升级用于下一局。
2. 两端打开 **Local Multiplayer**。一端点击 **Create Room**，另一端输入房间码并点击 **Join Room**。准备后分别点击 **Ready** 开战，或等准备倒计时结束。掉线时对局暂缓，在保留期内保持客户端打开可自动恢复。重启服务端后重新建房。
3. 有档案的玩家在终局用 **Claim result** 领取本局奖励。重复领取返回同一收据。**Profile** 可轮换候选英雄顺序，并消耗 3 金币和 1 碎片将一名英雄升一级。档案中也可领取首局邮件和周活动奖励。 [服务配置和奖励规则](server/Test.Server/README.md#m001-本机双人)

### 竞技分与赛季任务

**Find Match** 正常完赛后自动结算竞技分。终局显示本局分数变化及任务进度。打开 **Profile** 可查看赛季分数、胜负和个人排名。**Leaderboard** 显示前 20 名及个人名次，**Season tasks** 可领取完赛三场的 5 金币及赢一场的 2 碎片。两项奖励每个赛季各可领取一次。 [规则](design/trunk-reproduction/competitive-ops.md) · [跨端复跑](design/trunk-reproduction/competitive-ops-verification.md)

基础棋盘和英雄参数、试炼阵容与评星门槛分别维护在两份配置中。每关通过 `ThemeKey` 读取自制的配色资源，缺少资源时会在试炼窗口提示具体键名。修改配置后执行 `game.ps1 config -Name Test` 和 `game.ps1 sync -Name Test`。 [棋盘与英雄配置](configuration/Data/TrunkDuel.json) · [试炼配置](configuration/Data/TrunkDuelTrial.json) · [配色资源](client/Unity/Assets/Resources/TrunkDuel/TrialThemes) · [复跑与结果](design/trunk-reproduction/verification.md)

### 本机 WebGL

用 Unity 2022.3.16f1 构建 **ShowcaseHub** 与 **TrunkDuel**，然后通过本机预览脚本启动浏览器入口及隔离的 Test.Server。两页打开脚本打印的 `M001_WEBGL_URL`，可使用 **M001 Duel** 练习或用 **Find Match** 联调。 [构建和启动命令](design/trunk-reproduction/verification.md#本机-webgl-与快捷匹配)

在上述构建和本机服务准备好后，可以用相同运行器回归备战策略。Windows 运行器使用房间码，浏览器运行器使用快捷匹配。两端均验证出售补召、赐福、重连及新局清空。报告目录应分别指定。

```powershell
node games/Test/verify-trunk-duel.mjs $server $player $windowsReport --strategy
node games/Test/verify-trunk-duel-webgl.mjs --player $webgl --server $server --browser $chrome --output $browserReport --strategy
```

### 合作守关、英雄图鉴与回放

- **Profile → Co-op Guard** 使用两个本机档案创建和加入房间。双方独立召唤与合成，就绪后共同对抗两波敌人。规则包含重连、超时和首通记录。
- **Profile → Hero collection** 用 Lantern Gate 通关解锁 Bastion、用合作守关首通解锁 Pike、用 2 碎片解锁 Bolt。点击阵容位切换候选英雄，选中同阵容里的英雄会交换顺序。保存并激活其中一套方案后，在练习中点 **Restart** 开新局，或者发起新的试炼或房间码对局。
- 用已加载的档案开始 Lantern Gate，通关后收藏页可领取 Bastion。Windows 的试炼星级保存在本机玩家数据目录，WebGL 在同一浏览器与同一预览地址读回星级。英雄与阵容随 Test.Server 档案保存。 [英雄配置](configuration/hero-collection.json)
- **Profile → Match history → Replay** 回看最近五场已保存的正常竞技对局，可自动播放、单步查看双方备战动作和按回合跳转。客户端申请时按档案读取已保存的帧。
- **Profile → Activities** 查看竞技周挑战和合作首通的参与期、领奖期与档案进度。载入本机档案，完成活动后点击 **Claim reward**，并在 **Back to profile** 返回后核对余额。在合作首通的参与期内，给上面的 Windows 或 WebGL 验证命令传入 `--activities` 可复跑通关和领奖。 [活动规则与工单](design/trunk-reproduction/local-activities.md)
- **Profile → Alien Realm** 用独立的三英雄阵容挑战 Moonlit Causeway 和 Hollow Observatory。首关获得一星后解锁第二关，累计星数可解锁两份自选时机领取的奖励。两端验证命令使用 `--realm`。 [幻境规则与工单](design/trunk-reproduction/alien-realm.md)
- **Profile → Main Journey** 查看跨玩法的三章常驻目标。完成章节后点 **Send reward**，再到 **Inbox** 打开并领取奖励。入口以本机档案读取已完成的竞技、合作和幻境进度。两端验证命令使用 `--journey`。 [主线与邮箱规格](design/trunk-reproduction/main-journey.md)

 [范围与工单](design/trunk-reproduction/next-milestones.md) · [本机回放复算](server/Test.Server/README.md#m001-回放)

## BBads 背包战斗

从试玩大厅的 **BBads Battle** 或 `SampleScene` 的 **Open BBads** 可以进入背包战斗，也可在 Unity 直接打开 `BBadsBattle.unity` 并点击 Play。战斗上方的 **Restart** 重开，**Exit** 返回入口场景。直接打开战斗场景时，**Exit** 返回 `SampleScene`。默认按源配置自动摆放和合并。要检查手动拖放，在战斗场景的 `BattleDemoBootstrap` 上关闭 **Auto Place Items**，再将道具拖入背包。相邻的鱼给猫道具充能，猫道具召唤单位，敌人按波次产生，基地毁坏后停止刷怪。

Test.Domain 处理格子、合并与伤害。Test.Application 处理配置、刷怪、召唤顺序和充能。Unity 负责拖拽、场景接线、碰撞、动画、HUD 和资源表现。修改 CSV 后运行 `tools/game.ps1 config -Name Test`，修改外部 C# 后运行 `tools/game.ps1 sync -Name Test`。 [BBads 配置](configuration/BBads/README.md)

| 维护内容 | 入口 |
| --- | --- |
| 预览和应用纹理压缩 | [导入规则](design/bbads-integration/art-import.md) |
| 替换档位图片和核对逻辑尺寸 | [画质档位](design/bbads-integration/art-quality.md) |
| 编辑合批分组和复测 | [Sprite Atlas V2](design/bbads-integration/art-atlas.md) |
| 后台命令、截图与验收 | [集成验证](design/bbads-integration/verification.md) |

[原工程与版本迁移](design/bbads-integration/source-baseline.md) · [需求](design/bbads-integration/brief.md)

[BBads 框架能力验证与补强](design/bbads-framework-validation/brief.md)覆盖完整对局、框架接入、工具回归和工单交接。

从 `CombatShowcase` 选关页的 `Online PvP` 可进入采用帧同步的 Rain Pass 双人决斗，或采用状态同步的 BBads 双背包自动对战。 [启动和验证](design/pvp-framework-validation/integration.md) · [框架验证结论](design/pvp-framework-validation/framework-feedback.md)

PvP 网络故障验证通过消息级代理模拟有限丢包、延迟、抖动、重复、乱序和服务端重启。 [故障注入与复跑](design/pvp-network-chaos/verification.md)

联机进程恢复验证覆盖客户端退出、服务端重启、擂台存档恢复、存档损坏和多房间隔离。 [进程与存档恢复](design/pvp-process-recovery/verification.md)

调试 Rain Pass 帧同步时，Test.Server 可以记录权威输入并在对局结束或服务端退出后离线复算。 [联机复算证据](design/pvp-framework-validation/replay-evidence.md)

雨夜委托提供从历史版本写入器生成的存档兼容用例，覆盖升级重开、备份恢复和失败时保留原文件。 [历史存档回归](design/contract-save-compatibility/verification.md)

联机 BBads 的鱼为相邻的猫充能。召唤单位会沿战线攻击对方单位和基地。可从独立联机入口进入，也可在擂台赛打完 Rain Pass 后进入。 [BBads 基地攻防](design/pvp-framework-validation/bbads-pvp.md)

同一入口选择 **Tournament** 可以打一场双玩法擂台赛。两名玩家用相同房间码、不同玩家名入场，按局就绪，最后查看比分、各局胜负和 BBads 终局背包。 [双玩法擂台赛](design/dual-mode-tournament/verification.md)

擂台赛大厅由 `ui-prototypes/tournament.json` 生成，DevPanel 提供四种状态的浏览器预览。调整设计后可后台预检并更新 uGUI Prefab。 [界面编辑与验收](design/tournament-ui-pipeline/verification.md)

## 雨夜委托

在营地接取委托，进入杉林挑战 Cedar Sentinel。加载时可以取消。在战斗中按 `Esc` 暂停后可以撤退，战败后可以从当前检查点重试。胜利后结算保存完成记录，随后可以返回营地。重开后可以看到完成记录并再次挑战。存档位于 `Application.persistentDataPath/RainPassContract`。

`ContractSession` 管理委托状态和版本化存档。营地通过场景服务加载已有战斗场景，回营时关闭战斗宿主并释放场景。营地界面经视图服务加载。战斗继续使用现有杉林配置、规则和检查点。

在 Project 窗口打开 `Assets/Resources/RainPassContract/Panel.prefab`，可在 Inspector 调整卡片布局、字体、配色和各按钮。打开 `Assets/Scenes/RainPassCamp.unity` 可调整营地相机、Canvas Scaler 和 EventSystem。界面脚本根据委托状态填充标题、状态和错误信息，并选择当前可用按钮。

修改外部程序集后运行 `tools/game.ps1 sync -Name Test`。以下命令在隔离工程中跑 Unity 测试，再用无头 Chromium 对同一个 Prefab 和显示逻辑采集 Screen Space Overlay 画面。先安装与 [WebGL 验证](../../docs/reference/verification.md) 相同的 Playwright 依赖，并填写本机可执行文件路径。

```powershell
powershell -File tools/verify-game-unity.ps1 -Name Test -EditorPath '<Unity.exe>' -RunTests -KeepProject
powershell -File games/Test/verify-rain-pass-ui.ps1 -VerificationSummary '<本次证据目录>/summary.json' -EditorPath '<Unity.exe>' -BrowserPath '<Chromium.exe>'
```

Unity 测试验证正常场景接线、转场和存档。截图使用独立 Overlay Canvas 驱动营地、加载、暂停、战败、结算、下载和玩家设置等状态。PNG 和报告写入同一证据目录下的 `Overlay-*/Browser`。转场观感和真实鼠标焦点可从营地场景进入 Play 后人工检查。

### 手柄委托

Windows 上连接 Xbox 布局手柄，打开 `Assets/Scenes/RainPassCamp.unity` 进入 Play，或启动该场景构建出的 Windows Player。用方向键移动菜单焦点，A 确认，B 关闭弹窗、取消加载或从暂停返回战斗。要放弃委托，在暂停菜单选择「撤回营地」。同一局可交替使用手柄和键鼠。

| 操作 | 手柄 |
| --- | --- |
| 移动、视角、锁定 | 左摇杆、右摇杆、按下右摇杆 |
| 攻击、处决、弹反及格挡 | RB 攻击，破势后长按 RB 处决，LB 按下弹反、按住格挡 |
| 闪避、换武器、暂停 | X、方向键左装剑和右装弓、Menu |

Test 的 Unity 工程用 Input System 读取手柄，将手柄和既有键鼠映射合并为同一组动作。暂停按键设置仍可修改键盘绑定，手柄的 Menu 键跟随同一个暂停动作。手柄断开后摇杆和按键归零，键鼠保持可用。

后台 PlayMode 用虚拟 Xbox 布局手柄验证委托流程。无头浏览器检查暂停提示和焦点画面。实体手柄体验时检查摇杆力度、视角速度和拔插后键鼠接管。

### 玩家设置

在营地或委托暂停时点击「设置」。语言可切换中英文，音乐和音效可分别调整。点击暂停键的当前值后输入字母键、`Esc` 或空格，再点击「应用并保存」。设置会用于当前战斗和之后载入的委托。若按键已被占用，窗口显示冲突。若写盘失败，当前会话继续使用已应用的值，可在窗口内重试保存。

偏好存放在 `Application.persistentDataPath/RainPassSettings`，使用 `-contract-data` 时随隔离数据目录保存。营地持有设置服务，战斗宿主接收偏好并应用到输入和程序化音轨。文案在 [RainPassPreferences](src/Test.Application/Runtime/Combat/Contracts/RainPassPreferences.cs) 中维护，缺少的中文词条回退到英文。布局在 `Assets/Resources/RainPassContract/Settings.prefab` 中维护。字体是 Noto Sans SC Regular 的 OFL 子集，新增中文文案时需检查子集字符覆盖。

Windows Player 回归沿用下方下载委托的构建和发布步骤，在 `verify-contract-downloads.mjs` 命令末尾追加 `--settings`。它使用隔离存档，验证保存失败重试、跨场景应用、离线重开、输入模态和音轨增益。人工检查从营地进入 Play，试听暂停前后各音轨，实际操作重绑和长按移动键。

### 下载委托

营地可以从发布目录读取盐风堤和余烬铸造厂委托。点 `Next contract` 切换委托，首次点 `Download` 安装，再点 `Accept contract` 进入。用 `F5` 刷新目录，`U` 安装所选委托的发布版本，`Backspace` 回退至前一版。战斗暂停时也可以刷新和更新，继续战斗时沿用进场版本。每张委托独立记录完成状态及各版本的最佳用时。旧版杉林完成档在首次打开时迁移。

版本、地图、Boss 参数和旗帜颜色在 `configuration/contracts.json` 中。发布脚本在隔离 Unity 工程中生成 Boss 表与场景、材质 AssetBundle，并为每个版本输出内容清单。目录最后一条同 ID 记录成为当前发布版本。

```powershell
./tools/verify-game-unity.ps1 -Name Test -EditorPath '<Unity.exe>' -RunTests -BuildScene Assets/Scenes/RainPassCamp.unity -AdditionalBuildScenes Assets/Scenes/CombatShowcase.unity -ReleasePlayer -KeepProject
./games/Test/publish-contracts.ps1 -EditorPath '<Unity.exe>' -VerificationSummary '<证据目录>/summary.json' -OutputDirectory '<新发布目录>'
node games/Test/verify-contract-downloads.mjs '<Player>/Test.exe' '<发布目录>' '<旧版 slot-1.save>' '<新证据目录>'
```

后台验证启动本机 HTTP，并用同一 Windows Player 执行在线更新与离线重开。旧档参数使用旧版杉林委托完成后生成的 `slot-1.save`，脚本会复制到隔离数据目录。人工检查时可把发布目录通过本机 HTTP 提供，用 `-contract-feed http://127.0.0.1:<端口>/` 启动营地 Player，查看两个委托卡片、下载提示以及盐风堤更新后的旗帜和招式节奏。可额外传入 `-contract-data <独立目录>` 隔离试玩数据。

### 委托成绩同步

下载委托通关后，游戏先把成绩和待提交记录一起写入本机委托存档。结算显示待同步时可以返回营地或退出，营地显示尚未确认的成绩数。服务端确认后，本机同时保存确认游标和更新后的待提交列表。成绩按委托 ID 和实际游玩的内容版本记录。

为 Test.Server 配置 `ScorePort` 和 `ScoreDirectory`。客户端可在场景的 `RainPassCamp` Inspector 设置 `Contract Score Url`，或通过 `-contract-scores http://127.0.0.1:<端口>/` 启动 Player。首版使用本机单档案。历史完成记录可迁移，新通关产生可同步的独立提交。

在下载委托的后台验证命令末尾追加 `--scores '<Test.Server.dll>'`，并选择新的证据目录。脚本在独立服务进程上验证正常确认、离线通关后重开、服务端提交后断线、重复提交和双方重启。手动体验从营地选择已安装的下载委托，观察结算文字和回营后的待同步数量。 [服务端配置](server/Test.Server/README.md#委托成绩)

### 云端委托成绩

在营地选中已安装的下载委托，点击「云端成绩」查看该版本的前十名、自己的最佳用时和排名。窗口显示最近一次成功查询的本机时间。网络不可用时，已查询过的版本显示缓存和过期提示。服务恢复后点击「刷新」。待同步成绩在营地保留独立提示。

榜单沿用 `Contract Score Url`，也可用 `Contract Leaderboard Url` 指定查询服务。匿名标识保存在 `RainPassProfile/player-id.txt`。每个独立的 `-contract-data` 目录有自己的档案。既有无玩家标识的成绩归入 `local-player`，新提交归入当前匿名档案。

在下载委托的后台验证命令末尾追加 `--leaderboard '<Test.Server.dll>'`。脚本用三个独立档案完成四次通关，再验证同榜排序、分版本查询、最佳成绩、服务端重启、离线缓存和刷新。人工体验从营地入口打开已安装委托的榜单，检查返回焦点和不同窗口尺寸下的可读性。

### 委托回放

完成下载委托后，结算页的 `Replays` 会选中刚完成的内容版本。营地也可打开同一委托的回放列表，用 `Previous` 和 `Next` 切换已记录的版本。点 `Watch replay` 播放，可以暂停、半速播放，以及跳转到弹反和处决。关闭回放后返回营地。

每个委托版本保留最近一次成功的记录，单局记录上限为十分钟战斗时间。回放保存在本机档案的 `RainPassReplays`，使用原局安装包的指纹加载场景、旗帜和 Boss 配置。所需的历史包缺失时，列表显示该版本并允许关闭返回。回放画面使用记录的角色动作、位置和飞行箭，镜头跟随记录中的角色。

在下载委托的后台验证命令末尾追加 `--replay`，使用新的证据目录。该流程完成盐风堤 v1，安装 v2 后离线重开，然后在隔离档案中移走 v1，核对三种状态下的结果。体验入口为营地场景或该场景构建的 Windows Player。

### 雨夜远征

在营地打开 `Expedition`。可下载盐风堤或余烬铸造厂，把它作为首段。第一段胜利后自动保存休整点，在菜单选择补箭或清除架势压力。可当场继续，也可以关闭游戏，重开后从同一休整点进入杉林决战。续玩依据原局安装包的指纹校验版本。

首次完成一条分支奖励一枚印记，装备解锁花费一枚。可选标准、守势与远射装备。箭量、架势和解锁价格见[远征配置](configuration/expedition.md)。结算可分别回看两段战斗。若配置了本机成绩服务，游戏会补交待同步成绩，并按内容版本、分支和装备档查榜。

```powershell
node games/Test/verify-expedition.mjs '<Windows Release Player>' '<合同发布目录>' '<新证据目录>' --scores '<Test.Server.dll>'
```

脚本在后台使用同一档案跨三次启动验证休整、原版本续玩和联网结算。人工体验入口为 `RainPassCamp.unity` 或其 Windows Player，检查实体手柄、休整音效和两条路线的战斗节奏。 [远征需求和并行工单](design/expedition/brief.md)

默认验证盐风堤 v1 到 v2 的版本切换。追加 `--route ember-foundry` 可验证余烬铸造厂 v1 的两段远征、离线续玩和回放。使用新的证据目录。

用 `verify-game-unity.ps1` 以 `RainPassCamp.unity` 为首场景、`CombatShowcase.unity` 为附加场景构建 WebGL。浏览器脚本使用本机 Playwright，以无头 Chromium 验证营地、远征菜单、杉林训练、暂停和撤退，并保存截图。

```powershell
node games/Test/verify-expedition-webgl.mjs --player '<WebGL 输出目录>' --browser '<Chromium 可执行文件>' --output '<新证据目录>'
```

## Rain Pass 近战演示

### 雨夜试炼

进入场景后选守关者（Gatekeeper）或巡山者（Patrol Blade）。守关者出招慢、单次伤害高，巡山者出招快、反击空档短。胜利时显示本局时间和该对手的历史最佳。时间按 60 Hz 战斗步进累计，暂停和结算期间停止。胜利且刷新纪录后自动写入，本机存档位于 Unity `Application.persistentDataPath` 下的 `RainPassTrials` 目录。

结算时按 `R` 或点 `Retry` 立即重试。按 `Enter` 或点 `Choose opponent` 返回选择。选关页可用 `Play original Rain Pass` 进入原版三段关卡。

在对手配置的 `rows` 中复制一条记录，提供新的正整数 `id`，然后调整名称和数值。执行 `tools/game.ps1 sync -Name Test` 后重新进入 Play。已有纪录按 `id` 保留。若数值改动需要开启新的成绩榜，给该对手分配新 ID。 [对手配置](configuration/rain-pass-opponents.json)

### 新路线

在 `CombatShowcase` 的选关页选择地图。先清掉巡逻队，再穿过打开的闸门进入 Boss 区。`R` 重试当前检查点，`Enter` 在暂停、失败或通关时从本图入口重开。暂停和结算界面都可返回选关页。

| 地图 | 小怪 | Boss | 场地与打法 |
| --- | --- | --- | --- |
| Cedar Grove（杉林） | 3 名短剑斥候，快速贴身 | 双刃守林人，交替使用延迟斩和双连斩，半血后使用三连斩 | 林道两侧有石障，留意近身后的连续出刀 |
| Salt Causeway（盐风堤） | 2 名长枪兵，窄角远刺 | 破浪统领，使用突刺接横扫和延迟横扫 | 海堤较窄，注意横向走位，石障会挡箭 |
| Ember Foundry（余烬铸造厂） | 2 名盾锤卫兵，正面举盾 | 炉心铁匠，使用慢起手重砸与两段重击 | 炉柱之间有开阔侧翼，绕盾或抓攻击后的空档 |

`CombatMap.cs` 维护路线、巡逻队配置和招式参数。`CombatRun` 推进战斗与检查点，Unity 生成地形、掩体、角色、武器和灯光。新路线使用运行时生成。环境预览和烘焙入口适用于原版 Rain Pass。新路线的通关状态随本局保留，单场试炼记录最佳时间。

### 配置 Boss 试点

选关页的 `Route boss challenges` 提供 **Cedar Sentinel**。点 `Enter route` 从杉林入口开始，清掉斥候后在 Boss 区挑战新的双刃守卫。半血后会出现延迟第三击。直接选择 `Cedar Grove` 仍可挑战原守林人。

用 [Boss 表配置](configuration/README.md) 新增选项或调整招式，再生成、构建和同步。新增选项自动出现在可滚动的选关列表。后台验证使用 Boss ID `101` 完成杉林变体、重试 Boss 检查点并通关。`result.json` 会记录配置 hash、地图布局 hash、场景对象数量、AudioSource 数量和程序化建筑数量，便于检查重复切图后的资源增长。人工验收可检查选项可读性、点击路径和半血后的战斗节奏。

### 原版 Rain Pass

依次通过练习台、三人庭院与守门精英。靠近敌人后观察举剑和刀身变亮的预警，在挥击命中前按下右键弹反。敌方破势后，持剑靠近并长按左键 0.35 秒处决。看到处决提示时，提前松开左键会普通挥剑。练习区和庭院的铁门会在敌人清空后升起。

| 操作 | 键鼠 |
| --- | --- |
| 移动、视角、锁定 | `WASD`、鼠标、按下鼠标滚轮（中键），再按一次解除锁定 |
| 挥击、弹反与格挡、闪避 | 左键、右键按下与按住、`Space` |
| 切换剑、弓和射击 | `1` 装剑，`2` 装弓。装弓时用左键拉弓射击，用准星瞄准或按鼠标中键锁定 |
| 处决、暂停、重试、整关重开 | 长按左键、`Esc`、`R`（暂停或失败时）、`Enter`（暂停、失败或通关时） |
| 调试与取景 | `F2` 显示种子、阶段、弹反窗口和帧时间，`F3` 切换固定取景 |

选中场景中的 `Rain Pass` 根节点，在 Inspector 调整雨量、角色比例和音量。环境种子、密度、雾色和月光保存在 `RainPassEnvironment` 参数资源中。点击 `Generate Preview` 后在 Scene View 看布局与练习角色，`Clear Preview` 清掉临时对象，`Restore Default Parameters` 恢复初始值。运行时用同一个生成器创建环境，并启用天气、程序动作、剑光、合成声音和规则。固定种子复现布局，路线和出生点由关卡设计确定。

试炼和原版关卡均可用弓。每次开局、重试或进入检查点时，从剑和六支箭开始。箭有飞行时间，会被场景遮挡。装弓时可闪避，格挡、弹反和终结需要切回剑。弓身、弓弦和箭都是程序生成的模型。

### 程序化音频

原版 Rain Pass、杉林、盐风堤和余烬铸造厂各有一首循环配乐，分别使用弹拨、长笛、钟音和较低沉的金属音色。每张图都有自己的环境声和脚步音色。敌人出招时鼓点逐渐进入，Boss 区保留底鼓，胜负结算播放独立短曲。切换地图时停止上一张图的音乐和环境声。

战斗音效覆盖剑、长柄和重武器挥动、格挡、弹反、破势、倒地、处决、闪避、开闸、拉弓、放箭和命中。常用音效在三个合成版本之间轮换。在 `Rain Pass` 根节点的 Inspector 用 `Sound Volume` 调整总音量，用 `Music Volume` 单独调整配乐和胜负短曲。旋律与编排位于 [PassScore.cs](client/Unity/Assets/Scripts/Combat/Arena/PassScore.cs)，音效合成位于 [PassSound.cs](client/Unity/Assets/Scripts/Combat/Arena/PassSound.cs)。

### 环境资产工作流

Rain Pass 环境支持运行时生成和预生成资产两种模式。选中 `Rain Pass` 根节点，在 Inspector 的 `Environment Asset` 区域创建 `RainPassEnvironment` 参数资源。参数资源保存种子、环境密度、月光和雾色，修改它不会直接改写生成结果。

点击 `Bake Environment Asset` 后，Unity 在 `Assets/Content/RainPass/Generated` 保存 Prefab、材质、纹理和 manifest。每个新 Profile 使用自己的输出目录。重烘焙会覆盖当前生成资产的内容并保留已有 GUID，原有 manifest 会在重烘焙时更新为带输出哈希的格式。修改参数后，Inspector 会提示过期。`Validate Generated Asset` 检查来源、缺失文件和过期状态，并在 Console 列出本次烘焙后编辑过的文件。

`RuntimeGenerated` 每次运行时按参数和固定种子重建环境，适合需要动态变化的布局。`BakedAsset` 读取已烘焙的 Prefab，可在 Project 和 Prefab Mode 中维护。需要在重烘焙后保留的手工覆盖可以放到 Prefab Variant 或独立材质。天气、战斗特效、角色和音频按运行时状态创建。清理依据 Profile 及其 manifest 共同登记的输出路径。

`Test.Domain` 负责命中结果、弹反窗口和架势规则。 `Test.Application` 管理固定步进、输入缓冲、进攻轮转和检查点，通过 `ICombatSpace` 请求空间事实。Unity 负责实际扫掠查询、镜头以及几何、材质、贴花、动作、音频、特效和 HUD 的程序化生成。改变招式时序和数值时更新外部代码并重新构建、同步。

### 后台验证

从仓库根目录执行以下命令。第一条验证导入、运行 Unity 测试并构建，第二条运行已经构建的 Windows Player，使用 `summary.json` 中的 `player` 路径。

~~~powershell
powershell -File tools/verify-game-unity.ps1 -Name Test -EditorPath '<Unity.exe>' -RunTests -BuildScene Assets/Scenes/CombatShowcase.unity
powershell -File games/Test/verify-rain-pass.ps1 -PlayerPath '<Player/Test.exe>'
~~~

构建报告记录实际 Unity 版本、导入与构建日志、EditMode 和 PlayMode XML。PlayMode 覆盖试炼启动、重试、换对手和原关卡入口。`dotnet test games/Test/tests/Test.Application.Tests/Test.Application.Tests.csproj` 覆盖试炼配置、胜负、重开、实际文件存档重读及弓箭结算。后台 Player 冒烟验证箭命中真实角色、场景碰撞体能挡箭，以及原关卡的受击重试、弹反、终结和三段通关，结果写入 `result.json`。

### 待人工验收

准备好试玩时，双击构建报告里的 Player，或在 Unity 打开 `CombatShowcase` 并点击 Play。

- 用实体键鼠检查移动、锁定、弹反、闪避和终结的响应，以及暂停后恢复时的鼠标焦点。
- 检查雨雾中的线路、HUD 和举剑预警是否易读，确认弹反特效和声音提示是否清楚。
- 试玩雨夜试炼的两个对手，检查节奏区别、结算提示和连续重试体验。
- 记录首次游玩从练习台到守门精英通关的用时，并注明难以理解或卡住的位置。

需要图形和性能证据时，在有图形的 Windows Player 上传入 `-rain-pass-evidence <证据目录>`，保存截图和帧时间摘要。

已生成的 Rain Pass PNG 可提交给[画面自动验收](../../docs/reference/unity-visual-verification.md)的 `image` 用例，后台检查尺寸、纯色、异常洋红和已评审基准的变化。Rain Pass 的 HUD 在运行时用 IMGUI 绘制，截图应在相应的关卡状态采集。

## 特效库

1. 退出 Play Mode，打开 `Tools > Test > Effect Library`。在左侧按名称、标签和分类查找特效。在右侧看说明、图层和校验提示。`Play Preview` 可在独立预览中播放，支持暂停、重启、循环和拖动时间轴。
2. 用 `Create Effect…` 从模板另存资源，或用 `Duplicate…` 复制现有 Prefab。`Custom Layered Effect` 提供一个可以直接试播的基础环形图层。`Edit Prefab` 打开 Prefab Mode，`Locate` 在 Project 窗口定位资源。列表默认显示小图标，可在根对象的 `Particle Effect Metadata` 中设置 `Thumbnail`。查看实际画面用 `Play Preview`，Unity 的 Project 网格可能把未播放的效果显示为空白缩略图。
3. 在 Inspector 中编辑对应模块。程序化效果在根对象的 `Layers` 增删图层，原生粒子效果在子对象的 `Particle System` 调发射、速度、颜色等参数。闪电在根对象配置分段、抖动和持续时间，通过移动 `Anchor` 子对象改变传播路线。根对象上的元数据可设置说明、分类及搜索标签。
4. 用 `Add to Scene` 放进当前场景，或从 Project 把 Prefab 拖到 Hierarchy。放置可以 Undo。保留 `Play On Enable` 时，实例进入运行时且启用后自动播放，也可由宿主或展示场景调用 `Replay`。

`Assets/Particles/Presets` 下的 `Formula Burst` 是一个由青色螺旋和金色抛射扇两个图层组成的 Prefab。`Spiral` 和 `Projectile Fan` 各自保存一个图层，可单独预览、编辑和放置。两份独立 Prefab 与组合示例共享对应的公式参数资源，需独立调参时复制资源并重新绑定。新增 `Rain`、`Snow`、`Flame`、`Star Sparkle` 与 `Lightning Chain`。

### 使用公式图层

`Formula Burst` 的两层都使用 `Shape = Formula`，通过 `Launch Profile` 引用 `Assets/Particles/Formulas` 下的资源。选中资源可以调公式参数并供多个特效引用。需要独立参数时，在 Project 菜单选择 `Create > Test > Particle Formula` 创建另一份资源，再分配给图层。预览时重新点击 `Preview in Scene View` 即可读入新的资源参数。`u` 是粒子的归一化序号，范围为 0 到 1。

- `Archimedean Spiral` 使用 `θ = 2π × Turns × u` 和 `r = Radius × u`，在局部 XY 平面按 `(r cos θ, r sin θ)` 放置粒子，并以图层的 `Speed` 径向发射。
- `Projectile Fan` 使用 `Launch Angle` 和 `Launch Spread` 分配发射角，初速度为 `Speed × (cos θ, sin θ)`。Unity 粒子系统负责后续运动，并应用项目重力乘以图层的 `Gravity`。
- 新增发射公式时，在 [Domain](src/Test.Domain/README.md) 实现 `ILaunchFormula2D` 并添加纯 .NET 测试。需要 Unity Inspector 配置时，新增一个派生自 `ParticleLaunchProfile` 的资源类型，保存参数并创建对应公式。新类型继续使用同一个 `Shape = Formula` 入口。旧版螺旋和抛射图层仍读取原有内嵌参数。

| 代码所在位置 | 职责 |
| --- | --- |
| Unity 编辑器 `Assets/Scripts/Particles/Editor` | 特效库、Prefab 制作与放置、Inspector 预览 |
| Unity 表现层 `Assets/Scripts/Particles`、`Assets/Particles` | 图层配置、公式资源、把采样结果映射为 ParticleSystem 发射参数、模拟与渲染 |
| 外部纯计算 `src/Test.Domain/Runtime/Mathematics` | 螺旋和抛射的初始发射采样、闪电路径采样，可供 Test 的其他模块复用 |
| Unity 接线 `Assets/Scripts/Bootstrap/TestBootstrap.cs` | 把场景组件的播放回调和 Inspector 中的 `Repeat Seconds` 交给外部模块 |
| 外部客户端逻辑 `src/Test.Application/Runtime/ParticleDemoModule.cs` | 使用 GameHost 的 TimerScheduler 安排首播与重播，关闭宿主时取消计时器。接口使用普通 C# 回调 |

`GameHost` 的 `Repeat Seconds` 控制重播间隔。若它比最长图层的延迟加寿命更短，重播会打断上一次效果。修改外部模块代码后重新执行 `build` 和 `sync`。运行此场景只需 Unity 客户端，服务端入口可单独验证。

运行 `dotnet test games/Test/tests/Test.Domain.Tests/Test.Domain.Tests.csproj` 验证纯公式。在 Unity 的 Test Runner 中运行 EditMode 和 PlayMode 测试，验证资源接入、老图层兼容、预览重建、独立播放与宿主重播。完整工作区步骤见[游戏工作区指南](../../docs/getting-started/game-workspace.md)。

### 用通用编辑器命令演示参数调整

打开 Test 的 `SampleScene`，启用 Unity 菜单 `Tools > AwithGameFrame > Enable Editor Automation`，然后从仓库根执行下列命令。在确认预览结果后提交字段并按需保存场景。

```powershell
$project = @{ Name = 'Test'; Scene = 'Assets/Scenes/SampleScene.unity' }
./tools/unity-editor.ps1 @project -Action prefab.place -Asset 'Assets/Particles/Presets/Formula Burst.prefab' -ObjectName 'Formula Preview'
$effect = @{ Target = '/Formula Preview'; Kind = 'Test.Client.ProceduralParticleEffect' }
./tools/unity-editor.ps1 @project @effect -Action component.inspect -Query 'layers'
$changes = @{ seed = 1234; 'layers.Array.data[0].speed' = 3.5 }
./tools/unity-editor.ps1 @project @effect -Action component.set -Properties $changes -Preview
./tools/unity-editor.ps1 @project @effect -Action component.set -Properties $changes
./tools/unity-editor.ps1 @project -Action scene.save
```

也可用 `asset.find` 查找预设，通过 `scene.transaction` 把放置、坐标和字段写入合为一组预览与提交，再用 `scene.inspect` 或 `component.inspect` 读回。通用命令见 [Unity 编辑器自动化](../../docs/reference/unity-editor-automation.md)。

Test 的 Unity 项目提供模板生成、Prefab 编辑、公式资源绑定和特效预览。框架提供工作区 DLL 构建与同步、宿主生命周期和通用场景自动化。CLI 的事务范围是场景，支持已有序列化标量字段。Prefab 内容、公式资产引用和预览由 Test 的编辑器工具处理。

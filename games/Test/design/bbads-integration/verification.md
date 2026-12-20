# BBads 集成验证

本次用 Unity **2022.3.16f1** 的隔离工程验证 Test。Windows Release 可运行原 Test 场景和 BBads，后台测试分别验证战斗流程和 D3D11 离屏画面。

## 重跑验证

从仓库根目录构建。同一个 Player 以 CombatShowcase 为首场景，可运行 Rain Pass 的既有冒烟，也可通过 BBads 的参数进入新场景。

```powershell
$editor = '<Unity.exe>'
$scenes = @('Assets/BBads/Scenes/BBadsBattle.unity', 'Assets/Scenes/SampleScene.unity',
    'Assets/Scenes/RainPassCamp.unity', 'Assets/Scenes/EffectShowcase.unity')
& tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -BuildScene 'Assets/Scenes/CombatShowcase.unity' `
    -AdditionalBuildScenes $scenes -RunTests -ReleasePlayer
```

使用构建报告 `summary.json` 的 `player` 路径。

```powershell
$player = '<Player/Test.exe>'
& games/Test/verify-rain-pass.ps1 -PlayerPath $player
& tools/run-unity-player-smoke.ps1 -PlayerPath $player -Flag '-bbads-smoke' -SuccessMarker 'BBADS_SMOKE_PASSED'
```

画面复测给上面的命令追加 `-CaptureFlag '-bbads-smoke-capture'`。可追加 `-PlayerArguments @('-bbads-art-quality','low','-bbads-smoke-expect-tier','low','-bbads-smoke-capture-size','540x960')`。战斗相机渲染到 RenderTexture，截图包含实际启用的 Canvas、波次、出战单位和背包道具。将证据中的 PNG 路径写入画面用例的 `image` 字段即可运行像素检查。 [画面验收](../../../../docs/reference/unity-visual-verification.md)

以下命令从当前 BBads 表和图集目录生成验证输入，再交给 Unity 审计。验证副本会执行导入和引用检查。

```powershell
$out = 'artifacts/bbads-audit'
& games/Test/design/bbads-integration/write-resource-spec.ps1 -OutputPath "$out/resources.json" -AtlasOutputPath "$out/atlases.json"
& tools/verify-game-unity.ps1 -Name Test -EditorPath $editor -ResourceSpec "$out/resources.json" -AtlasSpec "$out/atlases.json"
```

高低档 PNG 使用 [导入配置](variant-import-profile.json)。预览和应用的参数见 [通用纹理导入](../../../../docs/reference/unity-art-import-profiles.md)。

Android 用同一验证脚本的 `-PlayerTarget Android` 构建 APK。Android 目标下的 ASTC 导入格式已在独立夹具验证。临时准备 Unity 2022.3.16f1 的 OpenJDK、SDK 和 NDK 后，构建通过 Unity 前置检查并进入 Gradle，Gradle 组装失败且没有生成 APK。真机触控、GPU 实际纹理格式和移动画质仍待验收。

## 手动摆放验收

从 `ShowcaseHub` 进入 **BBads Battle**，打开 **Campaign / Shop**，将 **Shop Items: Auto** 切为 **Shop Items: Tray**。购买一件道具后点 **Deploy Stage**，战场下方托盘可直接拖出刚买的道具。自动摆放遇到空间不足时也会把购入道具交到托盘。

- 拖到空格预览道具将占用的格子。拖到同类同级道具上时，可见合并后的大小和等级。
- 把鱼或猫移到异类道具的相邻边。蓝色标记显示哪些道具接入充能，说明同时显示连接数量。对角线和同一单位的多条共用边按实际充能规则计算。
- 将道具拖到冲突位置，确认有红色预览和文字提示，松开后核对道具仍在原处。拖动期间切出窗口，确认占格和充能标记消失。

PlayMode 的 `BBadsDragInputTests` 使用战斗场景的 EventSystem 执行放置、拒绝、合并和失焦，还检查商店购买从部署到托盘的流程。设计参考选取背包摆放对实际效果的反馈。 [Backpack Battles](https://store.steampowered.com/app/2427700/Backpack_Battles/) · [Backpack Hero](https://store.steampowered.com/app/1970580/Backpack_Hero/) · [GitHub 社区放置求解器](https://github.com/ottoblep/backpack-battles-solver)

## 首次鱼猫连线

用新档进入 **BBads Battle → Shop**，领取 **Claim Free Starter** 后选择 **Arrange Pair**。首波倒计时等你摆放，托盘里可直接拖出鱼和火箭猫。试试把竖向占两格的鱼和猫放在背包左、右两列，再把猫移到中间一列。猫贴到鱼的边时可看到蓝色充能预览，松手后按钮变为 **Start Waves**，布局沿用到首关实战。

**Deploy Stage** 可直接开战。进入摆放引导后，**Skip Layout** 会回到普通部署，首批鱼猫按原时间轴摆放。首关尚未通关时，回来仍可选择练习。PlayMode 从领取补给和原生拖拽验证未连通、移动后连通、第一波前实际召唤，以及坚持到三波结束和取得首关星级。跳过路径也检查首波前鱼猫自动落在默认位置。

## 战役首两关验收

从 **Campaign / Shop → Deploy Stage** 开始第一关。前 12 秒可整理首批鱼猫，随后开始刷敌。第一关三波分别出 1、1、2 个敌人，第二关为 1、2、2 个，并提升敌军生命和伤害。存活至最后一波结束获得星级，回到商店可以进入下一关。部署下一关时使用该关的波次和难度；初次打开 `BBadsBattle` 时的自由演示继续读取原 CSV。

波次复用 CSV 阵型和现有时间轴，根据关卡预算分配单位数，Boss 关在最后一波投入指定单位。PlayMode 回归验证第一关的实景召唤与生存结算，以及第二关的实际刷怪和敌军属性。后续关卡难度、末波首领提示和词缀仍需逐关验收。

## 霜雾与构筑

进入第 6 关 **Frozen Breakwater** 前，在 **Campaign / Shop** 查看 Frost Mist 提示。开战前 45 个战斗秒，鱼的周期速度降低 6.25 个百分点。未加成的 1 级鱼由每 2.60 秒一次变为每 2.77 秒一次。拖动鱼时看牌面上的实际周期，靠近猫时查看充能连线。可给关键猫再接一条相邻鱼，或从商店选带 Tide Charge 的装备补偿充能。风暴关的开场鱼充能加速也使用同一周期。

对照暂停前后，确认鱼的进度和霜雾计时冻结。战斗时间届满后，HUD 会显示 Frost Mist cleared，鱼以当前构筑倍率继续累积进度。PlayMode 回归验证真实鱼周期、暂停和到期恢复，应用层检查潮汐羁绊叠加及到期后保留。

## 毒雾关的商店取舍

在第 8 关 **Blighted Drydock** 休整时打开 **Shop**。Venom Spore 在开战后的 45 秒让新召唤猫的攻击与生命分别少 5.4 和 3.6 个百分点。可购买的 **[VENOM]** 卡片显示买入该装备后开场召唤的攻击倍率、生命倍率和护甲。背包已满或金币不足时，卡片会照常显示购买限制。

已有一件 Iron Bastion 和一件 Alchemist Venom 装备时，买第二件 Iron Bastion 可以增加猫生命和护甲，买第二件 Alchemist Venom 则可以提高攻击。摆好同一组相邻的鱼与火箭猫再部署，比较召唤后猫的属性和受击掉血。毒雾消退后，后续召唤的猫恢复正常词缀前属性。对照沿用背包构筑游戏中在开战前比较装备实际效果的做法。 [Backpack Battles](https://store.steampowered.com/app/2427700/Backpack_Battles/) · [Backpack Hero](https://store.steampowered.com/app/1970580/Backpack_Hero/)

自动复测使用种子 25，验证同一份商店的 Iron Crate 和 Alchemist Flask，购入后按普通入口部署，检查实际火箭猫面板和同一伤害输入的生命差。后续关卡的整体胜率仍需连续试玩。

## 首领集火与晋级

从第 5 关 **Wharf Overlord** 进场即可复跑。商店切到 **Shop Items: Tray** 再部署。下方两排从左到右竖放鱼、火箭猫、鱼，上方一排左侧放手榴弹猫，中间和右侧横放棒球猫。最后一波的首领出现后，点 **Focus Boss**，已进入攻击距离的猫会等当前攻击结束再改打首领。首领较远时，猫照常应对附近敌人。再点一次可取消集火，让近处的敌人重新成为优先目标。

首领关需要守完原有波次并击败首领。最后一波计时走完时，场上若仍有首领，最多再给 20 个战斗秒。期间鱼继续充能，按钮显示剩余首领生命与倒计时。超时显示 **Boss Escaped**，本关不发星、不开放下一关。第 10 关 **Frost Bear Matriarch** 同样适用；可在最后一波看范围内与范围外的目标选择。普通关仍按基地是否存活结算。构筑参考沿用装备位置与真实战斗效果的对应关系。 [Backpack Battles](https://store.steampowered.com/app/2427700/Backpack_Battles/) · [Backpack Hero](https://store.steampowered.com/app/1970580/Backpack_Hero/)

## 本机续玩

从大厅进入 **BBads Battle**，在 **Campaign / Shop** 购买物品，部署并完成一关。看到保存状态后立即点场景上方的 **Restart**，确认商店展示刚解锁的下一关且保留星级、金币和战役库存。也可直接点 **Exit** 返回大厅再进来。进行中离场时，下次从同一关的备战阶段重新部署，战场上的临时摆位、波次和单位从头开始。

Windows Player 默认使用 `Application.persistentDataPath/BBadsCampaign`，传 `-bbads-campaign-data <目录>` 可用独立进度。购买、刷新或锁定、扩容、合成、天赋、部署和结算都会保存。读取失败时可在面板点 **Retry load**，存档写入失败可点 **Retry save**。PlayMode 的 `BBadsHostTransitionTests` 使用单独临时档，验证结算后立即重开与战斗中立即退出的两个路径。

## 证据

| 项目 | 已验证内容 |
| --- | --- |
| 迁移和引用 | Windows 隔离导入检查全部场景和 Prefab 的 Missing Script。Unity 另按运行时类型实际加载了 54 个动态键，日志为 `bbads-resource-audit.log`。跨版本修复覆盖 TMP 字体材质和 Spine Rigidbody2D API。画面以 2022 的 Built-in 渲染为准。 [源基线](source-baseline.md) |
| 规则与配置 | 六张原表共 213 行。NUnit 检查坏引用、无效格子与合并，推进、暂停、重开与调度释放，还有充能余量。 [配置](../../configuration/BBads/README.md) |
| 美术导入 | 首次应用修改 145 个 TextureImporter，第二次应用为 0。两次报告见 `artifacts/game-unity/Test/20261126-165855-3e26ffc4/bbads-art-apply.json` 和 `bbads-art-repeat.json`。 [导入规则](art-import.md) |
| 图集 | 同组 Windows D3D11 夹具的 Draw Calls 为背包 13→1、HUD 6→1、世界 16→1。完整战斗采集当前 HUD 实际绑定的图集。 [图集](art-atlas.md) |
| 高低档 | 正式 Player 的战斗场景读取了 1080×1920 和 540×960 的 BC7 背景。两档完整构建大小为 136,681,041 和 135,018,913 字节，构建皆含 Test 原场景。独立档位包各自跑过了战斗冒烟。 [档位](art-quality.md) |
| 同帧画面 | 首段 16 秒的高低档 540×960 PNG 位于 `artifacts/game-unity/Test/20261126-172322-1e78ec50/bbads-high/initial.png` 和 `bbads-low/initial.png`。记录了出战双方的 Spine 动画轨道、HUD、血条和背包道具。 |
| 完整战斗合批 | 隔离工程构建有图集和无图集两个 Development Player。同一战斗相机在 15.35–15.67 秒渲染 20 帧。Draw Calls 中位数 28→19，SetPass 18→16。波次底图、填充和文字底框绑定同一张 1024×256 BC3 图集页。对照图和逐帧报告见同目录的 `scene-atlas-*` 和 `bbads-art-comparison.json`。 |
| Windows Release | `artifacts/game-unity/Test/20261126-172322-1e78ec50` 中，BBads 的无图形、高档和低档运行均通过。每轮核对 7 次敌人和 3 次道具生成、自动放置、一次召唤、非法放置拒绝和实际伤害。另用测试输入触发基地败北，死亡事件一次，后续刷怪为零。三轮覆盖重开、退出到 SampleScene 和再次进入。 |
| Test 回归 | EditMode 16/16、PlayMode 11/11、Application 97/97、Domain 60/60。Rain Pass 既有 Release 冒烟通过三条原路线和 Boss 试炼，含弓箭、格挡弹反和败北重试。报告见 `artifacts/game-unity/Test/PlayerSmoke-38fa85d42b5c46b2862945fd2bc6a581/result.json`。 |

人工验收可以在 Unity 打开 `BBadsBattle.unity`。检查鼠标实际拖拽、非法落点的反馈、窄屏边缘和动画观感。Android APK 生成后在目标机检查触控、GPU 实际纹理格式以及低档画面。源工程 Unity 6 的运行画面仍需对应编辑器复拍。

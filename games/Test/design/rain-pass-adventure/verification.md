# Rain Pass Adventure 首章防御练习

从 **ShowcaseHub → Rain Pass Adventure** 首次进入 Cedar Outskirts，在同一场景由一名陪练交替起手。观察 **INCOMING STRIKE** 和前摇进度条，按住鼠标右键或手柄左肩键防御。面对来袭方向，成功格挡或弹反后，目标切换为闪避。接近挥击生效的时刻按空格或手柄 X，用屏幕反馈确认闪避，并选择 **Enter courtyard** 开始庭院实战。

练习中命中反馈为 **TRY AGAIN**，生命和架势保持在练习前的数值。空按或错过接触时机时，当前目标继续等待下一次有效防御。按 Esc 或手柄 Start 暂停后可选择 **Skip defense practice**，直接从实战庭院出发。完成或跳过会写入战役存档，重新打开时从庭院开始。此前已解锁第二章的存档仍从所选地区开始。

Windows Player 可用 `-adventure-data <目录>` 隔离战役存档，用新的目录检查首次练习与跳过，再用同一目录重开验证保存。Unity PlayMode 的 `CombatSceneTests.FirstAdventureTeachesGuardAndDodgeThroughGamepadContacts` 用原生控制输入和实际场景接触验证练习。 `RainPassAdventureSessionTests.DefensePracticeRequiresResolvedDefenseAndRemembersLeavingIt` 另外覆盖未防御的命中、能力限制、进入三人庭院和存档重开。

练习的节奏和反馈参考了通过操作教学、允许安全练习的无障碍指引。 [Interactive tutorials](https://gameaccessibilityguidelines.com/include-interactive-tutorials/) · [Practice without failure](https://gameaccessibilityguidelines.com/include-a-means-of-practicing-without-failure-such-as-a-practice-level-or-sandbox-mode/)

## 首次庭院战败与重试

用新档从 Cedar Outskirts 进入庭院。连续格挡直到架势被打破，再继续战斗直至战败。结算应说明架势曾被打破，并给出 `Space / X` 闪避提示。选择 **Retry checkpoint** 后应从庭院入口满血重试，防御练习仍保持完成。另一场战败若全程未破势、仍持有全部药剂，结算会提示用 `Q / 方向键上` 提前治疗。提示以实际战斗结果为依据，在首章庭院首次清关前显示。

`CombatSceneTests.FirstCourtyardDefeatExplainsActualPostureBreakAndRetriesCheckpoint` 使用原生庭院碰撞记录破势，点击失败页重试，并复验下一次失败时提示切换。 [Game Accessibility Guidelines · Contextual in-game help](https://gameaccessibilityguidelines.com/include-contextual-in-game-helpguidancetips/) · [Xbox Accessibility Guideline 103](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/103)

## 盐路首通前的失败提示

首次挑战 Salt Causeway 时，如果受到 Breakwater Marshal 连招后段命中再战败，结算会提示横移避开长刺并等整套连招结束再反击。重试从 Boss 检查点开始。庭院失败时可按实际破势或未使用药剂得到对应提示，也可参考横移出枪线。盐路首通后，失败页恢复普通检查点说明。

`CombatSceneTests.FirstSaltCausewayDefeatExplainsMarshalFollowUpAndKeepsBossCheckpoint` 用隔离的盐路存档跨过庭院，记录真正的连招后段命中，检查失败页并点击重试。

重试之后，第一段刺击后的短暂停顿显示 **COMBO CONTINUES**。最后一击收招时，提示条按真实收招时间回落。位于剑的攻击范围内且来得及出手时，提示 **COUNTER · LMB / RB**，仍需面向首领。站得太远、未持剑或窗口即将关闭时，只显示 **MARSHAL RECOVERING**。同一个 PlayMode 用例验证区别，并用普通剑击在最终收招期间实际命中。

## 第五章弓箭应对

在 Ember Foundry 首通前挑战 Cinder Smith。键鼠操作按 **2** 换弓，按鼠标中键锁定首领，观察重锤前摇。如果仍有箭矢，且拉弓与预计飞行时间能赶在落锤前，提示条显示 **SHOOT · POSTURE BONUS**。按鼠标左键射箭，实际命中获得额外架势伤害。命中时若已打破架势，提示锤击被打断，否则提示锤击还会落下，需要准备闪避。未锁定、正在拉弓或出箭来不及时，继续显示原有攻击预警。换回剑可使用既有弹反提示。

`CombatSceneTests.FirstEmberFoundryWindupShowsARealBowPressureOpportunity` 从第五章隔离存档进入 Boss 检查点，验证锁定状态、真实弹道命中、实际增加架势、未破势时原招仍会落下。 [Crimson Echo 的攻击预警](https://github.com/Sumilys/CrimsonEcho) · [Game Accessibility Guidelines · Contextual in-game help](https://gameaccessibilityguidelines.com/include-contextual-in-game-helpguidancetips/)

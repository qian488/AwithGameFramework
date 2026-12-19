# Rain Pass Adventure 首章防御练习

从 **ShowcaseHub → Rain Pass Adventure** 首次进入 Cedar Outskirts，在同一场景由一名陪练交替起手。观察 **INCOMING STRIKE** 和前摇进度条，按住鼠标右键或手柄左肩键防御。面对来袭方向，成功格挡或弹反后，目标切换为闪避。接近挥击生效的时刻按空格或手柄 X，用屏幕反馈确认闪避，并选择 **Enter courtyard** 开始庭院实战。

练习中命中反馈为 **TRY AGAIN**，生命和架势保持在练习前的数值。空按或错过接触时机时，当前目标继续等待下一次有效防御。按 Esc 或手柄 Start 暂停后可选择 **Skip defense practice**，直接从实战庭院出发。完成或跳过会写入战役存档，重新打开时从庭院开始。此前已解锁第二章的存档仍从所选地区开始。

Windows Player 可用 `-adventure-data <目录>` 隔离战役存档，用新的目录检查首次练习与跳过，再用同一目录重开验证保存。Unity PlayMode 的 `CombatSceneTests.FirstAdventureTeachesGuardAndDodgeThroughGamepadContacts` 用原生控制输入和实际场景接触验证练习。 `RainPassAdventureSessionTests.DefensePracticeRequiresResolvedDefenseAndRemembersLeavingIt` 另外覆盖未防御的命中、能力限制、进入三人庭院和存档重开。

练习的节奏和反馈参考了通过操作教学、允许安全练习的无障碍指引。 [Interactive tutorials](https://gameaccessibilityguidelines.com/include-interactive-tutorials/) · [Practice without failure](https://gameaccessibilityguidelines.com/include-a-means-of-practicing-without-failure-such-as-a-practice-level-or-sandbox-mode/)

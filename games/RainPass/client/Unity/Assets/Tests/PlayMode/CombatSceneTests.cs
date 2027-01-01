using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Client.Combat;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Numerics = System.Numerics;

namespace Test.Client.Tests
{
    public sealed class CombatSceneTests
    {
        [UnityTest]
        public IEnumerator FirstAdventureTeachesGuardAndDodgeThroughGamepadContacts()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassPractice-" + System.Guid.NewGuid().ToString("N"));
            var pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            int previousFrameRate = UnityEngine.Application.targetFrameRate;
            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                UnityEngine.Application.targetFrameRate = CombatRun.StepsPerSecond;
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady);
                Assert.That(showcase.StartAdventure(), Is.True);

                CombatRun run = showcase.Run;
                var results = new List<ContactResult>();
                run.Cue += cue => results.Add(cue.Result);
                Assert.That(run.PracticeStage, Is.EqualTo(AdventurePracticeStage.Guard));
                Assert.That(run.Count, Is.EqualTo(2));
                yield return AwaitAdventure(() => results.Contains(ContactResult.Hit));
                Assert.That(run.PracticeStage, Is.EqualTo(AdventurePracticeStage.Guard));
                Assert.That(run.View(0).Vitality.Health, Is.EqualTo(run.View(0).HealthLimit));
                Assert.That(run.View(0).Vitality.Posture, Is.Zero);

                InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.LeftShoulder));
                yield return AwaitAdventure(() => run.PracticeStage == AdventurePracticeStage.Dodge);
                Assert.That(results, Does.Contain(ContactResult.Guard));
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return AwaitAdventure(() => run.View(1).Phase == AttackPhase.Windup && run.View(1).PhaseProgress >= .88f);
                InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.West) { leftStick = Vector2.up });
                yield return AwaitAdventure(() => run.PracticeStage == AdventurePracticeStage.Complete);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                Assert.That(results, Does.Contain(ContactResult.Dodge));

                var proceed = showcase.GetComponentsInChildren<Button>(true).Single(button => button.name == "Rain Pass Adventure Primary");
                yield return AwaitAdventure(() => proceed.gameObject.activeInHierarchy && proceed.interactable);
                Assert.That(proceed.GetComponentInChildren<Text>().text, Is.EqualTo("Enter courtyard"));
                proceed.onClick.Invoke();
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Courtyard));
                Assert.That(run.Count, Is.EqualTo(4));
                run.TogglePause();
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                showcase.ShowTrialSelection();
                Assert.That(showcase.StartAdventure(), Is.True);
                Assert.That(showcase.Run.PracticeStage, Is.EqualTo(AdventurePracticeStage.None));
                Assert.That(showcase.Run.Encounter, Is.EqualTo(Encounter.Courtyard));
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                UnityEngine.Application.targetFrameRate = previousFrameRate;
                InputSystem.RemoveDevice(pad);
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        [UnityTest]
        public IEnumerator FirstCourtyardDefeatExplainsActualPostureBreakAndRetriesCheckpoint()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassCourtyard-" + System.Guid.NewGuid().ToString("N"));
            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady);
                Assert.That(showcase.StartAdventure(), Is.True);

                CombatRun run = showcase.Run;
                run.TogglePause();
                var skip = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Rain Pass Skip Defense Practice");
                yield return AwaitAdventure(() => skip.gameObject.activeInHierarchy);
                skip.onClick.Invoke();
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Courtyard));
                Vector3 courtyardEntry = showcase.Space.Fighter(0).Root.localPosition;

                int postureBreaks = 0;
                run.Cue += cue =>
                {
                    if (cue.Target == 0 && cue.Result == ContactResult.Break) postureBreaks++;
                };
                LetEnemiesAttack(showcase, guardUntilBreak: true, () => postureBreaks > 0);
                Assert.That(postureBreaks, Is.Positive);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Defeated));

                var detail = showcase.GetComponentsInChildren<Text>(true).Single(label => label.name == "Encounter Summary");
                var retry = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Rain Pass Adventure Primary");
                yield return AwaitAdventure(() => detail.gameObject.activeInHierarchy && retry.interactable && showcase.CanLeaveAdventure);
                StringAssert.Contains("Your posture broke", detail.text);
                StringAssert.Contains("Space / X", detail.text);
                Assert.That(retry.GetComponentInChildren<Text>().text, Is.EqualTo("Retry checkpoint"));
                retry.onClick.Invoke();

                Assert.That(run.Encounter, Is.EqualTo(Encounter.Courtyard));
                Assert.That(run.Status, Is.EqualTo(RunStatus.Fighting));
                Assert.That(Vector3.Distance(showcase.Space.Fighter(0).Root.localPosition, courtyardEntry), Is.LessThan(.05f));
                Assert.That(run.View(0).Vitality.Health, Is.EqualTo(run.View(0).HealthLimit));
                Assert.That(run.View(0).Vitality.Posture, Is.Zero);
                Assert.That(showcase.AdventureSession.DefensePracticeComplete, Is.True);

                // Keep this attempt below the posture limit to isolate the unused-tonic advice.
                LetEnemiesAttack(showcase, guardUntilBreak: false, () => false);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Defeated));
                yield return AwaitAdventure(() => detail.text.Contains("all your tonics"));
                StringAssert.Contains("Q / D-pad Up", detail.text);
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        private static void LetEnemiesAttack(CombatShowcase showcase, bool guardUntilBreak, System.Func<bool> broke)
        {
            CombatRun run = showcase.Run;
            var player = showcase.Space.Fighter(0).Root;
            for (int tick = 0; tick < 1500 && run.Status == RunStatus.Fighting; tick++)
            {
                int actor = run.AttackOwner == 0 ? 1 : run.AttackOwner;
                Vector3 scout = showcase.Space.Fighter(actor).Root.localPosition;
                player.localPosition = scout - Vector3.forward * 1.45f;
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: guardUntilBreak && !broke());
                if (!guardUntilBreak) run.ApplyPlayerTonic(healthRestore: 0, postureRelief: 250);
            }
        }

        [UnityTest]
        public IEnumerator FirstSaltCausewayDefeatExplainsMarshalFollowUpAndKeepsBossCheckpoint()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassCauseway-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            saved.RecordRegionVictory(AdventureRegionId.MistwoodBridge, 140);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.SaltCauseway), Is.True);
            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                var save = saved.SaveAsync();
                yield return AwaitAdventure(() => save.IsCompleted);
                save.GetAwaiter().GetResult();
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady);
                Assert.That(showcase.StartAdventure(), Is.True);
                CombatRun run = showcase.Run;
                for (int actor = 1; actor < run.Count; actor++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(1000, 0, reach: 24), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                showcase.Space.Fighter(0).Root.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));

                bool hitByFollowUp = false;
                run.Cue += cue =>
                {
                    if (cue.Target == 0 && (cue.Result is ContactResult.Hit or ContactResult.Break or ContactResult.Fall) &&
                        run.View(cue.Attacker).ComboStep > 1)
                        hitByFollowUp = true;
                };
                LetEnemiesAttack(showcase, guardUntilBreak: false, () => false);
                Assert.That(hitByFollowUp, Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Defeated));
                var detail = showcase.GetComponentsInChildren<Text>(true).Single(label => label.name == "Encounter Summary");
                yield return AwaitAdventure(() => detail.gameObject.activeInHierarchy);
                StringAssert.Contains("wait out the full combo", detail.text);

                var retry = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Rain Pass Adventure Primary");
                retry.onClick.Invoke();
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(run.Status, Is.EqualTo(RunStatus.Fighting));
                Assert.That(run.View(0).Vitality.Health, Is.EqualTo(run.View(0).HealthLimit));
                Assert.That(showcase.AdventureSession.IsRegionUnlocked(AdventureRegionId.TidalBastion), Is.False);

                var timing = showcase.GetComponentsInChildren<Text>(true).Single(label => label.name == "Timing Label");
                AdvanceMarshalToRecovery(showcase, comboStep: 1);
                Assert.That(run.CanStartSwordCounter(1), Is.False);
                yield return null;
                Assert.That(timing.text, Is.EqualTo("COMBO CONTINUES"));

                AdvanceMarshalToRecovery(showcase, comboStep: 2);
                Transform player = showcase.Space.Fighter(0).Root;
                Vector3 boss = showcase.Space.Fighter(1).Root.localPosition;
                player.localPosition = boss - Vector3.forward * 3.5f;
                Physics.SyncTransforms();
                Assert.That(run.CanStartSwordCounter(1), Is.False);
                yield return null;
                Assert.That(timing.text, Is.EqualTo("MARSHAL RECOVERING"));

                player.localPosition = boss - Vector3.forward * 1.45f;
                Physics.SyncTransforms();
                Assert.That(run.CanStartSwordCounter(1), Is.True);
                yield return null;
                Assert.That(timing.text, Does.Contain("COUNTER"));

                int before = run.View(1).Vitality.Health;
                int playerHealth = run.View(0).Vitality.Health;
                run.Queue(CombatButtons.Attack);
                for (int tick = 0; tick < 18 && before == run.View(1).Vitality.Health; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.View(1).Vitality.Health, Is.LessThan(before));
                Assert.That(run.View(0).Vitality.Health, Is.EqualTo(playerHealth));
                Assert.That(run.View(1).Phase, Is.EqualTo(AttackPhase.Recovery));

                run.TogglePause();
                yield return null;
                Assert.That(timing.gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        private static void AdvanceMarshalToRecovery(CombatShowcase showcase, int comboStep)
        {
            CombatRun run = showcase.Run;
            Transform player = showcase.Space.Fighter(0).Root;
            for (int tick = 0; tick < 320; tick++)
            {
                FighterView boss = run.View(1);
                if (boss.Phase == AttackPhase.Recovery && boss.ComboStep == comboStep) return;
                player.localPosition = showcase.Space.Fighter(1).Root.localPosition - Vector3.forward * 1.45f;
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: true);
            }
            Assert.Fail($"The Marshal did not reach recovery after swing {comboStep}.");
        }

        [UnityTest]
        public IEnumerator FirstEmberFoundryWindupShowsARealBowPressureOpportunity()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassFoundry-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            saved.RecordRegionVictory(AdventureRegionId.MistwoodBridge, 140);
            saved.RecordRegionVictory(AdventureRegionId.SaltCauseway, 160);
            saved.RecordRegionVictory(AdventureRegionId.TidalBastion, 180);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.EmberFoundry), Is.True);
            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                var save = saved.SaveAsync();
                yield return AwaitAdventure(() => save.IsCompleted);
                save.GetAwaiter().GetResult();
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady);
                Assert.That(showcase.StartAdventure(), Is.True);
                CombatRun run = showcase.Run;
                for (int actor = 1; actor < run.Count; actor++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(1000, 0, reach: 24), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                showcase.Space.Fighter(0).Root.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));

                Transform player = showcase.Space.Fighter(0).Root;
                player.localPosition = showcase.Space.Fighter(1).Root.localPosition - Vector3.forward * 2.5f;
                Physics.SyncTransforms();
                run.Queue(CombatButtons.EquipBow);
                for (int tick = 0; tick < 120 && run.View(1).Phase != AttackPhase.Windup; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.View(1).Phase, Is.EqualTo(AttackPhase.Windup));
                Assert.That(run.CanStartBowShotDuringEnemyWindup(), Is.False, "An unlocked target does not show the bow hint.");
                run.Queue(CombatButtons.Lock);
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.CanStartBowShotDuringEnemyWindup(), Is.True);

                var timing = showcase.GetComponentsInChildren<Text>(true).Single(label => label.name == "Timing Label");
                yield return null;
                Assert.That(timing.text, Is.EqualTo("SHOOT · POSTURE BONUS"));
                int arrowsBefore = run.ArrowsRemaining;
                int bossPostureBefore = run.View(1).Vitality.Posture;
                run.Queue(CombatButtons.Attack);
                for (int tick = 0; tick < 42 && run.RunBowInterruptCount == 0; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);

                Assert.That(run.ArrowsRemaining, Is.EqualTo(arrowsBefore - 1));
                Assert.That(run.RunBowInterruptCount, Is.EqualTo(1));
                Assert.That(run.View(1).Vitality.Posture - bossPostureBefore, Is.GreaterThanOrEqualTo(CombatRun.BowInterruptBonusPosture));
                Assert.That(run.View(1).Broken, Is.False);
                Assert.That(run.AttackOwner, Is.EqualTo(1));
                var impact = showcase.GetComponentsInChildren<Text>(true).Single(label => label.name == "Impact Text");
                yield return null;
                Assert.That(impact.text, Is.EqualTo("POSTURE BONUS · HAMMER STILL COMING"));

                for (int tick = 0; tick < 65 && run.View(1).Phase == AttackPhase.Windup; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.View(1).Phase, Is.EqualTo(AttackPhase.Active));
                Assert.That(run.CanStartBowShotDuringEnemyWindup(), Is.False);
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        [UnityTest]
        public IEnumerator AdventureResumesSavedChapterAndContinuesFromNativeClearMenu()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassAdventure-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            saved.RecordRegionVictory(AdventureRegionId.MistwoodBridge, 140);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.SaltCauseway), Is.True);
            Assert.That(saved.TryUpgradeCampfire(), Is.True);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                Assert.That(showcase.StartAdventure(), Is.True);
                Assert.That(showcase.ActiveAdventureRegion, Is.EqualTo(AdventureRegionId.SaltCauseway));
                Assert.That(showcase.ActiveMapId, Is.EqualTo(CombatMapId.SaltCauseway));
                Assert.That(showcase.Run.View(0).HealthLimit, Is.EqualTo(saved.ComputeCombatBalance().PlayerMaxHealth));

                CombatRun run = showcase.Run;
                for (int index = 1; index < run.Count; index++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(1000, 0, reach: 24), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                var player = showcase.Space.Fighter(0).Root;
                player.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(run.ApplyPlayerTechniqueBurst(1000, 0, reach: 24), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Victory));

                var next = showcase.GetComponentsInChildren<Button>(true).Single(button => button.name == "Rain Pass Adventure Primary");
                yield return AwaitAdventure(() => next.gameObject.activeInHierarchy && next.interactable);
                StringAssert.Contains("Continue to Tidal Bastion", next.GetComponentInChildren<Text>().text);
                next.onClick.Invoke();
                Assert.That(showcase.ActiveAdventureRegion, Is.EqualTo(AdventureRegionId.TidalBastion));
                Assert.That(showcase.Run.Map.Boss.Name, Is.EqualTo("Tidebreaker Warden"));
                showcase.Run.TogglePause();
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);

                var reopened = new RainPassAdventureSession(directory);
                var open = reopened.OpenAsync();
                yield return AwaitAdventure(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                Assert.That(reopened.CurrentRegion, Is.EqualTo(AdventureRegionId.TidalBastion));
                Assert.That(reopened.GetBossKillRecord(AdventureRegionId.SaltCauseway).ClearCount, Is.EqualTo(1));
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        private static IEnumerator AwaitAdventure(System.Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, "Rain Pass adventure did not reach the expected state.");
        }

        [UnityTest]
        public IEnumerator AdventureHudLayoutBossPhasesAndAudioCleanupHoldCleanly()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassPolish-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.MistwoodBridge), Is.True);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;

                Assert.That(showcase.StartAdventure(), Is.True);
                yield return null;

                // 1. Verify Campfire Drawer header meta and upgrade button do NOT overlap.
                var drawerToggle = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Campfire Drawer Toggle");
                drawerToggle.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                var allTransforms = showcase.GetComponentsInChildren<RectTransform>(true);
                RectTransform drawerMeta = allTransforms.Single(rt => rt.name == "Drawer Meta");
                RectTransform upgradeBtn = allTransforms.Single(rt => rt.name == "Upgrade Campfire");
                Assert.That(drawerMeta.gameObject.activeInHierarchy, Is.True);
                Assert.That(upgradeBtn.gameObject.activeInHierarchy, Is.True);
                Assert.That(RectsOverlap(drawerMeta, upgradeBtn), Is.False,
                    "Expected Drawer Meta and Upgrade Campfire button not to overlap.");

                var closeDrawer = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Close Drawer");
                closeDrawer.onClick.Invoke();
                yield return null;

                // 2. Verify Courtyard patrol guard hides Boss Phase ticks and PHASE text.
                Transform bossBar = showcase.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Boss Bar Panel");
                Text bossPhaseText = bossBar.Find("Boss Phase").GetComponent<Text>();
                GameObject phase2Tick = bossBar.Find("Boss HP Track/Phase2 Tick").gameObject;
                GameObject phase3Tick = bossBar.Find("Boss HP Track/Phase3 Tick").gameObject;
                Assert.That(bossBar.gameObject.activeInHierarchy, Is.True);
                Assert.That(phase2Tick.activeSelf, Is.False, "Courtyard patrol should hide Phase 2 tick.");
                Assert.That(phase3Tick.activeSelf, Is.False, "Courtyard patrol should hide Phase 3 tick.");
                Assert.That(bossPhaseText.text, Does.Not.Contain("PHASE"),
                    "Courtyard patrol should not display Boss PHASE labels.");

                // 3. Advance to Gate Boss and verify Phase I -> II -> III HUD state and windup telegraph.
                CombatRun run = showcase.Run;
                for (int actor = 1; actor < run.Count; actor++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                showcase.Space.Fighter(0).Root.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                yield return null;

                Assert.That(phase2Tick.activeSelf, Is.True, "Gate boss should display Phase 2 tick.");
                Assert.That(phase3Tick.activeSelf, Is.True, "Gate boss should display Phase 3 tick.");
                StringAssert.Contains("PHASE I", bossPhaseText.text);

                int bossMaxHp = run.View(1).HealthLimit;
                Assert.That(run.ApplyPlayerTechniqueBurst(Mathf.RoundToInt(bossMaxHp * 0.45f), 0, reach: 30f), Is.True);
                yield return null;
                StringAssert.Contains("PHASE II", bossPhaseText.text);

                Assert.That(run.ApplyPlayerTechniqueBurst(Mathf.RoundToInt(bossMaxHp * 0.35f), 0, reach: 30f), Is.True);
                yield return null;
                StringAssert.Contains("PHASE III", bossPhaseText.text);

                // Position player near boss so boss begins windup telegraph and verify HUD telegraph widgets.
                Vector3 bossPos = showcase.Space.Fighter(1).Root.localPosition;
                showcase.Space.Fighter(0).Root.localPosition = bossPos - Vector3.forward * 1.6f;
                Physics.SyncTransforms();
                for (int tick = 0; tick < 260 && !(run.AttackOwner == 1 && run.View(1).Phase == AttackPhase.Windup); tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.AttackOwner, Is.EqualTo(1));
                Assert.That(run.View(1).Phase, Is.EqualTo(AttackPhase.Windup));
                yield return null;

                Transform windupPanel = showcase.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Enemy Windup");
                Assert.That(windupPanel.Find("Timing Track/Deflect Sweet Spot"), Is.Not.Null);
                Text windupLabel = windupPanel.Find("Timing Label").GetComponent<Text>();
                Assert.That(windupLabel.text, Does.Contain("COMBO").Or.Contain("HEAVY").Or.Contain("INCOMING"));

                // 4. Pause, return to selection, and confirm zero AudioSource leaks.
                run.TogglePause();
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                showcase.ShowTrialSelection();
                yield return null;
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources),
                    "Returning from Adventure leaked AudioSource instances.");
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Unloading CombatShowcase leaked AudioSource instances.");
        }

        private static bool RectsOverlap(RectTransform first, RectTransform second)
        {
            var a = new Vector3[4];
            var b = new Vector3[4];
            first.GetWorldCorners(a);
            second.GetWorldCorners(b);
            return a[0].x < b[2].x - 0.5f && a[2].x > b[0].x + 0.5f &&
                   a[0].y < b[2].y - 0.5f && a[2].y > b[0].y + 0.5f;
        }

        [UnityTest]
        public IEnumerator AdventureShortcutJumpsDirectlyToBossArenaWithZeroAudioLeaks()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassShortcut-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            Assert.That(saved.HasShortcut(AdventureRegionId.CedarOutskirts), Is.True);
            Assert.That(saved.TryToggleAffix(ChallengeAffixId.TempestWind), Is.True);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;

                Assert.That(showcase.StartAdventure(), Is.True);
                yield return null;
                Assert.That(showcase.ActiveAdventureRegion, Is.EqualTo(AdventureRegionId.CedarOutskirts));
                Assert.That(showcase.Run.Encounter, Is.EqualTo(Encounter.Courtyard));

                // Open Campfire drawer and verify the unlocked shortcut button is exposed without overlap.
                var drawerToggle = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Campfire Drawer Toggle");
                drawerToggle.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                var shortcutButton = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Rain Pass Shortcut Button");
                Assert.That(shortcutButton.gameObject.activeInHierarchy, Is.True);
                Assert.That(shortcutButton.interactable, Is.True);

                var allRects = showcase.GetComponentsInChildren<RectTransform>(true);
                RectTransform shortcutRect = (RectTransform)shortcutButton.transform;
                RectTransform drawerMeta = allRects.Single(rt => rt.name == "Drawer Meta");
                RectTransform upgradeBtn = allRects.Single(rt => rt.name == "Upgrade Campfire");
                Assert.That(RectsOverlap(shortcutRect, drawerMeta), Is.False,
                    "Expected Shortcut button and Drawer Meta not to overlap.");
                Assert.That(RectsOverlap(shortcutRect, upgradeBtn), Is.False,
                    "Expected Shortcut button and Upgrade Campfire button not to overlap.");

                // Trigger the shortcut to jump directly into Encounter.Gate with the Boss active.
                shortcutButton.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                CombatRun run = showcase.Run;
                Assert.That(shortcutButton.gameObject.activeInHierarchy, Is.False, "Shortcut click should close the Campfire drawer.");
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(run.Status, Is.EqualTo(RunStatus.Fighting));
                Assert.That(run.Count, Is.EqualTo(2));
                Assert.That(run.View(1).IsBoss, Is.True);
                Assert.That(run.View(1).Vitality.Alive, Is.True);

                Text bannerHeading = showcase.GetComponentsInChildren<Text>(true)
                    .Single(t => t.name == "Banner Heading");
                StringAssert.Contains("MOSSY MILL GATE", bannerHeading.text);
                StringAssert.Contains("SHORTCUT TO BOSS", bannerHeading.text);

                // Verify active challenge affix badge in Top-Left header does not collide with Top-Center Boss bar.
                RectTransform regionHeader = allRects.Single(rt => rt.name == "Region Header");
                RectTransform bossBar = allRects.Single(rt => rt.name == "Boss Bar Panel");
                Text challengeBadgeText = showcase.GetComponentsInChildren<Text>(true)
                    .Single(t => t.name == "Challenge Badge Text");
                Assert.That(challengeBadgeText.gameObject.activeInHierarchy, Is.True);
                StringAssert.Contains("TEMPEST WIND", challengeBadgeText.text);
                Assert.That(RectsOverlap(regionHeader, bossBar), Is.False,
                    "Expected Top-Left Region Header with Challenge Badge not to collide with Top-Center Boss Bar.");

                // Clear Boss and verify Combat Performance Breakdown renders cleanly without overlap in the Victory modal.
                Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Victory));

                var primaryBtn = showcase.GetComponentsInChildren<Button>(true)
                    .Single(button => button.name == "Rain Pass Adventure Primary");
                yield return AwaitAdventure(() => primaryBtn.gameObject.activeInHierarchy && primaryBtn.interactable);
                Canvas.ForceUpdateCanvases();

                RectTransform perfRect = allRects.Single(rt => rt.name == "Encounter Performance");
                RectTransform summaryRect = allRects.Single(rt => rt.name == "Encounter Summary");
                Text perfText = perfRect.GetComponentInChildren<Text>(true);
                Assert.That(perfRect.gameObject.activeInHierarchy, Is.True);
                StringAssert.Contains("Rank ", perfText.text);
                StringAssert.Contains("Deflects:", perfText.text);
                StringAssert.Contains("Finishes:", perfText.text);
                StringAssert.Contains("Bow Interrupts:", perfText.text);
                StringAssert.Contains("Dmg Taken:", perfText.text);
                Assert.That(RectsOverlap(perfRect, summaryRect), Is.False,
                    "Expected Combat Performance strip and Encounter Summary not to overlap.");
                Assert.That(RectsOverlap(perfRect, (RectTransform)primaryBtn.transform), Is.False,
                    "Expected Combat Performance strip and Primary button not to overlap.");

                // Return cleanly to trial selection and confirm zero AudioSource leaks.
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                showcase.ShowTrialSelection();
                yield return null;
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources),
                    "Returning after shortcut boss encounter leaked AudioSource instances.");
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Unloading CombatShowcase after shortcut test leaked AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator AdventureCampfireLandmarksWallSafeCameraAndCleanupHoldCleanly()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassLandmarks-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.MistwoodBridge), Is.True);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;

                Assert.That(showcase.StartAdventure(), Is.True);
                yield return null;

                // 1. Verify Adventure Campfire Shrine & Shortcut Lantern landmarks spawn cleanly.
                Transform campfireShrine = showcase.GetComponentsInChildren<Transform>(true)
                    .SingleOrDefault(t => t.name == "Adventure Campfire Shrine");
                Transform shortcutLantern = showcase.GetComponentsInChildren<Transform>(true)
                    .SingleOrDefault(t => t.name == "Adventure Shortcut Lantern");
                Assert.That(campfireShrine, Is.Not.Null, "Expected Adventure Campfire Shrine in Adventure chapter.");
                Assert.That(shortcutLantern, Is.Not.Null, "Expected Adventure Shortcut Lantern in Adventure chapter.");

                Light campfireLight = campfireShrine.GetComponentInChildren<Light>(true);
                Assert.That(campfireLight, Is.Not.Null, "Expected Campfire Shrine to include a point Light.");
                Assert.That(campfireLight.type, Is.EqualTo(LightType.Point));
                Assert.That(campfireLight.intensity, Is.GreaterThan(1f));

                Light shortcutLight = shortcutLantern.GetComponentInChildren<Light>(true);
                Assert.That(shortcutLight, Is.Not.Null, "Expected Shortcut Lantern to include a point Light.");
                Assert.That(shortcutLight.type, Is.EqualTo(LightType.Point));
                float lockedLanternIntensity = shortcutLight.intensity;

                // 2. Back player up directly in front of Stone cover and prove camera stays wall/cover-safe.
                Camera lens = showcase.GetComponentInChildren<Camera>(true);
                Assert.That(lens, Is.Not.Null);
                Transform cover = showcase.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "Stone cover" && t.gameObject.activeInHierarchy);
                Assert.That(cover, Is.Not.Null, "Expected active Stone cover in Adventure chapter.");

                Transform playerRoot = showcase.Space.Fighter(0).Root;
                playerRoot.localPosition = new Vector3(cover.localPosition.x - 0.35f, 0.02f, cover.localPosition.z + 1.05f);
                Physics.SyncTransforms();
                for (int frame = 0; frame < 4; frame++) yield return null;

                Vector3 anchor = playerRoot.position + Vector3.up * 1.58f;
                Vector3 unoccludedCameraPos = anchor + Quaternion.Euler(17f, showcase.CameraYaw, 0f) * new Vector3(1.69f, 0.69f, -4.65f);
                Assert.That(
                    Physics.Linecast(anchor, unoccludedCameraPos, out RaycastHit expectedCoverHit,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                    Is.True,
                    "Expected unoccluded camera ray behind backed-up player to intersect arena cover.");
                Assert.That(expectedCoverHit.collider.transform.name, Is.EqualTo("Stone cover"));
                Assert.That(
                    Physics.Linecast(anchor, lens.transform.position,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                    Is.False,
                    "Expected shoulder camera to stay clear of arena cover/walls when backing up.");
                Assert.That(
                    Vector3.Distance(anchor, lens.transform.position),
                    Is.LessThan(Vector3.Distance(anchor, unoccludedCameraPos) - 0.5f),
                    "Expected camera clearance to pull inward in front of cover.");

                // 3. Clear the chapter so its shortcut unlocks and verify Shortcut Lantern glow intensifies.
                CombatRun run = showcase.Run;
                for (int actor = 1; actor < run.Count; actor++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                playerRoot.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Victory));

                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                Assert.That(shortcutLight.intensity, Is.GreaterThan(lockedLanternIntensity + 1.0f),
                    "Expected unlocking the chapter shortcut to intensify the Shortcut Lantern light.");

                // 4. Exit Adventure and verify all landmark props are disposed with zero AudioSource leaks.
                showcase.ShowTrialSelection();
                yield return null;

                Assert.That(campfireShrine == null, Is.True, "Expected Campfire Shrine to be disposed on Adventure exit.");
                Assert.That(shortcutLantern == null, Is.True, "Expected Shortcut Lantern to be disposed on Adventure exit.");
                Assert.That(
                    showcase.GetComponentsInChildren<Transform>(true)
                        .Any(t => t.name == "Adventure Campfire Shrine" || t.name == "Adventure Shortcut Lantern"),
                    Is.False,
                    "Expected zero lingering Adventure landmark props after exiting Adventure.");
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources),
                    "Exiting Adventure after landmark chapter leaked AudioSource instances.");
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Unloading CombatShowcase after landmark test leaked AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator AdventureLowHpTonicPromptAndNgPlusAscensionWireCleanly()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassIter4-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            saved.RecordRegionVictory(AdventureRegionId.MistwoodBridge, 130);
            saved.RecordRegionVictory(AdventureRegionId.SaltCauseway, 140);
            saved.RecordRegionVictory(AdventureRegionId.TidalBastion, 150);
            saved.RecordRegionVictory(AdventureRegionId.EmberFoundry, 160);
            for (int rank = 0; rank < 4; rank++)
                Assert.That(saved.TryUpgradeCampfire(), Is.True);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.AshSovereignSanctum), Is.True);
            Assert.That(saved.CanAscendNgPlus, Is.False);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;

                Assert.That(showcase.StartAdventure(), Is.True);
                yield return null;
                Canvas.ForceUpdateCanvases();

                RainPassAdventureSession session = showcase.AdventureSession;
                Assert.That(session, Is.Not.Null);
                Assert.That(session.NgPlusTier, Is.Zero);
                Assert.That(session.CanAscendNgPlus, Is.False);

                var allTransforms = showcase.GetComponentsInChildren<Transform>(true);
                var allRects = showcase.GetComponentsInChildren<RectTransform>(true);
                Transform campfireModal = allTransforms.Single(t => t.name == "Campfire Modal");
                Transform encounterPanel = allTransforms.Single(t => t.name == "Encounter Panel");
                Button drawerNgPlusBtn = campfireModal.GetComponentsInChildren<Button>(true)
                    .Single(b => b.name == "Rain Pass NG Plus Button");
                Button victoryNgPlusBtn = encounterPanel.GetComponentsInChildren<Button>(true)
                    .Single(b => b.name == "Rain Pass NG Plus Button");

                // 1. Before Ch.6 clear, Campfire Drawer hides the NG+ Ascension button.
                var drawerToggle = showcase.GetComponentsInChildren<Button>(true)
                    .Single(b => b.name == "Campfire Drawer Toggle");
                drawerToggle.onClick.Invoke();
                yield return null;
                Assert.That(drawerNgPlusBtn.gameObject.activeInHierarchy, Is.False,
                    "NG+ Ascension button must stay hidden before Ch.6 is cleared.");
                var closeDrawer = showcase.GetComponentsInChildren<Button>(true)
                    .Single(b => b.name == "Close Drawer");
                closeDrawer.onClick.Invoke();
                yield return null;

                // 2. Verify Low-HP Tonic prompt stays hidden at full HP, appears at <= 40% HP without HUD overlap,
                //    hides after healing > 40% HP, and stays hidden when tonic charges reach 0.
                RectTransform lowHpPrompt = allRects.Single(rt => rt.name == "Low HP Tonic Prompt");
                Text lowHpText = lowHpPrompt.GetComponentInChildren<Text>(true);
                RectTransform regionHeader = allRects.Single(rt => rt.name == "Region Header");
                RectTransform bossBar = allRects.Single(rt => rt.name == "Boss Bar Panel");
                RectTransform playerVitality = allRects.Single(rt => rt.name == "Player Vitality Panel");

                Assert.That(lowHpPrompt.gameObject.activeInHierarchy, Is.False,
                    "Low HP Tonic Prompt must stay hidden at full HP.");

                CombatRun run = showcase.Run;
                Vector3 guardPos = showcase.Space.Fighter(1).Root.localPosition;
                showcase.Space.Fighter(0).Root.localPosition = guardPos - Vector3.forward * 1.45f;
                Physics.SyncTransforms();

                for (int tick = 0; tick < 800 && run.View(0).Vitality.Health * 5 > run.View(0).HealthLimit * 2; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);

                FighterView wounded = run.View(0);
                Assert.That(wounded.Vitality.Alive, Is.True);
                Assert.That(wounded.Vitality.Health * 5, Is.LessThanOrEqualTo(wounded.HealthLimit * 2));
                Assert.That(session.HealingCharges, Is.GreaterThan(0));
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That(lowHpPrompt.gameObject.activeInHierarchy, Is.True,
                    "Low HP Tonic Prompt must appear when alive, HP <= 40%, and tonic charges > 0.");
                StringAssert.Contains("LOW HP · [Q] TONIC", lowHpText.text);
                Assert.That(RectsOverlap(lowHpPrompt, regionHeader), Is.False,
                    "Low HP Tonic Prompt must not overlap Top-Left Region Header.");
                Assert.That(RectsOverlap(lowHpPrompt, bossBar), Is.False,
                    "Low HP Tonic Prompt must not overlap Top-Center Boss Bar.");
                Assert.That(RectsOverlap(lowHpPrompt, playerVitality), Is.False,
                    "Low HP Tonic Prompt must not overlap Bottom-Left Player Vitality Panel.");

                // Healing above 40% HP hides the prompt cleanly.
                Assert.That(run.ApplyPlayerTonic(healthRestore: 60, postureRelief: 40), Is.True);
                Assert.That(run.View(0).Vitality.Health * 5, Is.GreaterThan(run.View(0).HealthLimit * 2));
                yield return null;
                Assert.That(lowHpPrompt.gameObject.activeInHierarchy, Is.False,
                    "Low HP Tonic Prompt must hide once HP is restored above 40%.");

                // Drop HP back <= 40% and drain tonic charges to 0 to confirm prompt hides when out of charges.
                for (int tick = 0; tick < 600 && run.View(0).Vitality.Health * 5 > run.View(0).HealthLimit * 2; tick++)
                    run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.View(0).Vitality.Alive, Is.True);
                yield return null;
                Assert.That(lowHpPrompt.gameObject.activeInHierarchy, Is.True);

                while (session.HealingCharges > 0)
                {
                    session.Tick(RainPassAdventureSession.TonicCooldownSeconds + 0.5);
                    Assert.That(session.TryUseCampfireTonic(), Is.True);
                }
                yield return null;
                Assert.That(lowHpPrompt.gameObject.activeInHierarchy, Is.False,
                    "Low HP Tonic Prompt must hide when tonic charges are exhausted.");

                // 3. Clear Ch.6 Ash Sovereign Sanctum and ascend to NG+1 via the Ch.6 Victory panel button.
                for (int actor = 1; actor < run.Count; actor++)
                    Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Proceed));
                showcase.Space.Fighter(0).Root.localPosition = new Vector3(0f, .02f, run.Map.GateDepth + 2f);
                Physics.SyncTransforms();
                run.Step(Numerics.Vector3.Zero, Numerics.Vector3.UnitZ, guard: false);
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(run.ApplyPlayerTechniqueBurst(5000, 0, reach: 30f), Is.True);
                Assert.That(run.Status, Is.EqualTo(RunStatus.Victory));

                yield return AwaitAdventure(() => victoryNgPlusBtn.gameObject.activeInHierarchy && victoryNgPlusBtn.interactable);
                Canvas.ForceUpdateCanvases();

                Assert.That(session.CanAscendNgPlus, Is.True);
                string victoryNgLabel = victoryNgPlusBtn.GetComponentInChildren<Text>(true).text;
                StringAssert.Contains("ASCEND TO NG+1", victoryNgLabel);
                StringAssert.Contains("+55% SEALS", victoryNgLabel);

                RectTransform perfRect = allRects.Single(rt => rt.name == "Encounter Performance");
                Text perfText = perfRect.GetComponentInChildren<Text>(true);
                StringAssert.Contains("Perfect Dodges:", perfText.text);
                Assert.That(RectsOverlap((RectTransform)victoryNgPlusBtn.transform, perfRect), Is.False,
                    "Ch.6 Victory NG+ button must not overlap Combat Performance strip.");

                victoryNgPlusBtn.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That(session.NgPlusTier, Is.EqualTo(1));
                Assert.That(session.CanAscendNgPlus, Is.False);
                Assert.That(showcase.ActiveAdventureRegion, Is.EqualTo(AdventureRegionId.CedarOutskirts));
                Assert.That(showcase.Run.Encounter, Is.EqualTo(Encounter.Courtyard));
                Assert.That(showcase.Run.Status, Is.EqualTo(RunStatus.Fighting));

                Text challengeBadgeText = showcase.GetComponentsInChildren<Text>(true)
                    .Single(t => t.name == "Challenge Badge Text");
                Assert.That(challengeBadgeText.gameObject.activeInHierarchy, Is.True);
                StringAssert.Contains("NG+1", challengeBadgeText.text);

                // 4. Verify Campfire Drawer NG+ Ascension button appears cleanly when CanAscendNgPlus is true again.
                session.RecordRegionVictory(AdventureRegionId.AshSovereignSanctum, elapsedTicks: 300);
                Assert.That(session.CanAscendNgPlus, Is.True);

                drawerToggle.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That(drawerNgPlusBtn.gameObject.activeInHierarchy, Is.True);
                Assert.That(drawerNgPlusBtn.interactable, Is.True);
                string drawerNgLabel = drawerNgPlusBtn.GetComponentInChildren<Text>(true).text;
                StringAssert.Contains("ASCEND TO NG+2", drawerNgLabel);
                StringAssert.Contains("+110% SEALS", drawerNgLabel);

                RectTransform drawerNgRect = (RectTransform)drawerNgPlusBtn.transform;
                RectTransform drawerMeta = allRects.Single(rt => rt.name == "Drawer Meta");
                RectTransform upgradeBtn = allRects.Single(rt => rt.name == "Upgrade Campfire");
                RectTransform closeRect = (RectTransform)closeDrawer.transform;
                Assert.That(RectsOverlap(drawerNgRect, drawerMeta), Is.False,
                    "Campfire Drawer NG+ button must not overlap Drawer Meta.");
                Assert.That(RectsOverlap(drawerNgRect, upgradeBtn), Is.False,
                    "Campfire Drawer NG+ button must not overlap Upgrade Campfire button.");
                Assert.That(RectsOverlap(drawerNgRect, closeRect), Is.False,
                    "Campfire Drawer NG+ button must not overlap Close Drawer button.");

                drawerNgPlusBtn.onClick.Invoke();
                yield return null;

                Assert.That(session.NgPlusTier, Is.EqualTo(2));
                Assert.That(session.CanAscendNgPlus, Is.False);
                Assert.That(drawerNgPlusBtn.gameObject.activeInHierarchy, Is.False);

                // 5. Leave adventure cleanly and verify zero AudioSource leaks.
                showcase.Run.TogglePause();
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                showcase.ShowTrialSelection();
                yield return null;
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources),
                    "Exiting Adventure after Low-HP Tonic & NG+ test leaked AudioSource instances.");
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Unloading CombatShowcase after Iteration 4 test leaked AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator AdventureBuildPresetsBossPhasePipsAndPostureCriticalCueHoldCleanly()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassIter5-" + System.Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.RecordRegionVictory(AdventureRegionId.CedarOutskirts, 120);
            saved.RecordRegionVictory(AdventureRegionId.MistwoodBridge, 130);
            saved.RecordRegionVictory(AdventureRegionId.SaltCauseway, 140);
            saved.RecordRegionVictory(AdventureRegionId.TidalBastion, 150);
            saved.RecordRegionVictory(AdventureRegionId.EmberFoundry, 160);
            for (int rank = 0; rank < 4; rank++)
                Assert.That(saved.TryUpgradeCampfire(), Is.True);
            Assert.That(saved.TryUnlockCharm("obsidian_counter_plate"), Is.True);
            Assert.That(saved.TrySelectRegion(AdventureRegionId.EmberFoundry), Is.True);
            var save = saved.SaveAsync();
            yield return new WaitUntil(() => save.IsCompleted);
            save.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = Object.FindObjectOfType<CombatShowcase>();
                yield return AwaitAdventure(() => showcase.AdventureReady || showcase.Failure != null);
                Assert.That(showcase.Failure, Is.Null);
                int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;

                Assert.That(showcase.StartAdventure(), Is.True);
                yield return null;
                Canvas.ForceUpdateCanvases();

                RainPassAdventureSession session = showcase.AdventureSession;
                Assert.That(session, Is.Not.Null);

                var allTransforms = showcase.GetComponentsInChildren<Transform>(true);
                var allRects = showcase.GetComponentsInChildren<RectTransform>(true);
                var allButtons = showcase.GetComponentsInChildren<Button>(true);

                // 1. Open Campfire Drawer and verify all 3 one-click build preset buttons with zero overlap.
                Button drawerToggle = allButtons.Single(b => b.name == "Campfire Drawer Toggle");
                drawerToggle.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                Button presetDuelist = allButtons.Single(b => b.name == "Rain Pass Preset Duelist");
                Button presetSkirmisher = allButtons.Single(b => b.name == "Rain Pass Preset Skirmisher");
                Button presetWarden = allButtons.Single(b => b.name == "Rain Pass Preset Warden");
                Assert.That(presetDuelist.gameObject.activeInHierarchy && presetDuelist.interactable, Is.True);
                Assert.That(presetSkirmisher.gameObject.activeInHierarchy && presetSkirmisher.interactable, Is.True);
                Assert.That(presetWarden.gameObject.activeInHierarchy && presetWarden.interactable, Is.True);

                RectTransform duelistRect = (RectTransform)presetDuelist.transform;
                RectTransform skirmisherRect = (RectTransform)presetSkirmisher.transform;
                RectTransform wardenRect = (RectTransform)presetWarden.transform;
                RectTransform presetsHeading = allRects.Single(rt => rt.name == "Presets Heading");
                RectTransform statsSummary = allRects.Single(rt => rt.name == "Stats Summary");
                RectTransform[] affixRects =
                {
                    allRects.Single(rt => rt.name == "Affix_TempestWind"),
                    allRects.Single(rt => rt.name == "Affix_UnforgivingPosture"),
                    allRects.Single(rt => rt.name == "Affix_RelentlessFoes"),
                    allRects.Single(rt => rt.name == "Affix_IronmanVow")
                };

                Assert.That(RectsOverlap(duelistRect, skirmisherRect), Is.False, "Preset Duelist and Skirmisher must not overlap.");
                Assert.That(RectsOverlap(skirmisherRect, wardenRect), Is.False, "Preset Skirmisher and Warden must not overlap.");
                Assert.That(RectsOverlap(duelistRect, wardenRect), Is.False, "Preset Duelist and Warden must not overlap.");
                RectTransform[] presetRects = { duelistRect, skirmisherRect, wardenRect };
                for (int i = 0; i < presetRects.Length; i++)
                {
                    Assert.That(RectsOverlap(presetRects[i], presetsHeading), Is.False,
                        $"Preset button {presetRects[i].name} must not overlap Presets Heading.");
                    Assert.That(RectsOverlap(presetRects[i], statsSummary), Is.False,
                        $"Preset button {presetRects[i].name} must not overlap Stats Summary.");
                    for (int a = 0; a < affixRects.Length; a++)
                    {
                        Assert.That(RectsOverlap(presetRects[i], affixRects[a]), Is.False,
                            $"Preset button {presetRects[i].name} must not overlap {affixRects[a].name}.");
                    }
                }

                Text toastTitle = allTransforms.Single(t => t.name == "Toast Title").GetComponent<Text>();
                Text toastBody = allTransforms.Single(t => t.name == "Toast Body").GetComponent<Text>();

                presetDuelist.onClick.Invoke();
                yield return null;
                Assert.That(session.EquippedSwordTechnique, Is.EqualTo("sword_tempest_riposte"));
                Assert.That(session.IsCharmEquipped("obsidian_counter_plate"), Is.True);
                Assert.That(session.IsCharmEquipped("posture_breaker_crest"), Is.True);
                Assert.That(session.IsCharmEquipped("iron_deflect_seal"), Is.True);
                Assert.That(session.Notifications.Active, Is.Not.Null);
                StringAssert.Contains("PARRY DUELIST", toastTitle.text);
                StringAssert.Contains("Parry Duelist", toastBody.text);

                presetSkirmisher.onClick.Invoke();
                yield return null;
                Assert.That(session.EquippedSwordTechnique, Is.EqualTo("sword_whirlwind_cleave"));
                Assert.That(session.EquippedBowTechnique, Is.EqualTo("bow_rain_of_needles"));
                Assert.That(session.IsCharmEquipped("gale_step_anklet"), Is.True);
                StringAssert.Contains("SHADOW SKIRMISHER", toastTitle.text);
                StringAssert.Contains("Shadow Skirmisher", toastBody.text);

                presetWarden.onClick.Invoke();
                yield return null;
                Assert.That(session.EquippedSwordTechnique, Is.EqualTo(RainPassAdventureRules.DefaultSwordTechniqueId));
                Assert.That(session.IsCharmEquipped("hearthstone_ward"), Is.True);
                Assert.That(session.IsCharmEquipped("cinder_anvil_seal"), Is.True);
                Assert.That(showcase.Run.View(0).HealthLimit, Is.EqualTo(session.ComputeCombatBalance().PlayerMaxHealth));
                StringAssert.Contains("IRON WARDEN", toastTitle.text);
                StringAssert.Contains("Iron Warden", toastBody.text);

                Button closeDrawer = allButtons.Single(b => b.name == "Close Drawer");
                closeDrawer.onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();

                // 2. Verify Boss Phase Pips stay hidden for non-boss Courtyard guards and highlight P1->P2->P3 for Gate Boss.
                Transform bossBar = allTransforms.Single(t => t.name == "Boss Bar Panel");
                Transform bossPhasePips = bossBar.Find("Boss Phase Pips");
                Assert.That(bossPhasePips, Is.Not.Null, "Expected Boss Phase Pips container on Boss Bar Panel.");
                Assert.That(bossBar.gameObject.activeInHierarchy, Is.True);
                Assert.That(bossPhasePips.gameObject.activeInHierarchy, Is.False,
                    "Boss Phase Pips must stay hidden for non-boss Courtyard guards.");

                RectTransform postureCriticalBadge = allRects.Single(rt => rt.name == "Player Posture Critical Badge");
                Text postureCriticalText = postureCriticalBadge.GetComponentInChildren<Text>(true);
                Assert.That(postureCriticalBadge.gameObject.activeInHierarchy, Is.False,
                    "Player Posture Critical Badge must stay hidden at low posture.");

                CombatRun run = showcase.Run;
                Assert.That(run.EnterGateViaShortcut(), Is.True);
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That(run.Encounter, Is.EqualTo(Encounter.Gate));
                Assert.That(bossPhasePips.gameObject.activeInHierarchy, Is.True,
                    "Boss Phase Pips must be visible during Gate Boss encounters.");

                Image pip1Bg = bossPhasePips.Find("Boss Phase Pip 1").GetComponent<Image>();
                Image pip2Bg = bossPhasePips.Find("Boss Phase Pip 2").GetComponent<Image>();
                Image pip3Bg = bossPhasePips.Find("Boss Phase Pip 3").GetComponent<Image>();
                Text bossPhaseText = bossBar.Find("Boss Phase").GetComponent<Text>();

                RectTransform pipsRect = (RectTransform)bossPhasePips;
                RectTransform bossNameRect = (RectTransform)bossBar.Find("Boss Name");
                RectTransform bossPhaseRect = (RectTransform)bossBar.Find("Boss Phase");
                RectTransform bossHpTrackRect = (RectTransform)bossBar.Find("Boss HP Track");
                RectTransform bossPostureTrackRect = (RectTransform)bossBar.Find("Boss Posture Track");
                Assert.That(RectsOverlap(pipsRect, bossNameRect), Is.False, "Boss Phase Pips must not overlap Boss Name.");
                Assert.That(RectsOverlap(pipsRect, bossPhaseRect), Is.False, "Boss Phase Pips must not overlap Boss Phase label.");
                Assert.That(RectsOverlap(pipsRect, bossHpTrackRect), Is.False, "Boss Phase Pips must not overlap Boss HP Track.");
                Assert.That(RectsOverlap(pipsRect, bossPostureTrackRect), Is.False, "Boss Phase Pips must not overlap Boss Posture Track.");

                StringAssert.Contains("PHASE I", bossPhaseText.text);
                Color phase1Pip1Color = pip1Bg.color;
                Color phase1Pip2Color = pip2Bg.color;
                Color phase1Pip3Color = pip3Bg.color;
                Assert.That(phase1Pip1Color, Is.Not.EqualTo(phase1Pip2Color));
                Assert.That(phase1Pip1Color, Is.Not.EqualTo(phase1Pip3Color));

                int bossMaxHp = run.View(1).HealthLimit;
                Assert.That(run.ApplyPlayerTechniqueBurst(Mathf.RoundToInt(bossMaxHp * 0.42f), 0, reach: 30f), Is.True);
                yield return null;
                StringAssert.Contains("PHASE II", bossPhaseText.text);
                Assert.That(pip2Bg.color, Is.Not.EqualTo(phase1Pip2Color));
                Assert.That(pip2Bg.color, Is.Not.EqualTo(pip1Bg.color));
                Assert.That(pip2Bg.color, Is.Not.EqualTo(pip3Bg.color));

                Assert.That(run.ApplyPlayerTechniqueBurst(Mathf.RoundToInt(bossMaxHp * 0.35f), 0, reach: 30f), Is.True);
                yield return null;
                StringAssert.Contains("PHASE III", bossPhaseText.text);
                Assert.That(pip3Bg.color, Is.Not.EqualTo(phase1Pip3Color));
                Assert.That(pip3Bg.color, Is.Not.EqualTo(pip1Bg.color));
                Assert.That(pip3Bg.color, Is.Not.EqualTo(pip2Bg.color));

                // 3. Raise player posture pressure >= 75% by blocking Phase III Boss strikes and verify Posture Critical Badge + zero overlap.
                for (int tick = 0; tick < 900 && run.View(0).Vitality.Posture * 4 < run.View(0).PostureLimit * 3; tick++)
                {
                    Vector3 bossPos = showcase.Space.Fighter(1).Root.localPosition;
                    Vector3 playerPos = showcase.Space.Fighter(0).Root.localPosition;
                    if (Vector3.Distance(playerPos, bossPos) > 1.85f)
                    {
                        showcase.Space.Fighter(0).Root.localPosition = bossPos - Vector3.forward * 1.45f;
                        Physics.SyncTransforms();
                        playerPos = showcase.Space.Fighter(0).Root.localPosition;
                    }
                    Vector3 toBoss = bossPos - playerPos;
                    var lookDir = new Numerics.Vector3(toBoss.x, 0f, toBoss.z);
                    if (lookDir.LengthSquared() < 0.001f) lookDir = Numerics.Vector3.UnitZ;
                    run.Step(Numerics.Vector3.Zero, lookDir, guard: true);
                }

                FighterView pressuredPlayer = run.View(0);
                Assert.That(pressuredPlayer.Vitality.Alive, Is.True);
                Assert.That(pressuredPlayer.Vitality.Posture * 4, Is.GreaterThanOrEqualTo(pressuredPlayer.PostureLimit * 3));
                yield return null;
                Canvas.ForceUpdateCanvases();

                Assert.That(postureCriticalBadge.gameObject.activeInHierarchy, Is.True,
                    "Player Posture Critical Badge must appear when alive and posture >= 75% of limit.");
                StringAssert.Contains("POSTURE CRITICAL · DODGE", postureCriticalText.text);

                RectTransform playerVitality = allRects.Single(rt => rt.name == "Player Vitality Panel");
                RectTransform lowHpPrompt = allRects.Single(rt => rt.name == "Low HP Tonic Prompt");
                RectTransform shadowStepPill = allRects.Single(rt => rt.name == "Shadow Step Pill");
                RectTransform deflectStreakPill = allRects.Single(rt => rt.name == "Deflect Streak Pill");
                RectTransform controlsPanel = allRects.Single(rt => rt.name == "Controls Hint Panel");
                RectTransform regionHeader = allRects.Single(rt => rt.name == "Region Header");
                RectTransform bossBarRect = (RectTransform)bossBar;

                Assert.That(RectsOverlap(postureCriticalBadge, playerVitality), Is.False,
                    "Player Posture Critical Badge must not overlap Player Vitality Panel.");
                Assert.That(RectsOverlap(postureCriticalBadge, lowHpPrompt), Is.False,
                    "Player Posture Critical Badge must not overlap Low HP Tonic Prompt.");
                Assert.That(RectsOverlap(postureCriticalBadge, shadowStepPill), Is.False,
                    "Player Posture Critical Badge must not overlap Shadow Step Pill.");
                Assert.That(RectsOverlap(postureCriticalBadge, deflectStreakPill), Is.False,
                    "Player Posture Critical Badge must not overlap Deflect Streak Pill.");
                Assert.That(RectsOverlap(postureCriticalBadge, controlsPanel), Is.False,
                    "Player Posture Critical Badge must not overlap Controls Hint Panel.");
                Assert.That(RectsOverlap(postureCriticalBadge, regionHeader), Is.False,
                    "Player Posture Critical Badge must not overlap Region Header.");
                Assert.That(RectsOverlap(postureCriticalBadge, bossBarRect), Is.False,
                    "Player Posture Critical Badge must not overlap Boss Bar Panel.");

                // Relieving posture hides the Posture Critical Badge cleanly.
                Assert.That(run.ApplyPlayerTonic(healthRestore: 0, postureRelief: 250), Is.True);
                Assert.That(run.View(0).Vitality.Posture * 4, Is.LessThan(run.View(0).PostureLimit * 3));
                yield return null;
                Assert.That(postureCriticalBadge.gameObject.activeInHierarchy, Is.False,
                    "Player Posture Critical Badge must hide once posture drops below 75%.");

                // 4. Exit cleanly and confirm zero AudioSource leaks.
                run.TogglePause();
                yield return AwaitAdventure(() => showcase.CanLeaveAdventure);
                showcase.ShowTrialSelection();
                yield return null;
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources),
                    "Exiting Adventure after Iteration 5 test leaked AudioSource instances.");
            }
            finally
            {
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Unloading CombatShowcase after Iteration 5 test leaked AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator NewRoutesLoadDistinctNativeLayoutsAndRestoreTheOriginalSelection()
        {
            yield return SceneManager.LoadSceneAsync("CombatShowcase");
            var showcase = Object.FindObjectOfType<CombatShowcase>();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!showcase.TrialsReady && showcase.Failure == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(showcase.Failure, Is.Null);
            Assert.That(showcase.TrialsReady, Is.True);
            string original = showcase.LayoutDigest;
            var layouts = new HashSet<string> { original };
            var originalMusic = showcase.GetComponentsInChildren<AudioSource>().Single(source => source.name == "Music theme");
            var themes = new HashSet<string> { originalMusic.clip.name };
            int baselineObjects = showcase.GetComponentsInChildren<Transform>(true).Length;
            int baselineAudioSources = showcase.GetComponentsInChildren<AudioSource>(true).Length;
            AssertAudible(originalMusic.clip);

            foreach (var map in CombatMap.Routes)
            {
                Assert.That(showcase.StartMap(map.Id), Is.True);
                Assert.That(showcase.ActiveMapId, Is.EqualTo(map.Id));
                Assert.That(showcase.CurrentArea, Is.EqualTo(nameof(Encounter.Courtyard)));
                string digest = showcase.LayoutDigest;
                Assert.That(layouts.Add(digest), Is.True, map.Name);
                var mapRoot = showcase.transform.Find(map.Name);
                Assert.That(mapRoot.Find("Route checkpoint").GetComponent<BoxCollider>().enabled, Is.True, map.Name);
                Assert.That(mapRoot.Find("Encounter actors/Courtyard/" + map.Patrol.Name), Is.Not.Null);
                var music = mapRoot.Find("Procedural audio/Music theme").GetComponent<AudioSource>();
                var drums = mapRoot.Find("Procedural audio/Combat percussion").GetComponent<AudioSource>();
                var ambience = mapRoot.Find("Procedural audio/Environment loop").GetComponent<AudioSource>();
                Assert.That(themes.Add(music.clip.name), Is.True, map.Name);
                Assert.That(originalMusic.gameObject.activeInHierarchy, Is.False);
                Assert.That(music.loop && drums.loop && ambience.loop, Is.True);
                Assert.That(drums.clip.samples, Is.EqualTo(music.clip.samples));
                Assert.That(drums.clip.frequency, Is.EqualTo(music.clip.frequency));
                Assert.That(music.clip.length, Is.InRange(19f, 31f));
                Assert.That(ambience.clip.length, Is.EqualTo(8));
                AssertAudible(music.clip);
                AssertAudible(drums.clip);
                AssertAudible(ambience.clip);
                Assert.That(Object.FindObjectsOfType<Camera>(), Has.Length.EqualTo(1));
                showcase.RetryEncounter();
                showcase.RestartRun();
                Assert.That(showcase.LayoutDigest, Is.EqualTo(digest));
                showcase.ShowTrialSelection();
                yield return null;
                Assert.That(showcase.ActiveMapId, Is.Null);
                Assert.That(showcase.LayoutDigest, Is.EqualTo(original));
                Assert.That(mapRoot == null, Is.True, map.Name);
                Assert.That(music == null, Is.True);
                Assert.That(originalMusic.gameObject.activeInHierarchy, Is.True);
                Assert.That(showcase.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(baselineObjects));
                Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources));
            }
            Assert.That(showcase.StartMapBoss(101), Is.True);
            Assert.That(showcase.ActiveMapId, Is.EqualTo(CombatMapId.CedarGrove));
            Assert.That(showcase.CurrentArea, Is.EqualTo(nameof(Encounter.Courtyard)));
            showcase.ShowTrialSelection();
            yield return null;
            Assert.That(showcase.LayoutDigest, Is.EqualTo(original));
            Assert.That(showcase.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(baselineObjects));
            Assert.That(showcase.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(baselineAudioSources));
            Assert.That(showcase.StartTrial(1), Is.True);
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        private static void AssertAudible(AudioClip clip)
        {
            Assert.That(clip.channels, Is.EqualTo(2));
            var samples = new float[4096];
            Assert.That(clip.GetData(samples, 0), Is.True, clip.name);
            float peak = 0;
            foreach (float sample in samples)
            {
                Assert.That(float.IsNaN(sample) || float.IsInfinity(sample), Is.False, clip.name);
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }
            Assert.That(peak, Is.InRange(.003f, .95f), clip.name);
        }

        [UnityTest]
        public IEnumerator SceneGeneratesContentAndReusesTheEnvironmentAcrossRetries()
        {
            yield return SceneManager.LoadSceneAsync("CombatShowcase");
            var showcase = Object.FindObjectOfType<CombatShowcase>();
            Assert.That(showcase, Is.Not.Null);
            for (int frame = 0; frame < 90 && showcase.LayoutDigest == null && showcase.Failure == null; frame++) yield return null;
            Assert.That(showcase.Failure, Is.Null);
            Assert.That(showcase.LayoutDigest, Has.Length.EqualTo(64));
            Assert.That(showcase.ArchitectureCount, Is.GreaterThan(300));
            int count = showcase.GetComponentsInChildren<Transform>(true).Length;
            string digest = showcase.LayoutDigest;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                showcase.RetryEncounter();
                Assert.That(showcase.SimulationTick, Is.Zero);
                Assert.That(showcase.CurrentArea, Is.EqualTo("Practice"));
                yield return null;
                Assert.That(showcase.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(count));
                Assert.That(showcase.LayoutDigest, Is.EqualTo(digest));
            }
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }

        [UnityTest]
        public IEnumerator TrialSelectionDrivesRealSceneAndKeepsTheOriginalRunAccessible()
        {
            yield return SceneManager.LoadSceneAsync("CombatShowcase");
            var showcase = Object.FindObjectOfType<CombatShowcase>();
            Assert.That(showcase, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!showcase.TrialsReady && showcase.Failure == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(showcase.Failure, Is.Null);
            Assert.That(showcase.TrialsReady, Is.True);
            Assert.That(showcase.IsTrialSelection, Is.True);
            Assert.That(showcase.SimulationTick, Is.Zero);
            string digest = showcase.LayoutDigest;

            Assert.That(showcase.StartTrial(1), Is.True);
            Assert.That(showcase.ActiveTrialId, Is.EqualTo(1));
            Assert.That(showcase.IsTrialSelection, Is.False);
            showcase.RetryEncounter();
            Assert.That(showcase.ActiveTrialId, Is.EqualTo(1));
            Assert.That(showcase.SimulationTick, Is.Zero);
            showcase.ShowTrialSelection();
            Assert.That(showcase.StartTrial(2), Is.True);
            Assert.That(showcase.ActiveTrialId, Is.EqualTo(2));
            Assert.That(showcase.LayoutDigest, Is.EqualTo(digest));

            showcase.ShowTrialSelection();
            showcase.RestartRun();
            Assert.That(showcase.ActiveTrialId, Is.Null);
            Assert.That(showcase.IsTrialSelection, Is.False);
            Assert.That(showcase.CurrentArea, Is.EqualTo("Practice"));
            yield return SceneManager.LoadSceneAsync("RainPassTestEmpty");
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Domain.Combat;

namespace Test.Application.Tests
{
    public sealed class RainPassAdventureSessionTests
    {
        [Test]
        public async Task SaveAndReloadRoundTripsFullAdventureState()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "RainPassAdventureTests_" + Guid.NewGuid().ToString("N"));
            try
            {
                var session = new RainPassAdventureSession(tempDir);
                await session.OpenAsync();
                Assert.That(session.IsLoaded, Is.True);
                Assert.That(session.CurrentRegion, Is.EqualTo(AdventureRegionId.CedarOutskirts));

                AdventureClearSummary firstClear = session.RecordRegionVictory(AdventureRegionId.CedarOutskirts, elapsedTicks: 420);
                Assert.That(firstClear.IsFirstClear, Is.True);
                Assert.That(firstClear.UnlockedNextRegion, Is.EqualTo(AdventureRegionId.MistwoodBridge));
                Assert.That(session.TryUpgradeCampfire(), Is.True);
                Assert.That(session.TryEquipCharm("iron_deflect_seal"), Is.True);
                Assert.That(session.TryEquipCharm("posture_breaker_crest"), Is.True);
                Assert.That(session.TryEquipTechnique("sword_whirlwind_cleave"), Is.True);
                Assert.That(session.TryToggleAffix(ChallengeAffixId.TempestWind), Is.True);
                Assert.That(session.TrySelectRegion(AdventureRegionId.MistwoodBridge), Is.True);
                session.Tick(12.5);

                await session.SaveAsync();

                var reloaded = new RainPassAdventureSession(tempDir);
                await reloaded.OpenAsync();

                Assert.That(reloaded.CurrentRegion, Is.EqualTo(AdventureRegionId.MistwoodBridge));
                Assert.That(reloaded.HighestUnlockedRegion, Is.EqualTo(AdventureRegionId.MistwoodBridge));
                Assert.That(reloaded.CampfireRank, Is.EqualTo(1));
                Assert.That(reloaded.Seals, Is.EqualTo(session.Seals));
                Assert.That(reloaded.IsCharmEquipped("iron_deflect_seal"), Is.True);
                Assert.That(reloaded.IsCharmEquipped("posture_breaker_crest"), Is.True);
                Assert.That(reloaded.EquippedSwordTechnique, Is.EqualTo("sword_whirlwind_cleave"));
                Assert.That(reloaded.IsAffixActive(ChallengeAffixId.TempestWind), Is.True);
                Assert.That(reloaded.HasShortcut(AdventureRegionId.CedarOutskirts), Is.True);
                Assert.That(reloaded.TotalPlaySeconds, Is.EqualTo(12.5).Within(0.001));

                AdventureBossKillRecord kill = reloaded.GetBossKillRecord(AdventureRegionId.CedarOutskirts);
                Assert.That(kill, Is.Not.Null);
                Assert.That(kill.ClearCount, Is.EqualTo(1));
                Assert.That(kill.BestTicks, Is.EqualTo(420));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void CharmBudgetEnforcementAndMerchantUnlockSynchronizeStats()
        {
            var session = new RainPassAdventureSession();
            float baseBowDamage = session.Stats.GetValue(AdventureStatKey.BowDamage);
            float baseQuiver = session.Stats.GetValue(AdventureStatKey.QuiverCapacity);

            Assert.That(session.CharmSlotBudget, Is.EqualTo(2));
            Assert.That(session.TryEquipCharm("iron_deflect_seal"), Is.True);
            Assert.That(session.TryEquipCharm("stormdraw_quiver"), Is.True);
            Assert.That(session.UsedCharmSlots, Is.EqualTo(2));
            Assert.That(session.Stats.GetValue(AdventureStatKey.QuiverCapacity), Is.EqualTo(baseQuiver + 4f).Within(0.01f));
            Assert.That(session.Stats.GetValue(AdventureStatKey.BowDamage), Is.GreaterThan(baseBowDamage));

            session.RecordRegionVictory(AdventureRegionId.CedarOutskirts, elapsedTicks: 300);
            Assert.That(session.IsCharmUnlocked("posture_breaker_crest"), Is.True);
            Assert.That(session.TryEquipCharm("posture_breaker_crest"), Is.False);

            Assert.That(session.TryUnlockCharm("lantern_pilgrim_bell"), Is.True);
            Assert.That(session.IsCharmUnlocked("lantern_pilgrim_bell"), Is.True);

            session.RecordRegionVictory(AdventureRegionId.MistwoodBridge, elapsedTicks: 350);
            session.RecordRegionVictory(AdventureRegionId.SaltCauseway, elapsedTicks: 400);
            Assert.That(session.TryUpgradeCampfire(), Is.True);
            Assert.That(session.TryUpgradeCampfire(), Is.True);
            Assert.That(session.CampfireRank, Is.EqualTo(2));
            Assert.That(session.CharmSlotBudget, Is.EqualTo(3));

            Assert.That(session.TryEquipCharm("posture_breaker_crest"), Is.True);
            Assert.That(session.UsedCharmSlots, Is.EqualTo(3));

            Assert.That(session.TryUnequipCharm("stormdraw_quiver"), Is.True);
            Assert.That(session.Stats.GetValue(AdventureStatKey.QuiverCapacity), Is.EqualTo(baseQuiver).Within(0.01f));
        }

        [Test]
        public void StatusEffectsAndCooldownsSynchronizeLiveAttributesAndExpireDeterministically()
        {
            var session = new RainPassAdventureSession();
            Assert.That(session.TryEquipCharm("iron_deflect_seal"), Is.True);
            float baseSwordDamage = session.Stats.GetValue(AdventureStatKey.SwordDamage);
            float basePostureRecovery = session.Stats.GetValue(AdventureStatKey.PostureRecovery);

            session.NotifyCombatCue(new CombatCue(attacker: 1, target: 0, ContactResult.Deflect));
            Assert.That(session.StatusEffects.Has(AdventureStatusId.ParryFury), Is.True);
            Assert.That(session.StatusEffects.GetStacks(AdventureStatusId.ParryFury), Is.EqualTo(2));
            Assert.That(session.Stats.GetValue(AdventureStatKey.SwordDamage), Is.GreaterThan(baseSwordDamage));

            session.NotifyCombatCue(new CombatCue(attacker: 1, target: 0, ContactResult.Break));
            Assert.That(session.StatusEffects.Has(AdventureStatusId.GuardBreak), Is.True);
            Assert.That(session.Stats.GetValue(AdventureStatKey.PostureRecovery), Is.LessThan(basePostureRecovery));

            Assert.That(session.TryUseCampfireTonic(), Is.True);
            Assert.That(session.StatusEffects.Has(AdventureStatusId.GuardBreak), Is.False);
            Assert.That(session.StatusEffects.Has(AdventureStatusId.IronResolve), Is.True);
            Assert.That(session.TryUseCampfireTonic(), Is.False);
            Assert.That(session.Cooldowns.IsReady(RainPassAdventureSession.TonicCooldownKey), Is.False);

            string swordKey = RainPassAdventureSession.GetTechniqueCooldownKey(session.EquippedSwordTechnique);
            Assert.That(session.TryTriggerTechnique(PlayerWeapon.Sword), Is.True);
            Assert.That(session.Cooldowns.IsReady(swordKey), Is.False);
            Assert.That(session.TryTriggerTechnique(PlayerWeapon.Sword), Is.False);

            session.Tick(6.1);
            Assert.That(session.StatusEffects.Has(AdventureStatusId.ParryFury), Is.False);
            Assert.That(session.Stats.GetValue(AdventureStatKey.SwordDamage), Is.EqualTo(baseSwordDamage).Within(0.01f));
            Assert.That(session.Cooldowns.IsReady(swordKey), Is.True);

            session.Tick(4.0);
            Assert.That(session.Cooldowns.IsReady(RainPassAdventureSession.TonicCooldownKey), Is.True);
            Assert.That(session.StatusEffects.Has(AdventureStatusId.IronResolve), Is.False);
        }

        [Test]
        public void SixRegionCampaignProgressesToNgPlusAndAppliesBalanceToCombatRun()
        {
            var session = new RainPassAdventureSession();
            Assert.That(session.CanAscendNgPlus, Is.False);

            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                Assert.That(session.TrySelectRegion(region.Id), Is.True);

                Assert.That(session.UpdateBossHealth(100, 100), Is.EqualTo(BossPhase.Phase1Opening));
                Assert.That(session.UpdateBossHealth(60, 100), Is.EqualTo(BossPhase.Phase2Enrage));
                Assert.That(session.UpdateBossHealth(25, 100), Is.EqualTo(BossPhase.Phase3Desperation));
                Assert.That(session.Notifications.Active, Is.Not.Null);

                AdventureClearSummary clear = session.RecordRegionVictory(region.Id, elapsedTicks: 500 + i * 30);
                Assert.That(clear.IsFirstClear, Is.True);
                Assert.That(clear.SealsAwarded, Is.GreaterThan(0));
                Assert.That(session.HasShortcut(region.Id), Is.True);
                Assert.That(session.IsCharmUnlocked(region.UnlockRewardCharmId), Is.True);
                if (!string.IsNullOrEmpty(region.UnlockTechniqueId))
                    Assert.That(session.IsTechniqueUnlocked(region.UnlockTechniqueId), Is.True);
            }

            Assert.That(session.CanAscendNgPlus, Is.True);
            Assert.That(session.TryAscendNgPlus(), Is.True);
            Assert.That(session.NgPlusTier, Is.EqualTo(1));
            Assert.That(session.CurrentRegion, Is.EqualTo(AdventureRegionId.CedarOutskirts));
            Assert.That(session.CanAscendNgPlus, Is.False);

            Assert.That(session.TryEquipCharm("stormdraw_quiver"), Is.True);
            Assert.That(session.TryEquipCharm("iron_deflect_seal"), Is.True);
            AdventureCombatBalance balance = session.ComputeCombatBalance();
            Assert.That(balance.PlayerQuiverCapacity, Is.EqualTo(BowRules.QuiverCapacity + 4));
            Assert.That(balance.PlayerDeflectTicks, Is.EqualTo(CombatRules.DeflectTicks + 2));
            Assert.That(balance.EnemyHealthMultiplier, Is.GreaterThan(1.4f));

            var run = new CombatRun(new StubCombatSpace());
            session.ApplyToCombatRun(run);
            Assert.That(run.QuiverCapacity, Is.EqualTo(balance.PlayerQuiverCapacity));
            Assert.That(run.ArrowsRemaining, Is.EqualTo(balance.PlayerQuiverCapacity));
            Assert.That(run.View(0).PostureLimit, Is.EqualTo(balance.PlayerMaxPosture));
        }

        [Test]
        public void CombatRunTonicAndTechniqueBurstApplyDeterministically()
        {
            var tonicSpace = new StubCombatSpace { EnableEnemyHits = true };
            var tonicRun = new CombatRun(tonicSpace);
            tonicRun.ConfigureExpeditionKit(arrows: 6, capacity: 8, posture: 40, postureLimit: 100, recoveryBonus: 0);

            for (int tick = 0; tick < 120 && tonicRun.View(0).Vitality.Health == tonicRun.View(0).HealthLimit; tick++)
                tonicRun.Step(Vector3.Zero, Vector3.UnitZ, guard: false);

            int damagedHealth = tonicRun.View(0).Vitality.Health;
            int elevatedPosture = tonicRun.View(0).Vitality.Posture;
            Assert.That(damagedHealth, Is.LessThan(tonicRun.View(0).HealthLimit));
            Assert.That(elevatedPosture, Is.GreaterThan(40));

            Assert.That(tonicRun.ApplyPlayerTonic(healthRestore: 10, postureRelief: 25), Is.True);
            Assert.That(tonicRun.View(0).Vitality.Health, Is.EqualTo(damagedHealth + 10));
            Assert.That(tonicRun.View(0).Vitality.Posture, Is.EqualTo(elevatedPosture - 25));

            Assert.That(tonicRun.ApplyPlayerTonic(healthRestore: 500, postureRelief: 500), Is.True);
            Assert.That(tonicRun.View(0).Vitality.Health, Is.EqualTo(tonicRun.View(0).HealthLimit));
            Assert.That(tonicRun.View(0).Vitality.Posture, Is.EqualTo(0));

            tonicRun.TogglePause();
            Assert.That(tonicRun.Status, Is.EqualTo(RunStatus.Paused));
            Assert.That(tonicRun.ApplyPlayerTonic(20, 20), Is.False);
            tonicRun.TogglePause();

            var burstRun = new CombatRun(new StubCombatSpace());
            var cues = new List<CombatCue>();
            burstRun.Cue += cues.Add;

            Assert.That(burstRun.ApplyPlayerTechniqueBurst(healthDamage: 15, postureDamage: 20, reach: 2.0f), Is.False);
            Assert.That(cues, Is.Empty);

            int initialEnemyHealth = burstRun.View(1).Vitality.Health;
            Assert.That(burstRun.ApplyPlayerTechniqueBurst(healthDamage: 15, postureDamage: 20, reach: 3.8f), Is.True);
            Assert.That(burstRun.View(1).Vitality.Health, Is.EqualTo(initialEnemyHealth - 15));
            Assert.That(burstRun.View(1).Vitality.Posture, Is.EqualTo(20));
            Assert.That(cues, Has.Count.EqualTo(1));
            Assert.That(cues[0].Attacker, Is.EqualTo(0));
            Assert.That(cues[0].Target, Is.EqualTo(1));
            Assert.That(cues[0].Result, Is.EqualTo(ContactResult.Hit));
            Assert.That(burstRun.Status, Is.EqualTo(RunStatus.Fighting));

            Assert.That(burstRun.ApplyPlayerTechniqueBurst(healthDamage: 10, postureDamage: 80, reach: 3.8f), Is.True);
            Assert.That(burstRun.View(1).Vitality.Health, Is.EqualTo(initialEnemyHealth - 25));
            Assert.That(burstRun.View(1).Vitality.Posture, Is.EqualTo(burstRun.View(1).PostureLimit));
            Assert.That(burstRun.View(1).Broken, Is.True);
            Assert.That(cues, Has.Count.EqualTo(2));
            Assert.That(cues[1].Result, Is.EqualTo(ContactResult.Break));
            Assert.That(burstRun.Status, Is.EqualTo(RunStatus.Fighting));

            Assert.That(burstRun.ApplyPlayerTechniqueBurst(healthDamage: 200, postureDamage: 10, reach: 3.8f), Is.True);
            Assert.That(burstRun.View(1).Vitality.Alive, Is.False);
            Assert.That(burstRun.View(1).Vitality.Health, Is.EqualTo(0));
            Assert.That(cues, Has.Count.EqualTo(3));
            Assert.That(cues[2].Result, Is.EqualTo(ContactResult.Fall));
            Assert.That(burstRun.Status, Is.EqualTo(RunStatus.Proceed));

            Assert.That(burstRun.ApplyPlayerTechniqueBurst(healthDamage: 10, postureDamage: 10, reach: 3.8f), Is.False);
            Assert.That(burstRun.ApplyPlayerTonic(10, 10), Is.False);

            var lockedSpace = new StubCombatSpace();
            var courtyardRun = new CombatRun(lockedSpace, CombatMap.Routes[0]);
            CombatCue lockedCue = default;
            courtyardRun.Cue += cue => lockedCue = cue;
            courtyardRun.Queue(CombatButtons.Lock);
            courtyardRun.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
            Assert.That(courtyardRun.Locked, Is.EqualTo(1));
            lockedSpace.Move(1, new Vector3(0, 0, 1.5f));
            Assert.That(courtyardRun.ApplyPlayerTechniqueBurst(healthDamage: 10, postureDamage: 10, reach: 6.0f), Is.True);
            Assert.That(lockedCue.Target, Is.EqualTo(1));
            Assert.That(courtyardRun.View(1).Vitality.Health, Is.LessThan(courtyardRun.View(1).HealthLimit));
            Assert.That(courtyardRun.View(2).Vitality.Health, Is.EqualTo(courtyardRun.View(2).HealthLimit));
        }

        private sealed class StubCombatSpace : ICombatSpace
        {
            private Vector3[] positions = Array.Empty<Vector3>();

            public bool EnableEnemyHits { get; set; }

            public void Reset(Encounter encounter, int actorCount)
            {
                positions = new Vector3[actorCount];
                for (int i = 1; i < actorCount; i++)
                    positions[i] = new Vector3(0, 0, 2f + i);
            }

            public Vector3 Position(int actor) => positions[actor];
            public void Move(int actor, Vector3 displacement) => positions[actor] += displacement;
            public void Sweep(int actor, Vector3 facing, Strike strike, List<int> contacts)
            {
                if (EnableEnemyHits && actor > 0 && Vector3.Distance(positions[actor], positions[0]) <= strike.Reach)
                    contacts.Add(0);
            }
            public bool TraceArrow(Vector3 from, Vector3 to, out int target)
            {
                target = 0;
                return false;
            }
        }
    }
}

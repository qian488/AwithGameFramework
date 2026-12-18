using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using NUnit.Framework;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class TrunkDuelCampaignSessionTests
    {
        private string tempDirectory;

        [SetUp]
        public void SetUp()
        {
            tempDirectory = Path.Combine(Path.GetTempPath(), "TrunkDuelCampaignTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(tempDirectory) && Directory.Exists(tempDirectory))
            {
                try
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }

        [Test]
        public async Task FreshSessionStartsWithSixStarterHeroesAndPersistsViaVersionedSaveService()
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(session.HasPersistence, Is.True);
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(1));
            Assert.That(session.HighestClearedStage, Is.Zero);
            Assert.That(session.IsEndlessUnlocked, Is.False);
            Assert.That(session.UnlockedHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4),
                "Starter 6-hero deck activates Dawnwatch (2), Ironroot (2), Vanguard (2), and Marksman (2).");

            TrunkDuelStageClearResult clear1 = session.RecordStageOutcome(1, victory: true, remainingLife: 3, battleDurationSeconds: 28);
            Assert.That(clear1.Victory, Is.True);
            Assert.That(clear1.StarsEarned, Is.EqualTo(3));
            Assert.That(clear1.FirstClear, Is.True);
            Assert.That(clear1.ShardsGranted, Is.GreaterThan(0));
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(2));

            IReadOnlyList<TrunkDuelRelicSpec> draft = session.RollRelicDraftChoices(3);
            Assert.That(draft.Count, Is.EqualTo(3));
            Assert.That(session.TryPickDraftRelic(draft[0].Id, out TrunkDuelRelicSpec picked), Is.True);
            Assert.That(picked, Is.Not.Null);

            SaveMetadata meta = await session.SaveAsync();
            Assert.That(meta, Is.Not.Null);
            Assert.That(meta.SchemaVersion, Is.EqualTo(TrunkDuelCampaignSession.CurrentSchemaVersion));

            TrunkDuelCampaignSession reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.HighestClearedStage, Is.EqualTo(1));
            Assert.That(reloaded.HighestUnlockedStage, Is.EqualTo(2));
            Assert.That(reloaded.GetBestStars(1), Is.EqualTo(3));
            Assert.That(reloaded.Shards, Is.EqualTo(session.Shards));
            Assert.That(reloaded.OwnedRelicIds, Contains.Item(picked.Id));
            Assert.That(reloaded.EquippedRelicIds, Contains.Item(picked.Id));
            Assert.That(reloaded.DraftRound, Is.EqualTo(1));
        }

        [Test]
        public void StatCollectionAndStatusEffectsReflectSynergiesStarsRelicsAndTimedBuffExpiration()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());

            // Baseline hero 101 (Solen Aegis) with starter synergies active.
            TrunkDuelHeroCombatSnapshot withStarterSynergies = session.ComputeHeroCombatSnapshot(101);
            Assert.That(withStarterSynergies.EffectiveHealth, Is.GreaterThan(withStarterSynergies.Hero.BaseHealth));
            Assert.That(withStarterSynergies.EffectiveArmor, Is.GreaterThan(withStarterSynergies.Hero.BaseArmor));
            Assert.That(withStarterSynergies.ActiveStatuses.Any(s => s.Spec.Id == "status_dawnwatch_ward"), Is.True);

            // Simulate 10 seconds elapsed: 8s Dawnwatch Ward expires and its armor modifier is automatically removed.
            TrunkDuelHeroCombatSnapshot afterWardExpired = session.ComputeHeroCombatSnapshot(101, simulateElapsedSeconds: 10.0d);
            Assert.That(afterWardExpired.ActiveStatuses.Any(s => s.Spec.Id == "status_dawnwatch_ward"), Is.False);
            Assert.That(afterWardExpired.EffectiveArmor, Is.LessThan(withStarterSynergies.EffectiveArmor));

            // Promote hero 101 to 2-star and verify scaling increases HP & Damage.
            session.GrantShards(30);
            Assert.That(session.TryPromoteHeroStar(101, shardCost: 20), Is.True);
            TrunkDuelHeroCombatSnapshot twoStar = session.ComputeHeroCombatSnapshot(101);
            Assert.That(twoStar.StarLevel, Is.EqualTo(2));
            Assert.That(twoStar.EffectiveHealth, Is.GreaterThan(withStarterSynergies.EffectiveHealth));
            Assert.That(twoStar.EffectiveDamage, Is.GreaterThan(withStarterSynergies.EffectiveDamage));

            // Draft a relic and verify combat power increases or stays boosted.
            IReadOnlyList<TrunkDuelRelicSpec> choices = session.RollRelicDraftChoices(3);
            Assert.That(session.TryPickDraftRelic(choices[0].Id, out _), Is.True);
            TrunkDuelHeroCombatSnapshot withRelic = session.ComputeHeroCombatSnapshot(101);
            Assert.That(withRelic.CombatPower, Is.GreaterThanOrEqualTo(twoStar.CombatPower));

            // Apply hero's own timed active skill self-buff and verify it stacks onto armor.
            TrunkDuelHeroCombatSnapshot withSkillBuff = session.ComputeHeroCombatSnapshot(
                101,
                extraBattleStatuses: new[] { withRelic.Hero.ActiveSkill.SelfBuff });
            Assert.That(withSkillBuff.EffectiveArmor, Is.GreaterThan(withRelic.EffectiveArmor));
        }

        [Test]
        public async Task SixteenStageCampaignUnlocksHeroesRelicsNotificationsAndEndlessTower()
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);

            var observedTitles = new List<string>();
            session.Notifications.Changed += (NotificationMessage message) =>
            {
                if (message != null)
                {
                    observedTitles.Add(message.Title);
                }
            };

            // Progress through all 16 campaign stages (4 chapters x 4 stages).
            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                Assert.That(session.IsStageUnlocked(stage), Is.True, "Stage " + stage + " should be unlocked.");
                TrunkDuelStageClearResult result = session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 30);
                Assert.That(result.Victory, Is.True);
                Assert.That(result.StarsEarned, Is.EqualTo(3));

                if (stage % 4 == 0)
                {
                    Assert.That(result.ChapterJustCleared, Is.True);
                    Assert.That(session.CurrentDraftChoices.Count, Is.EqualTo(3), "Chapter boss clear offers 3-choice relic draft.");
                    Assert.That(session.TryPickDraftRelic(session.CurrentDraftChoices[0].Id, out _), Is.True);
                }

                if (stage == 16)
                {
                    Assert.That(result.EndlessJustUnlocked, Is.True);
                }
            }

            Assert.That(session.HighestClearedStage, Is.EqualTo(16));
            Assert.That(session.TotalStars, Is.EqualTo(48));
            Assert.That(session.IsEndlessUnlocked, Is.True);
            Assert.That(session.IsStageUnlocked(17), Is.True);
            Assert.That(session.IsStageUnlocked(18), Is.False);

            // Unlock remaining Dawnwatch heroes (103, 104) via campaign stars/shards and assemble 4-piece Dawnwatch deck.
            Assert.That(session.TryUnlockHero(103, out _), Is.True);
            Assert.That(session.TryUnlockHero(104, out _), Is.True);
            Assert.That(session.TrySetActiveDeck(new[] { 101, 102, 103, 104, 105, 106 }, out string deckError), Is.True, deckError);
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Any(s => s.ActiveTier.Title == "Dawnwatch (4)"), Is.True);

            // Clear Endless Floor 17 and Floor 18.
            TrunkDuelStageClearResult floor17 = session.RecordStageOutcome(17, victory: true, remainingLife: 2, battleDurationSeconds: 42);
            Assert.That(floor17.Stage.IsEndless, Is.True);
            Assert.That(session.HighestEndlessFloor, Is.EqualTo(17));
            Assert.That(session.IsStageUnlocked(18), Is.True);

            TrunkDuelStageClearResult floor18 = session.RecordStageOutcome(18, victory: true, remainingLife: 3, battleDurationSeconds: 38);
            Assert.That(floor18.StarsEarned, Is.EqualTo(3));
            Assert.That(session.HighestEndlessFloor, Is.EqualTo(18));

            // Drain notification queue via TickNotifications and verify key milestone toasts fired.
            int guard = 0;
            while (session.Notifications.Active != null && guard < 100)
            {
                session.TickNotifications(5.0d);
                guard++;
            }

            Assert.That(session.Notifications.Active, Is.Null);
            Assert.That(observedTitles.Any(t => t.Contains("Chapter 4 Cleared")), Is.True);
            Assert.That(observedTitles.Any(t => t.Contains("Endless Tower Unlocked")), Is.True);
            Assert.That(observedTitles.Any(t => t.Contains("Hero Unlocked")), Is.True);
            Assert.That(observedTitles.Any(t => t.Contains("Synergy Active: Dawnwatch (4)")), Is.True);

            // Save and reload full endgame state.
            await session.SaveAsync();
            TrunkDuelCampaignSession reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.HighestClearedStage, Is.EqualTo(16));
            Assert.That(reloaded.TotalStars, Is.EqualTo(48));
            Assert.That(reloaded.HighestEndlessFloor, Is.EqualTo(18));
            Assert.That(reloaded.IsEndlessUnlocked, Is.True);
            Assert.That(reloaded.IsHeroUnlocked(103), Is.True);
            Assert.That(reloaded.IsHeroUnlocked(104), Is.True);
            Assert.That(reloaded.ActiveDeckHeroIds, Is.EqualTo(new[] { 101, 102, 103, 104, 105, 106 }));
            Assert.That(reloaded.OwnedRelicIds.Count, Is.EqualTo(4));
        }

        private static uint SeedForTests()
        {
            return 20261218u;
        }
    }
}

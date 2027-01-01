using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using Newtonsoft.Json;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Tests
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
        public async Task LiveCampaignBattleSettlesActualFightersExactlyOnceAndPersistsTheNextStage()
        {
            var session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            DuelRules layout = await DuelCatalog.LoadAsync();
            Assert.Throws<InvalidOperationException>(() => session.StartBattle(2, layout));
            var abandoned = session.StartBattle(1, layout);
            Assert.Throws<InvalidOperationException>(() => abandoned.Complete());
            Assert.That(session.Shards, Is.Zero);
            Assert.That(session.IsStageUnlocked(2), Is.False);

            var battle = session.StartBattle(1, layout);
            DuelSession match = battle.Match;
            Assert.That(match.Player.Cells.Where(cell => cell != null).Select(cell => cell.HeroId),
                Is.EquivalentTo(session.ActiveDeckHeroIds));
            Assert.That(match.Opponent.Cells.Where(cell => cell != null).Select(cell => cell.HeroId),
                Is.EquivalentTo(battle.Stage.EnemyHeroIds));

            int source = Enumerable.Range(0, match.Player.Cells.Count).First(i => match.Player.Cells[i] != null);
            int target = Enumerable.Range(0, match.Player.Cells.Count).First(i => match.Player.Cells[i] == null);
            DuelPiece piece = match.Player.Cells[source];
            Assert.That(battle.TryReposition(source, target), Is.True);
            Assert.That(match.Player.Cells[target], Is.SameAs(piece));
            Assert.That(match.Ready(), Is.True);
            Assert.That(battle.TryReposition(target, source), Is.False);
            while (match.Phase == DuelPhase.Fighting) match.Step();
            Assert.That(match.Fight.Tick, Is.GreaterThan(0));
            Assert.That(session.Shards, Is.Zero);

            TrunkDuelStageClearResult result = battle.Complete();
            Assert.That(result.Victory, Is.True);
            Assert.That(battle.EnemiesAlive, Is.Zero);
            Assert.That(result.BattleDurationSeconds,
                Is.EqualTo((int)Math.Ceiling(match.Fight.Tick / (double)DuelSession.TicksPerSecond)));
            Assert.That(battle.Complete(), Is.SameAs(result));
            Assert.That(session.Shards, Is.EqualTo(battle.Stage.FirstClearShards));
            await session.SaveAsync();

            var reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.GetBestStars(1), Is.EqualTo(result.StarsEarned));
            Assert.That(reloaded.IsStageUnlocked(2), Is.True);
            Assert.That(reloaded.IsStageUnlocked(3), Is.False);
        }

        [Test]
        public async Task SellingTheWholeFormationLosesWithoutChangingProgress()
        {
            var session = TrunkDuelCampaignSession.CreateInMemory();
            var battle = session.StartBattle(1, await DuelCatalog.LoadAsync());
            for (int slot = 0; slot < battle.Match.Player.Cells.Count; slot++) battle.Match.TrySell(slot);
            Assert.That(battle.Match.Ready(), Is.True);
            Assert.That(battle.Match.Phase, Is.EqualTo(DuelPhase.Finished));
            Assert.That(battle.Complete().Victory, Is.False);
            Assert.That(battle.EnemiesAlive, Is.EqualTo(battle.Stage.EnemyHeroIds.Count));
            Assert.That(session.Shards, Is.Zero);
            Assert.That(session.IsStageUnlocked(2), Is.False);
        }

        [Test]
        public async Task ScoutingMatchesEnemyAtBattleStartAndRetryKeepsThePreparedBoard()
        {
            var session = TrunkDuelCampaignSession.CreateInMemory();
            var battle = session.StartBattle(1, await DuelCatalog.LoadAsync());
            DuelSession match = battle.Match;
            int enemySlot = Enumerable.Range(0, match.Opponent.Cells.Count).First(i => match.Opponent.Cells[i] != null);
            DuelPiece enemy = match.Opponent.Cells[enemySlot];
            DuelFighterStats scout = battle.GetEnemyOpeningStats(enemySlot);
            Assert.That(scout.Hero.Id, Is.EqualTo(enemy.HeroId));
            int emptyEnemySlot = Enumerable.Range(0, match.Opponent.Cells.Count).First(i => match.Opponent.Cells[i] == null);
            Assert.That(battle.GetEnemyOpeningStats(emptyEnemySlot), Is.Null);

            Assert.That(match.TrySummon(), Is.True);
            int occupied = Enumerable.Range(0, match.Player.Cells.Count)
                .First(i => match.Player.Cells[i]?.HeroId == 102);
            for (int slot = 0; slot < match.Player.Cells.Count; slot++)
                if (slot != occupied) match.TrySell(slot);
            int newCell = match.Player.Cells.Count - 1;
            Assert.That(battle.TryReposition(occupied, newCell), Is.True);
            int food = match.Player.Food;
            var deployed = match.Player.Cells[newCell];
            Assert.That(match.Ready(), Is.True);
            var enemyFighter = match.Fight.Fighters.Single(fighter => fighter.Seat == 1 && fighter.HeroId == enemy.HeroId);
            Assert.That(enemyFighter.MaxHealth, Is.EqualTo(scout.HealthFor(enemy)));
            while (match.Phase == DuelPhase.Fighting) match.Step();
            Assert.That(battle.Complete().Victory, Is.False);
            Assert.That(battle.ToughestSurvivor.Health, Is.GreaterThan(0));

            var retry = battle.Retry();
            Assert.That(retry.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(retry.Match.Player.Food, Is.EqualTo(food));
            Assert.That(retry.Match.Player.Cells[newCell], Is.SameAs(deployed));
            Assert.That(retry.Match.Opponent.Cells, Is.EqualTo(match.Opponent.Cells));
            Assert.That(retry.GetEnemyOpeningStats(enemySlot), Is.SameAs(scout));
            var matchingRetry = battle.Retry();
            Assert.That(retry.Match.TrySummon(), Is.True);
            Assert.That(matchingRetry.Match.TrySummon(), Is.True);
            Assert.That(retry.Match.Player.Cells[0].HeroId, Is.EqualTo(matchingRetry.Match.Player.Cells[0].HeroId));
            Assert.That(match.Player.Cells[0], Is.Null);
            Assert.That(session.Shards, Is.Zero);
        }

        [Test]
        public async Task ChangingOnePositionOnRetryCanBeatHeartwoodSovereign()
        {
            var session = TrunkDuelCampaignSession.CreateInMemory();
            DuelRules layout = await DuelCatalog.LoadAsync();
            for (int stage = 1; stage < 8; stage++)
            {
                var battle = session.StartBattle(stage, layout);
                Assert.That(battle.Match.TrySummon(), Is.True);
                Assert.That(battle.Match.TrySummon(), Is.True);
                Assert.That(Finish(battle).Victory, Is.True, battle.Stage.Name);
                if (stage == 4) Assert.That(session.TryPickDraftRelic(206, out _), Is.True, "Runic Chalk");
            }

            var original = session.StartBattle(8, layout);
            Assert.That(original.Match.TrySummon(), Is.True);
            Assert.That(original.Match.TrySummon(), Is.True);
            Assert.That(Finish(original).Victory, Is.False);
            Assert.That(original.EnemiesAlive, Is.EqualTo(2));

            var retry = original.Retry();
            var before = retry.Match.Player.Cells.ToArray();
            int food = retry.Match.Player.Food;
            int shards = session.Shards;
            Assert.That(original.EvaluateFormationMoves(), Is.Empty);
            TrunkDuelFormationMove suggestion = null;
            foreach (TrunkDuelFormationMove move in retry.EvaluateFormationMoves())
                if (move.IsBetterThan(suggestion)) suggestion = move;
            Assert.That(suggestion, Is.Not.Null);
            Assert.That(suggestion.Before.Victory, Is.False);
            Assert.That(suggestion.Before.EnemiesAlive, Is.EqualTo(original.EnemiesAlive));
            Assert.That(suggestion.After.Victory, Is.True);
            Assert.That(retry.Match.Player.Cells, Is.EqualTo(before));
            Assert.That(retry.Match.Player.Food, Is.EqualTo(food));
            Assert.That(session.Shards, Is.EqualTo(shards));
            Assert.That(retry.TryReposition(suggestion.Source, suggestion.Target), Is.True);
            Assert.That(Finish(retry).Victory, Is.True);
            Assert.That(retry.AllyHealthPercent, Is.EqualTo(suggestion.After.AllyHealthPercent));
            Assert.That(retry.EnemiesAlive, Is.EqualTo(suggestion.After.EnemiesAlive));

            static TrunkDuelStageClearResult Finish(TrunkDuelCampaignBattle battle)
            {
                Assert.That(battle.Match.Ready(), Is.True);
                while (battle.Match.Phase == DuelPhase.Fighting) battle.Match.Step();
                return battle.Complete();
            }
        }

        [Test]
        public async Task DefeatedSquadCanPreviewTwoRolesAndEquipAnUnlockedSubstitute()
        {
            var session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            DuelRules layout = await DuelCatalog.LoadAsync();
            for (int stage = 1; stage < 8; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 10);
                if (stage == 4) Assert.That(session.TryPickDraftRelic(206, out _), Is.True);
            }
            Assert.That(session.TryUnlockHero(109, out _), Is.True, "Kael Voltguard");
            Assert.That(session.TryUnlockHero(110, out _), Is.True, "Vex Railshot");
            var originalDeck = session.ActiveDeckHeroIds.ToArray();
            var original = session.StartBattle(8, layout);
            Assert.That(original.Match.TrySummon(), Is.True);
            Assert.That(original.Match.TrySummon(), Is.True);
            Assert.That(original.CanCompareRoster, Is.False);
            Assert.That(Finish(original).Victory, Is.False);
            Assert.That(original.HasPendingRelicDraft, Is.False);
            Assert.That(original.CanCompareRoster, Is.True);
            int shards = session.Shards;
            var proposals = original.EvaluateRosterSwaps().ToArray();
            var vanguard = proposals.Single(swap => swap.OutgoingHeroId == 116 && swap.IncomingHeroId == 109);
            var marksman = proposals.Single(swap => swap.OutgoingHeroId == 116 && swap.IncomingHeroId == 110);
            Assert.That(vanguard.Before.Victory, Is.False);
            Assert.That(vanguard.Before.EnemiesAlive, Is.EqualTo(original.EnemiesAlive));
            Assert.That(vanguard.After.Victory, Is.True);
            Assert.That(vanguard.After.AllyHealthPercent, Is.EqualTo(47));
            Assert.That(marksman.After.Victory, Is.True);
            Assert.That(marksman.After.AllyHealthPercent, Is.EqualTo(50));
            Assert.That(session.ActiveDeckHeroIds, Is.EqualTo(originalDeck));
            Assert.That(session.Shards, Is.EqualTo(shards));
            Assert.That(session.EquippedRelicIds, Is.EqualTo(new[] { 206 }));
            Assert.That(original.TrySwapRosterAndRetry(vanguard, out var retry), Is.True);
            Assert.That(original.TrySwapRosterAndRetry(marksman, out _), Is.False);
            Assert.That(retry.Match.Player.Food, Is.Zero, "The two predicted summons are included in the new deployment.");
            Assert.That(retry.Match.Player.Cells.Any(piece => piece?.HeroId == 109), Is.True);
            Assert.That(Finish(retry).Victory, Is.True);
            Assert.That(retry.AllyHealthPercent, Is.EqualTo(vanguard.After.AllyHealthPercent));

            await session.SaveAsync();
            var reopened = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reopened.ActiveDeckHeroIds, Contains.Item(109));
            Assert.That(reopened.ActiveDeckHeroIds, Does.Not.Contain(116));
            Assert.That(reopened.HighestClearedStage, Is.EqualTo(8));

            static TrunkDuelStageClearResult Finish(TrunkDuelCampaignBattle current)
            {
                Assert.That(current.Match.Ready(), Is.True);
                while (current.Match.Phase == DuelPhase.Fighting) current.Match.Step();
                return current.Complete();
            }
        }

        [Test]
        public async Task PendingRelicProjectionsDistinguishBuildsAndCommitOneWinnerForEclipseRetry()
        {
            var session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            DuelRules layout = await DuelCatalog.LoadAsync();
            for (int stage = 1; stage < 16; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 10);
                if (stage == 4) Assert.That(session.TryPickDraftRelic(206, out _), Is.True);
                if (stage == 8) Assert.That(session.TryPickDraftRelic(217, out _), Is.True);
            }
            foreach (int heroId in new[] { 101, 102, 105 })
                Assert.That(session.TryPromoteHeroStar(heroId), Is.True);

            const int focusLens = 205;
            const int tacticianStandard = 223;
            const int featherPin = 204;
            var battle = session.StartBattle(16, layout);
            Assert.That(battle.Match.TrySummon(), Is.True);
            Assert.That(battle.Match.TrySummon(), Is.True);
            var formation = battle.Match.Player.Cells.ToArray();
            int food = battle.Match.Player.Food;
            var originalRelics = session.EquippedRelicIds.ToArray();
            int draftRound = session.DraftRound;
            Assert.That(battle.TryPreviewDraftRelic(tacticianStandard, out _), Is.False);
            Assert.That(Finish(battle).Victory, Is.False);
            Assert.That(battle.Retry().EvaluateFormationMoves().Any(move => move.After.Victory), Is.False);

            Assert.That(battle.TryPreviewDraftRelic(focusLens, out var focus), Is.True);
            Assert.That(battle.TryPreviewDraftRelic(tacticianStandard, out var standard), Is.True);
            Assert.That(battle.TryPreviewDraftRelic(featherPin, out var feather), Is.True);
            Assert.That(focus.Victory, Is.False);
            Assert.That(standard.Victory, Is.True);
            Assert.That(feather.Victory, Is.False);
            Assert.That(standard.AllyHealthPercent, Is.EqualTo(10));
            Assert.That(session.EquippedRelicIds, Is.EqualTo(originalRelics));
            Assert.That(session.DraftRound, Is.EqualTo(draftRound));

            Assert.That(battle.TryDraftRelicAndRetry(tacticianStandard, out var retry), Is.True);
            Assert.That(session.DraftRound, Is.EqualTo(draftRound + 1));
            Assert.That(session.EquippedRelicIds, Is.EqualTo(originalRelics.Append(tacticianStandard)));
            Assert.That(battle.TryDraftRelicAndRetry(featherPin, out _), Is.False);
            Assert.That(retry.Match.Player.Cells, Is.EqualTo(formation));
            Assert.That(retry.Match.Player.Food, Is.EqualTo(food));
            Assert.That(Finish(retry).Victory, Is.True);
            Assert.That(retry.AllyHealthPercent, Is.EqualTo(standard.AllyHealthPercent));
            Assert.That(session.CurrentDraftChoices, Is.Not.Empty);
            int nextBossReward = session.CurrentDraftChoices[0].Id;
            Assert.That(battle.TryDraftRelicAndRetry(nextBossReward, out _), Is.False,
                "A resolved defeat cannot spend the new reward earned by the retry.");

            await session.SaveAsync();
            var reopened = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reopened.DraftRound, Is.EqualTo(draftRound + 1));
            Assert.That(reopened.EquippedRelicIds, Is.EqualTo(originalRelics.Append(tacticianStandard)));

            static TrunkDuelStageClearResult Finish(TrunkDuelCampaignBattle current)
            {
                Assert.That(current.Match.Ready(), Is.True);
                while (current.Match.Phase == DuelPhase.Fighting) current.Match.Step();
                return current.Complete();
            }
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

        [Test]
        public async Task CombatTelemetryTracksDamageKillsCritsSkillsAndPreservesReplaySerializationByteIdentity()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
            DuelRules layout = await DuelCatalog.LoadAsync();
            TrunkDuelCampaignBattle battle = session.StartBattle(1, layout);
            DuelSession match = battle.Match;

            Assert.That(match.Ready(), Is.True);
            int eventsObservedPerTick = 0;
            while (match.Phase == DuelPhase.Fighting)
            {
                match.Step();
                DuelSnapshot snapshot = match.Capture();
                eventsObservedPerTick += snapshot.LastTickEvents.Count;
            }

            Assert.That(eventsObservedPerTick, Is.GreaterThan(0));
            Assert.That(match.Fight.CombatEvents.Count, Is.EqualTo(eventsObservedPerTick));

            int allyDamageFromEvents = match.Fight.CombatEvents
                .Where(evt => match.Fight.Fighters.Any(f => f.Id == evt.AttackerId && f.Seat == 0))
                .Sum(evt => evt.Damage);
            int allyDamageFromFighters = match.Fight.Fighters.Where(f => f.Seat == 0).Sum(f => f.DamageDealt);
            int allyKillsFromFighters = match.Fight.Fighters.Where(f => f.Seat == 0).Sum(f => f.Kills);
            int allySkillsFromFighters = match.Fight.Fighters.Where(f => f.Seat == 0).Sum(f => f.SkillCasts);
            int deadEnemies = match.Fight.Fighters.Count(f => f.Seat == 1 && f.Health == 0);

            Assert.That(allyDamageFromFighters, Is.EqualTo(allyDamageFromEvents));
            Assert.That(allyDamageFromFighters, Is.GreaterThan(0));
            Assert.That(allyKillsFromFighters, Is.EqualTo(deadEnemies));
            Assert.That(match.Fight.CombatEvents.Count(evt => evt.IsKill), Is.EqualTo(match.Fight.Fighters.Sum(f => f.Kills)));
            Assert.That(match.Fight.CombatEvents.Count(evt => evt.IsSkill), Is.EqualTo(match.Fight.Fighters.Sum(f => f.SkillCasts)));
            Assert.That(match.Fight.CombatEvents.Count(evt => evt.IsCrit), Is.EqualTo(match.Fight.Fighters.Sum(f => f.CritCount)));
            Assert.That(allySkillsFromFighters, Is.GreaterThanOrEqualTo(0));

            TrunkDuelStageClearResult result = battle.Complete();
            Assert.That(result.Victory, Is.True);
            Assert.That(battle.Report, Is.Not.Null);
            Assert.That(battle.Report.AllyReports.Count, Is.EqualTo(battle.AlliesDeployed));
            Assert.That(battle.Report.Mvp, Is.Not.Null);
            Assert.That(battle.Report.Mvp.DamageDealt, Is.EqualTo(battle.Report.AllyReports.Max(r => r.DamageDealt)));
            Assert.That(battle.Report.Mvp.Dps, Is.GreaterThan(0d));
            Assert.That(battle.Report.Diagnosis, Is.Not.Empty);

            // Verify replay JSON serialization omits read-only telemetry fields and round-trips cleanly.
            DuelSnapshot finalSnapshot = match.Capture();
            string json = JsonConvert.SerializeObject(finalSnapshot);
            Assert.That(json, Does.Not.Contain("DamageDealt"));
            Assert.That(json, Does.Not.Contain("DamageTaken"));
            Assert.That(json, Does.Not.Contain("Kills"));
            Assert.That(json, Does.Not.Contain("CritCount"));
            Assert.That(json, Does.Not.Contain("SkillCasts"));
            Assert.That(json, Does.Not.Contain("LastTickEvents"));
            DuelSnapshot roundTripped = JsonConvert.DeserializeObject<DuelSnapshot>(json);
            Assert.That(JsonConvert.SerializeObject(roundTripped), Is.EqualTo(json));
            Assert.That(DuelReplay.Fingerprint(layout), Is.Not.Empty);

            // Verify FindMergeTargets identifies merge-compatible cells accurately.
            DuelBoard board = new DuelBoard(layout, 20261201u);
            board.TryPlaceStartingHero(0, layout.Heroes[0].Id, 1);
            board.TryPlaceStartingHero(1, layout.Heroes[0].Id, 1);
            board.TryPlaceStartingHero(2, layout.Heroes[1].Id, 1);
            Assert.That(board.FindMergeTargets(0), Is.EqualTo(new[] { 1 }));
            Assert.That(board.FindMergeTargets(2), Is.Empty);
        }

        [Test]
        public void PreviewRelicPowerDeltaMatchesActualEquippedDeckPowerWithoutMutatingSession()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
            Assert.That(session.HasPendingRelicDraft, Is.False);

            IReadOnlyList<TrunkDuelRelicSpec> choices = session.RollRelicDraftChoices(3);
            Assert.That(session.HasPendingRelicDraft, Is.True);
            Assert.That(choices.Count, Is.EqualTo(3));

            int baselinePower = session.ComputeActiveDeckPower();
            int predictedDelta = session.PreviewRelicPowerDelta(choices[0].Id);
            Assert.That(session.EquippedRelicIds, Is.Empty, "Preview must not mutate equipped relics.");
            Assert.That(session.ComputeActiveDeckPower(), Is.EqualTo(baselinePower));

            Assert.That(session.TryPickDraftRelic(choices[0].Id, out TrunkDuelRelicSpec picked), Is.True);
            Assert.That(session.HasPendingRelicDraft, Is.False);
            int actualDelta = session.ComputeActiveDeckPower() - baselinePower;
            Assert.That(actualDelta, Is.EqualTo(predictedDelta));
            Assert.That(TrunkDuelCampaignSession.FormatRelicStatPreview(picked), Is.Not.Empty);

            for (int i = 0; i < TrunkDuelExtendedCatalog.Relics.Count; i++)
            {
                string iconKey = TrunkDuelExtendedCatalog.GetRelicIconResourceKey(TrunkDuelExtendedCatalog.Relics[i]);
                Assert.That(iconKey, Does.StartWith("Art/Generated/Charms/"));
            }
        }

        [Test]
        public void StageCounterHintsCoverAllChaptersBossesAndEndlessFloors()
        {
            Assert.That(TrunkDuelExtendedCatalog.GetStageCounterHint(null), Is.Empty);

            var bossHints = new HashSet<string>(StringComparer.Ordinal);
            for (int stageNumber = 1; stageNumber <= TrunkDuelExtendedCatalog.CampaignStageCount; stageNumber++)
            {
                TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(stageNumber);
                string hint = TrunkDuelExtendedCatalog.GetStageCounterHint(stage);
                Assert.That(hint, Is.Not.Empty, "Stage " + stage.StageCode + " should have a tactical counter-hint.");
                Assert.That(hint, Does.Not.Contain("\n"), "Counter-hint must remain a single line.");
                if (stage.IsChapterBoss)
                {
                    bossHints.Add(hint);
                }
            }

            Assert.That(bossHints.Count, Is.EqualTo(TrunkDuelExtendedCatalog.CampaignChapterCount),
                "Each chapter boss should provide a distinct tactical counter-hint.");
            Assert.That(TrunkDuelExtendedCatalog.GetStageCounterHint(TrunkDuelExtendedCatalog.GetStage(4)), Does.Contain("Solar Bulwark"));
            Assert.That(TrunkDuelExtendedCatalog.GetStageCounterHint(TrunkDuelExtendedCatalog.GetStage(8)), Does.Contain("Heartwood"));
            Assert.That(TrunkDuelExtendedCatalog.GetStageCounterHint(TrunkDuelExtendedCatalog.GetStage(12)), Does.Contain("Overcharge"));
            Assert.That(TrunkDuelExtendedCatalog.GetStageCounterHint(TrunkDuelExtendedCatalog.GetStage(16)), Does.Contain("Rift Cataclysm"));

            for (int floor = TrunkDuelExtendedCatalog.EndlessStartFloor; floor <= TrunkDuelExtendedCatalog.EndlessStartFloor + 5; floor++)
            {
                TrunkDuelStageSpec endless = TrunkDuelExtendedCatalog.GetStage(floor);
                string hint = TrunkDuelExtendedCatalog.GetStageCounterHint(endless);
                Assert.That(hint, Is.Not.Empty);
                Assert.That(hint, Does.Not.Contain("\n"));
            }
        }

        [Test]
        public void SynergyRecommendationSuggestsHighestValueBreakpointSwapOrUnlock()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());

            // Fresh starter session: all 6 unlocked heroes are deployed, so recommend a locked hero unlock.
            string starterAdvice = session.EvaluateSynergyRecommendation(out int starterRecId);
            Assert.That(starterRecId, Is.GreaterThan(0));
            Assert.That(starterAdvice, Is.Not.Empty);
            Assert.That(starterAdvice, Does.Contain("Unlock"));

            // Unlock hero 103 (Caelum Dawnweaver, Dawnwatch Support) while keeping the starter deck.
            session.GrantShards(40);
            Assert.That(session.TryUnlockHero(103, out _), Is.True);
            string swapAdvice = session.EvaluateSynergyRecommendation(out int swapRecId);
            Assert.That(swapRecId, Is.EqualTo(103));
            Assert.That(swapAdvice, Does.Contain("Swap"));
            Assert.That(swapAdvice, Does.Contain("Caelum Dawnweaver"));
            Assert.That(swapAdvice, Does.Contain("Support (2)"));

            // Progress through Chapter 1 to unlock hero 104 (Aurelia Flare, Dawnwatch Arcanist) and test 5-hero deck -> Dawnwatch (4).
            for (int stage = 1; stage <= 4; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 25);
            }
            session.GrantShards(50);
            Assert.That(session.TryUnlockHero(104, out _), Is.True);
            Assert.That(session.TrySetActiveDeck(new[] { 101, 102, 103, 105, 106 }, out _), Is.True);
            string deployAdvice = session.EvaluateSynergyRecommendation(out int deployRecId);
            Assert.That(deployRecId, Is.EqualTo(104));
            Assert.That(deployAdvice, Does.Contain("Deploy"));
            Assert.That(deployAdvice, Does.Contain("Dawnwatch (4)"));

            // Fully optimized 6-hero deck (Dawnwatch 4 + Ironroot 2 + Vanguard 2 + Marksman 2): no single swap increases breakpoints.
            Assert.That(session.TrySetActiveDeck(new[] { 101, 102, 103, 104, 105, 106 }, out _), Is.True);
            string optimalAdvice = session.EvaluateSynergyRecommendation(out int optimalRecId);
            Assert.That(optimalRecId, Is.EqualTo(0));
            Assert.That(optimalAdvice, Is.Not.Empty);
        }

        [Test]
        public async Task AutoArrangeFormationMovesVanguardsFrontAndRangedRearWithoutLosingPieces()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
            DuelRules layout = await DuelCatalog.LoadAsync();
            TrunkDuelCampaignBattle battle = session.StartBattle(1, layout);
            DuelSession match = battle.Match;
            int columns = match.Rules.Columns;

            // Scramble formation: move a Vanguard to column 0 and a ranged hero to the frontmost column.
            int vanguardSlot = Enumerable.Range(0, match.Player.Cells.Count)
                .First(i => match.Player.Cells[i] != null &&
                            TrunkDuelExtendedCatalog.GetHero(match.Player.Cells[i].HeroId).HeroClass == TrunkDuelHeroClass.Vanguard);
            int rangedSlot = Enumerable.Range(0, match.Player.Cells.Count)
                .First(i => match.Player.Cells[i] != null &&
                            TrunkDuelExtendedCatalog.GetHero(match.Player.Cells[i].HeroId).HeroClass != TrunkDuelHeroClass.Vanguard);
            if (vanguardSlot != 0)
            {
                Assert.That(battle.TryReposition(vanguardSlot, 0), Is.True);
                if (rangedSlot == 0) rangedSlot = vanguardSlot;
            }
            int frontSlot = columns - 1;
            if (rangedSlot != frontSlot)
            {
                Assert.That(battle.TryReposition(rangedSlot, frontSlot), Is.True);
            }

            List<(int HeroId, int Stars, int Level)> beforePieces = match.Player.Cells
                .Where(p => p != null)
                .Select(p => (p.HeroId, p.Stars, p.Level))
                .OrderBy(p => p.HeroId)
                .ThenBy(p => p.Stars)
                .ThenBy(p => p.Level)
                .ToList();

            int moved = battle.AutoArrangeFormation();
            Assert.That(moved, Is.GreaterThan(0));

            List<(int HeroId, int Stars, int Level)> afterPieces = match.Player.Cells
                .Where(p => p != null)
                .Select(p => (p.HeroId, p.Stars, p.Level))
                .OrderBy(p => p.HeroId)
                .ThenBy(p => p.Stars)
                .ThenBy(p => p.Level)
                .ToList();
            Assert.That(afterPieces, Is.EqualTo(beforePieces), "AutoArrange must preserve every piece, star, and level identically.");

            int minVanguardX = int.MaxValue;
            int maxRangedX = int.MinValue;
            for (int slot = 0; slot < match.Player.Cells.Count; slot++)
            {
                DuelPiece piece = match.Player.Cells[slot];
                if (piece == null) continue;
                int x = slot % columns;
                if (TrunkDuelExtendedCatalog.GetHero(piece.HeroId).HeroClass == TrunkDuelHeroClass.Vanguard)
                {
                    if (x < minVanguardX) minVanguardX = x;
                }
                else
                {
                    if (x > maxRangedX) maxRangedX = x;
                }
            }

            Assert.That(minVanguardX, Is.EqualTo(columns - 1), "Vanguards should occupy the frontmost column.");
            Assert.That(maxRangedX, Is.LessThan(minVanguardX), "Ranged heroes should occupy rear columns behind Vanguards.");

            // Idempotency: invoking AutoArrange a second time returns 0.
            Assert.That(battle.AutoArrangeFormation(), Is.EqualTo(0));

            // Outside Preparing phase, AutoArrange is a no-op returning 0.
            Assert.That(match.Ready(), Is.True);
            Assert.That(battle.AutoArrangeFormation(), Is.EqualTo(0));
        }

        [Test]
        public async Task EndlessStreakAndMilestoneProgressPersistAndLoadLegacySavesCleanly()
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(session.CurrentWinStreak, Is.Zero);
            Assert.That(session.BestWinStreak, Is.Zero);

            TrunkDuelEndlessMilestone initialMilestone = session.GetNextEndlessMilestone();
            Assert.That(initialMilestone.TargetEndlessFloors, Is.EqualTo(5));
            Assert.That(initialMilestone.TargetStageNumber, Is.EqualTo(21));
            Assert.That(initialMilestone.CurrentEndlessFloors, Is.EqualTo(0));
            Assert.That(initialMilestone.Progress, Is.EqualTo(0f));

            // Clear all 16 campaign stages (16 consecutive wins).
            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 28);
            }
            Assert.That(session.CurrentWinStreak, Is.EqualTo(16));
            Assert.That(session.BestWinStreak, Is.EqualTo(16));

            // Defeat resets CurrentWinStreak while preserving BestWinStreak.
            session.RecordStageOutcome(17, victory: false, remainingLife: 0, battleDurationSeconds: 40);
            Assert.That(session.CurrentWinStreak, Is.Zero);
            Assert.That(session.BestWinStreak, Is.EqualTo(16));

            // Clear Endless floors 17..19 (3 Endless floors cleared -> 3/5 toward Floor 5 milestone E-21).
            for (int floor = 17; floor <= 19; floor++)
            {
                session.RecordStageOutcome(floor, victory: true, remainingLife: 3, battleDurationSeconds: 35);
            }
            Assert.That(session.CurrentWinStreak, Is.EqualTo(3));
            Assert.That(session.BestWinStreak, Is.EqualTo(16));

            TrunkDuelEndlessMilestone midMilestone = session.GetNextEndlessMilestone();
            Assert.That(midMilestone.TargetEndlessFloors, Is.EqualTo(5));
            Assert.That(midMilestone.CurrentEndlessFloors, Is.EqualTo(3));
            Assert.That(midMilestone.RemainingFloors, Is.EqualTo(2));
            Assert.That(midMilestone.Progress, Is.EqualTo(0.6f).Within(0.001f));

            // Clear floors 20..21 (5 Endless floors cleared -> advances to Floor 10 milestone E-26).
            session.RecordStageOutcome(20, victory: true, remainingLife: 3, battleDurationSeconds: 35);
            session.RecordStageOutcome(21, victory: true, remainingLife: 3, battleDurationSeconds: 35);
            TrunkDuelEndlessMilestone nextMilestone = session.GetNextEndlessMilestone();
            Assert.That(nextMilestone.TargetEndlessFloors, Is.EqualTo(10));
            Assert.That(nextMilestone.TargetStageNumber, Is.EqualTo(26));
            Assert.That(nextMilestone.CurrentEndlessFloors, Is.EqualTo(5));
            Assert.That(nextMilestone.Progress, Is.EqualTo(0.5f).Within(0.001f));

            // Persist and verify streak + milestone survive save/load.
            await session.SaveAsync();
            TrunkDuelCampaignSession reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.CurrentWinStreak, Is.EqualTo(5));
            Assert.That(reloaded.BestWinStreak, Is.EqualTo(16));
            Assert.That(reloaded.GetNextEndlessMilestone().TargetEndlessFloors, Is.EqualTo(10));

            // Backward compatibility: load a legacy schema-v1 save payload that omits streak fields.
            string legacyDir = Path.Combine(tempDirectory, "legacy");
            var legacyService = new VersionedSaveService<LegacyCampaignSavePayload>(
                legacyDir,
                new AwithGameFrame.Foundation.DataPersistence.JsonSerializer(),
                TrunkDuelCampaignSession.CurrentSchemaVersion,
                migrations: null,
                maxSlots: 4);
            var legacyData = new LegacyCampaignSavePayload
            {
                SchemaVersion = TrunkDuelCampaignSession.CurrentSchemaVersion,
                HighestUnlockedStage = 5,
                HighestClearedStage = 4,
                HighestEndlessFloor = 0,
                Shards = 42,
                StageBestStars = new Dictionary<int, int> { { 1, 3 }, { 2, 3 }, { 3, 3 }, { 4, 3 } },
                UnlockedHeroIds = new List<int>(TrunkDuelExtendedCatalog.GetStarterHeroIds()),
                HeroStarLevels = new Dictionary<int, int> { { 101, 2 } },
                ActiveDeckHeroIds = new List<int>(TrunkDuelExtendedCatalog.GetStarterHeroIds()),
                OwnedRelicIds = new List<int> { 201 },
                EquippedRelicIds = new List<int> { 201 },
                DraftSeed = 20261218u,
                DraftRound = 1
            };
            await legacyService.SaveAsync(TrunkDuelCampaignSession.DefaultSaveSlot, legacyData, "Legacy v1");

            TrunkDuelCampaignSession loadedLegacy = await TrunkDuelCampaignSession.LoadOrCreateAsync(legacyDir);
            Assert.That(loadedLegacy.HighestClearedStage, Is.EqualTo(4));
            Assert.That(loadedLegacy.Shards, Is.EqualTo(42));
            Assert.That(loadedLegacy.CurrentWinStreak, Is.Zero);
            Assert.That(loadedLegacy.BestWinStreak, Is.Zero);
            Assert.That(loadedLegacy.GetNextEndlessMilestone().TargetEndlessFloors, Is.EqualTo(5));
        }

        [Test]
        public void TryApplyBestSynergyDeckBuildsValidSixHeroSquadAndHonorsPreferredFaction()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());

            // Shrink active deck to 2 heroes first, then auto-build from starter 6 unlocked heroes.
            Assert.That(session.TrySetActiveDeck(new[] { 101, 102 }, out _), Is.True);
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(2));

            Assert.That(session.TryApplyBestSynergyDeck(null, out string starterSummary), Is.True);
            Assert.That(starterSummary, Does.Contain("Applied 6-hero squad"));
            Assert.That(starterSummary, Does.Contain("Power"));
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.Distinct().Count(), Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.All(session.IsHeroUnlocked), Is.True);
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4));

            // Clear all 16 stages and unlock the full 16-hero roster.
            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 28);
            }

            session.GrantShards(400);
            foreach (TrunkDuelHeroSpec hero in TrunkDuelExtendedCatalog.Heroes)
            {
                if (!session.IsHeroUnlocked(hero.Id))
                {
                    Assert.That(session.TryUnlockHero(hero.Id, out string unlockReason), Is.True, unlockReason);
                }
            }

            // Unconstrained auto-build picks a valid 6-hero unlocked squad with >= 4 active synergies including a 4-piece tier.
            Assert.That(session.TryApplyBestSynergyDeck(null, out string fullSummary), Is.True);
            Assert.That(fullSummary, Does.Contain("Applied 6-hero squad"));
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.Distinct().Count(), Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.All(session.IsHeroUnlocked), Is.True);
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Any(s => s.ActiveTier.RequiredCount == 4), Is.True,
                "Auto-build must prioritize 4-piece synergy breakpoints over 2-piece-only builds.");

            // Honoring preferredFaction = Stormspire builds a Stormspire (4) 6-hero squad with >= 4 active synergies.
            Assert.That(session.TryApplyBestSynergyDeck(TrunkDuelFaction.Stormspire, out string stormSummary), Is.True);
            Assert.That(stormSummary, Does.Contain("Applied 6-hero squad"));
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveDeckHeroIds.All(session.IsHeroUnlocked), Is.True);
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(session.ActiveSynergies.FactionCounts[TrunkDuelFaction.Stormspire], Is.EqualTo(4));
            Assert.That(
                session.ActiveSynergies.TriggeredSynergies.Any(
                    s => s.Definition.Faction == TrunkDuelFaction.Stormspire && s.ActiveTier.RequiredCount == 4),
                Is.True);

            // Honoring preferredFaction = Voidlantern builds a Voidlantern (4) 6-hero squad with >= 4 active synergies.
            Assert.That(session.TryApplyBestSynergyDeck(TrunkDuelFaction.Voidlantern, out string voidSummary), Is.True);
            Assert.That(voidSummary, Does.Contain("Applied 6-hero squad"));
            Assert.That(session.ActiveDeckHeroIds.Count, Is.EqualTo(6));
            Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(session.ActiveSynergies.FactionCounts[TrunkDuelFaction.Voidlantern], Is.EqualTo(4));
            Assert.That(
                session.ActiveSynergies.TriggeredSynergies.Any(
                    s => s.Definition.Faction == TrunkDuelFaction.Voidlantern && s.ActiveTier.RequiredCount == 4),
                Is.True);
        }

        [Test]
        public async Task FormatStarChecklistReportsPassedAndMissedThreeStarConditions()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
            DuelRules layout = await DuelCatalog.LoadAsync();

            TrunkDuelCampaignBattle victoryBattle = session.StartBattle(1, layout);
            Assert.That(victoryBattle.FormatStarChecklist(), Is.Empty, "Checklist is empty before battle completion.");
            Assert.That(victoryBattle.Match.Ready(), Is.True);
            while (victoryBattle.Match.Phase == DuelPhase.Fighting)
            {
                victoryBattle.Match.Step();
            }

            TrunkDuelStageClearResult victoryResult = victoryBattle.Complete();
            Assert.That(victoryResult.Victory, Is.True);
            string victoryChecklist = victoryBattle.FormatStarChecklist();
            string expectedHpToken = victoryBattle.AllyHealthPercent >= 60 ? "[OK] Squad HP >= 60%" : "[X] Squad HP >= 60%";
            string expectedTimeToken = victoryResult.BattleDurationSeconds <= victoryBattle.Stage.ThreeStarMaxDurationSeconds
                ? $"[OK] Time <= {victoryBattle.Stage.ThreeStarMaxDurationSeconds}s"
                : $"[X] Time <= {victoryBattle.Stage.ThreeStarMaxDurationSeconds}s";
            Assert.That(victoryChecklist, Is.EqualTo($"[OK] Victory  |  {expectedHpToken}  |  {expectedTimeToken}"));

            // Selling the entire formation causes defeat and marks all 3-star conditions missed.
            TrunkDuelCampaignBattle defeatBattle = session.StartBattle(1, layout);
            for (int slot = 0; slot < defeatBattle.Match.Player.Cells.Count; slot++)
            {
                defeatBattle.Match.TrySell(slot);
            }

            Assert.That(defeatBattle.Match.Ready(), Is.True);
            TrunkDuelStageClearResult defeatResult = defeatBattle.Complete();
            Assert.That(defeatResult.Victory, Is.False);
            Assert.That(
                defeatBattle.FormatStarChecklist(),
                Is.EqualTo($"[X] Victory  |  [X] Squad HP >= 60%  |  [X] Time <= {defeatBattle.Stage.ThreeStarMaxDurationSeconds}s"));
        }

        [Test]
        public void LateCampaignStagesEscalateMonotonicallyWhileStagesOneThroughTenRemainUnchanged()
        {
            float[] expectedEarlyMultipliers =
            {
                0.80f, 0.90f, 1.00f, 1.12f,
                1.15f, 1.22f, 1.30f, 1.40f,
                1.42f, 1.48f
            };
            for (int i = 0; i < expectedEarlyMultipliers.Length; i++)
            {
                TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(i + 1);
                Assert.That(stage.EnemyPowerMultiplier, Is.EqualTo(expectedEarlyMultipliers[i]).Within(0.0001f),
                    "Stages 1-10 EnemyPowerMultiplier must remain unchanged.");
            }

            float[] expectedLateMultipliers =
            {
                1.68f, 1.80f,
                1.84f, 1.94f, 2.04f, 2.19f
            };
            for (int i = 0; i < expectedLateMultipliers.Length; i++)
            {
                int stageNumber = 11 + i;
                TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(stageNumber);
                Assert.That(stage.EnemyPowerMultiplier, Is.EqualTo(expectedLateMultipliers[i]).Within(0.0001f),
                    "Stage " + stage.StageCode + " should use escalated Chapter 3-4 tactical scaling.");
            }

            float previous = 0f;
            for (int stageNumber = 1; stageNumber <= TrunkDuelExtendedCatalog.CampaignStageCount; stageNumber++)
            {
                TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(stageNumber);
                Assert.That(stage.EnemyPowerMultiplier, Is.GreaterThan(previous),
                    "Campaign EnemyPowerMultiplier must scale strictly monotonically at stage " + stage.StageCode + ".");
                previous = stage.EnemyPowerMultiplier;
            }
        }

        [Test]
        public async Task EndlessFloorSeventeenPlusLiveBattlesAndEveryFifthAscensionBossGrantBonusGoldAndPersist()
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            DuelRules layout = await DuelCatalog.LoadAsync();

            // Verify Ascension Boss floor cadence (every 5th Endless floor: 20, 25, 30...).
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(16), Is.False);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(17), Is.False);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(19), Is.False);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(20), Is.True);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(21), Is.False);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(25), Is.True);
            Assert.That(TrunkDuelCampaignSession.IsEndlessAscensionBossFloor(30), Is.True);

            Assert.That(TrunkDuelCampaignSession.GetAscensionBossBonusGold(17), Is.Zero);
            Assert.That(TrunkDuelCampaignSession.GetAscensionBossBonusGold(20), Is.EqualTo(50));
            Assert.That(TrunkDuelCampaignSession.GetAscensionBossBonusGold(25), Is.EqualTo(75));
            Assert.That(TrunkDuelCampaignSession.GetAscensionBossBonusGold(30), Is.EqualTo(100));

            // Clear Chapters 1-4 to unlock Endless Floor 17+.
            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                TrunkDuelStageClearResult clear = session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 28);
                Assert.That(clear.IsAscensionBoss, Is.False);
                Assert.That(clear.BonusGoldGranted, Is.Zero);
            }

            Assert.That(session.IsEndlessUnlocked, Is.True);
            Assert.That(session.IsStageUnlocked(17), Is.True);
            Assert.That(session.Gold, Is.Zero);

            // Launch and complete a live Endless Floor 17 battle cleanly.
            TrunkDuelCampaignBattle liveFloor17 = session.StartBattle(17, layout);
            Assert.That(liveFloor17.Stage.IsEndless, Is.True);
            Assert.That(liveFloor17.IsAscensionBoss, Is.False);
            Assert.That(liveFloor17.IsBossBattle, Is.False);
            Assert.That(TrunkDuelCampaignBattle.DescribeBossMechanic(liveFloor17.Stage), Is.Empty);
            Assert.That(liveFloor17.Match.Ready(), Is.True);
            while (liveFloor17.Match.Phase == DuelPhase.Fighting)
            {
                liveFloor17.Match.Step();
            }

            TrunkDuelStageClearResult liveFloor17Result = liveFloor17.Complete();
            Assert.That(liveFloor17Result.Stage.StageNumber, Is.EqualTo(17));
            Assert.That(liveFloor17Result.IsAscensionBoss, Is.False);
            Assert.That(liveFloor17Result.BonusGoldGranted, Is.Zero);

            // Progress through Floors 17..19 (non-boss Endless floors).
            for (int floor = 17; floor <= 19; floor++)
            {
                TrunkDuelStageClearResult r = session.RecordStageOutcome(floor, victory: true, remainingLife: 3, battleDurationSeconds: 32);
                Assert.That(r.IsAscensionBoss, Is.False);
                Assert.That(r.BonusGoldGranted, Is.Zero);
            }

            Assert.That(session.Gold, Is.Zero);
            Assert.That(session.IsStageUnlocked(20), Is.True);

            // Launch a live Endless Floor 20 Ascension Boss battle and verify boss flags & rule text.
            TrunkDuelCampaignBattle liveFloor20 = session.StartBattle(20, layout);
            Assert.That(liveFloor20.Stage.IsEndless, Is.True);
            Assert.That(liveFloor20.IsAscensionBoss, Is.True);
            Assert.That(liveFloor20.IsBossBattle, Is.True);
            Assert.That(TrunkDuelCampaignBattle.DescribeBossMechanic(liveFloor20.Stage), Is.Not.Empty);

            // Completing Floor 20 grants first-clear Ascension Boss bonus gold (+50).
            TrunkDuelStageClearResult floor20First = session.RecordStageOutcome(20, victory: true, remainingLife: 3, battleDurationSeconds: 36);
            Assert.That(floor20First.IsAscensionBoss, Is.True);
            Assert.That(floor20First.BonusGoldGranted, Is.EqualTo(50));
            Assert.That(session.Gold, Is.EqualTo(50));
            Assert.That(session.HighestEndlessFloor, Is.EqualTo(20));

            // Repeat clear on Floor 20 grants reduced repeat bonus gold (+25).
            TrunkDuelStageClearResult floor20Repeat = session.RecordStageOutcome(20, victory: true, remainingLife: 3, battleDurationSeconds: 34);
            Assert.That(floor20Repeat.IsAscensionBoss, Is.True);
            Assert.That(floor20Repeat.BonusGoldGranted, Is.EqualTo(25));
            Assert.That(session.Gold, Is.EqualTo(75));

            // Push to Floor 25 Ascension Boss (+75 first-clear bonus gold -> 150 total).
            for (int floor = 21; floor <= 24; floor++)
            {
                TrunkDuelStageClearResult r = session.RecordStageOutcome(floor, victory: true, remainingLife: 3, battleDurationSeconds: 34);
                Assert.That(r.IsAscensionBoss, Is.False);
                Assert.That(r.BonusGoldGranted, Is.Zero);
            }

            TrunkDuelStageClearResult floor25 = session.RecordStageOutcome(25, victory: true, remainingLife: 3, battleDurationSeconds: 38);
            Assert.That(floor25.IsAscensionBoss, Is.True);
            Assert.That(floor25.BonusGoldGranted, Is.EqualTo(75));
            Assert.That(session.Gold, Is.EqualTo(150));

            // Persist and reload Gold + HighestEndlessFloor.
            await session.SaveAsync();
            TrunkDuelCampaignSession reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.Gold, Is.EqualTo(150));
            Assert.That(reloaded.HighestEndlessFloor, Is.EqualTo(25));
        }

        [Test]
        public async Task NextStageChainingAdvancesAcrossChaptersAndIntoEndlessAfterVictoryOnly()
        {
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
            DuelRules layout = await DuelCatalog.LoadAsync();

            // Stage 2 is locked before clearing Stage 1.
            Assert.That(session.TryGetNextStage(1, out _), Is.False);
            Assert.That(TrunkDuelCampaignSession.FormatNextStageLabel(null), Is.Empty);

            // Live Stage 1 battle does not offer next stage before completion.
            TrunkDuelCampaignBattle battle1 = session.StartBattle(1, layout);
            Assert.That(battle1.TryGetNextStage(out _), Is.False);
            Assert.That(battle1.Match.Ready(), Is.True);
            while (battle1.Match.Phase == DuelPhase.Fighting)
            {
                battle1.Match.Step();
            }

            Assert.That(battle1.Complete().Victory, Is.True);
            Assert.That(battle1.TryGetNextStage(out TrunkDuelStageSpec nextFrom1), Is.True);
            Assert.That(nextFrom1.StageNumber, Is.EqualTo(2));
            Assert.That(TrunkDuelCampaignSession.FormatNextStageLabel(nextFrom1), Is.EqualTo("Next: Ch.1-2"));

            // Defeat on Stage 2 must NOT offer Next Stage on the battle instance.
            TrunkDuelCampaignBattle defeatStage2 = session.StartBattle(2, layout);
            for (int slot = 0; slot < defeatStage2.Match.Player.Cells.Count; slot++)
            {
                defeatStage2.Match.TrySell(slot);
            }

            Assert.That(defeatStage2.Match.Ready(), Is.True);
            Assert.That(defeatStage2.Complete().Victory, Is.False);
            Assert.That(defeatStage2.TryGetNextStage(out _), Is.False);

            // Chapter boundary chaining: clearing Stage 4 (1-4) chains to Stage 5 (Ch.2-1).
            for (int stage = 2; stage <= 4; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 26);
            }

            Assert.That(session.TryGetNextStage(4, out TrunkDuelStageSpec nextChapter), Is.True);
            Assert.That(nextChapter.StageNumber, Is.EqualTo(5));
            Assert.That(nextChapter.StageCode, Is.EqualTo("2-1"));
            Assert.That(TrunkDuelCampaignSession.FormatNextStageLabel(nextChapter), Is.EqualTo("Next: Ch.2-1"));

            // Finale -> Endless chaining: clearing Stage 16 (4-4) chains seamlessly to Endless Floor 17.
            for (int stage = 5; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 28);
            }

            Assert.That(session.TryGetNextStage(16, out TrunkDuelStageSpec endless17), Is.True);
            Assert.That(endless17.StageNumber, Is.EqualTo(17));
            Assert.That(endless17.IsEndless, Is.True);
            Assert.That(TrunkDuelCampaignSession.FormatNextStageLabel(endless17), Is.EqualTo("Next: Endless F17"));

            // Endless floor-to-floor chaining into Ascension Boss Floor 20.
            for (int floor = 17; floor <= 19; floor++)
            {
                session.RecordStageOutcome(floor, victory: true, remainingLife: 3, battleDurationSeconds: 32);
            }

            Assert.That(session.TryGetNextStage(19, out TrunkDuelStageSpec endless20), Is.True);
            Assert.That(endless20.StageNumber, Is.EqualTo(20));
            Assert.That(TrunkDuelCampaignSession.IsAscensionBossStage(endless20), Is.True);
            Assert.That(TrunkDuelCampaignSession.FormatNextStageLabel(endless20), Is.EqualTo("Next: Endless F20"));
        }

        [Test]
        public async Task HasPendingRelicDraftLifecycleAndEndlessAscensionBossRelicGoldFlow()
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            DuelRules layout = await DuelCatalog.LoadAsync();

            // Fresh session has no pending relic draft and zero gold.
            Assert.That(session.HasPendingRelicDraft, Is.False);
            Assert.That(session.CurrentDraftChoices, Is.Empty);
            Assert.That(session.Gold, Is.Zero);

            // Clearing non-boss stages 1..3 keeps HasPendingRelicDraft false.
            for (int stage = 1; stage <= 3; stage++)
            {
                TrunkDuelStageClearResult clear = session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 26);
                Assert.That(clear.Victory, Is.True);
                Assert.That(session.HasPendingRelicDraft, Is.False);
                Assert.That(session.CurrentDraftChoices, Is.Empty);
            }

            // Defeat on Chapter 1 Boss (Stage 4) does not open a pending relic draft.
            TrunkDuelStageClearResult bossDefeat = session.RecordStageOutcome(4, victory: false, remainingLife: 0, battleDurationSeconds: 40);
            Assert.That(bossDefeat.Victory, Is.False);
            Assert.That(session.HasPendingRelicDraft, Is.False);

            // Live Chapter 1 Boss victory opens a 3-choice relic draft and exposes it on both session and battle.
            TrunkDuelCampaignBattle bossBattle = session.StartBattle(4, layout);
            Assert.That(bossBattle.IsBossBattle, Is.True);
            Assert.That(bossBattle.HasPendingRelicDraft, Is.False);
            Assert.That(bossBattle.PendingRelicDraftCount, Is.Zero);
            Assert.That(bossBattle.Match.TrySummon(), Is.True);
            Assert.That(bossBattle.Match.TrySummon(), Is.True);
            Assert.That(bossBattle.Match.Ready(), Is.True);
            while (bossBattle.Match.Phase == DuelPhase.Fighting)
            {
                bossBattle.Match.Step();
            }

            TrunkDuelStageClearResult bossVictory = bossBattle.Complete();
            Assert.That(bossVictory.Victory, Is.True);
            Assert.That(session.HasPendingRelicDraft, Is.True);
            Assert.That(session.CurrentDraftChoices.Count, Is.EqualTo(3));
            Assert.That(bossBattle.HasPendingRelicDraft, Is.True);
            Assert.That(bossBattle.PendingRelicDraftCount, Is.EqualTo(3));

            // Selecting a drafted relic equips it and clears HasPendingRelicDraft back to false.
            TrunkDuelRelicSpec bossRelic;
            Assert.That(session.TryPickDraftRelic(session.CurrentDraftChoices[0].Id, out bossRelic), Is.True);
            Assert.That(bossRelic, Is.Not.Null);
            Assert.That(session.HasPendingRelicDraft, Is.False);
            Assert.That(session.CurrentDraftChoices, Is.Empty);
            Assert.That(bossBattle.HasPendingRelicDraft, Is.False);
            Assert.That(bossBattle.PendingRelicDraftCount, Is.Zero);
            Assert.That(session.EquippedRelicIds, Contains.Item(bossRelic.Id));

            // Progress through Chapters 2-4 and Endless Floors 17..19, claiming each draft so HasPendingRelicDraft resets.
            for (int stage = 5; stage <= 19; stage++)
            {
                TrunkDuelStageClearResult clear = session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 30);
                Assert.That(clear.Victory, Is.True);
                if (session.HasPendingRelicDraft)
                {
                    TrunkDuelRelicSpec picked;
                    Assert.That(session.TryPickDraftRelic(session.CurrentDraftChoices[0].Id, out picked), Is.True);
                    Assert.That(picked, Is.Not.Null);
                    Assert.That(session.HasPendingRelicDraft, Is.False);
                }
            }

            Assert.That(session.IsStageUnlocked(20), Is.True);
            Assert.That(session.HasPendingRelicDraft, Is.False);
            Assert.That(session.Gold, Is.Zero);

            // Defeat on Endless Ascension Boss Floor 20 grants neither gold nor a relic draft.
            TrunkDuelStageClearResult floor20Defeat = session.RecordStageOutcome(20, victory: false, remainingLife: 0, battleDurationSeconds: 45);
            Assert.That(floor20Defeat.Victory, Is.False);
            Assert.That(floor20Defeat.IsAscensionBoss, Is.True);
            Assert.That(floor20Defeat.BonusGoldGranted, Is.Zero);
            Assert.That(session.Gold, Is.Zero);
            Assert.That(session.HasPendingRelicDraft, Is.False);

            // Victory on Endless Ascension Boss Floor 20 grants +50 Gold AND a 3-choice Relic Draft.
            TrunkDuelStageClearResult floor20Victory = session.RecordStageOutcome(20, victory: true, remainingLife: 3, battleDurationSeconds: 35);
            Assert.That(floor20Victory.Victory, Is.True);
            Assert.That(floor20Victory.IsAscensionBoss, Is.True);
            Assert.That(floor20Victory.BonusGoldGranted, Is.EqualTo(50));
            Assert.That(session.Gold, Is.EqualTo(50));
            Assert.That(session.HasPendingRelicDraft, Is.True);
            Assert.That(session.CurrentDraftChoices.Count, Is.EqualTo(3));

            TrunkDuelRelicSpec ascensionRelic;
            Assert.That(session.TryPickDraftRelic(session.CurrentDraftChoices[0].Id, out ascensionRelic), Is.True);
            Assert.That(ascensionRelic, Is.Not.Null);
            Assert.That(session.HasPendingRelicDraft, Is.False);
            Assert.That(session.CurrentDraftChoices, Is.Empty);
            Assert.That(session.EquippedRelicIds, Contains.Item(ascensionRelic.Id));
            Assert.That(session.Gold, Is.EqualTo(50));

            await session.SaveAsync();
            TrunkDuelCampaignSession reloaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(tempDirectory);
            Assert.That(reloaded.Gold, Is.EqualTo(50));
            Assert.That(reloaded.EquippedRelicIds, Contains.Item(bossRelic.Id));
            Assert.That(reloaded.EquippedRelicIds, Contains.Item(ascensionRelic.Id));
            Assert.That(reloaded.HasPendingRelicDraft, Is.False);
        }

        [Test]
        public async Task LateCampaignStagesSupportMultipleDistinctFactionArchetypes()
        {
            DuelRules layout = await DuelCatalog.LoadAsync();

            // Two completely disjoint 4-hero archetypes (zero hero overlap, zero faction overlap):
            // Archetype A: Dawnwatch + Ironroot Vanguard/Marksman bastion (101, 102, 105, 106)
            // Archetype B: Stormspire + Voidlantern Vanguard/Arcanist burst (109, 111, 113, 115)
            int[][] archetypes =
            {
                new[] { 101, 102, 105, 106 },
                new[] { 109, 111, 113, 115 }
            };

            Assert.That(archetypes[0].Intersect(archetypes[1]).Count(), Is.Zero,
                "Archetypes must have zero overlapping heroes to prove late-game roster diversity.");

            foreach (int[] deck in archetypes)
            {
                TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory(SeedForTests());
                for (int stage = 1; stage < 14; stage++)
                {
                    session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 18);
                    if (session.HasPendingRelicDraft && session.CurrentDraftChoices.Count > 0)
                    {
                        TrunkDuelRelicSpec best = session.CurrentDraftChoices
                            .OrderByDescending(c => session.PreviewRelicPowerDelta(c.Id))
                            .First();
                        Assert.That(session.TryPickDraftRelic(best.Id, out _), Is.True);
                    }
                }

                session.GrantShards(200);
                foreach (int heroId in deck)
                {
                    if (!session.IsHeroUnlocked(heroId))
                        Assert.That(session.TryUnlockHero(heroId, out _), Is.True);
                    Assert.That(session.TryPromoteHeroStar(heroId, shardCost: 20), Is.True);
                }

                Assert.That(session.TrySetActiveDeck(deck, out string deckError), Is.True, deckError);
                Assert.That(session.ActiveSynergies.TriggeredSynergies.Count, Is.GreaterThanOrEqualTo(4),
                    "Each 2+2 archetype must trigger at least 4 distinct synergies.");

                foreach (int targetStage in new[] { 12, 14 })
                {
                    TrunkDuelCampaignBattle battle = session.StartBattle(targetStage, layout);
                    for (int step = 0; step < 8 && battle.Match.Phase == DuelPhase.Preparing; step++)
                    {
                        if (!TryMergeFirstPair(battle.Match) && !battle.Match.TrySummon())
                            break;
                    }
                    battle.AutoArrangeFormation();
                    Assert.That(battle.Match.Ready(), Is.True);
                    int ticks = 0;
                    while (battle.Match.Phase == DuelPhase.Fighting && ticks < 1200)
                    {
                        battle.Match.Step();
                        ticks++;
                    }
                    TrunkDuelStageClearResult clear = battle.Complete();
                    Assert.That(clear.Victory, Is.True,
                        $"Archetype [{string.Join(",", deck)}] should be able to clear late-game stage {targetStage} (diagnosis: {battle.Report?.Diagnosis}).");
                }
            }

            static bool TryMergeFirstPair(DuelSession match)
            {
                for (int i = 0; i < match.Player.Cells.Count; i++)
                {
                    if (match.Player.Cells[i] == null) continue;
                    IReadOnlyList<int> targets = match.Player.FindMergeTargets(i);
                    if (targets.Count > 0 && match.TryMerge(i, targets[0]))
                        return true;
                }
                return false;
            }
        }

        private sealed class LegacyCampaignSavePayload
        {
            public int SchemaVersion { get; set; }
            public int HighestUnlockedStage { get; set; }
            public int HighestClearedStage { get; set; }
            public int HighestEndlessFloor { get; set; }
            public int Shards { get; set; }
            public Dictionary<int, int> StageBestStars { get; set; }
            public List<int> UnlockedHeroIds { get; set; }
            public Dictionary<int, int> HeroStarLevels { get; set; }
            public List<int> ActiveDeckHeroIds { get; set; }
            public List<int> OwnedRelicIds { get; set; }
            public List<int> EquippedRelicIds { get; set; }
            public uint DraftSeed { get; set; }
            public int DraftRound { get; set; }
        }

        private static uint SeedForTests()
        {
            return 20261218u;
        }
    }
}

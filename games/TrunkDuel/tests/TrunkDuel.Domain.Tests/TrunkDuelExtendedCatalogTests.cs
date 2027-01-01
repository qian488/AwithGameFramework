using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Domain.Tests
{
    [TestFixture]
    public sealed class TrunkDuelExtendedCatalogTests
    {
        [Test]
        public void HeroCatalogHasSixteenDistinctHeroesAcrossFourFactionsAndFourClasses()
        {
            IReadOnlyList<TrunkDuelHeroSpec> heroes = TrunkDuelExtendedCatalog.Heroes;
            Assert.That(heroes.Count, Is.EqualTo(16));
            Assert.That(heroes.Select(h => h.Id).Distinct().Count(), Is.EqualTo(16));
            Assert.That(heroes.Select(h => h.Key).Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(16));
            Assert.That(TrunkDuelExtendedCatalog.GetStarterHeroIds().Count, Is.EqualTo(6));

            foreach (TrunkDuelFaction faction in Enum.GetValues(typeof(TrunkDuelFaction)))
            {
                TrunkDuelHeroSpec[] inFaction = heroes.Where(h => h.Faction == faction).ToArray();
                Assert.That(inFaction.Length, Is.EqualTo(4), "Each faction must contain 4 heroes.");
                Assert.That(inFaction.Select(h => h.HeroClass).Distinct().Count(), Is.EqualTo(4),
                    "Each faction must cover all 4 classes.");
            }

            foreach (TrunkDuelHeroClass heroClass in Enum.GetValues(typeof(TrunkDuelHeroClass)))
            {
                Assert.That(heroes.Count(h => h.HeroClass == heroClass), Is.EqualTo(4),
                    "Each class must contain 4 heroes.");
            }

            foreach (TrunkDuelHeroSpec hero in heroes)
            {
                Assert.That(hero.PortraitResourceKey, Is.EqualTo("Art/Generated/Heroes/" + hero.Key));
                Assert.That(hero.BaseHealth, Is.GreaterThan(0));
                Assert.That(hero.BaseDamage, Is.GreaterThan(0));
                Assert.That(hero.BaseRange, Is.GreaterThan(0));
                Assert.That(hero.BaseAttackSpeed, Is.GreaterThan(0f));
                Assert.That(hero.ActiveSkill, Is.Not.Null);
                Assert.That(hero.GetStarMultiplier(1), Is.EqualTo(1f));
                Assert.That(hero.GetStarMultiplier(2), Is.GreaterThan(1.5f));
                Assert.That(hero.GetStarMultiplier(3), Is.GreaterThan(hero.GetStarMultiplier(2)));

                DuelHero legacy = hero.ToLegacyDuelHero(starLevel: 2);
                Assert.That(legacy.Id, Is.EqualTo(hero.Id));
                Assert.That(legacy.Health, Is.GreaterThan(hero.BaseHealth));
                Assert.That(legacy.Damage, Is.GreaterThan(hero.BaseDamage));
            }
        }

        [Test]
        public void SynergyEngineEvaluatesTwoAndFourPieceTiersAndDeduplicatesBoardHeroes()
        {
            TrunkDuelSynergyEvaluation empty = TrunkDuelExtendedCatalog.EvaluateSynergies(Array.Empty<int>());
            Assert.That(empty.TriggeredSynergies, Is.Empty);
            Assert.That(empty.CombinedStatBonuses, Is.Empty);
            Assert.That(empty.BattleStartStatuses, Is.Empty);

            // Duplicate hero IDs must only count once toward synergy thresholds.
            TrunkDuelSynergyEvaluation duplicates = TrunkDuelExtendedCatalog.EvaluateSynergies(new[] { 101, 101, 101 });
            Assert.That(duplicates.FactionCounts[TrunkDuelFaction.Dawnwatch], Is.EqualTo(1));
            Assert.That(duplicates.TriggeredSynergies, Is.Empty);

            // Two Dawnwatch heroes (101 Vanguard, 102 Marksman) trigger Dawnwatch (2).
            TrunkDuelSynergyEvaluation twoPiece = TrunkDuelExtendedCatalog.EvaluateSynergies(new[] { 101, 102 });
            Assert.That(twoPiece.TriggeredSynergies.Count, Is.EqualTo(1));
            Assert.That(twoPiece.TriggeredSynergies[0].ActiveTier.Title, Is.EqualTo("Dawnwatch (2)"));
            Assert.That(twoPiece.CombinedStatBonuses, Is.Not.Empty);
            Assert.That(twoPiece.BattleStartStatuses, Is.Not.Empty);

            // All four Dawnwatch heroes trigger Dawnwatch (4) instead of stacking 2-piece and 4-piece.
            TrunkDuelSynergyEvaluation fourPiece = TrunkDuelExtendedCatalog.EvaluateSynergies(new[] { 101, 102, 103, 104 });
            TrunkDuelActiveSynergy dawnwatch = fourPiece.TriggeredSynergies.Single(s => s.Definition.Faction == TrunkDuelFaction.Dawnwatch);
            Assert.That(dawnwatch.ActiveUniqueHeroCount, Is.EqualTo(4));
            Assert.That(dawnwatch.ActiveTier.RequiredCount, Is.EqualTo(4));
            Assert.That(dawnwatch.ActiveTier.Title, Is.EqualTo("Dawnwatch (4)"));

            // All four Vanguards trigger Vanguard (4).
            TrunkDuelSynergyEvaluation fourVanguards = TrunkDuelExtendedCatalog.EvaluateSynergies(new[] { 101, 105, 109, 113 });
            TrunkDuelActiveSynergy vanguard = fourVanguards.TriggeredSynergies.Single(s => s.Definition.HeroClass == TrunkDuelHeroClass.Vanguard);
            Assert.That(vanguard.ActiveTier.RequiredCount, Is.EqualTo(4));
            Assert.That(fourVanguards.BattleStartStatuses.Any(s => s.Id == "status_vanguard_line"), Is.True);
        }

        [Test]
        public void RelicCatalogHasTwentyFourRelicsAcrossThreeRaritiesAndDeterministicDraft()
        {
            IReadOnlyList<TrunkDuelRelicSpec> relics = TrunkDuelExtendedCatalog.Relics;
            Assert.That(relics.Count, Is.EqualTo(24));
            Assert.That(relics.Select(r => r.Id).Distinct().Count(), Is.EqualTo(24));
            Assert.That(relics.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(24));
            Assert.That(relics.Count(r => r.Rarity == TrunkDuelRelicRarity.Common), Is.GreaterThan(0));
            Assert.That(relics.Count(r => r.Rarity == TrunkDuelRelicRarity.Rare), Is.GreaterThan(0));
            Assert.That(relics.Count(r => r.Rarity == TrunkDuelRelicRarity.Mythic), Is.GreaterThan(0));

            foreach (TrunkDuelRelicSpec relic in relics)
            {
                Assert.That(relic.StatBonuses.Count > 0 || relic.BattleStartStatus != null, Is.True,
                    "Every relic must grant stat bonuses or a battle-start status.");
            }

            IReadOnlyList<TrunkDuelRelicSpec> firstDraft = TrunkDuelExtendedCatalog.DraftRelics(20261218u, draftRound: 0, ownedRelicIds: null, count: 3);
            IReadOnlyList<TrunkDuelRelicSpec> replayDraft = TrunkDuelExtendedCatalog.DraftRelics(20261218u, draftRound: 0, ownedRelicIds: null, count: 3);
            Assert.That(firstDraft.Count, Is.EqualTo(3));
            Assert.That(firstDraft.Select(r => r.Id).Distinct().Count(), Is.EqualTo(3));
            Assert.That(replayDraft.Select(r => r.Id), Is.EqualTo(firstDraft.Select(r => r.Id)));

            int[] owned = firstDraft.Select(r => r.Id).ToArray();
            IReadOnlyList<TrunkDuelRelicSpec> filteredDraft = TrunkDuelExtendedCatalog.DraftRelics(20261218u, draftRound: 0, ownedRelicIds: owned, count: 3);
            Assert.That(filteredDraft.Count, Is.EqualTo(3));
            Assert.That(filteredDraft.Select(r => r.Id).Intersect(owned), Is.Empty);

            IReadOnlyList<TrunkDuelRelicSpec> nextRoundDraft = TrunkDuelExtendedCatalog.DraftRelics(20261218u, draftRound: 5, ownedRelicIds: null, count: 3);
            Assert.That(nextRoundDraft.Select(r => r.Id), Is.Not.EqualTo(firstDraft.Select(r => r.Id)));
        }

        [Test]
        public void CampaignHasSixteenStagesAcrossFourChaptersPlusScalingEndlessTower()
        {
            Assert.That(TrunkDuelExtendedCatalog.Chapters.Count, Is.EqualTo(4));
            Assert.That(TrunkDuelExtendedCatalog.CampaignStages.Count, Is.EqualTo(16));

            int previousRecommended = 0;
            for (int chapter = 1; chapter <= 4; chapter++)
            {
                IReadOnlyList<TrunkDuelStageSpec> stages = TrunkDuelExtendedCatalog.GetStagesInChapter(chapter);
                Assert.That(stages.Count, Is.EqualTo(4));
                for (int i = 0; i < stages.Count; i++)
                {
                    TrunkDuelStageSpec stage = stages[i];
                    Assert.That(stage.ChapterNumber, Is.EqualTo(chapter));
                    Assert.That(stage.StageInChapter, Is.EqualTo(i + 1));
                    Assert.That(stage.IsEndless, Is.False);
                    Assert.That(stage.RecommendedPower, Is.GreaterThan(previousRecommended));
                    previousRecommended = stage.RecommendedPower;

                    bool expectedBoss = i == 3;
                    Assert.That(stage.IsChapterBoss, Is.EqualTo(expectedBoss));
                    if (expectedBoss)
                    {
                        Assert.That(stage.BossMechanicName, Is.Not.Empty);
                        Assert.That(stage.BossMechanicDescription, Is.Not.Empty);
                    }
                }
            }

            TrunkDuelStageSpec stage1 = TrunkDuelExtendedCatalog.GetStage(1);
            Assert.That(TrunkDuelExtendedCatalog.EvaluateStarRating(stage1, false, 0, 40), Is.EqualTo(0));
            Assert.That(TrunkDuelExtendedCatalog.EvaluateStarRating(stage1, true, 1, 60), Is.EqualTo(1));
            Assert.That(TrunkDuelExtendedCatalog.EvaluateStarRating(stage1, true, 2, 60), Is.EqualTo(2));
            Assert.That(TrunkDuelExtendedCatalog.EvaluateStarRating(stage1, true, 3, 30), Is.EqualTo(3));

            TrunkDuelStageSpec floor17 = TrunkDuelExtendedCatalog.GetStage(17);
            TrunkDuelStageSpec floor21 = TrunkDuelExtendedCatalog.GetStage(21);
            Assert.That(floor17.IsEndless, Is.True);
            Assert.That(floor17.StageCode, Is.EqualTo("E-17"));
            Assert.That(floor21.IsEndless, Is.True);
            Assert.That(floor21.IsChapterBoss, Is.True);
            Assert.That(floor21.RecommendedPower, Is.GreaterThan(floor17.RecommendedPower));
            Assert.That(floor21.EnemyPowerMultiplier, Is.GreaterThan(floor17.EnemyPowerMultiplier));
        }
    }
}

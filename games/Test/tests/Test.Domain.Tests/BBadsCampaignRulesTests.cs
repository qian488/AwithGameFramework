using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Test.Domain.BBads;

namespace Test.Domain.Tests
{
    [TestFixture]
    public sealed class BBadsCampaignRulesTests
    {
        [Test]
        public void CampaignHasThreeChaptersFiveStagesEachWithProgressiveBudgetsAndBosses()
        {
            IReadOnlyList<BBadsStageDefinition> stages = BBadsCampaignRules.GetAllCampaignStages();

            Assert.That(stages.Count, Is.EqualTo(15));
            int previousBudget = 0;
            for (int i = 0; i < stages.Count; i++)
            {
                BBadsStageDefinition stage = stages[i];
                int expectedStage = i + 1;
                int expectedChapter = (i / 5) + 1;
                bool expectedBoss = expectedStage % 5 == 0;

                Assert.That(stage.StageNumber, Is.EqualTo(expectedStage));
                Assert.That(stage.Chapter, Is.EqualTo(expectedChapter));
                Assert.That(stage.IsEndless, Is.False);
                Assert.That(stage.IsBossStage, Is.EqualTo(expectedBoss));
                Assert.That(stage.EnemyWaveBudget, Is.GreaterThan(previousBudget));
                Assert.That(stage.GoldReward, Is.GreaterThan(0));
                Assert.That(stage.MaxStars, Is.EqualTo(3));

                if (expectedBoss)
                {
                    Assert.That(stage.BossBonusGold, Is.GreaterThan(0));
                    Assert.That(stage.BossUnitId, Is.Not.Empty);
                }

                previousBudget = stage.EnemyWaveBudget;
            }
        }

        [Test]
        public void EndlessStagesScaleMonotonicallyAndPlaceBossesEveryFiveWaves()
        {
            BBadsStageDefinition stage15 = BBadsCampaignRules.GetStage(15);
            BBadsStageDefinition stage16 = BBadsCampaignRules.GetStage(16);
            BBadsStageDefinition stage20 = BBadsCampaignRules.GetStage(20);
            BBadsStageDefinition stage25 = BBadsCampaignRules.GetStage(25);

            Assert.That(stage16.IsEndless, Is.True);
            Assert.That(stage16.Chapter, Is.EqualTo(4));
            Assert.That(stage16.IsBossStage, Is.False);
            Assert.That(stage16.EnemyWaveBudget, Is.GreaterThan(stage15.EnemyWaveBudget));

            Assert.That(stage20.IsBossStage, Is.True);
            Assert.That(stage20.BossUnitId, Is.Not.Empty);
            Assert.That(stage20.EnemyWaveBudget, Is.GreaterThan(stage16.EnemyWaveBudget));
            Assert.That(stage20.EnemyHealthMultiplier, Is.GreaterThan(stage16.EnemyHealthMultiplier));

            Assert.That(stage25.IsBossStage, Is.True);
            Assert.That(stage25.EnemyWaveBudget, Is.GreaterThan(stage20.EnemyWaveBudget));
            Assert.That(stage25.Chapter, Is.EqualTo(5));
        }

        [Test]
        public void GetStageRejectsNonPositiveNumbers()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => BBadsCampaignRules.GetStage(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => BBadsCampaignRules.GetStage(-4));
        }

        [TestCase(1, 1.00f, 3)]
        [TestCase(1, 0.85f, 3)]
        [TestCase(1, 0.60f, 2)]
        [TestCase(1, 0.25f, 1)]
        [TestCase(1, 0.00f, 0)]
        [TestCase(16, 0.95f, 1)]
        [TestCase(16, 0.00f, 0)]
        public void ComputeClearStarsMatchesThresholds(int stageNumber, float hullRatio, int expectedStars)
        {
            Assert.That(BBadsCampaignRules.ComputeClearStars(stageNumber, hullRatio), Is.EqualTo(expectedStars));
        }

        [Test]
        public void ShopRollIsDeterministicAndPreservesLockedOffersAcrossRefreshes()
        {
            BBadsShopState first = BBadsCampaignRules.RollShop(seed: 4242u, stageNumber: 6, rollCounter: 1);
            BBadsShopState duplicate = BBadsCampaignRules.RollShop(seed: 4242u, stageNumber: 6, rollCounter: 1);

            Assert.That(first.Offers.Count, Is.EqualTo(BBadsCampaignRules.ShopSlotCount));
            for (int i = 0; i < BBadsCampaignRules.ShopSlotCount; i++)
            {
                Assert.That(duplicate.Offers[i].ItemId, Is.EqualTo(first.Offers[i].ItemId));
                Assert.That(duplicate.Offers[i].Cost, Is.EqualTo(first.Offers[i].Cost));
            }

            BBadsShopState locked = BBadsCampaignRules.ToggleOfferLock(first, 1);
            Assert.That(locked.Offers[1].IsLocked, Is.True);
            Assert.That(locked.Offers[0].IsLocked, Is.False);

            BBadsShopState rerolled = BBadsCampaignRules.RollShop(
                seed: 4242u,
                stageNumber: 6,
                rollCounter: 2,
                refreshCountThisIntermission: 1,
                existingOffers: locked.Offers);

            Assert.That(rerolled.Offers[1].ItemId, Is.EqualTo(first.Offers[1].ItemId));
            Assert.That(rerolled.Offers[1].IsLocked, Is.True);
            Assert.That(rerolled.RefreshCountThisIntermission, Is.EqualTo(1));
        }

        [Test]
        public void ShopOddsShiftHigherWithShopLevelAndCostsScaleProperly()
        {
            BBadsRarityOdds level1 = BBadsCampaignRules.GetRarityOdds(1);
            BBadsRarityOdds level5 = BBadsCampaignRules.GetRarityOdds(5);

            Assert.That(level1.Common + level1.Rare + level1.Epic + level1.Legendary, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(level5.Common + level5.Rare + level5.Epic + level5.Legendary, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(level5.Legendary, Is.GreaterThan(level1.Legendary));
            Assert.That(level5.Common, Is.LessThan(level1.Common));

            Assert.That(BBadsCampaignRules.GetRefreshCost(0, 0), Is.EqualTo(2));
            Assert.That(BBadsCampaignRules.GetRefreshCost(2, 0), Is.EqualTo(4));
            Assert.That(BBadsCampaignRules.GetRefreshCost(0, 2), Is.EqualTo(0));

            int costAtBase = BBadsCampaignRules.GetExpandBagCost(BBadsCampaignRules.BaseBagCapacity);
            int costAfterOne = BBadsCampaignRules.GetExpandBagCost(BBadsCampaignRules.BaseBagCapacity + BBadsCampaignRules.ExpandBagSlotGain);
            Assert.That(costAfterOne, Is.GreaterThan(costAtBase));
            Assert.That(BBadsCampaignRules.CanExpandBag(BBadsCampaignRules.MaxBagCapacity), Is.False);
            Assert.That(BBadsCampaignRules.GetExpandBagCost(BBadsCampaignRules.MaxBagCapacity), Is.EqualTo(-1));

            int tier1Refund = BBadsCampaignRules.GetSellRefund("cat_baseball", 1);
            int tier2Refund = BBadsCampaignRules.GetSellRefund("cat_baseball", 2);
            int tier3Refund = BBadsCampaignRules.GetSellRefund("cat_baseball", 3);
            Assert.That(tier2Refund, Is.GreaterThan(tier1Refund));
            Assert.That(tier3Refund, Is.GreaterThan(tier2Refund));
        }

        [Test]
        public void SynergiesEvaluateTwoFourAndSixPieceThresholdsAndIgnoreReserve()
        {
            var items = new List<BBadsOwnedItem>
            {
                new BBadsOwnedItem(1, "fish_tide", 1, inReserve: false),
                new BBadsOwnedItem(2, "fish_koi", 1, inReserve: false),
                new BBadsOwnedItem(3, "aegis_bell", 1, inReserve: false),
                new BBadsOwnedItem(4, "plague_vial", 1, inReserve: false),
                new BBadsOwnedItem(5, "abyss_leviathan", 1, inReserve: false),
                new BBadsOwnedItem(6, "tempest_admiral", 1, inReserve: false),
                new BBadsOwnedItem(7, "cat_stray", 1, inReserve: true),
                new BBadsOwnedItem(8, "cat_stray", 1, inReserve: true)
            };

            IReadOnlyList<BBadsSynergyBonus> rank0 = BBadsCampaignRules.EvaluateSynergies(items, synergyMasteryRank: 0);
            IReadOnlyList<BBadsSynergyBonus> rank3 = BBadsCampaignRules.EvaluateSynergies(items, synergyMasteryRank: 3);

            Assert.That(rank0.Count, Is.EqualTo(5));

            BBadsSynergyBonus tide0 = rank0.Single(s => s.Synergy == BBadsSynergyTag.TideCharge);
            BBadsSynergyBonus tide3 = rank3.Single(s => s.Synergy == BBadsSynergyTag.TideCharge);
            BBadsSynergyBonus feline0 = rank0.Single(s => s.Synergy == BBadsSynergyTag.FelineSwarm);
            BBadsSynergyBonus venom0 = rank0.Single(s => s.Synergy == BBadsSynergyTag.AlchemistVenom);

            Assert.That(tide0.ActiveCount, Is.EqualTo(6));
            Assert.That(tide0.ActiveTier, Is.EqualTo(6));
            Assert.That(tide0.StatusEffectId, Is.EqualTo("synergy_tide_surge"));
            Assert.That(tide3.ChargeRatePercentBonus, Is.GreaterThan(tide0.ChargeRatePercentBonus));

            Assert.That(venom0.ActiveCount, Is.EqualTo(3));
            Assert.That(venom0.ActiveTier, Is.EqualTo(2));

            // Reserve items must not activate synergies.
            Assert.That(feline0.ActiveCount, Is.EqualTo(0));
            Assert.That(feline0.ActiveTier, Is.EqualTo(0));
            Assert.That(feline0.IsActive, Is.False);
        }

        [Test]
        public void EvolutionMergesProgressUpToTierThreeAndAutoMergeCascades()
        {
            var fourCopies = new List<BBadsOwnedItem>
            {
                new BBadsOwnedItem(1, "cat_gangster", 1, inReserve: false),
                new BBadsOwnedItem(2, "cat_gangster", 1, inReserve: true),
                new BBadsOwnedItem(3, "cat_gangster", 1, inReserve: true),
                new BBadsOwnedItem(4, "cat_gangster", 1, inReserve: true)
            };

            int merges = BBadsCampaignRules.TryAutoMergeAll(fourCopies, out List<BBadsOwnedItem> merged, out List<BBadsOwnedItem> evolved);

            Assert.That(merges, Is.EqualTo(3));
            Assert.That(evolved.Count, Is.EqualTo(3));
            Assert.That(merged.Count, Is.EqualTo(1));
            Assert.That(merged[0].EvolutionTier, Is.EqualTo(3));
            Assert.That(merged[0].InReserve, Is.False);

            // Tier 3 items cannot merge any further.
            var twoMaxTier = new List<BBadsOwnedItem>
            {
                new BBadsOwnedItem(10, "cat_gangster", 3, inReserve: false),
                new BBadsOwnedItem(11, "cat_gangster", 3, inReserve: false)
            };
            Assert.That(BBadsCampaignRules.CanMergeEvolution(twoMaxTier[0], twoMaxTier[1]), Is.False);
            Assert.That(BBadsCampaignRules.TryMergeEvolution(twoMaxTier, 10, 11, out _, out _), Is.False);
            Assert.That(BBadsCampaignRules.GetEvolutionStatMultiplier(3), Is.GreaterThan(BBadsCampaignRules.GetEvolutionStatMultiplier(2)));
        }

        [Test]
        public void MetaTalentsCoverAllSixUpgradesWithEscalatingStarCosts()
        {
            IReadOnlyList<BBadsTalentDefinition> talents = BBadsCampaignRules.GetAllTalents();
            Assert.That(talents.Count, Is.EqualTo(6));

            foreach (BBadsTalentDefinition talent in talents)
            {
                int cost0 = BBadsCampaignRules.GetNextTalentCost(talent.Kind, 0);
                int cost1 = BBadsCampaignRules.GetNextTalentCost(talent.Kind, 1);

                Assert.That(cost0, Is.GreaterThan(0));
                Assert.That(cost1, Is.GreaterThan(cost0));
                Assert.That(BBadsCampaignRules.CanUpgradeTalent(talent.Kind, 0, cost0), Is.True);
                Assert.That(BBadsCampaignRules.CanUpgradeTalent(talent.Kind, 0, cost0 - 1), Is.False);
                Assert.That(BBadsCampaignRules.CanUpgradeTalent(talent.Kind, talent.MaxRank, 999), Is.False);
                Assert.That(BBadsCampaignRules.ComputeTalentBonus(talent.Kind, 2), Is.GreaterThan(0f));
            }
        }
    }
}

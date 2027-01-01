using System;
using System.Collections.Generic;
using NUnit.Framework;
using Test.Domain.Combat;

namespace Test.Domain.Tests
{
    public sealed class RainPassAdventureRulesTests
    {
        [Test]
        public void CampaignDefinesSixEscalatingRegionsExceedingTwoHours()
        {
            Assert.That(RainPassAdventureRules.Regions.Count, Is.EqualTo(6));
            Assert.That(RainPassAdventureRules.CalculateTotalEstimatedCampaignMinutes(), Is.GreaterThanOrEqualTo(120));

            var names = new HashSet<string>(StringComparer.Ordinal);
            var shortcuts = new HashSet<string>(StringComparer.Ordinal);
            float previousHealth = 0f;
            float previousPosture = 0f;
            float previousDamage = 0f;

            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                Assert.That(region.ChapterNumber, Is.EqualTo(i + 1));
                Assert.That(names.Add(region.Name), Is.True, "Duplicate region name: " + region.Name);
                Assert.That(shortcuts.Add(region.ShortcutName), Is.True, "Duplicate shortcut: " + region.ShortcutName);
                Assert.That(region.EnemyHealthMultiplier, Is.GreaterThan(previousHealth));
                Assert.That(region.EnemyPostureMultiplier, Is.GreaterThan(previousPosture));
                Assert.That(region.EnemyDamageMultiplier, Is.GreaterThan(previousDamage));
                Assert.That(region.Phase2HealthThreshold, Is.GreaterThan(region.Phase3HealthThreshold));
                Assert.That(region.Phase3HealthThreshold, Is.GreaterThan(0f));
                Assert.That(region.FirstClearSeals, Is.GreaterThan(region.RepeatClearSeals));

                if (!string.IsNullOrEmpty(region.UnlockRewardCharmId))
                    Assert.That(RainPassAdventureRules.FindCharm(region.UnlockRewardCharmId), Is.Not.Null);
                if (!string.IsNullOrEmpty(region.UnlockTechniqueId))
                    Assert.That(RainPassAdventureRules.FindTechnique(region.UnlockTechniqueId), Is.Not.Null);

                previousHealth = region.EnemyHealthMultiplier;
                previousPosture = region.EnemyPostureMultiplier;
                previousDamage = region.EnemyDamageMultiplier;
            }
        }

        [Test]
        public void CatalogDefinesTwelveDistinctCharmsAndSixBalancedTechniques()
        {
            Assert.That(RainPassAdventureRules.Charms.Count, Is.EqualTo(12));
            var charmIds = new HashSet<string>(StringComparer.Ordinal);
            int starters = 0;
            int purchasable = 0;
            int regionRewards = 0;

            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.Charms[i];
                Assert.That(charmIds.Add(charm.Id), Is.True);
                Assert.That(charm.SlotCost, Is.InRange(1, 2));
                Assert.That(charm.StatBonuses.Count, Is.GreaterThan(0));
                if (charm.IsStarter) starters++;
                else if (charm.IsPurchasable) purchasable++;
                else regionRewards++;
            }

            Assert.That(starters, Is.EqualTo(2));
            Assert.That(regionRewards, Is.EqualTo(6));
            Assert.That(purchasable, Is.EqualTo(4));

            Assert.That(RainPassAdventureRules.Techniques.Count, Is.EqualTo(6));
            var techIds = new HashSet<string>(StringComparer.Ordinal);
            int swordCount = 0;
            int bowCount = 0;

            for (int i = 0; i < RainPassAdventureRules.Techniques.Count; i++)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.Techniques[i];
                Assert.That(techIds.Add(tech.Id), Is.True);
                Assert.That(tech.CooldownSeconds, Is.GreaterThan(0));
                Assert.That(tech.DamageMultiplier, Is.GreaterThan(1f));
                Assert.That(tech.PostureMultiplier, Is.GreaterThan(1f));
                if (tech.WeaponKind == WeaponStanceKind.Sword) swordCount++;
                else bowCount++;
            }

            Assert.That(swordCount, Is.EqualTo(3));
            Assert.That(bowCount, Is.EqualTo(3));
        }

        [TestCase(100, 100, BossPhase.Phase1Opening)]
        [TestCase(66, 100, BossPhase.Phase1Opening)]
        [TestCase(65, 100, BossPhase.Phase2Enrage)]
        [TestCase(31, 100, BossPhase.Phase2Enrage)]
        [TestCase(30, 100, BossPhase.Phase3Desperation)]
        [TestCase(1, 100, BossPhase.Phase3Desperation)]
        public void BossPhaseEvaluatesExactHealthThresholds(int currentHealth, int maxHealth, BossPhase expected)
        {
            BossPhase actual = RainPassAdventureRules.EvaluateBossPhase(AdventureRegionId.CedarOutskirts, currentHealth, maxHealth);
            Assert.That(actual, Is.EqualTo(expected));

            BossPhaseModifiers p1 = RainPassAdventureRules.GetBossPhaseModifiers(BossPhase.Phase1Opening);
            BossPhaseModifiers p2 = RainPassAdventureRules.GetBossPhaseModifiers(BossPhase.Phase2Enrage);
            BossPhaseModifiers p3 = RainPassAdventureRules.GetBossPhaseModifiers(BossPhase.Phase3Desperation);
            Assert.That(p2.DamageMultiplier, Is.GreaterThan(p1.DamageMultiplier));
            Assert.That(p3.DamageMultiplier, Is.GreaterThan(p2.DamageMultiplier));
            Assert.That(p3.PosturePressureMultiplier, Is.GreaterThan(p2.PosturePressureMultiplier));
        }

        [Test]
        public void CampfireProgressionExpandsCharmSlotBudgetUpToFourAndValidatesLoadouts()
        {
            Assert.That(RainPassAdventureRules.GetCharmSlotBudget(0), Is.EqualTo(2));
            Assert.That(RainPassAdventureRules.GetCharmSlotBudget(2), Is.EqualTo(3));
            Assert.That(RainPassAdventureRules.GetCharmSlotBudget(4), Is.EqualTo(4));
            Assert.That(RainPassAdventureRules.GetCharmSlotBudget(10), Is.EqualTo(4));

            int prevCost = 0;
            for (int rank = 0; rank < RainPassAdventureRules.MaxCampfireRank; rank++)
            {
                int cost = RainPassAdventureRules.GetCampfireUpgradeCost(rank);
                Assert.That(cost, Is.GreaterThan(prevCost));
                prevCost = cost;
            }

            Assert.That(RainPassAdventureRules.ValidateCharmLoadout(
                new[] { "iron_deflect_seal", "stormdraw_quiver" }, campfireRank: 0, out int costAt0, out int budgetAt0), Is.True);
            Assert.That(costAt0, Is.EqualTo(2));
            Assert.That(budgetAt0, Is.EqualTo(2));

            Assert.That(RainPassAdventureRules.ValidateCharmLoadout(
                new[] { "iron_deflect_seal", "bloodletting_edge" }, campfireRank: 0, out _, out _), Is.False);
            Assert.That(RainPassAdventureRules.ValidateCharmLoadout(
                new[] { "iron_deflect_seal", "bloodletting_edge" }, campfireRank: 2, out int costAt2, out int budgetAt2), Is.True);
            Assert.That(costAt2, Is.EqualTo(3));
            Assert.That(budgetAt2, Is.EqualTo(3));

            Assert.That(RainPassAdventureRules.ValidateCharmLoadout(
                new[] { "iron_deflect_seal", "iron_deflect_seal" }, campfireRank: 4, out _, out _), Is.False);
            Assert.That(RainPassAdventureRules.ValidateCharmLoadout(
                new[] { "nonexistent_charm" }, campfireRank: 4, out _, out _), Is.False);
        }

        [Test]
        public void NgPlusAndChallengeAffixesScaleDifficultyAndMultiplySealRewards()
        {
            AdventureEncounterScaling baseScale = RainPassAdventureRules.EvaluateScaling(
                AdventureRegionId.EmberFoundry, ngPlusTier: 0, activeAffixes: null);
            AdventureEncounterScaling ng1AffixScale = RainPassAdventureRules.EvaluateScaling(
                AdventureRegionId.EmberFoundry, ngPlusTier: 1,
                activeAffixes: new[]
                {
                    ChallengeAffixId.TempestWind,
                    ChallengeAffixId.UnforgivingPosture,
                    ChallengeAffixId.IronmanVow,
                    ChallengeAffixId.TempestWind
                });

            Assert.That(ng1AffixScale.EnemyHealthMultiplier, Is.GreaterThan(baseScale.EnemyHealthMultiplier));
            Assert.That(ng1AffixScale.EnemyPostureMultiplier, Is.GreaterThan(baseScale.EnemyPostureMultiplier));
            Assert.That(ng1AffixScale.EnemyDamageMultiplier, Is.GreaterThan(baseScale.EnemyDamageMultiplier));
            Assert.That(ng1AffixScale.PlayerHealthMultiplier, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(ng1AffixScale.DeflectWindowDelta, Is.EqualTo(-3));
            Assert.That(ng1AffixScale.SealRewardMultiplier, Is.GreaterThan(baseScale.SealRewardMultiplier * 2.5f));

            int baseSeals = RainPassAdventureRules.CalculateClearSeals(
                AdventureRegionId.EmberFoundry, isFirstClear: true, ngPlusTier: 0);
            int boostedSeals = RainPassAdventureRules.CalculateClearSeals(
                AdventureRegionId.EmberFoundry, isFirstClear: true, ngPlusTier: 1,
                activeAffixes: new[] { ChallengeAffixId.IronmanVow, ChallengeAffixId.RelentlessFoes },
                charmSealGainMultiplier: 1.25f);
            Assert.That(boostedSeals, Is.GreaterThan(baseSeals * 3));
        }
    }
}

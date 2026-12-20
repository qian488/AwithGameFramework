using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Gameplay.Stats;
using NUnit.Framework;
using Test.Application.BBads;
using Test.Domain.BBads;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class BBadsCampaignSessionTests
    {
        private string tempSaveDirectory;

        [SetUp]
        public void SetUp()
        {
            tempSaveDirectory = Path.Combine(Path.GetTempPath(), "bbads-campaign-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempSaveDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(tempSaveDirectory) && Directory.Exists(tempSaveDirectory))
            {
                Directory.Delete(tempSaveDirectory, recursive: true);
            }
        }

        [Test]
        public void StatsCombineBaseInventoryEvolutionSynergiesTalentsAndStatusEffects()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: 777u);

            BBadsCombatStatsSnapshot baseline = session.GetEffectiveCombatSnapshot();
            Assert.That(baseline.AttackPower, Is.EqualTo(20f).Within(0.01f));
            Assert.That(baseline.BaseHullMax, Is.EqualTo(100f).Within(0.01f));
            Assert.That(baseline.ChargeRate, Is.EqualTo(1.0f).Within(0.01f));

            // Grant two Tide Charge items to trigger 2-piece synergy and verify StatCollection + StatusEffectContainer.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: false, out BBadsOwnedItem tide1, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("fish_koi", toReserve: false, out _, out _), Is.True);

            BBadsCombatStatsSnapshot withSynergy = session.GetEffectiveCombatSnapshot();
            Assert.That(withSynergy.ChargeRate, Is.GreaterThan(baseline.ChargeRate + 0.32f));
            Assert.That(withSynergy.ActiveSynergyCount, Is.EqualTo(1));
            Assert.That(session.StatusEffects.Has("synergy_tide_surge"), Is.True);
            Assert.That(session.StatusEffects.GetStacks("synergy_tide_surge"), Is.EqualTo(1));

            // Grant a duplicate fish_tide in reserve and evolve to Tier 2 -> stats increase.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: true, out BBadsOwnedItem tide2, out _), Is.True);
            float chargeBeforeMerge = session.Stats.GetValue(BBadsStatKeys.ChargeRate);
            Assert.That(session.TryMergeItems(tide2.InstanceId, tide1.InstanceId, out BBadsOwnedItem evolved, out _), Is.True);
            Assert.That(evolved.EvolutionTier, Is.EqualTo(2));
            Assert.That(session.Stats.GetValue(BBadsStatKeys.ChargeRate), Is.GreaterThan(chargeBeforeMerge));

            // Apply a timed wave buff via StatusEffectContainer, verify stat increase, then expire via Tick.
            float atkBeforeBuff = session.Stats.GetValue(BBadsStatKeys.AttackPower);
            session.ApplyTemporaryBuff(new StatusEffectSpec(
                "test_overdrive",
                durationSeconds: 5.0,
                maxStacks: 1,
                stackPolicy: StatusStackPolicy.RefreshDuration,
                tags: new[] { "buff" },
                modifiersPerStack: new[]
                {
                    new StatModifier("atk_boost", BBadsStatKeys.AttackPower, StatModifierMode.PercentAdd, 0.50f)
                }));

            Assert.That(session.Stats.GetValue(BBadsStatKeys.AttackPower), Is.GreaterThan(atkBeforeBuff * 1.25f));
            session.Tick(6.0);
            Assert.That(session.StatusEffects.Has("test_overdrive"), Is.False);
            Assert.That(session.Stats.GetValue(BBadsStatKeys.AttackPower), Is.EqualTo(atkBeforeBuff).Within(0.01f));
        }

        [Test]
        public void FrostMistUsesBattleTimeAndLeavesTideChargeAfterExpiration()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun();
            for (int stage = 1; stage < 6; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(1f);
            }

            Assert.That(session.CurrentStage.Hazard, Is.EqualTo(BBadsHazardKind.FrostMist));
            Assert.That(BBadsCampaignSession.GetChargeRateHazardAdjustment(session.CurrentStage),
                Is.EqualTo(-0.0625f));
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("fish_koi", toReserve: false, out _, out _), Is.True);
            float normalRate = session.ChargeRate;
            Assert.That(normalRate, Is.GreaterThan(1.32f), "two Tide items activate the charge synergy");
            Assert.That(session.BeginStageCombat(), Is.True);
            Assert.That(session.ChargeRate, Is.EqualTo(normalRate - 0.0625f).Within(0.0001f));

            session.Tick(effectSeconds: 0.0, notificationSeconds: 90.0);
            Assert.That(session.IsChargeHazardActive(BBadsHazardKind.FrostMist), Is.True);
            session.Tick(effectSeconds: 44.9, notificationSeconds: 0.0);
            Assert.That(session.IsChargeHazardActive(BBadsHazardKind.FrostMist), Is.True);
            session.Tick(effectSeconds: 0.11, notificationSeconds: 0.0);
            Assert.That(session.IsChargeHazardActive(BBadsHazardKind.FrostMist), Is.False);
            Assert.That(session.ChargeRate, Is.EqualTo(normalRate).Within(0.0001f));
        }

        [Test]
        public void ShopOperationsSupportBuyLockRefreshSellExpandAndNotifications()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            var seenTitles = new List<string>();
            session.Notifications.Changed += (NotificationMessage msg) =>
            {
                if (msg != null)
                {
                    seenTitles.Add(msg.Title);
                }
            };

            session.StartRun(startStage: 1, seed: 2026u);
            Assert.That(session.Shop, Is.Not.Null);
            Assert.That(session.Shop.Offers.Count, Is.EqualTo(BBadsCampaignRules.ShopSlotCount));

            // Lock slot 0 and buy slot 1 into active bag.
            string lockedItemId = session.Shop.Offers[0].ItemId;
            Assert.That(session.TryToggleShopLock(0), Is.True);
            Assert.That(session.Shop.Offers[0].IsLocked, Is.True);

            int goldBeforeBuy = session.Gold;
            int offer1Cost = session.Shop.Offers[1].Cost;
            Assert.That(session.TryBuyOffer(1, toReserve: false, out BBadsOwnedItem bought, out _), Is.True);
            Assert.That(session.Gold, Is.EqualTo(goldBeforeBuy - offer1Cost));
            Assert.That(session.Shop.Offers[1].IsPurchased, Is.True);
            Assert.That(session.UsedBagSlots, Is.GreaterThan(0));

            // Refresh shop: locked slot 0 persists while purchased slot 1 gets a fresh offer.
            int refreshCost = session.GetCurrentRefreshCost();
            int goldBeforeRefresh = session.Gold;
            Assert.That(session.TryRefreshShop(out _), Is.True);
            Assert.That(session.Gold, Is.EqualTo(goldBeforeRefresh - refreshCost));
            Assert.That(session.Shop.Offers[0].ItemId, Is.EqualTo(lockedItemId));
            Assert.That(session.Shop.Offers[0].IsLocked, Is.True);
            Assert.That(session.Shop.Offers[1].IsPurchased, Is.False);

            // Move item to reserve and back, then sell it for refund.
            Assert.That(session.TryMoveItemBetweenBagAndReserve(bought.InstanceId, toReserve: true, out _), Is.True);
            Assert.That(session.UsedReserveSlots, Is.EqualTo(1));
            Assert.That(session.UsedBagSlots, Is.EqualTo(0));

            int goldBeforeSell = session.Gold;
            Assert.That(session.TrySellItem(bought.InstanceId, out int refund, out _), Is.True);
            Assert.That(refund, Is.GreaterThan(0));
            Assert.That(session.Gold, Is.EqualTo(goldBeforeSell + refund));
            Assert.That(session.Inventory.Count, Is.EqualTo(0));

            // Expand bag capacity.
            int capBefore = session.BagCapacity;
            Assert.That(session.TryExpandBag(out _), Is.True);
            Assert.That(session.BagCapacity, Is.EqualTo(capBefore + BBadsCampaignRules.ExpandBagSlotGain));

            // Advance notifications so queued toasts cycle through.
            for (int i = 0; i < 6; i++)
            {
                session.Tick(4.0);
            }
            Assert.That(seenTitles, Does.Contain("Campaign Run Started"));
            Assert.That(seenTitles, Does.Contain("Backpack Expanded"));
        }

        [Test]
        public async Task FullCampaignToEndlessRunPersistsAndReloadsWithTalentsAndCheckpoints()
        {
            BBadsCampaignSession session = await BBadsCampaignSession.LoadAsync(tempSaveDirectory);
            Assert.That(session.CanPersist, Is.True);
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(1));
            Assert.That(session.IsEndlessUnlocked, Is.False);

            session.StartRun(startStage: 1, seed: 9001u);

            // Clear all 15 campaign stages (Chapters 1-3), upgrading talents and expanding bag along the way.
            for (int stage = 1; stage <= BBadsCampaignRules.CampaignStageCount; stage++)
            {
                Assert.That(session.CurrentStageNumber, Is.EqualTo(stage));
                Assert.That(session.BeginStageCombat(), Is.True);

                // Verify stage 6 Frost Mist hazard applies a timed debuff into StatusEffectContainer.
                if (stage == 6)
                {
                    Assert.That(session.StatusEffects.Has("hazard_frost_mist"), Is.True);
                }

                int goldEarned = session.CompleteStageVictory(remainingHullRatio: 0.92f);
                Assert.That(goldEarned, Is.GreaterThan(0));
                Assert.That(session.GetStageStars(stage), Is.EqualTo(3));

                // Spend stars on meta talents when affordable.
                if (stage == 2)
                {
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.StartingGold, out _), Is.True);
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.ChargeRate, out _), Is.True);
                }
                else if (stage == 5)
                {
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.BaseHull, out _), Is.True);
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.BagCapacity, out _), Is.True);
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.RerollDiscount, out _), Is.True);
                    Assert.That(session.TryUpgradeTalent(BBadsTalentKind.SynergyMastery, out _), Is.True);
                }
            }

            Assert.That(session.IsEndlessUnlocked, Is.True);
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(16));
            Assert.That(session.CurrentStageNumber, Is.EqualTo(16));
            Assert.That(session.TotalEarnedStars, Is.EqualTo(45));

            // Buy an item, auto-merge duplicates, lock slot 0, and clear Endless Waves 1..5 (Stages 16..20).
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: false, out _, out _), Is.True);
            Assert.That(session.AutoMergeAll(), Is.EqualTo(1));
            Assert.That(session.Inventory.Single(i => i.ItemId == "cat_stray").EvolutionTier, Is.EqualTo(2));

            for (int stage = 16; stage <= 20; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(remainingHullRatio: 0.80f);
            }

            Assert.That(session.BestEndlessWave, Is.EqualTo(5));
            Assert.That(session.EndlessEmblems, Is.EqualTo(5));
            Assert.That(session.CurrentStageNumber, Is.EqualTo(21));
            Assert.That(session.StatusEffects.Has("boss_momentum"), Is.True);

            // Expire transient combat momentum buff so baseline checkpoint stats match reload exactly.
            session.Tick(35.0);
            Assert.That(session.StatusEffects.Has("boss_momentum"), Is.False);

            // Lock shop slot 2 and save mid-run checkpoint using VersionedSaveService (schema v1).
            string lockedOfferId = session.Shop.Offers[2].ItemId;
            Assert.That(session.TryToggleShopLock(2), Is.True);
            int savedGold = session.Gold;
            int savedBagCap = session.BagCapacity;
            float savedHullMax = session.HullMax;
            float savedAtk = session.Stats.GetValue(BBadsStatKeys.AttackPower);

            SaveMetadata meta = await session.SaveAsync("Endless checkpoint wave 6");
            Assert.That(meta.SchemaVersion, Is.EqualTo(BBadsCampaignSession.SaveSchemaVersion));

            // Reload into a brand-new session instance from disk and verify every single persisted field & computed stat.
            BBadsCampaignSession reloaded = await BBadsCampaignSession.LoadAsync(tempSaveDirectory);
            Assert.That(reloaded.HasActiveRun, Is.True);
            Assert.That(reloaded.InIntermission, Is.True);
            Assert.That(reloaded.HighestUnlockedStage, Is.EqualTo(21));
            Assert.That(reloaded.CurrentStageNumber, Is.EqualTo(21));
            Assert.That(reloaded.BestEndlessWave, Is.EqualTo(5));
            Assert.That(reloaded.TotalEarnedStars, Is.EqualTo(50));
            Assert.That(reloaded.Gold, Is.EqualTo(savedGold));
            Assert.That(reloaded.BagCapacity, Is.EqualTo(savedBagCap));
            Assert.That(reloaded.HullMax, Is.EqualTo(savedHullMax).Within(0.01f));
            Assert.That(reloaded.Stats.GetValue(BBadsStatKeys.AttackPower), Is.EqualTo(savedAtk).Within(0.01f));
            Assert.That(reloaded.GetTalentRank(BBadsTalentKind.StartingGold), Is.EqualTo(1));
            Assert.That(reloaded.GetTalentRank(BBadsTalentKind.SynergyMastery), Is.EqualTo(1));
            Assert.That(reloaded.Inventory.Single(i => i.ItemId == "cat_stray").EvolutionTier, Is.EqualTo(2));
            Assert.That(reloaded.Shop.Offers[2].IsLocked, Is.True);
            Assert.That(reloaded.Shop.Offers[2].ItemId, Is.EqualTo(lockedOfferId));

            // Verify defeat ends active run cleanly while preserving campaign meta unlocks.
            reloaded.CompleteStageDefeat();
            Assert.That(reloaded.HasActiveRun, Is.False);
            Assert.That(reloaded.IsEndlessUnlocked, Is.True);
            Assert.That(reloaded.BestEndlessWave, Is.EqualTo(5));
        }

        [Test]
        public void PlayerUnitCombatModifiersReflectBonusesAndAllFiveStageHazards()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: 4242u);

            BBadsUnitCombatModifiers baseline = session.GetPlayerUnitCombatModifiers();
            Assert.That(baseline.AttackMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(baseline.HealthMultiplier, Is.EqualTo(1f).Within(0.001f));
            Assert.That(baseline.Armor, Is.EqualTo(0f).Within(0.001f));
            Assert.That(session.TryGetActiveStageHazard(out _, out _), Is.False);

            // Grant two Iron Bastion items to verify Attack/HP/Armor scaling.
            Assert.That(session.TryGrantBonusItem("iron_crate", toReserve: false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("aegis_bell", toReserve: false, out _, out _), Is.True);
            BBadsUnitCombatModifiers boosted = session.GetPlayerUnitCombatModifiers();
            Assert.That(boosted.AttackMultiplier, Is.GreaterThan(1.25f));
            Assert.That(boosted.HealthMultiplier, Is.GreaterThan(1.50f));
            Assert.That(boosted.Armor, Is.GreaterThanOrEqualTo(13f));

            // Advance through campaign stages to verify all 5 hazard kinds expose active countdown & stat effects.
            var seenHazards = new HashSet<BBadsHazardKind>();
            for (int stage = 1; stage <= 11; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                BBadsHazardKind expected = session.CurrentStage.Hazard;
                if (expected != BBadsHazardKind.None)
                {
                    seenHazards.Add(expected);
                    Assert.That(session.TryGetActiveStageHazard(out BBadsHazardKind active, out double remaining), Is.True);
                    Assert.That(active, Is.EqualTo(expected));
                    Assert.That(remaining, Is.EqualTo(BBadsCampaignSession.StageHazardDurationSeconds).Within(0.01));

                    BBadsUnitCombatModifiers duringHazard = session.GetPlayerUnitCombatModifiers();
                    switch (expected)
                    {
                        case BBadsHazardKind.IronFortification:
                            Assert.That(duringHazard.AttackMultiplier, Is.LessThan(boosted.AttackMultiplier));
                            break;
                        case BBadsHazardKind.FrenzySwarm:
                            Assert.That(duringHazard.Armor, Is.LessThan(boosted.Armor));
                            break;
                        case BBadsHazardKind.VenomSpore:
                            Assert.That(duringHazard.AttackMultiplier, Is.LessThan(boosted.AttackMultiplier));
                            Assert.That(duringHazard.HealthMultiplier, Is.LessThan(boosted.HealthMultiplier));
                            break;
                        case BBadsHazardKind.FrostMist:
                            Assert.That(duringHazard.ChargeRate, Is.LessThan(boosted.ChargeRate));
                            break;
                        case BBadsHazardKind.ThunderStorm:
                            Assert.That(duringHazard.ChargeRate, Is.GreaterThan(boosted.ChargeRate));
                            Assert.That(duringHazard.HealthMultiplier, Is.LessThan(boosted.HealthMultiplier));
                            break;
                    }

                    session.Tick(15.0);
                    Assert.That(session.TryGetActiveStageHazard(out active, out remaining), Is.True);
                    Assert.That(remaining, Is.EqualTo(30.0).Within(0.05));

                    session.Tick(31.0);
                    Assert.That(session.TryGetActiveStageHazard(out _, out _), Is.False);
                }

                session.CompleteStageVictory(remainingHullRatio: 0.95f);
            }

            Assert.That(seenHazards, Is.EquivalentTo(new[]
            {
                BBadsHazardKind.FrenzySwarm,
                BBadsHazardKind.IronFortification,
                BBadsHazardKind.FrostMist,
                BBadsHazardKind.VenomSpore,
                BBadsHazardKind.ThunderStorm
            }));
        }

        [Test]
        public void GetStageCounterHintCoversAllSixHazardsAndBossStages()
        {
            Assert.That(BBadsCampaignRules.GetStageCounterHint(null), Is.EqualTo(string.Empty));

            var expectedStages = new[]
            {
                (Hazard: BBadsHazardKind.None, Stage: BBadsCampaignRules.GetStage(1), Keyword: "Clear Skies"),
                (Hazard: BBadsHazardKind.FrostMist, Stage: BBadsCampaignRules.GetStage(6), Keyword: "Tide Charge"),
                (Hazard: BBadsHazardKind.IronFortification, Stage: BBadsCampaignRules.GetStage(4), Keyword: "Storm Volley"),
                (Hazard: BBadsHazardKind.FrenzySwarm, Stage: BBadsCampaignRules.GetStage(3), Keyword: "Iron Bastion"),
                (Hazard: BBadsHazardKind.VenomSpore, Stage: BBadsCampaignRules.GetStage(8), Keyword: "Venom"),
                (Hazard: BBadsHazardKind.ThunderStorm, Stage: BBadsCampaignRules.GetStage(11), Keyword: "Thunder Storm")
            };

            var hints = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < expectedStages.Length; i++)
            {
                var entry = expectedStages[i];
                Assert.That(entry.Stage.Hazard, Is.EqualTo(entry.Hazard));
                Assert.That(entry.Stage.IsBossStage, Is.False);

                string hint = BBadsCampaignRules.GetStageCounterHint(entry.Stage);
                Assert.That(hint, Is.Not.Null.And.Not.Empty);
                Assert.That(hint, Does.Not.Contain("\n"));
                Assert.That(hint, Does.Contain(entry.Keyword));
                hints.Add(hint);
            }

            Assert.That(hints.Count, Is.EqualTo(expectedStages.Length), "Each hazard kind should have a distinct counter hint.");

            BBadsStageDefinition bossStage = BBadsCampaignRules.GetStage(10);
            Assert.That(bossStage.IsBossStage, Is.True);
            string bossHint = BBadsCampaignRules.GetStageCounterHint(bossStage);
            Assert.That(bossHint, Does.Contain("Frost Mist"));
            Assert.That(bossHint, Does.Contain("Boss"));
            Assert.That(bossHint, Does.Not.Contain("\n"));
        }

        [Test]
        public void VenomPurchasePreviewMatchesThePurchaseAndOpeningHazard()
        {
            var session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(seed: 25u);
            for (int stage = 1; stage < 8; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(1f);
            }
            Assert.That(session.TryGrantBonusItem("iron_crate", false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("venom_flask", false, out _, out _), Is.True);

            int slot = session.Shop.Offers.Single(offer => offer.ItemId == "iron_crate").SlotIndex;
            int offenseSlot = session.Shop.Offers.Single(offer => offer.ItemId == "venom_flask").SlotIndex;
            var attackPreview = session.PreviewVenomSporePurchase(offenseSlot);

            Assert.That(session.TryUpgradeTalent(BBadsTalentKind.SynergyMastery, out _), Is.True);
            int gold = session.Gold;
            var preview = session.PreviewVenomSporePurchase(slot);
            Assert.That(preview.HasValue, Is.True);
            Assert.That(attackPreview.HasValue, Is.True);
            Assert.That(attackPreview.Value.AttackMultiplier, Is.GreaterThan(preview.Value.AttackMultiplier));
            Assert.That(preview.Value.HealthMultiplier, Is.GreaterThan(attackPreview.Value.HealthMultiplier));
            Assert.That(preview.Value.Armor, Is.GreaterThan(attackPreview.Value.Armor));
            Assert.That(session.Gold, Is.EqualTo(gold));
            Assert.That(session.TryBuyOffer(slot, false, out _, out _), Is.True);
            Assert.That(session.PreviewVenomSporePurchase(slot), Is.Null);
            session.BeginStageCombat();
            BBadsUnitCombatModifiers live = session.GetPlayerUnitCombatModifiers();
            Assert.That(live.AttackMultiplier, Is.EqualTo(preview.Value.AttackMultiplier).Within(0.001f));
            Assert.That(live.HealthMultiplier, Is.EqualTo(preview.Value.HealthMultiplier).Within(0.001f));
            Assert.That(live.Armor, Is.EqualTo(preview.Value.Armor).Within(0.001f));
        }

        [Test]
        public void EvaluateShopRecommendationCoversMergeReadySynergyBreakpointDuplicateOfferAndFallback()
        {
            // 1. Fresh run with empty inventory recommends expanding bag or buying an affordable offer.
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: 2026u);
            string initialHint = session.EvaluateShopRecommendation(out int initialSlot);
            Assert.That(initialHint, Does.StartWith("Expand Bag (+2) or buy "));
            Assert.That(initialSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(initialSlot, Is.LessThan(BBadsCampaignRules.ShopSlotCount));

            // 2. Duplicate-offer Tier 2 merge case: own 1 copy in reserve (0 active synergies so breakpoint does not preempt).
            BBadsShopOffer offer0 = session.Shop.Offers[0];
            BBadsShopItemDefinition def0 = BBadsCampaignRules.GetShopItem(offer0.ItemId);
            Assert.That(session.TryGrantBonusItem(offer0.ItemId, toReserve: true, out _, out _), Is.True);
            string duplicateHint = session.EvaluateShopRecommendation(out int duplicateSlot);
            Assert.That(duplicateHint, Is.EqualTo("Buy " + def0.DisplayName + " for a Tier 2 merge!"));
            Assert.That(duplicateSlot, Is.EqualTo(offer0.SlotIndex));

            // 3. Synergy-breakpoint case: move item into active bag so owning 1 active piece lets shop complete 2pc!
            Assert.That(session.TryMoveItemBetweenBagAndReserve(session.Inventory[0].InstanceId, toReserve: false, out _), Is.True);
            string synergyHint = session.EvaluateShopRecommendation(out int synergySlot);
            Assert.That(synergyHint, Does.StartWith("Buy "));
            Assert.That(synergyHint, Does.Contain(" to unlock "));
            Assert.That(synergyHint, Does.Contain("2pc!"));
            Assert.That(synergySlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(synergySlot, Is.LessThan(BBadsCampaignRules.ShopSlotCount));

            // 4. Merge-ready case: grant a second copy of the same Tier 1 item -> Priority 1 overrides shop offers.
            Assert.That(session.TryGrantBonusItem(offer0.ItemId, toReserve: true, out _, out _), Is.True);
            string mergeHint = session.EvaluateShopRecommendation(out int mergeSlot);
            Assert.That(mergeHint, Is.EqualTo("Merge Ready! Click Auto-Merge"));
            Assert.That(mergeSlot, Is.EqualTo(-1));

            // 5. Fallback when broke after merging & spending all gold -> Ready to Deploy!
            Assert.That(session.AutoMergeAll(), Is.EqualTo(1));
            int safety = 0;
            while (safety++ < 24)
            {
                bool spent = false;
                for (int i = 0; i < session.Shop.Offers.Count; i++)
                {
                    if (session.TryBuyOffer(i, toReserve: false, out _, out _))
                    {
                        spent = true;
                        break;
                    }
                }
                if (!spent && !session.TryExpandBag(out _) && !session.TryRefreshShop(out _))
                {
                    break;
                }
            }
            session.AutoMergeAll();
            string deployHint = session.EvaluateShopRecommendation(out int deploySlot);
            Assert.That(deployHint, Is.EqualTo("Ready to Deploy!"));
            Assert.That(deploySlot, Is.EqualTo(-1));
        }

        [Test]
        public async Task WelcomeCrateClaimsOnceBoostsTideChargeAndPersistsAcrossReload()
        {
            BBadsCampaignSession session = await BBadsCampaignSession.LoadAsync(tempSaveDirectory);
            session.StartRun(startStage: 1, seed: 3030u);

            // Fresh run baseline remains untouched until the player opts into the starter crate.
            Assert.That(session.HasClaimedWelcomeCrate, Is.False);
            Assert.That(session.Inventory.Count, Is.EqualTo(0));
            BBadsCombatStatsSnapshot baseline = session.GetEffectiveCombatSnapshot();
            Assert.That(baseline.AttackPower, Is.EqualTo(20f).Within(0.01f));
            Assert.That(baseline.BaseHullMax, Is.EqualTo(100f).Within(0.01f));
            Assert.That(baseline.ChargeRate, Is.EqualTo(1.0f).Within(0.01f));

            // Claim starter crate once -> grants Tier 1 fish_tide into active bag and boosts Tide Charge count.
            Assert.That(session.TryClaimWelcomeCrate(out BBadsOwnedItem granted, out string message), Is.True);
            Assert.That(session.HasClaimedWelcomeCrate, Is.True);
            Assert.That(granted, Is.Not.Null);
            Assert.That(granted.ItemId, Is.EqualTo("fish_tide"));
            Assert.That(granted.EvolutionTier, Is.EqualTo(1));
            Assert.That(granted.InReserve, Is.False);
            Assert.That(message, Is.EqualTo("Starter Crate Claimed: Tide Fish!"));
            Assert.That(session.Inventory.Count, Is.EqualTo(1));
            Assert.That(session.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveCount, Is.EqualTo(1));
            Assert.That(session.ChargeRate, Is.GreaterThan(baseline.ChargeRate));

            // Cannot double-claim within the same run.
            Assert.That(session.TryClaimWelcomeCrate(out BBadsOwnedItem duplicate, out _), Is.False);
            Assert.That(duplicate, Is.Null);
            Assert.That(session.Inventory.Count, Is.EqualTo(1));

            // Save and reload checkpoint -> claimed state & granted fish persist cleanly.
            await session.SaveAsync("Welcome crate checkpoint");
            BBadsCampaignSession reloaded = await BBadsCampaignSession.LoadAsync(tempSaveDirectory);
            Assert.That(reloaded.HasClaimedWelcomeCrate, Is.True);
            Assert.That(reloaded.Inventory.Count, Is.EqualTo(1));
            Assert.That(reloaded.Inventory[0].ItemId, Is.EqualTo("fish_tide"));
            Assert.That(reloaded.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveCount, Is.EqualTo(1));
            Assert.That(reloaded.TryClaimWelcomeCrate(out _, out _), Is.False);

            // Starting a fresh run resets HasClaimedWelcomeCrate and falls back to reserve when the active bag is full.
            reloaded.StartRun(startStage: 1, seed: 3031u);
            Assert.That(reloaded.HasClaimedWelcomeCrate, Is.False);
            for (int i = 0; i < reloaded.BagCapacity; i++)
            {
                Assert.That(reloaded.TryGrantBonusItem("cat_stray", toReserve: false, out _, out _), Is.True);
            }
            Assert.That(reloaded.UsedBagSlots, Is.EqualTo(reloaded.BagCapacity));
            Assert.That(reloaded.TryClaimWelcomeCrate(out BBadsOwnedItem reserveFish, out string reserveMsg), Is.True);
            Assert.That(reserveFish.ItemId, Is.EqualTo("fish_tide"));
            Assert.That(reserveFish.InReserve, Is.True);
            Assert.That(reserveMsg, Is.EqualTo("Starter Crate Claimed: Tide Fish!"));
            Assert.That(reloaded.HasClaimedWelcomeCrate, Is.True);
        }

        [Test]
        public void FormatSynergyBonusSummaryCoversActiveAndInactiveSynergies()
        {
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(null), Is.EqualTo(string.Empty));

            // Inactive synergies show concise 2pc previews.
            IReadOnlyList<BBadsSynergyBonus> emptySynergies = BBadsCampaignRules.EvaluateSynergies(Array.Empty<BBadsOwnedItem>());
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(emptySynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge)),
                Is.EqualTo("2pc: +4% HP/+14% Chg"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(emptySynergies.Single(s => s.Synergy == BBadsSynergyTag.FelineSwarm)),
                Is.EqualTo("2pc: +10% ATK/+8% Chg"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(emptySynergies.Single(s => s.Synergy == BBadsSynergyTag.IronBastion)),
                Is.EqualTo("2pc: +14% HP/+5 ARM"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(emptySynergies.Single(s => s.Synergy == BBadsSynergyTag.StormVolley)),
                Is.EqualTo("2pc: +16% ATK"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(emptySynergies.Single(s => s.Synergy == BBadsSynergyTag.AlchemistVenom)),
                Is.EqualTo("2pc: +8% ATK/+10% Gold"));

            // Active 2pc synergy omits preview prefix and reflects live bonus values.
            var twoTide = new List<BBadsOwnedItem>
            {
                new BBadsOwnedItem(1, "fish_tide", 1, false),
                new BBadsOwnedItem(2, "fish_koi", 1, false)
            };
            BBadsSynergyBonus activeTide2 = BBadsCampaignRules.EvaluateSynergies(twoTide)
                .Single(s => s.Synergy == BBadsSynergyTag.TideCharge);
            Assert.That(activeTide2.IsActive, Is.True);
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(activeTide2), Is.EqualTo("+4% HP/+14% Chg"));

            // Active custom bonuses format individual and combined stat summaries cleanly.
            var customChg = new BBadsSynergyBonus(BBadsSynergyTag.TideCharge, 4, 4, 0f, 0f, 0.35f, 0f, 0f, "synergy_tide_surge");
            var customAtk = new BBadsSynergyBonus(BBadsSynergyTag.StormVolley, 2, 2, 0.18f, 0f, 0f, 0f, 0f, "synergy_storm_overcharge");
            var customArm = new BBadsSynergyBonus(BBadsSynergyTag.IronBastion, 4, 4, 0f, 0f, 0f, 12f, 0f, "synergy_iron_bulwark");
            var customDual = new BBadsSynergyBonus(BBadsSynergyTag.FelineSwarm, 4, 4, 0.20f, 0.15f, 0f, 0f, 0f, "synergy_feline_frenzy");
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(customChg), Is.EqualTo("+35% Chg"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(customAtk), Is.EqualTo("+18% ATK"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(customArm), Is.EqualTo("+12 ARM"));
            Assert.That(BBadsCampaignRules.FormatSynergyBonusSummary(customDual), Is.EqualTo("+20% ATK/+15% HP"));
        }

        [Test]
        public void EndlessMilestoneBoonsGrantScaledBonusGoldAtStages15And20AndClearOnNormalStages()
        {
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(1), Is.EqualTo(0));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(10), Is.EqualTo(0));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(14), Is.EqualTo(0));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(15), Is.EqualTo(1));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(16), Is.EqualTo(0));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(20), Is.EqualTo(2));
            Assert.That(BBadsCampaignSession.GetEndlessMilestoneTier(25), Is.EqualTo(3));

            Assert.That(BBadsCampaignSession.ComputeEndlessMilestoneBonusGold(14), Is.EqualTo(0));
            Assert.That(BBadsCampaignSession.ComputeEndlessMilestoneBonusGold(15), Is.EqualTo(8));
            Assert.That(BBadsCampaignSession.ComputeEndlessMilestoneBonusGold(20), Is.EqualTo(10));
            Assert.That(BBadsCampaignSession.ComputeEndlessMilestoneBonusGold(25), Is.EqualTo(12));

            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: 5150u);

            for (int stage = 1; stage <= 14; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(remainingHullRatio: 0.90f);
                Assert.That(session.LastEndlessMilestoneGold, Is.EqualTo(0));
                Assert.That(session.LastEndlessMilestoneSummary, Is.EqualTo(string.Empty));
            }

            // Stage 15 (Campaign finale / Endless gateway milestone tier 1: +8g boon)
            BBadsStageDefinition stage15 = session.CurrentStage;
            Assert.That(stage15.StageNumber, Is.EqualTo(15));
            int expectedBaseStage15Gold = BBadsCampaignRules.ComputeStageGoldReward(stage15, 3, 0, 1f);
            Assert.That(session.BeginStageCombat(), Is.True);
            int stage15Earned = session.CompleteStageVictory(remainingHullRatio: 0.95f);
            Assert.That(stage15Earned, Is.EqualTo(expectedBaseStage15Gold + 8));
            Assert.That(session.LastEndlessMilestoneStage, Is.EqualTo(15));
            Assert.That(session.LastEndlessMilestoneTier, Is.EqualTo(1));
            Assert.That(session.LastEndlessMilestoneGold, Is.EqualTo(8));
            Assert.That(session.LastEndlessMilestoneSummary, Does.Contain("Stage 15"));
            Assert.That(session.LastEndlessMilestoneSummary, Does.Contain("+8g"));

            // Stages 16..19 are non-milestone endless stages -> clear last milestone state.
            for (int stage = 16; stage <= 19; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(remainingHullRatio: 0.85f);
                Assert.That(session.LastEndlessMilestoneStage, Is.EqualTo(0));
                Assert.That(session.LastEndlessMilestoneTier, Is.EqualTo(0));
                Assert.That(session.LastEndlessMilestoneGold, Is.EqualTo(0));
                Assert.That(session.LastEndlessMilestoneSummary, Is.EqualTo(string.Empty));
            }

            // Stage 20 (Endless Wave 5 / Milestone tier 2: +10g boon)
            BBadsStageDefinition stage20 = session.CurrentStage;
            Assert.That(stage20.StageNumber, Is.EqualTo(20));
            int expectedBaseStage20Gold = BBadsCampaignRules.ComputeStageGoldReward(stage20, 1, 0, 1f);
            Assert.That(session.BeginStageCombat(), Is.True);
            int stage20Earned = session.CompleteStageVictory(remainingHullRatio: 0.80f);
            Assert.That(stage20Earned, Is.EqualTo(expectedBaseStage20Gold + 10));
            Assert.That(session.LastEndlessMilestoneStage, Is.EqualTo(20));
            Assert.That(session.LastEndlessMilestoneTier, Is.EqualTo(2));
            Assert.That(session.LastEndlessMilestoneGold, Is.EqualTo(10));
            Assert.That(session.LastEndlessMilestoneSummary, Does.Contain("Stage 20"));
            Assert.That(session.LastEndlessMilestoneSummary, Does.Contain("+10g"));
        }

        [Test]
        public void FormatCampaignToggleLabelTracksOverlayWelcomeCrateRecommendationsAndCombat()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop"));
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: true), Is.EqualTo("Close Shop"));

            session.StartRun(startStage: 1, seed: 2026u);
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop · 12g · [FREE]"));
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: true), Is.EqualTo("Close Shop"));

            // Claim starter crate -> [FREE] clears and switches to [REC] while offers are affordable.
            Assert.That(session.TryClaimWelcomeCrate(out _, out _), Is.True);
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop · 12g · [REC]"));

            // Spend gold until no offer is affordable and merge any duplicates -> plain gold badge.
            int safety = 0;
            while (safety++ < 24)
            {
                bool spent = false;
                for (int i = 0; i < session.Shop.Offers.Count; i++)
                {
                    if (session.TryBuyOffer(i, toReserve: false, out _, out _))
                    {
                        spent = true;
                        break;
                    }
                }
                if (!spent && !session.TryExpandBag(out _) && !session.TryRefreshShop(out _))
                {
                    break;
                }
            }
            session.AutoMergeAll();
            Assert.That(session.HasRecommendedShopAction(), Is.False);
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop · " + session.Gold + "g"));

            // Owning a mergeable duplicate restores [REC] even with low gold.
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);
            Assert.That(session.HasRecommendedShopAction(), Is.True);
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop · " + session.Gold + "g · [REC]"));

            // Entering combat suppresses intermission tags while keeping live gold visible.
            Assert.That(session.BeginStageCombat(), Is.True);
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop · " + session.Gold + "g"));

            // Ending the run returns to plain Shop label.
            session.CompleteStageDefeat();
            Assert.That(session.FormatCampaignToggleLabel(isOverlayOpen: false), Is.EqualTo("Shop"));
        }

        [Test]
        public void AutoPlaceReserveToBagMovesFittingItemsUpdatesSynergiesAndRespectsCapacity()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: 6060u);

            Assert.That(session.ReserveItems, Is.Empty);
            Assert.That(session.AutoPlaceReserveToBag(), Is.EqualTo(0));

            // Place two Tide Charge items in reserve -> synergy inactive until moved to bag.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: true, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("fish_koi", toReserve: true, out _, out _), Is.True);
            Assert.That(session.ReserveItems.Count, Is.EqualTo(2));
            Assert.That(session.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).IsActive, Is.False);

            int placed = session.AutoPlaceReserveToBag();
            Assert.That(placed, Is.EqualTo(2));
            Assert.That(session.ReserveItems, Is.Empty);
            Assert.That(session.UsedReserveSlots, Is.EqualTo(0));
            Assert.That(session.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveTier, Is.EqualTo(2));

            // Fill remaining bag capacity down to 1 free slot, then add a 1-slot and a 2-slot item to reserve.
            while (session.UsedBagSlots < session.BagCapacity - 1)
            {
                Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: false, out _, out _), Is.True);
            }
            Assert.That(session.BagCapacity - session.UsedBagSlots, Is.EqualTo(1));
            Assert.That(session.TryGrantBonusItem("cat_rocket", toReserve: true, out _, out _), Is.True); // 2 slots
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);  // 1 slot
            Assert.That(session.ReserveItems.Count, Is.EqualTo(2));

            int partialPlaced = session.AutoPlaceReserveToBag();
            Assert.That(partialPlaced, Is.EqualTo(1));
            Assert.That(session.ReserveItems.Count, Is.EqualTo(1));
            Assert.That(session.ReserveItems[0].ItemId, Is.EqualTo("cat_rocket"));
            Assert.That(session.UsedBagSlots, Is.EqualTo(session.BagCapacity));
            Assert.That(session.AutoPlaceReserveToBag(), Is.EqualTo(0));
        }

        [Test]
        public void FormatNextSynergyGoalTracksClosestBreakpointAndScalesAcrossTiers()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo(string.Empty));

            session.StartRun(startStage: 1, seed: 7101u);
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo(string.Empty));

            // Reserve-only items do not count toward active synergy progress.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: true, out BBadsOwnedItem tide1, out _), Is.True);
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo(string.Empty));

            // Moving fish_tide to active bag creates a 1/2 Tide Charge goal.
            Assert.That(session.TryMoveItemBetweenBagAndReserve(tide1.InstanceId, toReserve: false, out _), Is.True);
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo("Next Synergy: Tide Charge 1/2 (+4% HP / +14% Chg)"));

            // With Tide Charge 2/4 (2-away) and Feline Swarm 1/2 (1-away), the closest 1-away goal wins.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: false, out _, out _), Is.True);
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo("Next Synergy: Feline Swarm 1/2 (+10% ATK / +8% Chg)"));

            // With Tide Charge 3/4 (1-away from 4pc) and Feline Swarm 1/2 (1-away from 2pc), higher tier breakpoint wins.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            Assert.That(session.FormatNextSynergyGoal(), Is.EqualTo("Next Synergy: Tide Charge 3/4 (+8% HP / +29% Chg)"));

            // When the only started synergy reaches 6/6 (maxed), no next synergy goal remains.
            BBadsCampaignSession maxedSession = BBadsCampaignSession.CreateInMemory();
            maxedSession.StartRun(startStage: 1, seed: 7102u);
            for (int i = 0; i < 6; i++)
            {
                Assert.That(maxedSession.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            }
            Assert.That(maxedSession.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveTier, Is.EqualTo(6));
            Assert.That(maxedSession.FormatNextSynergyGoal(), Is.EqualTo(string.Empty));
        }

        [Test]
        public void OfferAdvancesSynergyBreakpointDetectsMatchingOffersAndExcludesPurchasedOrInvalid()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            Assert.That(session.OfferAdvancesSynergyBreakpoint(0), Is.False);

            session.StartRun(startStage: 1, seed: 2026u);
            Assert.That(session.OfferAdvancesSynergyBreakpoint(-1), Is.False);
            Assert.That(session.OfferAdvancesSynergyBreakpoint(BBadsCampaignRules.ShopSlotCount), Is.False);
            for (int i = 0; i < session.Shop.Offers.Count; i++)
            {
                Assert.That(session.OfferAdvancesSynergyBreakpoint(i), Is.False,
                    "Empty bag cannot reach a 2pc breakpoint from a single offer.");
            }

            // Grant one copy of offer 0's item into active bag so offer 0 completes a 2pc synergy breakpoint.
            BBadsShopOffer offer0 = session.Shop.Offers[0];
            BBadsShopItemDefinition def0 = BBadsCampaignRules.GetShopItem(offer0.ItemId);
            Assert.That(session.TryGrantBonusItem(def0.Id, toReserve: false, out _, out _), Is.True);
            Assert.That(session.OfferAdvancesSynergyBreakpoint(0), Is.True);

            for (int i = 0; i < session.Shop.Offers.Count; i++)
            {
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(session.Shop.Offers[i].ItemId);
                bool expected = session.ActiveSynergies.Single(s => s.Synergy == def.PrimarySynergy).ActiveCount == 1
                    || (def.SecondarySynergy.HasValue
                        && def.SecondarySynergy.Value != def.PrimarySynergy
                        && session.ActiveSynergies.Single(s => s.Synergy == def.SecondarySynergy.Value).ActiveCount == 1);
                Assert.That(session.OfferAdvancesSynergyBreakpoint(i), Is.EqualTo(expected));
            }

            // Purchasing offer 0 clears its breakpoint eligibility.
            Assert.That(session.TryBuyOffer(0, toReserve: false, out _, out _), Is.True);
            Assert.That(session.OfferAdvancesSynergyBreakpoint(0), Is.False);

            // Entering combat disables shop offer checks.
            Assert.That(session.BeginStageCombat(), Is.True);
            for (int i = 0; i < BBadsCampaignRules.ShopSlotCount; i++)
            {
                Assert.That(session.OfferAdvancesSynergyBreakpoint(i), Is.False);
            }
        }

        [Test]
        public void TrySellAllReserveLiquidatesReserveAtStandardValuePreservesActiveBagAndRespectsIntermission()
        {
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            Assert.That(session.TrySellAllReserve(out int idleSold, out int idleGold), Is.False);
            Assert.That(idleSold, Is.EqualTo(0));
            Assert.That(idleGold, Is.EqualTo(0));

            session.StartRun(startStage: 1, seed: 7070u);
            Assert.That(session.TrySellAllReserve(out int emptySold, out int emptyGold), Is.False);
            Assert.That(emptySold, Is.EqualTo(0));
            Assert.That(emptyGold, Is.EqualTo(0));

            // Mix active bag and reserve items.
            Assert.That(session.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("fish_koi", toReserve: true, out _, out _), Is.True);

            int expectedRefund = BBadsCampaignRules.GetSellRefund("cat_stray", 1)
                + BBadsCampaignRules.GetSellRefund("fish_koi", 1);
            Assert.That(session.ComputeReserveSellValue(), Is.EqualTo(expectedRefund));
            int goldBefore = session.Gold;
            float atkBefore = session.Stats.GetValue(BBadsStatKeys.AttackPower);

            Assert.That(session.TrySellAllReserve(out int sold, out int earned), Is.True);
            Assert.That(sold, Is.EqualTo(2));
            Assert.That(earned, Is.EqualTo(expectedRefund));
            Assert.That(session.Gold, Is.EqualTo(goldBefore + expectedRefund));
            Assert.That(session.ReserveItems, Is.Empty);
            Assert.That(session.UsedReserveSlots, Is.EqualTo(0));
            Assert.That(session.ComputeReserveSellValue(), Is.EqualTo(0));
            Assert.That(session.Inventory.Count, Is.EqualTo(1));
            Assert.That(session.Inventory[0].ItemId, Is.EqualTo("fish_tide"));
            Assert.That(session.Inventory[0].InReserve, Is.False);
            Assert.That(session.Stats.GetValue(BBadsStatKeys.AttackPower), Is.EqualTo(atkBefore).Within(0.001f));

            // Second call with empty reserve returns false cleanly.
            Assert.That(session.TrySellAllReserve(out int secondSold, out int secondGold), Is.False);
            Assert.That(secondSold, Is.EqualTo(0));
            Assert.That(secondGold, Is.EqualTo(0));

            // Evolved Tier 2 item in reserve liquidates at Tier 2 sell value.
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out BBadsOwnedItem stray1, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out BBadsOwnedItem stray2, out _), Is.True);
            Assert.That(session.TryMergeItems(stray2.InstanceId, stray1.InstanceId, out BBadsOwnedItem evolvedStray, out _), Is.True);
            Assert.That(evolvedStray.EvolutionTier, Is.EqualTo(2));
            Assert.That(evolvedStray.InReserve, Is.True);

            int tier2Refund = BBadsCampaignRules.GetSellRefund("cat_stray", 2);
            int goldBeforeTier2 = session.Gold;
            Assert.That(session.TrySellAllReserve(out int tier2Sold, out int tier2Gold), Is.True);
            Assert.That(tier2Sold, Is.EqualTo(1));
            Assert.That(tier2Gold, Is.EqualTo(tier2Refund));
            Assert.That(session.Gold, Is.EqualTo(goldBeforeTier2 + tier2Refund));
            Assert.That(session.ReserveItems, Is.Empty);

            // Selling reserve is blocked outside intermission.
            Assert.That(session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);
            Assert.That(session.BeginStageCombat(), Is.True);
            Assert.That(session.TrySellAllReserve(out int combatSold, out int combatGold), Is.False);
            Assert.That(combatSold, Is.EqualTo(0));
            Assert.That(combatGold, Is.EqualTo(0));
            Assert.That(session.ReserveItems.Count, Is.EqualTo(1));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;
using Test.Application.BBads;
using Test.Application.TrunkDuel;
using Test.Domain.BBads;
using Test.Domain.TrunkDuel;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class IndustryBalanceAuditTests
    {
        private static readonly List<BalanceTelemetryReport> CollectedReports = new List<BalanceTelemetryReport>();

        [OneTimeSetUp]
        public void ClearCollected() => CollectedReports.Clear();

        [OneTimeTearDown]
        public void ExportDigestIfRequested()
        {
            string digestDir = Environment.GetEnvironmentVariable("AWITH_PLAYTEST_DIGEST_DIR");
            if (string.IsNullOrWhiteSpace(digestDir) || CollectedReports.Count == 0)
                return;

            Directory.CreateDirectory(digestDir);
            var sb = new StringBuilder();
            sb.AppendLine("# Industry Meta & Build Balance Delta Summary");
            sb.AppendLine();
            for (int i = 0; i < CollectedReports.Count; i++)
                sb.AppendLine(CollectedReports[i].ToMarkdown(maxTags: 10));
            File.WriteAllText(Path.Combine(digestDir, "industry-balance-summary.md"), sb.ToString(), Encoding.UTF8);
        }

        [Test]
        public void BBadsShopSmoothingPreventsDuplicatesEnforcesRarePityAndSupportsActiveSynergy()
        {
            // 1. Within-shop anti-duplication across 60 rolls on Stage 1 (5 Common items, 4 shop slots).
            for (uint seed = 1; seed <= 60; seed++)
            {
                BBadsShopState shop = BBadsCampaignRules.RollShopSmoothed(
                    seed, stageNumber: 1, rollCounter: (int)seed, refreshCountThisIntermission: 0,
                    existingOffers: null, preferredSynergies: null, nonRareStreak: 0);
                var distinctIds = new HashSet<string>(shop.Offers.Select(o => o.ItemId), StringComparer.OrdinalIgnoreCase);
                Assert.That(distinctIds.Count, Is.EqualTo(shop.Offers.Count),
                    $"Smoothed shop roll on seed {seed} should avoid duplicate offers within the same roll.");
            }

            // 2. Rare+ pity (Slay the Spire style): at Shop Level >= 2 (Stage 3+) with nonRareStreak >= 4, guarantee Rare+.
            for (uint seed = 100; seed <= 140; seed++)
            {
                BBadsShopState shop = BBadsCampaignRules.RollShopSmoothed(
                    seed, stageNumber: 3, rollCounter: (int)seed, refreshCountThisIntermission: 1,
                    existingOffers: null, preferredSynergies: null, nonRareStreak: 4);
                bool hasRareOrHigher = shop.Offers.Any(o => BBadsCampaignRules.GetShopItem(o.ItemId).Rarity >= 2);
                Assert.That(hasRareOrHigher, Is.True, $"Rare+ pity failed on seed {seed}.");
            }

            // 3. Synergy offering smoothing (Backpack Battles style): on 2nd+ refresh with a preferred synergy, guarantee a match.
            foreach (BBadsSynergyTag synergy in Enum.GetValues(typeof(BBadsSynergyTag)))
            {
                for (uint seed = 200; seed <= 215; seed++)
                {
                    BBadsShopState shop = BBadsCampaignRules.RollShopSmoothed(
                        seed, stageNumber: 4, rollCounter: (int)seed, refreshCountThisIntermission: 2,
                        existingOffers: null, preferredSynergies: new[] { synergy }, nonRareStreak: 0);
                    bool offersSynergy = shop.Offers.Any(o =>
                    {
                        BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(o.ItemId);
                        return def.PrimarySynergy == synergy || def.SecondarySynergy == synergy;
                    });
                    Assert.That(offersSynergy, Is.True, $"Synergy smoothing failed for {synergy} on seed {seed}.");
                }
            }
        }

        [Test]
        public void BBadsFiveSynergyArchetypesMaintainViabilityParityAndItemDeltaHealth()
        {
            BBadsSynergyTag[] archetypes =
            {
                BBadsSynergyTag.TideCharge,
                BBadsSynergyTag.FelineSwarm,
                BBadsSynergyTag.IronBastion,
                BBadsSynergyTag.StormVolley,
                BBadsSynergyTag.AlchemistVenom
            };

            var samples = new List<BalanceRunSample>(archetypes.Length * 8);
            for (int a = 0; a < archetypes.Length; a++)
            {
                BBadsSynergyTag targetSynergy = archetypes[a];
                for (int s = 0; s < 8; s++)
                {
                    int seed = 5000 + (a * 100) + s;
                    samples.Add(RunBBadsSynergyArchetypeTrial(seed, targetSynergy));
                }
            }

            BalanceTelemetryReport report = BalanceTelemetryAnalyzer.Analyze(
                "BBads-5Synergy-Meta",
                samples,
                new BalanceHealthGate(
                    minArchetypeWinRate: 0.50,
                    maxArchetypeWinRate: 1.0,
                    maxArchetypeWinRateSpread: 0.50,
                    minNormalizedDiversity: 0.88,
                    maxTagWinRateDelta: 0.55,
                    minTagWinRateDelta: -0.55,
                    minSamplesForTagGate: 6));

            CollectedReports.Add(report);
            TestContext.Out.WriteLine(report.ToMarkdown(maxTags: 10));
            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
        }

        [Test]
        public async Task M001FourFactionArchetypesAndRelicsMaintainMetaDiversityAndDeltaHealth()
        {
            DuelRules layout = await DuelCatalog.LoadAsync();
            (string Name, int[] Deck)[] factionArchetypes =
            {
                ("Dawnwatch", new[] { 101, 102, 103, 104 }),
                ("Ironroot", new[] { 105, 106, 107, 108 }),
                ("Stormspire", new[] { 109, 110, 111, 112 }),
                ("Voidlantern", new[] { 113, 114, 115, 116 })
            };

            int[] stagePool = { 10, 12, 14, 15 };
            var samples = new List<BalanceRunSample>();
            int seedCursor = 7000;
            for (int f = 0; f < factionArchetypes.Length; f++)
            {
                var (factionName, deck) = factionArchetypes[f];
                for (int st = 0; st < stagePool.Length; st++)
                {
                    int stage = stagePool[st];
                    for (int trial = 0; trial < 4; trial++)
                    {
                        int seed = seedCursor++;
                        samples.Add(RunM001FactionStageTrial(layout, seed, factionName, deck, stage));
                    }
                }
            }

            BalanceTelemetryReport report = BalanceTelemetryAnalyzer.Analyze(
                "M001-4Faction-Relic-Meta",
                samples,
                new BalanceHealthGate(
                    minArchetypeWinRate: 0.50,
                    maxArchetypeWinRate: 1.0,
                    maxArchetypeWinRateSpread: 0.45,
                    minNormalizedDiversity: 0.90,
                    maxTagWinRateDelta: 0.45,
                    minTagWinRateDelta: -0.45,
                    minSamplesForTagGate: 5));

            CollectedReports.Add(report);
            TestContext.Out.WriteLine(report.ToMarkdown(maxTags: 10));
            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
        }

        private static BalanceRunSample RunBBadsSynergyArchetypeTrial(int seed, BBadsSynergyTag targetSynergy)
        {
            var rng = new Random(seed);
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: (uint)seed);

            int stagesCleared = 0;
            double totalSeconds = 0.0;
            var pickedItems = new List<string>();

            for (int stage = 1; stage <= BBadsCampaignRules.CampaignStageCount; stage++)
            {
                if (!session.HasClaimedWelcomeCrate && session.TryClaimWelcomeCrate(out BBadsOwnedItem crate, out _))
                    pickedItems.Add(crate.ItemId);

                // Spend stars on core talents.
                if (session.AvailableStars >= 2)
                {
                    if (!session.TryUpgradeTalent(BBadsTalentKind.ChargeRate, out _))
                        if (!session.TryUpgradeTalent(BBadsTalentKind.SynergyMastery, out _))
                            session.TryUpgradeTalent(BBadsTalentKind.BagCapacity, out _);
                }

                // Expand bag when tight.
                if (session.UsedBagSlots >= session.BagCapacity - 1 && session.GetCurrentExpandBagCost() > 0 &&
                    session.Gold >= session.GetCurrentExpandBagCost())
                {
                    session.TryExpandBag(out _);
                }

                // Focused archetype shopping: prioritize target synergy + merges, using up to 2 smoothed refreshes.
                for (int pass = 0; pass < 3; pass++)
                {
                    BuyPreferredBBadsOffers(session, targetSynergy, pickedItems);
                    session.AutoMergeAll();
                    session.AutoPlaceReserveToBag();
                    if (pass < 2 && session.Gold >= session.GetCurrentRefreshCost() + 4)
                    {
                        if (!session.TryRefreshShop(out _))
                            break;
                    }
                    else
                    {
                        break;
                    }
                }

                // Fallback buy if bag still under-populated early.
                if (session.UsedBagSlots < Math.Min(4, session.BagCapacity))
                {
                    for (int i = 0; i < session.Shop.Offers.Count; i++)
                    {
                        BBadsShopOffer offer = session.Shop.Offers[i];
                        if (!offer.IsPurchased && session.TryBuyOffer(i, toReserve: false, out BBadsOwnedItem bought, out _))
                            pickedItems.Add(bought.ItemId);
                    }
                    session.AutoMergeAll();
                }

                Assert.That(session.BeginStageCombat(), Is.True);
                BBadsStageDefinition def = session.CurrentStage;
                BBadsCombatStatsSnapshot stats = session.GetEffectiveCombatSnapshot();
                BBadsUnitCombatModifiers mods = session.GetPlayerUnitCombatModifiers();

                double stageDuration = def.WaveCount * 16.0;
                double playerPower =
                    (stats.AttackPower * mods.AttackMultiplier * stats.ChargeRate * (1.0 + stats.ActiveSynergyCount * 0.14)) +
                    (stats.Armor * 4.5) +
                    (stats.BaseHullMax * 0.35);

                double hazardPenalty = def.Hazard switch
                {
                    BBadsHazardKind.FrostMist => 1.06,
                    BBadsHazardKind.IronFortification => 1.08,
                    BBadsHazardKind.FrenzySwarm => 1.10,
                    BBadsHazardKind.VenomSpore => 1.07,
                    BBadsHazardKind.ThunderStorm => 0.96,
                    _ => 1.0
                };
                double requiredPower = (52.0 + (def.EnemyWaveBudget * 0.85)) * hazardPenalty * (def.IsBossStage ? 1.10 : 1.0);
                double effectivePower = playerPower * (0.94 + (rng.NextDouble() * 0.12));

                session.Tick(stageDuration);
                totalSeconds += stageDuration;

                if (effectivePower >= requiredPower)
                {
                    float remainingHull = (float)Math.Clamp(0.45 + ((effectivePower - requiredPower) / Math.Max(1.0, requiredPower)) * 0.85, 0.25, 1.0);
                    session.CompleteStageVictory(remainingHull);
                    stagesCleared++;
                }
                else
                {
                    session.CompleteStageDefeat();
                    break;
                }
            }

            return new BalanceRunSample(
                seed,
                archetypeId: BBadsCampaignRules.GetSynergyDisplayName(targetSynergy),
                won: stagesCleared == BBadsCampaignRules.CampaignStageCount,
                progressScore: stagesCleared,
                simulatedSeconds: totalSeconds,
                tags: pickedItems);
        }

        private static void BuyPreferredBBadsOffers(BBadsCampaignSession session, BBadsSynergyTag targetSynergy, List<string> pickedItems)
        {
            var ownedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < session.Inventory.Count; i++)
            {
                string id = session.Inventory[i].ItemId;
                ownedCounts[id] = ownedCounts.TryGetValue(id, out int c) ? c + 1 : 1;
            }

            // Rank slots by target synergy match, merge potential, and rarity.
            var candidates = new List<(int Slot, int Score)>();
            for (int i = 0; i < session.Shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = session.Shop.Offers[i];
                if (offer.IsPurchased || session.Gold < offer.Cost) continue;
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(offer.ItemId);
                bool matchesTarget = def.PrimarySynergy == targetSynergy || def.SecondarySynergy == targetSynergy;
                bool merges = ownedCounts.ContainsKey(def.Id);
                int score = (matchesTarget ? 50 : 0) + (merges ? 30 : 0) + (def.Rarity * 10);
                if (matchesTarget || merges || def.Rarity >= 3)
                    candidates.Add((i, score));
            }
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

            for (int i = 0; i < candidates.Count; i++)
            {
                int slot = candidates[i].Slot;
                if (session.TryBuyOffer(slot, toReserve: false, out BBadsOwnedItem bought, out _) ||
                    session.TryBuyOffer(slot, toReserve: true, out bought, out _))
                {
                    pickedItems.Add(bought.ItemId);
                }
            }
        }

        private static BalanceRunSample RunM001FactionStageTrial(
            DuelRules layout,
            int seed,
            string factionName,
            int[] deck,
            int stageNumber)
        {
            var rng = new Random(seed);
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory((uint)seed);
            var equippedRelicNames = new List<string>();

            // Progress through campaign prerequisites (at least through Ch3 Stage 12 so all 4 full faction rosters are unlockable).
            int prereqMax = Math.Max(12, stageNumber - 1);
            for (int s = 1; s <= prereqMax; s++)
            {
                session.RecordStageOutcome(s, victory: true, remainingLife: 3, battleDurationSeconds: 10);
                if (session.HasPendingRelicDraft && session.CurrentDraftChoices.Count > 0 && equippedRelicNames.Count < (stageNumber >= 12 ? 3 : 2))
                {
                    TrunkDuelRelicSpec pick = session.CurrentDraftChoices[rng.Next(session.CurrentDraftChoices.Count)];
                    if (session.TryPickDraftRelic(pick.Id, out _))
                        equippedRelicNames.Add(pick.Name);
                }
            }

            // Grant shards from standard replay/farming clears so every 4-hero faction deck can be unlocked & upgraded.
            int farmClears = stageNumber >= 12 ? 12 : 6;
            for (int extra = 0; extra < farmClears; extra++)
            {
                session.RecordStageOutcome(Math.Max(1, stageNumber - 1), victory: true, remainingLife: 3, battleDurationSeconds: 10);
            }

            for (int i = 0; i < deck.Length; i++)
            {
                int heroId = deck[i];
                if (!session.UnlockedHeroIds.Contains(heroId))
                    Assert.That(session.TryUnlockHero(heroId, out string unlockReason), Is.True, $"Failed to unlock hero {heroId}: {unlockReason}");
            }

            // Promote faction deck proportionally to campaign progression (2-star by Ch2, 3-star by Ch3-4).
            int promotionsPerHero = stageNumber >= 12 ? 2 : 1;
            for (int p = 0; p < promotionsPerHero; p++)
            {
                for (int i = 0; i < deck.Length; i++)
                    session.TryPromoteHeroStar(deck[i]);
            }

            Assert.That(session.TrySetActiveDeck(deck, out string deckReason), Is.True, deckReason);

            TrunkDuelCampaignBattle battle = session.StartBattle(stageNumber, layout);
            // Spend food to maximize board width; only merge when food permits immediate refill (preserves unit count).
            while (battle.Match.TrySummon())
            {
            }
            battle.AutoArrangeFormation();

            Assert.That(battle.Match.Ready(), Is.True);
            int ticks = 0;
            while (battle.Match.Phase == DuelPhase.Fighting && ticks < 2000)
            {
                battle.Match.Step();
                ticks++;
            }

            TrunkDuelStageClearResult result = battle.Complete();
            return new BalanceRunSample(
                seed,
                archetypeId: factionName,
                won: result.Victory,
                progressScore: result.Victory ? (100.0 + battle.AllyHealthPercent) : (100.0 - (battle.EnemiesAlive * 20.0)),
                simulatedSeconds: ticks / (double)DuelSession.TicksPerSecond,
                tags: equippedRelicNames);
        }
    }
}

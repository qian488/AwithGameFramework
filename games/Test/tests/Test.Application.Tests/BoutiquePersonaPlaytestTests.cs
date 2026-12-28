using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;
using Test.Application.BBads;
using Test.Application.Combat;
using Test.Application.TrunkDuel;
using Test.Domain.BBads;
using Test.Domain.Combat;
using Test.Domain.TrunkDuel;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class BoutiquePersonaPlaytestTests
    {
        private static readonly List<PersonaPlaytestReport> CollectedReports = new List<PersonaPlaytestReport>();
        private static readonly Dictionary<(string Scenario, PlaytestPersonaKind Persona), List<TrialEvidence>> CollectedTrials =
            new Dictionary<(string, PlaytestPersonaKind), List<TrialEvidence>>();

        private sealed record TrialEvidence(
            int Seed, int ClearedCheckpoints, bool Cleared, bool SoftLocked, double SimulatedSeconds,
            int Decisions, string FailureReason, IReadOnlyDictionary<string, double> Metrics);

        [OneTimeSetUp]
        public void ClearCollectedReports()
        {
            CollectedReports.Clear();
            CollectedTrials.Clear();
        }

        [OneTimeTearDown]
        public void ExportDigestIfRequested()
        {
            string digestDir = Environment.GetEnvironmentVariable("AWITH_PLAYTEST_DIGEST_DIR");
            if (string.IsNullOrWhiteSpace(digestDir) || CollectedReports.Count == 0)
                return;

            Directory.CreateDirectory(digestDir);
            var reports = CollectedReports.Select(report =>
            {
                var trials = CollectedTrials[(report.ScenarioId, report.Persona)];
                var counts = new SortedDictionary<int, int>(
                    trials.GroupBy(trial => trial.ClearedCheckpoints).ToDictionary(group => group.Key, group => group.Count()));
                return new
                {
                    scenario = report.ScenarioId,
                    persona = report.Persona.ToString(),
                    trials = report.TrialCount,
                    winRate = report.WinRate,
                    softLockRate = report.SoftLockRate,
                    avgSeconds = report.AverageSimulatedSeconds,
                    p95Seconds = report.P95SimulatedSeconds,
                    avgDecisions = report.AverageDecisions,
                    passed = report.Passed,
                    firstClearCount = report.TrialCount - counts.GetValueOrDefault(0),
                    trialsByClearedCheckpoints = counts,
                    trialEvidence = trials
                };
            }).ToArray();

            var markdown = new StringBuilder(PersonaPlaytestRunner.FormatMarkdownSummary(CollectedReports));
            markdown.AppendLine();
            markdown.AppendLine("### First checkpoint and progress distribution");
            markdown.AppendLine();
            markdown.AppendLine("The first checkpoint is Chapter 1 for Rain Pass and Stage 1 for BBads and M001. The distribution shows cleared checkpoints → trial count.");
            markdown.AppendLine();
            markdown.AppendLine("| Scenario | Persona | First checkpoint | Cleared checkpoints → trials |");
            markdown.AppendLine("| --- | --- | ---: | --- |");
            foreach (var report in reports.OrderBy(report => report.scenario, StringComparer.Ordinal))
            {
                string distribution = string.Join(", ", report.trialsByClearedCheckpoints.Select(
                    pair => FormattableString.Invariant($"{pair.Key} → {pair.Value}")));
                markdown.AppendLine(FormattableString.Invariant(
                    $"| {report.scenario} | {report.persona} | {report.firstClearCount}/{report.trials} | {distribution} |"));
            }
            markdown.AppendLine();
            markdown.AppendLine("The JSON companion includes each trial's seed, stopping reason and scenario metrics.");
            File.WriteAllText(Path.Combine(digestDir, "l1-persona-summary.md"), markdown.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(digestDir, "l1-persona-summary.json"),
                JsonSerializer.Serialize(new { reports }, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true
                }), Encoding.UTF8);
        }

        private static PersonaPlaytestReport RunScenario(string scenario, PlaytestPersonaKind persona, int trialCount, int baseSeed,
            Func<int, PlaytestTrialResult> executeTrial, PlaytestBalanceGate gate, string progressMetric = "stagesCleared")
        {
            var trials = new List<TrialEvidence>(trialCount);
            CollectedTrials.Add((scenario, persona), trials);
            return PersonaPlaytestRunner.Run(scenario, persona, trialCount, baseSeed, seed =>
            {
                PlaytestTrialResult result = executeTrial(seed);
                trials.Add(new TrialEvidence(result.Seed, (int)result.Metrics[progressMetric],
                    result.Cleared, result.SoftLocked, result.SimulatedSeconds, result.DecisionsCount,
                    result.FailureReason, result.Metrics));
                return result;
            }, gate);
        }

        [Test]
        public void RainPassPersonaBotsValidateSixChapterProgressionAndZeroSoftLocks()
        {
            PersonaPlaytestReport novice = RunScenario(
                "RainPass-6Ch",
                PlaytestPersonaKind.Novice,
                trialCount: 6,
                baseSeed: 101,
                seed => RunRainPassCampaignTrial(seed, PlaytestPersonaKind.Novice),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 1.0, maxSoftLockRate: 0.0, minAverageSimulatedSeconds: 15.0),
                progressMetric: "chaptersCleared");

            PersonaPlaytestReport standard = RunScenario(
                "RainPass-6Ch",
                PlaytestPersonaKind.Standard,
                trialCount: 8,
                baseSeed: 202,
                seed => RunRainPassCampaignTrial(seed, PlaytestPersonaKind.Standard),
                new PlaytestBalanceGate(minWinRate: 0.75, maxWinRate: 1.0, maxSoftLockRate: 0.0, minAverageSimulatedSeconds: 30.0),
                progressMetric: "chaptersCleared");

            PersonaPlaytestReport optimal = RunScenario(
                "RainPass-6Ch",
                PlaytestPersonaKind.Optimal,
                trialCount: 8,
                baseSeed: 303,
                seed => RunRainPassCampaignTrial(seed, PlaytestPersonaKind.Optimal),
                new PlaytestBalanceGate(
                    minWinRate: 1.0,
                    maxWinRate: 1.0,
                    maxSoftLockRate: 0.0,
                    minAverageSimulatedSeconds: 20.0,
                    minMetricAverages: new Dictionary<string, double> { ["deflects"] = 6.0, ["chaptersCleared"] = 6.0 }),
                progressMetric: "chaptersCleared");

            PersonaPlaytestReport fuzzer = RunScenario(
                "RainPass-6Ch",
                PlaytestPersonaKind.Fuzzer,
                trialCount: 6,
                baseSeed: 404,
                seed => RunRainPassCampaignTrial(seed, PlaytestPersonaKind.Fuzzer),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 1.0, maxSoftLockRate: 0.0),
                progressMetric: "chaptersCleared");

            CollectedReports.AddRange(new[] { novice, standard, optimal, fuzzer });

            Assert.That(novice.Passed, Is.True, string.Join("; ", novice.Violations));
            Assert.That(standard.Passed, Is.True, string.Join("; ", standard.Violations));
            Assert.That(optimal.Passed, Is.True, string.Join("; ", optimal.Violations));
            Assert.That(fuzzer.Passed, Is.True, string.Join("; ", fuzzer.Violations));
            Assert.That(optimal.MetricAverages["chaptersCleared"], Is.GreaterThanOrEqualTo(novice.MetricAverages["chaptersCleared"]));
            Assert.That(optimal.MetricAverages["deflects"], Is.GreaterThan(novice.MetricAverages["deflects"]));
        }

        [Test]
        public void BBadsPersonaBotsValidateFifteenStageEconomyAndMonotonicProgression()
        {
            PersonaPlaytestReport novice = RunScenario(
                "BBads-15Stg",
                PlaytestPersonaKind.Novice,
                trialCount: 15,
                baseSeed: 1101,
                seed => RunBBadsCampaignTrial(seed, PlaytestPersonaKind.Novice),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 0.90, maxSoftLockRate: 0.0));

            PersonaPlaytestReport standard = RunScenario(
                "BBads-15Stg",
                PlaytestPersonaKind.Standard,
                trialCount: 20,
                baseSeed: 2202,
                seed => RunBBadsCampaignTrial(seed, PlaytestPersonaKind.Standard),
                new PlaytestBalanceGate(
                    minWinRate: 0.60,
                    maxWinRate: 1.0,
                    maxSoftLockRate: 0.0,
                    minMetricAverages: new Dictionary<string, double> { ["stagesCleared"] = 10.0 }));

            PersonaPlaytestReport optimal = RunScenario(
                "BBads-15Stg",
                PlaytestPersonaKind.Optimal,
                trialCount: 20,
                baseSeed: 3303,
                seed => RunBBadsCampaignTrial(seed, PlaytestPersonaKind.Optimal),
                new PlaytestBalanceGate(
                    minWinRate: 0.90,
                    maxWinRate: 1.0,
                    maxSoftLockRate: 0.0,
                    minMetricAverages: new Dictionary<string, double> { ["stagesCleared"] = 14.0, ["activeSynergies"] = 1.5 }));

            PersonaPlaytestReport fuzzer = RunScenario(
                "BBads-15Stg",
                PlaytestPersonaKind.Fuzzer,
                trialCount: 15,
                baseSeed: 4404,
                seed => RunBBadsCampaignTrial(seed, PlaytestPersonaKind.Fuzzer),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 1.0, maxSoftLockRate: 0.0));

            CollectedReports.AddRange(new[] { novice, standard, optimal, fuzzer });

            Assert.That(novice.Passed, Is.True, string.Join("; ", novice.Violations));
            Assert.That(standard.Passed, Is.True, string.Join("; ", standard.Violations));
            Assert.That(optimal.Passed, Is.True, string.Join("; ", optimal.Violations));
            Assert.That(fuzzer.Passed, Is.True, string.Join("; ", fuzzer.Violations));
            Assert.That(optimal.WinRate, Is.GreaterThanOrEqualTo(standard.WinRate));
            Assert.That(optimal.MetricAverages["stagesCleared"], Is.GreaterThanOrEqualTo(novice.MetricAverages["stagesCleared"]));
            int noviceFirstClears = CollectedTrials[("BBads-15Stg", PlaytestPersonaKind.Novice)].Count(t => t.ClearedCheckpoints >= 1);
            Assert.That(noviceFirstClears, Is.GreaterThanOrEqualTo(10),
                "Stage 1 opening curve must allow most novices who claim Welcome Crate + buy 1 item to clear 1-1.");
        }

        [Test]
        public async Task M001PersonaBotsValidateSixteenStageTacticsAndZeroSoftLocks()
        {
            DuelRules layout = await DuelCatalog.LoadAsync();

            PersonaPlaytestReport novice = RunScenario(
                "M001-16Stg",
                PlaytestPersonaKind.Novice,
                trialCount: 6,
                baseSeed: 5101,
                seed => RunM001CampaignTrial(seed, PlaytestPersonaKind.Novice, layout),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 1.0, maxSoftLockRate: 0.0));

            PersonaPlaytestReport standard = RunScenario(
                "M001-16Stg",
                PlaytestPersonaKind.Standard,
                trialCount: 8,
                baseSeed: 6202,
                seed => RunM001CampaignTrial(seed, PlaytestPersonaKind.Standard, layout),
                new PlaytestBalanceGate(
                    minWinRate: 0.50,
                    maxWinRate: 1.0,
                    maxSoftLockRate: 0.0,
                    minMetricAverages: new Dictionary<string, double> { ["stagesCleared"] = 10.0 }));

            PersonaPlaytestReport optimal = RunScenario(
                "M001-16Stg",
                PlaytestPersonaKind.Optimal,
                trialCount: 8,
                baseSeed: 7303,
                seed => RunM001CampaignTrial(seed, PlaytestPersonaKind.Optimal, layout),
                new PlaytestBalanceGate(
                    minWinRate: 0.85,
                    maxWinRate: 1.0,
                    maxSoftLockRate: 0.0,
                    minMetricAverages: new Dictionary<string, double> { ["stagesCleared"] = 15.0, ["activeSynergies"] = 3.0 }));

            PersonaPlaytestReport fuzzer = RunScenario(
                "M001-16Stg",
                PlaytestPersonaKind.Fuzzer,
                trialCount: 6,
                baseSeed: 8404,
                seed => RunM001CampaignTrial(seed, PlaytestPersonaKind.Fuzzer, layout),
                new PlaytestBalanceGate(minWinRate: 0.0, maxWinRate: 1.0, maxSoftLockRate: 0.0));

            CollectedReports.AddRange(new[] { novice, standard, optimal, fuzzer });

            Assert.That(novice.Passed, Is.True, string.Join("; ", novice.Violations));
            Assert.That(standard.Passed, Is.True, string.Join("; ", standard.Violations));
            Assert.That(optimal.Passed, Is.True, string.Join("; ", optimal.Violations));
            Assert.That(fuzzer.Passed, Is.True, string.Join("; ", fuzzer.Violations));
            Assert.That(optimal.MetricAverages["stagesCleared"], Is.GreaterThanOrEqualTo(novice.MetricAverages["stagesCleared"]));
        }

        // ---------------------------------------------------------------------
        // Rain Pass Headless Persona Driver
        // ---------------------------------------------------------------------

        private static PlaytestTrialResult RunRainPassCampaignTrial(int seed, PlaytestPersonaKind persona)
        {
            var rng = new Random(seed);
            var session = new RainPassAdventureSession();
            session.CompleteDefensePractice();

            int totalTicks = 0;
            int totalDeflects = 0;
            int totalFinishes = 0;
            int decisions = 0;
            int chaptersCleared = 0;
            bool softLocked = false;
            string failureReason = null;

            double deflectProbability = persona switch
            {
                PlaytestPersonaKind.Novice => 0.18,
                PlaytestPersonaKind.Standard => 0.72,
                PlaytestPersonaKind.Optimal => 0.96,
                _ => 0.35
            };

            IReadOnlyList<AdventureRegionSpec> regions = RainPassAdventureRules.Regions;
            for (int r = 0; r < regions.Count; r++)
            {
                AdventureRegionSpec region = regions[r];
                if (!session.TrySelectRegion(region.Id))
                {
                    failureReason = "Region locked: " + region.Id;
                    break;
                }

                // Between-chapter progression decisions.
                if (persona == PlaytestPersonaKind.Novice && session.CampfireRank < region.RecommendedCampfireRank)
                {
                    if (session.TryUpgradeCampfire()) decisions++;
                }
                else if (persona is PlaytestPersonaKind.Standard or PlaytestPersonaKind.Optimal)
                {
                    while (session.TryUpgradeCampfire()) decisions++;
                    RainPassBuildPresetId preset = persona == PlaytestPersonaKind.Optimal
                        ? RainPassBuildPresetId.ParryDuelist
                        : RainPassBuildPresetId.IronWarden;
                    if (session.TryApplyBuildPreset(preset, out _))
                        decisions++;
                }

                var space = new PlaytestArenaSpace();
                var run = new CombatRun(space, CombatMap.ForAdventureRegion(region.Id));
                session.ApplyToCombatRun(run);
                session.ResetEncounterRuntime();

                int chapterDeflects = 0;
                int chapterFinishes = 0;
                run.Cue += cue =>
                {
                    session.NotifyCombatCue(cue);
                    if (cue.Result == ContactResult.Deflect) chapterDeflects++;
                    if (cue.Result == ContactResult.Finish) chapterFinishes++;
                };

                int maxTicksPerRegion = persona == PlaytestPersonaKind.Fuzzer ? 2400 : 12000;
                int chapterTicks = 0;
                int techCooldown = 0;
                int tonicCooldown = 0;
                bool pendingDeflectAttempt = false;
                bool willDeflectThisSwing = false;

                while ((run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed) && chapterTicks < maxTicksPerRegion)
                {
                    FighterView player = run.View(0);
                    int targetIdx = FindClosestAliveEnemy(run, space);
                    if (targetIdx <= 0)
                    {
                        run.Step(Vector3.UnitZ, Vector3.UnitZ, guard: false);
                        chapterTicks++;
                        continue;
                    }

                    FighterView enemy = run.View(targetIdx);
                    Vector3 toEnemy = space.Position(targetIdx) - space.Position(0);
                    toEnemy.Y = 0f;
                    float dist = toEnemy.Length();
                    Vector3 dir = dist > 0.001f ? toEnemy / dist : Vector3.UnitZ;

                    if (persona == PlaytestPersonaKind.Fuzzer)
                    {
                        CombatButtons fuzzButtons = CombatButtons.None;
                        int roll = rng.Next(12);
                        if (roll == 0) fuzzButtons |= CombatButtons.Attack;
                        else if (roll == 1) fuzzButtons |= CombatButtons.Guard;
                        else if (roll == 2) fuzzButtons |= CombatButtons.Dodge;
                        else if (roll == 3) { run.CycleLockedTarget(1); decisions++; }
                        else if (roll == 4) fuzzButtons |= CombatButtons.EquipSword;
                        if (fuzzButtons != CombatButtons.None)
                        {
                            run.Queue(fuzzButtons);
                            decisions++;
                        }
                        run.Step(dist > 1.8f ? dir : Vector3.Zero, dir, guard: roll == 5);
                        chapterTicks++;
                        continue;
                    }

                    bool enemyWindingUp = enemy.Phase == AttackPhase.Windup;
                    if (!enemyWindingUp)
                        pendingDeflectAttempt = false;

                    bool holdGuard = false;
                    Vector3 move = dist > 1.9f ? dir : Vector3.Zero;

                    // Tonic heal when low HP.
                    if (tonicCooldown <= 0 && player.Vitality.Health < player.HealthLimit * 0.45f &&
                        session.TryUseCampfireTonic())
                    {
                        run.ApplyPlayerTonic(42, 35);
                        tonicCooldown = 90;
                        decisions++;
                    }

                    // Technique burst when available in Standard/Optimal.
                    if (techCooldown <= 0 && dist <= 4.2f &&
                        (persona == PlaytestPersonaKind.Optimal || (persona == PlaytestPersonaKind.Standard && enemy.IsBoss)) &&
                        session.TryTriggerTechnique(PlayerWeapon.Sword))
                    {
                        WeaponTechniqueSpec tech = RainPassAdventureRules.FindTechnique(session.EquippedSwordTechnique);
                        int burstDmg = (int)Math.Round(18f * (tech != null ? tech.DamageMultiplier : 1.35f));
                        int burstPosture = (int)Math.Round(20f * (tech != null ? tech.PostureMultiplier : 1.35f));
                        run.ApplyPlayerTechniqueBurst(burstDmg, burstPosture, reach: 5.5f);
                        techCooldown = 120;
                        decisions++;
                    }

                    if (enemyWindingUp)
                    {
                        if (!pendingDeflectAttempt)
                        {
                            pendingDeflectAttempt = true;
                            willDeflectThisSwing = rng.NextDouble() < deflectProbability;
                        }

                        if (willDeflectThisSwing && enemy.PhaseProgress >= 0.86f)
                        {
                            if (persona == PlaytestPersonaKind.Optimal && player.Vitality.Posture * 4 >= player.PostureLimit * 3)
                            {
                                run.Queue(CombatButtons.Dodge);
                                decisions++;
                            }
                            else
                            {
                                run.Queue(CombatButtons.Guard);
                                holdGuard = true;
                                decisions++;
                            }
                        }
                        else if (persona != PlaytestPersonaKind.Novice && enemy.PhaseProgress >= 0.78f)
                        {
                            holdGuard = true;
                        }
                    }
                    else if (enemy.Broken && dist <= 2.3f)
                    {
                        run.Queue(CombatButtons.Finish);
                        decisions++;
                    }
                    else if (dist <= 2.2f && player.Phase == AttackPhase.Ready && enemy.Phase != AttackPhase.Active)
                    {
                        if (persona != PlaytestPersonaKind.Novice || rng.NextDouble() < 0.35)
                        {
                            run.Queue(CombatButtons.Attack);
                            decisions++;
                        }
                    }

                    run.Step(move, dir, guard: holdGuard);
                    session.Tick(1.0 / 60.0);
                    if (techCooldown > 0) techCooldown--;
                    if (tonicCooldown > 0) tonicCooldown--;
                    chapterTicks++;
                }

                totalTicks += chapterTicks;
                totalDeflects += chapterDeflects;
                totalFinishes += chapterFinishes;

                if (run.Status == RunStatus.Victory)
                {
                    session.RecordRegionVictory(region.Id, chapterTicks);
                    chaptersCleared++;
                }
                else if (run.Status == RunStatus.Defeated)
                {
                    failureReason = $"Defeated in {region.Name} ({run.Encounter})";
                    break;
                }
                else
                {
                    if (persona != PlaytestPersonaKind.Fuzzer)
                        softLocked = true;
                    failureReason = "Timeout in " + region.Name;
                    break;
                }
            }

            return new PlaytestTrialResult(
                seed,
                cleared: chaptersCleared == regions.Count,
                softLocked: softLocked,
                simulatedSeconds: totalTicks / 60.0,
                decisionsCount: decisions,
                metrics: new Dictionary<string, double>
                {
                    ["chaptersCleared"] = chaptersCleared,
                    ["deflects"] = totalDeflects,
                    ["finishes"] = totalFinishes,
                    ["campfireRank"] = session.CampfireRank
                },
                failureReason: failureReason);
        }

        private static int FindClosestAliveEnemy(CombatRun run, PlaytestArenaSpace space)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            Vector3 playerPos = space.Position(0);
            for (int i = 1; i < run.Count; i++)
            {
                if (!run.View(i).Vitality.Alive) continue;
                float d = Vector3.Distance(playerPos, space.Position(i));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            return best;
        }

        // ---------------------------------------------------------------------
        // BBads Headless Persona Driver
        // ---------------------------------------------------------------------

        private static PlaytestTrialResult RunBBadsCampaignTrial(int seed, PlaytestPersonaKind persona)
        {
            var rng = new Random(seed);
            BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(startStage: 1, seed: (uint)Math.Abs(seed) + 1u);

            int stagesCleared = 0;
            int decisions = 0;
            double totalSimSeconds = 0.0;
            bool softLocked = false;
            string failureReason = null;

            for (int stage = 1; stage <= BBadsCampaignRules.CampaignStageCount; stage++)
            {
                // Intermission shop decisions based on persona.
                RunBBadsShopDecisions(session, persona, rng, ref decisions);

                if (!session.BeginStageCombat())
                {
                    softLocked = true;
                    failureReason = "Cannot begin stage " + stage;
                    break;
                }

                BBadsStageDefinition def = session.CurrentStage;
                BBadsCombatStatsSnapshot stats = session.GetEffectiveCombatSnapshot();
                BBadsUnitCombatModifiers mods = session.GetPlayerUnitCombatModifiers();

                // Deterministic combat power vs stage wave pressure model grounded in effective campaign stats.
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
                double variance = 0.92 + (rng.NextDouble() * 0.16);
                double effectivePower = playerPower * variance;

                session.Tick(stageDuration);
                totalSimSeconds += stageDuration;

                if (effectivePower >= requiredPower)
                {
                    float remainingHull = (float)Math.Clamp(0.45 + ((effectivePower - requiredPower) / Math.Max(1.0, requiredPower)) * 0.85, 0.25, 1.0);
                    session.CompleteStageVictory(remainingHull);
                    stagesCleared++;
                }
                else
                {
                    session.CompleteStageDefeat();
                    failureReason = $"Overwhelmed at stage {stage} ({effectivePower:F0} < {requiredPower:F0})";
                    break;
                }
            }

            return new PlaytestTrialResult(
                seed,
                cleared: stagesCleared == BBadsCampaignRules.CampaignStageCount,
                softLocked: softLocked,
                simulatedSeconds: totalSimSeconds,
                decisionsCount: decisions,
                metrics: new Dictionary<string, double>
                {
                    ["stagesCleared"] = stagesCleared,
                    ["activeSynergies"] = session.GetEffectiveCombatSnapshot().ActiveSynergyCount,
                    ["stars"] = session.TotalEarnedStars,
                    ["bagCapacity"] = session.BagCapacity
                },
                failureReason: failureReason);
        }

        private static void RunBBadsShopDecisions(BBadsCampaignSession session, PlaytestPersonaKind persona, Random rng, ref int decisions)
        {
            if (persona == PlaytestPersonaKind.Fuzzer)
            {
                for (int step = 0; step < 5; step++)
                {
                    int action = rng.Next(8);
                    if (action == 0) session.TryBuyOffer(rng.Next(BBadsCampaignRules.ShopSlotCount), rng.Next(2) == 0, out _, out _);
                    else if (action == 1) session.TryToggleShopLock(rng.Next(BBadsCampaignRules.ShopSlotCount));
                    else if (action == 2) session.TryRefreshShop(out _);
                    else if (action == 3) session.TryExpandBag(out _);
                    else if (action == 4) session.AutoMergeAll();
                    else if (action == 5 && session.Inventory.Count > 0)
                        session.TrySellItem(session.Inventory[rng.Next(session.Inventory.Count)].InstanceId, out _, out _);
                    else if (action == 6) session.AutoPlaceReserveToBag();
                    else if (action == 7) session.TrySellAllReserve(out _, out _);
                    decisions++;
                }
                return;
            }

            if (persona == PlaytestPersonaKind.Novice)
            {
                // Novice claims the highlighted free starter crate at Stage 1, then spends starting gold on up to 2 items
                // in Stage 1 (or 1 item in later intermissions) without optimizing synergies, merges, talents, or rerolls.
                if (!session.HasClaimedWelcomeCrate && session.TryClaimWelcomeCrate(out _, out _))
                    decisions++;
                int buyBudget = session.CurrentStageNumber == 1 ? 2 : 1;
                int bought = 0;
                for (int i = 0; i < session.Shop.Offers.Count && bought < buyBudget; i++)
                {
                    if (!session.Shop.Offers[i].IsPurchased && session.TryBuyOffer(i, toReserve: false, out _, out _))
                    {
                        decisions++;
                        bought++;
                    }
                }
                return;
            }

            if (!session.HasClaimedWelcomeCrate && session.TryClaimWelcomeCrate(out _, out _))
                decisions++;

            // Standard & Optimal upgrade talents when affordable.
            foreach (BBadsTalentKind talent in new[]
            {
                BBadsTalentKind.ChargeRate,
                BBadsTalentKind.BagCapacity,
                BBadsTalentKind.SynergyMastery,
                BBadsTalentKind.BaseHull,
                BBadsTalentKind.StartingGold
            })
            {
                if (session.TryUpgradeTalent(talent, out _)) decisions++;
            }

            // Expand bag when close to full.
            if (session.UsedBagSlots >= session.BagCapacity - 1 && session.TryExpandBag(out _))
                decisions++;

            // Optimal persona consults live shop recommendation first.
            if (persona == PlaytestPersonaKind.Optimal)
            {
                string rec = session.EvaluateShopRecommendation(out int recSlot);
                if (!string.IsNullOrEmpty(rec) && recSlot >= 0 && session.TryBuyOffer(recSlot, toReserve: false, out _, out _))
                {
                    decisions++;
                    int merged = session.AutoMergeAll();
                    if (merged > 0) decisions += merged;
                }
            }

            // Buy best value offers (Optimal prioritizes Tide/Feline/Storm synergy overlap & merges).
            int maxBuys = persona == PlaytestPersonaKind.Optimal ? 4 : 3;
            for (int buy = 0; buy < maxBuys; buy++)
            {
                int bestSlot = -1;
                int bestScore = int.MinValue;
                for (int i = 0; i < session.Shop.Offers.Count; i++)
                {
                    BBadsShopOffer offer = session.Shop.Offers[i];
                    if (offer.IsPurchased || offer.Cost > session.Gold) continue;
                    BBadsShopItemDefinition itemDef = BBadsCampaignRules.GetShopItem(offer.ItemId);
                    int score = itemDef.Rarity * 10 - offer.Cost;
                    if (persona == PlaytestPersonaKind.Optimal)
                    {
                        bool ownsDuplicate = session.Inventory.Any(inv => inv.ItemId == offer.ItemId);
                        if (ownsDuplicate) score += 25;
                        if (session.OfferAdvancesSynergyBreakpoint(i)) score += 20;
                        if (itemDef.PrimarySynergy == BBadsSynergyTag.TideCharge ||
                            itemDef.PrimarySynergy == BBadsSynergyTag.FelineSwarm ||
                            itemDef.SecondarySynergy == BBadsSynergyTag.TideCharge ||
                            itemDef.SecondarySynergy == BBadsSynergyTag.FelineSwarm)
                            score += 12;
                    }
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestSlot = i;
                    }
                }

                if (bestSlot < 0)
                {
                    if (persona == PlaytestPersonaKind.Optimal && session.Gold >= session.GetCurrentRefreshCost() + 4 && session.TryRefreshShop(out _))
                    {
                        decisions++;
                        continue;
                    }
                    break;
                }

                if (session.TryBuyOffer(bestSlot, toReserve: false, out _, out _))
                {
                    decisions++;
                    int merged = session.AutoMergeAll();
                    if (merged > 0) decisions += merged;
                }
                else if (session.TryExpandBag(out _))
                {
                    decisions++;
                }
                else
                {
                    break;
                }
            }
        }

        // ---------------------------------------------------------------------
        // M001 TrunkDuel Headless Persona Driver
        // ---------------------------------------------------------------------

        private static PlaytestTrialResult RunM001CampaignTrial(int seed, PlaytestPersonaKind persona, DuelRules layout)
        {
            var rng = new Random(seed);
            TrunkDuelCampaignSession session = TrunkDuelCampaignSession.CreateInMemory((uint)Math.Abs(seed) + 1u);

            int stagesCleared = 0;
            int decisions = 0;
            double totalSimSeconds = 0.0;
            bool softLocked = false;
            string failureReason = null;

            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                // Between-stage relic drafting & hero star promotions for Standard/Optimal.
                if (persona is PlaytestPersonaKind.Standard or PlaytestPersonaKind.Optimal)
                {
                    if (session.HasPendingRelicDraft || (stage > 1 && stage % 4 == 1))
                    {
                        IReadOnlyList<TrunkDuelRelicSpec> choices = session.RollRelicDraftChoices(3);
                        if (choices.Count > 0)
                        {
                            TrunkDuelRelicSpec pick = persona == PlaytestPersonaKind.Optimal
                                ? choices.OrderByDescending(c => session.PreviewRelicPowerDelta(c.Id)).First()
                                : choices[rng.Next(choices.Count)];
                            if (session.TryPickDraftRelic(pick.Id, out _)) decisions++;
                        }
                    }

                    // Optimal unlocks heroes & uses one-click best synergy deck builder.
                    if (persona == PlaytestPersonaKind.Optimal)
                    {
                        bool unlockedAny = false;
                        foreach (TrunkDuelHeroSpec hero in TrunkDuelExtendedCatalog.Heroes)
                        {
                            if (!session.IsHeroUnlocked(hero.Id) && session.TryUnlockHero(hero.Id, out _))
                            {
                                decisions++;
                                unlockedAny = true;
                                break;
                            }
                        }
                        if (unlockedAny && session.TryApplyBestSynergyDeck(null, out _))
                            decisions++;
                    }

                    // Spend earned shards promoting active deck heroes (1* -> 2* -> 3*).
                    int promotionsPerStage = persona == PlaytestPersonaKind.Optimal ? 3 : 1;
                    for (int p = 0; p < promotionsPerStage; p++)
                    {
                        bool promoted = false;
                        foreach (int heroId in session.ActiveDeckHeroIds)
                        {
                            if (session.TryPromoteHeroStar(heroId, shardCost: 20))
                            {
                                decisions++;
                                promoted = true;
                                break;
                            }
                        }
                        if (!promoted) break;
                    }
                }

                TrunkDuelCampaignBattle battle = session.StartBattle(stage, layout);
                DuelSession match = battle.Match;

                // Preparation phase decisions.
                int prepActions = persona switch
                {
                    PlaytestPersonaKind.Novice => 1,
                    PlaytestPersonaKind.Standard => 4,
                    PlaytestPersonaKind.Optimal => 8,
                    _ => 5
                };

                for (int a = 0; a < prepActions && match.Phase == DuelPhase.Preparing; a++)
                {
                    if (persona == PlaytestPersonaKind.Fuzzer)
                    {
                        int r = rng.Next(4);
                        if (r == 0) match.TrySummon();
                        else if (r == 1)
                        {
                            int from = rng.Next(match.Player.Cells.Count);
                            int to = rng.Next(match.Player.Cells.Count);
                            battle.TryReposition(from, to);
                        }
                        else if (r == 2)
                        {
                            // Try any valid merge.
                            TryMergeAnyPair(match);
                        }
                        decisions++;
                        continue;
                    }

                    if (TryMergeAnyPair(match))
                    {
                        decisions++;
                        continue;
                    }

                    if (match.TrySummon())
                    {
                        decisions++;
                        TryMergeAnyPair(match);
                    }
                    else
                    {
                        break;
                    }
                }

                // Optimal persona applies one-click tactical frontline/backline auto-arrange before Ready.
                if (persona == PlaytestPersonaKind.Optimal && match.Phase == DuelPhase.Preparing)
                {
                    int moved = battle.AutoArrangeFormation();
                    if (moved > 0) decisions++;
                }

                if (!match.Ready())
                {
                    softLocked = true;
                    failureReason = "Failed to ready at stage " + stage;
                    break;
                }

                int maxTicks = 1200;
                int fightTicks = 0;
                while (match.Phase == DuelPhase.Fighting && fightTicks < maxTicks)
                {
                    match.Step();
                    fightTicks++;
                }

                if (match.Phase == DuelPhase.Fighting)
                {
                    softLocked = true;
                    failureReason = "Combat timeout at stage " + stage;
                    break;
                }

                TrunkDuelStageClearResult clear = battle.Complete();
                totalSimSeconds += Math.Max(1.0, fightTicks / (double)DuelSession.TicksPerSecond);

                if (clear.Victory)
                {
                    stagesCleared++;
                }
                else if (persona is PlaytestPersonaKind.Standard or PlaytestPersonaKind.Optimal)
                {
                    // Exercise round-8 Compare Squad (EvaluateRosterSwaps) first, then round-6 formation move advisor.
                    TrunkDuelCampaignBattle retry = null;
                    if (battle.CanCompareRoster)
                    {
                        TrunkDuelRosterSwap bestSwap = battle.EvaluateRosterSwaps()
                            .Where(swap => swap.After.Victory)
                            .Aggregate((TrunkDuelRosterSwap)null, (best, candidate) =>
                                best == null || candidate.IsBetterThan(best) ? candidate : best);
                        if (bestSwap != null && battle.TrySwapRosterAndRetry(bestSwap, out retry))
                            decisions++;
                    }

                    if (retry == null)
                    {
                        retry = battle.Retry();
                        TrunkDuelFormationMove winningMove = retry.EvaluateFormationMoves()
                            .FirstOrDefault(move => move.After.Victory);
                        if (winningMove != null && retry.TryReposition(winningMove.Source, winningMove.Target))
                        {
                            decisions++;
                        }
                        else
                        {
                            DuelSession fallbackMatch = retry.Match;
                            int emptySlot = Enumerable.Range(0, fallbackMatch.Player.Cells.Count)
                                .LastOrDefault(i => fallbackMatch.Player.Cells[i] == null);
                            int occupiedSlot = Enumerable.Range(0, fallbackMatch.Player.Cells.Count)
                                .FirstOrDefault(i => fallbackMatch.Player.Cells[i] != null);
                            if (fallbackMatch.Player.Cells[emptySlot] == null && fallbackMatch.Player.Cells[occupiedSlot] != null)
                            {
                                retry.TryReposition(occupiedSlot, emptySlot);
                                decisions++;
                            }
                        }
                    }

                    DuelSession retryMatch = retry.Match;
                    retryMatch.Ready();
                    int retryTicks = 0;
                    while (retryMatch.Phase == DuelPhase.Fighting && retryTicks < maxTicks)
                    {
                        retryMatch.Step();
                        retryTicks++;
                    }
                    totalSimSeconds += Math.Max(1.0, retryTicks / (double)DuelSession.TicksPerSecond);
                    TrunkDuelStageClearResult retryClear = retry.Complete();
                    if (retryClear.Victory)
                    {
                        stagesCleared++;
                    }
                    else
                    {
                        failureReason = $"Defeated after retry at stage {stage} (diagnosis: {retry.Report?.Diagnosis ?? "none"})";
                        break;
                    }
                }
                else
                {
                    failureReason = $"Defeated at stage {stage} (diagnosis: {battle.Report?.Diagnosis ?? "none"})";
                    break;
                }
            }

            return new PlaytestTrialResult(
                seed,
                cleared: stagesCleared == TrunkDuelExtendedCatalog.CampaignStageCount,
                softLocked: softLocked,
                simulatedSeconds: totalSimSeconds,
                decisionsCount: decisions,
                metrics: new Dictionary<string, double>
                {
                    ["stagesCleared"] = stagesCleared,
                    ["activeSynergies"] = session.ActiveSynergies.TriggeredSynergies.Count,
                    ["deckPower"] = session.ComputeActiveDeckPower(),
                    ["relics"] = session.EquippedRelicIds.Count
                },
                failureReason: failureReason);
        }

        private static bool TryMergeAnyPair(DuelSession match)
        {
            IReadOnlyList<DuelPiece> cells = match.Player.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i] == null) continue;
                IReadOnlyList<int> targets = match.Player.FindMergeTargets(i);
                if (targets.Count > 0 && match.TryMerge(i, targets[0]))
                    return true;
            }
            return false;
        }

        private sealed class PlaytestArenaSpace : ICombatSpace
        {
            private Vector3[] positions = Array.Empty<Vector3>();

            public void Reset(Encounter encounter, int actorCount)
            {
                positions = new Vector3[actorCount];
                positions[0] = Vector3.Zero;
                for (int i = 1; i < actorCount; i++)
                    positions[i] = new Vector3((i - 2) * 1.4f, 0f, 2.2f + (i * 0.8f));
            }

            public Vector3 Position(int actor) => positions[actor];

            public void Move(int actor, Vector3 displacement)
            {
                Vector3 next = positions[actor] + displacement;
                next.X = Math.Clamp(next.X, -8f, 8f);
                next.Z = Math.Clamp(next.Z, -8f, 24f);
                positions[actor] = next;
            }

            public void Sweep(int actor, Vector3 facing, Strike strike, List<int> contacts)
            {
                Vector3 origin = positions[actor];
                for (int i = 0; i < positions.Length; i++)
                {
                    if (i == actor) continue;
                    bool sameTeam = (actor > 0 && i > 0);
                    if (sameTeam) continue;
                    if (Vector3.Distance(origin, positions[i]) <= strike.Reach + 0.35f)
                        contacts.Add(i);
                }
            }

            public bool TraceArrow(Vector3 from, Vector3 to, out int target)
            {
                target = 0;
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using Test.Application.TrunkDuel;
using Test.Domain.Combat.Pvp;
using Test.Domain.TrunkDuel;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class PvpDifficultyLadderTests
    {
        private static readonly PvpBotEntry[] StandardLadder =
        {
            new PvpBotEntry("easy", "Easy", PvpBotDifficulty.Easy, tierOrder: 0),
            new PvpBotEntry("normal", "Normal", PvpBotDifficulty.Normal, tierOrder: 1),
            new PvpBotEntry("hard", "Hard", PvpBotDifficulty.Hard, tierOrder: 2)
        };

        private static readonly List<PvpLadderReport> CollectedReports = new List<PvpLadderReport>();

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
            sb.AppendLine("# PvP Bot Difficulty Ladder Summary");
            sb.AppendLine();
            for (int i = 0; i < CollectedReports.Count; i++)
            {
                sb.AppendLine(CollectedReports[i].ToMarkdown());
            }
            File.WriteAllText(Path.Combine(digestDir, "pvp-ladder-summary.md"), sb.ToString(), Encoding.UTF8);
        }

        [Test]
        public void RainPassPvpBotsMaintainMonotonicDifficultyGradientAndSeatFairness()
        {
            PvpLadderReport report = PvpLadderEvaluator.Evaluate(
                "RainPass-PvP",
                StandardLadder,
                seedsPerPair: 20,
                baseSeed: 1001,
                runMatch: (seed, seatZero, seatOne) => RunRainPassPvpMatch(seed, seatZero.Difficulty, seatOne.Difficulty),
                gate: new PvpLadderGate(
                    minAdjacentScoreRate: 0.60,
                    maxAdjacentScoreRate: 0.96,
                    minCrossTierScoreRate: 0.80,
                    maxMirrorDeviation: 0.16,
                    maxSeatBias: 0.10,
                    maxSoftLockRate: 0.0,
                    maxDrawRate: 0.25,
                    minAdjacentEloGap: 45.0,
                    requireStrictEloMonotonicity: true),
                swapSeats: true);

            CollectedReports.Add(report);
            TestContext.Out.WriteLine(report.ToMarkdown());
            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
        }

        [Test]
        public void BBadsPvpBotsMaintainMonotonicDifficultyGradientAndSeatFairness()
        {
            PvpLadderReport report = PvpLadderEvaluator.Evaluate(
                "BBads-PvP",
                StandardLadder,
                seedsPerPair: 20,
                baseSeed: 2001,
                runMatch: (seed, seatZero, seatOne) => RunBBadsPvpMatch(seed, seatZero.Difficulty, seatOne.Difficulty),
                gate: new PvpLadderGate(
                    minAdjacentScoreRate: 0.60,
                    maxAdjacentScoreRate: 0.92,
                    minCrossTierScoreRate: 0.80,
                    maxMirrorDeviation: 0.12,
                    maxSeatBias: 0.10,
                    maxSoftLockRate: 0.0,
                    maxDrawRate: 0.65,
                    minAdjacentEloGap: 45.0,
                    requireStrictEloMonotonicity: true),
                swapSeats: true);

            CollectedReports.Add(report);
            TestContext.Out.WriteLine(report.ToMarkdown());
            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
        }

        [Test]
        public async Task M001TrunkDuelPvpBotsMaintainMonotonicDifficultyGradientAndSeatFairness()
        {
            DuelRules rules = await DuelCatalog.LoadAsync();

            PvpLadderReport report = PvpLadderEvaluator.Evaluate(
                "M001-PvP",
                StandardLadder,
                seedsPerPair: 25,
                baseSeed: 3001,
                runMatch: (seed, seatZero, seatOne) => RunM001PvpMatch(rules, seed, seatZero.Difficulty, seatOne.Difficulty),
                gate: new PvpLadderGate(
                    minAdjacentScoreRate: 0.58,
                    maxAdjacentScoreRate: 0.96,
                    minCrossTierScoreRate: 0.78,
                    maxMirrorDeviation: 0.14,
                    maxSeatBias: 0.10,
                    maxSoftLockRate: 0.0,
                    maxDrawRate: 0.25,
                    minAdjacentEloGap: 40.0,
                    requireStrictEloMonotonicity: true),
                swapSeats: true);

            CollectedReports.Add(report);
            TestContext.Out.WriteLine(report.ToMarkdown());
            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
        }

        private static PvpMatchOutcome RunRainPassPvpMatch(int seed, PvpBotDifficulty seatZero, PvpBotDifficulty seatOne)
        {
            var match = new RainPassPvpNetworkMatch();
            var bot0 = new RainPassPvpBot(slot: 0, seatZero, seed);
            var bot1 = new RainPassPvpBot(slot: 1, seatOne, seed);

            const int maxTicks = 60 * 90; // 90 simulated seconds cap
            int tick = 0;
            while (match.Snapshot.Result == null && tick < maxTicks)
            {
                tick++;
                PvpFrameControls c0 = bot0.NextControls(match.Snapshot, tick);
                PvpFrameControls c1 = bot1.NextControls(match.Snapshot, tick);
                match.Advance(PvpFrameSync.Decode(tick, 0, c0), PvpFrameSync.Decode(tick, 1, c1));
            }

            PvpNetworkSnapshot final = match.Snapshot;
            int winner = final.Result?.Winner ?? -1;
            bool softLocked = false;
            bool closeMatch = false;
            if (winner >= 0)
            {
                PvpNetworkPlayerState winnerState = winner == 0 ? final.PlayerOne : final.PlayerTwo;
                closeMatch = winnerState.Health <= 40f;
            }
            else
            {
                // Timeout tie is a draw, not a soft-lock unless zero decisions occurred.
                softLocked = bot0.DecisionsCount == 0 && bot1.DecisionsCount == 0;
                closeMatch = true;
            }

            return new PvpMatchOutcome(
                seed,
                winner,
                simulatedSeconds: tick / (double)PvpCombatConfig.StepsPerSecond,
                isCloseMatch: closeMatch,
                softLocked: softLocked,
                seatZeroDecisions: bot0.DecisionsCount,
                seatOneDecisions: bot1.DecisionsCount);
        }

        private static PvpMatchOutcome RunBBadsPvpMatch(int seed, PvpBotDifficulty seatZero, PvpBotDifficulty seatOne)
        {
            var match = new BBadsPvpNetworkMatch();
            var bot0 = new BBadsPvpBot(slot: 0, seatZero, seed);
            var bot1 = new BBadsPvpBot(slot: 1, seatOne, seed);

            const int maxTicks = 60 * 90;
            int tick = 0;
            while (match.Snapshot.Result == null && tick < maxTicks)
            {
                tick++;
                PvpFrameControls c0 = bot0.NextControls(match.Snapshot, tick);
                PvpFrameControls c1 = bot1.NextControls(match.Snapshot, tick);
                match.Advance(PvpFrameSync.Decode(tick, 0, c0), PvpFrameSync.Decode(tick, 1, c1));
            }

            PvpNetworkSnapshot final = match.Snapshot;
            int winner = final.Result?.Winner ?? -1;
            // Symmetric BBads layouts (1-fish vs 1-fish or 2-fish vs 2-fish) cancel evenly in the lane until timeout -> valid draw.
            // Only failing to leave Preparing or spawning zero units counts as a soft-lock.
            bool softLocked = final.Phase == BBadsPvpPhase.Preparing ||
                (final.BBadsLane != null && final.BBadsLane.Spawned == 0);
            bool closeMatch = winner < 0 || (winner == 0 ? final.PlayerOne.Health : final.PlayerTwo.Health) <= 20f;

            return new PvpMatchOutcome(
                seed,
                winner,
                simulatedSeconds: tick / (double)PvpCombatConfig.StepsPerSecond,
                isCloseMatch: closeMatch,
                softLocked: softLocked,
                seatZeroDecisions: bot0.DecisionsCount,
                seatOneDecisions: bot1.DecisionsCount);
        }

        private static PvpMatchOutcome RunM001PvpMatch(DuelRules rules, int seed, PvpBotDifficulty seatZero, PvpBotDifficulty seatOne)
        {
            var match = new DuelSession(rules, (uint)Math.Abs(seed) + 1u, versusHuman: true);
            Assert.That(match.Start(), Is.True);

            int d0 = 0;
            int d1 = 0;
            int lastRoundPrepared = 0;
            int ticks = 0;
            const int maxTicks = 12000;

            while (match.Phase != DuelPhase.Finished && ticks < maxTicks)
            {
                if (match.Phase == DuelPhase.Preparing && match.Round != lastRoundPrepared)
                {
                    lastRoundPrepared = match.Round;
                    d0 += DuelPvpBot.PrepareSeat(match, seat: 0, seatZero, seed).Count;
                    d1 += DuelPvpBot.PrepareSeat(match, seat: 1, seatOne, seed).Count;
                }
                if (match.Phase != DuelPhase.Finished)
                {
                    match.Step();
                    ticks++;
                }
            }

            bool softLocked = match.Phase != DuelPhase.Finished;
            int winner = match.Winner;
            bool closeMatch = winner < 0 || Math.Abs(match.PlayerLife - match.OpponentLife) <= 1;

            return new PvpMatchOutcome(
                seed,
                winner,
                simulatedSeconds: ticks / (double)DuelSession.TicksPerSecond,
                isCloseMatch: closeMatch,
                softLocked: softLocked,
                seatZeroDecisions: d0,
                seatOneDecisions: d1);
        }
    }
}

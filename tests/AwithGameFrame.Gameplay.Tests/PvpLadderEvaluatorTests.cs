using System;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;

namespace AwithGameFrame.Gameplay.Tests
{
    [TestFixture]
    public sealed class PvpLadderEvaluatorTests
    {
        private static readonly PvpBotEntry Easy = new PvpBotEntry("easy", "Easy Bot", PvpBotDifficulty.Easy, tierOrder: 0);
        private static readonly PvpBotEntry Normal = new PvpBotEntry("normal", "Normal Bot", PvpBotDifficulty.Normal, tierOrder: 1);
        private static readonly PvpBotEntry Hard = new PvpBotEntry("hard", "Hard Bot", PvpBotDifficulty.Hard, tierOrder: 2);

        [Test]
        public void EvaluateComputesMonotonicEloFairMirrorsAndMarkdownReport()
        {
            PvpLadderReport report = PvpLadderEvaluator.Evaluate(
                "Synthetic-Ladder",
                new[] { Hard, Easy, Normal },
                seedsPerPair: 40,
                baseSeed: 1000,
                runMatch: (seed, seatZero, seatOne) =>
                {
                    var rng = new Random(seed ^ (seatZero.TierOrder * 397) ^ (seatOne.TierOrder * 7919));
                    int tierDiff = seatZero.TierOrder - seatOne.TierOrder;
                    double seatZeroWinProb = tierDiff switch
                    {
                        0 => 0.50,
                        1 => 0.75,
                        -1 => 0.25,
                        >= 2 => 0.92,
                        _ => 0.08
                    };
                    double roll = rng.NextDouble();
                    int winner = roll < 0.05 ? -1 : (roll < 0.05 + (0.95 * seatZeroWinProb) ? 0 : 1);
                    return new PvpMatchOutcome(
                        seed,
                        winner,
                        simulatedSeconds: 25.0 + (seed % 15),
                        isCloseMatch: tierDiff == 0 || roll > 0.45,
                        softLocked: false,
                        seatZeroDecisions: 10 + (seatZero.TierOrder * 8),
                        seatOneDecisions: 10 + (seatOne.TierOrder * 8));
                },
                gate: new PvpLadderGate(
                    minAdjacentScoreRate: 0.62,
                    maxAdjacentScoreRate: 0.88,
                    minCrossTierScoreRate: 0.82,
                    maxMirrorDeviation: 0.15,
                    maxSeatBias: 0.10,
                    maxSoftLockRate: 0.0,
                    maxDrawRate: 0.20,
                    minAdjacentEloGap: 60.0));

            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
            Assert.That(report.TotalMatches, Is.EqualTo(6 * 40 * 2));
            Assert.That(report.Ratings.Count, Is.EqualTo(3));
            Assert.That(report.Ratings[0].BotId, Is.EqualTo("easy"));
            Assert.That(report.Ratings[1].BotId, Is.EqualTo("normal"));
            Assert.That(report.Ratings[2].BotId, Is.EqualTo("hard"));
            Assert.That(report.Ratings[2].EloRating, Is.GreaterThan(report.Ratings[1].EloRating));
            Assert.That(report.Ratings[1].EloRating, Is.GreaterThan(report.Ratings[0].EloRating));
            Assert.That(Math.Abs(report.OverallSeatZeroBias), Is.LessThanOrEqualTo(0.10));

            PvpMatchupSummary easyVsHard = report.GetMatchup("easy", "hard");
            Assert.That(easyVsHard, Is.Not.Null);
            Assert.That(1.0 - easyVsHard.FirstScoreRate, Is.GreaterThanOrEqualTo(0.82));

            string markdown = report.ToMarkdown();
            Assert.That(markdown, Does.Contain("Synthetic-Ladder"));
            Assert.That(markdown, Does.Contain("PASS"));
            Assert.That(markdown, Does.Contain("Easy Bot"));
            Assert.That(markdown, Does.Contain("Hard Bot"));
        }

        [Test]
        public void EvaluateFlagsSeatBiasInvertedLadderAndSoftLocks()
        {
            PvpLadderReport report = PvpLadderEvaluator.Evaluate(
                "Broken-Ladder",
                new[] { Easy, Normal },
                seedsPerPair: 10,
                baseSeed: 42,
                runMatch: (seed, seatZero, seatOne) =>
                {
                    // Seat 0 always wins regardless of bot skill, plus one soft-lock.
                    bool stalled = seed == 42;
                    return new PvpMatchOutcome(seed, winnerSeat: 0, simulatedSeconds: 10.0, softLocked: stalled);
                },
                gate: new PvpLadderGate(
                    minAdjacentScoreRate: 0.65,
                    maxMirrorDeviation: 0.10,
                    maxSeatBias: 0.10,
                    maxSoftLockRate: 0.0,
                    minAdjacentEloGap: 50.0));

            Assert.That(report.Passed, Is.False);
            Assert.That(report.OverallSeatZeroBias, Is.EqualTo(0.5).Within(0.001));
            Assert.That(report.Violations, Has.Some.Contains("soft-lock"));
            Assert.That(report.Violations, Has.Some.Contains("seat-0 bias"));
            Assert.That(report.Violations, Has.Some.Contains("Mirror matchup"));
            Assert.That(report.Violations, Has.Some.Contains("Adjacent matchup"));
            Assert.That(report.ToMarkdown(), Does.Contain("FAIL"));
        }

        [Test]
        public void EvaluateRejectsInvalidArguments()
        {
            Assert.Throws<ArgumentException>(() => PvpLadderEvaluator.Evaluate(
                "", new[] { Easy, Normal }, 5, 1, (_, _, _) => new PvpMatchOutcome(1, 0, 1.0)));
            Assert.Throws<ArgumentException>(() => PvpLadderEvaluator.Evaluate(
                "single", new[] { Easy }, 5, 1, (_, _, _) => new PvpMatchOutcome(1, 0, 1.0)));
            Assert.Throws<ArgumentException>(() => PvpLadderEvaluator.Evaluate(
                "dup", new[] { Easy, new PvpBotEntry("easy", "Dup", PvpBotDifficulty.Normal, 1) }, 5, 1,
                (_, _, _) => new PvpMatchOutcome(1, 0, 1.0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PvpMatchOutcome(1, winnerSeat: 2, simulatedSeconds: 1.0));
        }
    }
}

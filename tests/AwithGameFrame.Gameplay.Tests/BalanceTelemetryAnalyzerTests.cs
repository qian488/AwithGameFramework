using System;
using System.Collections.Generic;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;

namespace AwithGameFrame.Gameplay.Tests
{
    [TestFixture]
    public sealed class BalanceTelemetryAnalyzerTests
    {
        [Test]
        public void AnalyzeComputesHealthyParityDiversityAndTagDeltas()
        {
            var samples = new List<BalanceRunSample>();
            string[] archetypes = { "Dawnwatch", "Ironroot", "Stormspire", "Voidlantern" };
            for (int a = 0; a < archetypes.Length; a++)
            {
                for (int i = 0; i < 10; i++)
                {
                    bool won = i < (6 + (a % 2)); // 60% or 70% win rate across all 4 archetypes
                    var tags = new List<string>();
                    if (i % 2 == 0) tags.Add("Relic_Standard");
                    if (won && i % 3 == 0) tags.Add("Relic_Finisher");
                    samples.Add(new BalanceRunSample(
                        seed: (a * 100) + i,
                        archetypeId: archetypes[a],
                        won: won,
                        progressScore: won ? 16.0 : 12.0,
                        simulatedSeconds: 42.0 + i,
                        tags: tags));
                }
            }

            BalanceTelemetryReport report = BalanceTelemetryAnalyzer.Analyze(
                "Synthetic-Meta",
                samples,
                new BalanceHealthGate(
                    minArchetypeWinRate: 0.50,
                    maxArchetypeWinRate: 0.85,
                    maxArchetypeWinRateSpread: 0.25,
                    minNormalizedDiversity: 0.90,
                    maxTagWinRateDelta: 0.50,
                    minTagWinRateDelta: -0.35,
                    minSamplesForTagGate: 4));

            Assert.That(report.Passed, Is.True, string.Join("; ", report.Violations));
            Assert.That(report.TotalRuns, Is.EqualTo(40));
            Assert.That(report.Archetypes.Count, Is.EqualTo(4));
            Assert.That(report.ArchetypeWinRateSpread, Is.EqualTo(0.10).Within(0.001));
            Assert.That(report.NormalizedWinningDiversity, Is.GreaterThan(0.98));

            TagDeltaSummary finisher = report.GetTagDelta("Relic_Finisher");
            Assert.That(finisher, Is.Not.Null);
            Assert.That(finisher.WinRateWhenPicked, Is.EqualTo(1.0).Within(0.001));
            Assert.That(finisher.WinRateDelta, Is.GreaterThan(0.30));

            string markdown = report.ToMarkdown();
            Assert.That(markdown, Does.Contain("Synthetic-Meta"));
            Assert.That(markdown, Does.Contain("PASS"));
            Assert.That(markdown, Does.Contain("Dawnwatch"));
            Assert.That(markdown, Does.Contain("Relic_Finisher"));
        }

        [Test]
        public void AnalyzeFlagsDeadArchetypeLowDiversityAndOverpoweredItem()
        {
            var samples = new List<BalanceRunSample>();
            for (int i = 0; i < 10; i++)
            {
                samples.Add(new BalanceRunSample(i, "MetaKing", won: true, progressScore: 15, tags: new[] { "BrokenSword" }));
                samples.Add(new BalanceRunSample(100 + i, "DeadBuild", won: false, progressScore: 3, tags: new[] { "TrapShield" }));
            }

            BalanceTelemetryReport report = BalanceTelemetryAnalyzer.Analyze(
                "Broken-Meta",
                samples,
                new BalanceHealthGate(
                    minArchetypeWinRate: 0.30,
                    maxArchetypeWinRate: 0.90,
                    maxArchetypeWinRateSpread: 0.40,
                    minNormalizedDiversity: 0.60,
                    maxTagWinRateDelta: 0.35,
                    minTagWinRateDelta: -0.35,
                    minSamplesForTagGate: 4));

            Assert.That(report.Passed, Is.False);
            Assert.That(report.NormalizedWinningDiversity, Is.EqualTo(0.0).Within(0.001));
            Assert.That(report.Violations, Has.Some.Contains("DeadBuild"));
            Assert.That(report.Violations, Has.Some.Contains("spread"));
            Assert.That(report.Violations, Has.Some.Contains("diversity").IgnoreCase);
            Assert.That(report.Violations, Has.Some.Contains("BrokenSword"));
            Assert.That(report.Violations, Has.Some.Contains("TrapShield"));
            Assert.That(report.ToMarkdown(), Does.Contain("FAIL"));
        }

        [Test]
        public void AnalyzeRejectsInvalidInputs()
        {
            Assert.Throws<ArgumentException>(() => BalanceTelemetryAnalyzer.Analyze("", Array.Empty<BalanceRunSample>()));
            Assert.Throws<ArgumentException>(() => BalanceTelemetryAnalyzer.Analyze("empty", Array.Empty<BalanceRunSample>()));
            Assert.Throws<ArgumentException>(() => new BalanceRunSample(1, "", true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BalanceRunSample(1, "A", true, simulatedSeconds: -1.0));
        }
    }
}

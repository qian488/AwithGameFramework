using System;
using System.Collections.Generic;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;

namespace AwithGameFrame.Gameplay.Tests
{
    public sealed class PlaytestAndGameFeelTests
    {
        [Test]
        public void PersonaPlaytestRunnerAggregatesMetricsAndEvaluatesPassingGate()
        {
            var gate = new PlaytestBalanceGate(
                minWinRate: 0.60,
                maxWinRate: 0.90,
                maxSoftLockRate: 0.0,
                minAverageSimulatedSeconds: 100.0,
                maxAverageSimulatedSeconds: 300.0,
                minMetricAverages: new Dictionary<string, double> { ["dps"] = 40.0 },
                maxMetricAverages: new Dictionary<string, double> { ["deaths"] = 2.0 });

            PersonaPlaytestReport report = PersonaPlaytestRunner.Run(
                "Campaign-Act1",
                PlaytestPersonaKind.Standard,
                trialCount: 10,
                baseSeed: 1000,
                seed =>
                {
                    int index = Math.Abs(seed) % 10;
                    bool won = index < 8;
                    return new PlaytestTrialResult(
                        seed,
                        cleared: won,
                        softLocked: false,
                        simulatedSeconds: 120.0 + (index * 10.0),
                        decisionsCount: 25 + index,
                        metrics: new Dictionary<string, double>
                        {
                            ["dps"] = 50.0 + index,
                            ["deaths"] = won ? 0.0 : 2.0
                        },
                        failureReason: won ? null : "Boss enrage");
                },
                gate);

            Assert.That(report.Passed, Is.True);
            Assert.That(report.ScenarioId, Is.EqualTo("Campaign-Act1"));
            Assert.That(report.Persona, Is.EqualTo(PlaytestPersonaKind.Standard));
            Assert.That(report.TrialCount, Is.EqualTo(10));
            Assert.That(report.WinCount, Is.EqualTo(8));
            Assert.That(report.WinRate, Is.EqualTo(0.8).Within(0.001));
            Assert.That(report.SoftLockCount, Is.Zero);
            Assert.That(report.SoftLockRate, Is.Zero);
            Assert.That(report.AverageSimulatedSeconds, Is.InRange(140.0, 200.0));
            Assert.That(report.P50SimulatedSeconds, Is.GreaterThan(0.0));
            Assert.That(report.P95SimulatedSeconds, Is.GreaterThanOrEqualTo(report.P50SimulatedSeconds));
            Assert.That(report.AverageDecisions, Is.GreaterThan(20.0));
            Assert.That(report.MetricAverages["dps"], Is.GreaterThan(45.0));

            string markdown = PersonaPlaytestRunner.FormatMarkdownSummary(new[] { report });
            Assert.That(markdown, Does.Contain("Campaign-Act1"));
            Assert.That(markdown, Does.Contain("Standard"));
            Assert.That(markdown, Does.Contain("PASS"));
        }

        [Test]
        public void PersonaPlaytestRunnerReportsAllGateViolations()
        {
            var gate = new PlaytestBalanceGate(
                minWinRate: 0.70,
                maxWinRate: 0.90,
                maxSoftLockRate: 0.0,
                minAverageSimulatedSeconds: 180.0,
                maxAverageSimulatedSeconds: 240.0,
                minMetricAverages: new Dictionary<string, double> { ["synergies"] = 3.0 },
                maxMetricAverages: new Dictionary<string, double> { ["damageTaken"] = 50.0 });

            PersonaPlaytestReport report = PersonaPlaytestRunner.Run(
                "Spike-Boss",
                PlaytestPersonaKind.Novice,
                trialCount: 4,
                baseSeed: 42,
                seed => new PlaytestTrialResult(
                    seed,
                    cleared: false,
                    softLocked: true,
                    simulatedSeconds: 30.0,
                    decisionsCount: 3,
                    metrics: new Dictionary<string, double>
                    {
                        ["synergies"] = 1.0,
                        ["damageTaken"] = 120.0
                    },
                    failureReason: "Soft lock"),
                gate);

            Assert.That(report.Passed, Is.False);
            Assert.That(report.Violations.Count, Is.EqualTo(5));
            Assert.That(PersonaPlaytestRunner.FormatMarkdownSummary(new[] { report }), Does.Contain("FAIL"));
        }

        [Test]
        public void PersonaPlaytestRunnerValidatesArguments()
        {
            Assert.Throws<ArgumentException>(() =>
                PersonaPlaytestRunner.Run("", PlaytestPersonaKind.Fuzzer, 1, 1, _ => new PlaytestTrialResult(1, true, false, 1)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                PersonaPlaytestRunner.Run("S", PlaytestPersonaKind.Fuzzer, 0, 1, _ => new PlaytestTrialResult(1, true, false, 1)));
            Assert.Throws<ArgumentNullException>(() =>
                PersonaPlaytestRunner.Run("S", PlaytestPersonaKind.Fuzzer, 1, 1, null));
            Assert.Throws<InvalidOperationException>(() =>
                PersonaPlaytestRunner.Run("S", PlaytestPersonaKind.Fuzzer, 1, 1, _ => null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlaytestTrialResult(1, true, false, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlaytestTrialResult(1, true, false, 1, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlaytestBalanceGate(minWinRate: 0.8, maxWinRate: 0.4));
            Assert.Throws<ArgumentNullException>(() => PersonaPlaytestRunner.FormatMarkdownSummary(null));
        }

        [Test]
        public void GameFeelTelemetryMonitorPassesHealthyActionSessionAndIgnoresCameraCuts()
        {
            var monitor = new GameFeelTelemetryMonitor(frameWindowSize: 60, frameBudgetMs: 16.67);
            for (int i = 0; i < 20; i++)
            {
                monitor.RecordInputResponse(16.0 + (i % 3) * 4.0);
                monitor.RecordTelegraphLead(320.0 + (i % 4) * 40.0);
                monitor.RecordCameraSample(occluded: false, angularDeltaDegrees: 4.5);
                monitor.RecordFrame(0.014, activeAudioVoices: 8);
            }

            // An intentional cut (e.g., entering a boss room) must not trip camera snap thresholds.
            monitor.RecordCameraSample(occluded: false, angularDeltaDegrees: 145.0, isCut: true);

            GameFeelReport report = monitor.Evaluate(new GameFeelThresholds());
            Assert.That(report.Passed, Is.True);
            Assert.That(report.InputSampleCount, Is.EqualTo(20));
            Assert.That(report.P95InputLatencyMs, Is.LessThanOrEqualTo(25.0));
            Assert.That(report.TelegraphSampleCount, Is.EqualTo(20));
            Assert.That(report.MinTelegraphLeadMs, Is.EqualTo(320.0));
            Assert.That(report.MaxTelegraphLeadMs, Is.EqualTo(440.0));
            Assert.That(report.CameraSampleCount, Is.EqualTo(21));
            Assert.That(report.CameraOcclusionRatio, Is.Zero);
            Assert.That(report.MaxCameraAngularJumpDegrees, Is.EqualTo(4.5).Within(0.01));
            Assert.That(report.FrameSampleCount, Is.EqualTo(20));
            Assert.That(report.FrameP95Ms, Is.LessThan(16.0));
            Assert.That(report.PeakAudioVoices, Is.EqualTo(8));
            Assert.That(report.ToMarkdownRow("Rain Pass"), Does.Contain("PASS"));

            monitor.Reset();
            GameFeelReport empty = monitor.Evaluate();
            Assert.That(empty.Passed, Is.True);
            Assert.That(empty.CameraSampleCount, Is.Zero);
            Assert.That(empty.InputSampleCount, Is.Zero);
        }

        [Test]
        public void GameFeelTelemetryMonitorDetectsLatencyTelegraphCameraFrameAndAudioViolations()
        {
            var monitor = new GameFeelTelemetryMonitor();
            monitor.RecordInputResponse(85.0);
            monitor.RecordTelegraphLead(90.0);
            monitor.RecordTelegraphLead(1600.0);
            monitor.RecordCameraSample(occluded: true, angularDeltaDegrees: 62.0, isCut: false);
            monitor.RecordFrame(0.038, activeAudioVoices: 32);

            GameFeelReport report = monitor.Evaluate(new GameFeelThresholds());
            Assert.That(report.Passed, Is.False);
            Assert.That(report.Violations.Count, Is.EqualTo(7));
            Assert.That(report.ToMarkdownRow("Broken"), Does.Contain("FAIL"));

            Assert.Throws<ArgumentOutOfRangeException>(() => monitor.RecordInputResponse(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => monitor.RecordTelegraphLead(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => monitor.RecordCameraSample(false, -2));
            Assert.Throws<ArgumentOutOfRangeException>(() => monitor.RecordFrame(0.016, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameFeelThresholds(maxP95InputLatencyMs: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameFeelThresholds(minTelegraphLeadMs: 500, maxTelegraphLeadMs: 200));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwithGameFrame.Gameplay.Diagnostics
{
    /// <summary>Standard player archetype identifiers for automated headless playtesting.</summary>
    public enum PlaytestPersonaKind
    {
        /// <summary>First-time or casual player making suboptimal or delayed decisions.</summary>
        Novice = 0,

        /// <summary>Average player following readable heuristics without micro-optimization.</summary>
        Standard = 1,

        /// <summary>Experienced player optimizing economy, synergies, and reaction windows.</summary>
        Optimal = 2,

        /// <summary>Adversarial/randomized input explorer targeting soft-locks and edge cases.</summary>
        Fuzzer = 3
    }

    /// <summary>Immutable outcome of a single deterministic headless playtest trial.</summary>
    public sealed class PlaytestTrialResult
    {
        private static readonly IReadOnlyDictionary<string, double> EmptyMetrics =
            new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Initializes a single playtest trial outcome.</summary>
        public PlaytestTrialResult(
            int seed,
            bool cleared,
            bool softLocked,
            double simulatedSeconds,
            int decisionsCount = 0,
            IReadOnlyDictionary<string, double> metrics = null,
            string failureReason = null)
        {
            if (double.IsNaN(simulatedSeconds) || double.IsInfinity(simulatedSeconds) || simulatedSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(simulatedSeconds));
            if (decisionsCount < 0)
                throw new ArgumentOutOfRangeException(nameof(decisionsCount));

            Seed = seed;
            Cleared = cleared;
            SoftLocked = softLocked;
            SimulatedSeconds = simulatedSeconds;
            DecisionsCount = decisionsCount;
            FailureReason = failureReason ?? string.Empty;

            if (metrics == null || metrics.Count == 0)
            {
                Metrics = EmptyMetrics;
            }
            else
            {
                var copy = new Dictionary<string, double>(metrics.Count, StringComparer.Ordinal);
                foreach (KeyValuePair<string, double> pair in metrics)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !double.IsNaN(pair.Value) && !double.IsInfinity(pair.Value))
                        copy[pair.Key] = pair.Value;
                }
                Metrics = copy;
            }
        }

        /// <summary>Gets the deterministic seed used for this trial.</summary>
        public int Seed { get; }

        /// <summary>Gets a value indicating whether the scenario objective was cleared.</summary>
        public bool Cleared { get; }

        /// <summary>Gets a value indicating whether the trial hit an unrecoverable soft-lock or timeout.</summary>
        public bool SoftLocked { get; }

        /// <summary>Gets the total simulated gameplay duration in seconds.</summary>
        public double SimulatedSeconds { get; }

        /// <summary>Gets the number of meaningful player decisions executed during the trial.</summary>
        public int DecisionsCount { get; }

        /// <summary>Gets optional scenario-specific numeric telemetry (for example remaining HP ratio, DPS, or gold spent).</summary>
        public IReadOnlyDictionary<string, double> Metrics { get; }

        /// <summary>Gets an optional failure or defeat diagnosis string.</summary>
        public string FailureReason { get; }
    }

    /// <summary>Quantitative balance and progression acceptance thresholds for a persona playtest batch.</summary>
    public sealed class PlaytestBalanceGate
    {
        /// <summary>Initializes a balance gate with optional win-rate, soft-lock, and duration bounds.</summary>
        public PlaytestBalanceGate(
            double minWinRate = 0.0,
            double maxWinRate = 1.0,
            double maxSoftLockRate = 0.0,
            double minAverageSimulatedSeconds = 0.0,
            double maxAverageSimulatedSeconds = double.MaxValue,
            IReadOnlyDictionary<string, double> minMetricAverages = null,
            IReadOnlyDictionary<string, double> maxMetricAverages = null)
        {
            if (minWinRate < 0.0 || minWinRate > 1.0) throw new ArgumentOutOfRangeException(nameof(minWinRate));
            if (maxWinRate < minWinRate || maxWinRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxWinRate));
            if (maxSoftLockRate < 0.0 || maxSoftLockRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxSoftLockRate));
            if (minAverageSimulatedSeconds < 0.0) throw new ArgumentOutOfRangeException(nameof(minAverageSimulatedSeconds));
            if (maxAverageSimulatedSeconds < minAverageSimulatedSeconds) throw new ArgumentOutOfRangeException(nameof(maxAverageSimulatedSeconds));

            MinWinRate = minWinRate;
            MaxWinRate = maxWinRate;
            MaxSoftLockRate = maxSoftLockRate;
            MinAverageSimulatedSeconds = minAverageSimulatedSeconds;
            MaxAverageSimulatedSeconds = maxAverageSimulatedSeconds;
            MinMetricAverages = CopyMetrics(minMetricAverages);
            MaxMetricAverages = CopyMetrics(maxMetricAverages);
        }

        /// <summary>Gets the minimum acceptable clear rate in [0, 1].</summary>
        public double MinWinRate { get; }

        /// <summary>Gets the maximum acceptable clear rate in [0, 1].</summary>
        public double MaxWinRate { get; }

        /// <summary>Gets the maximum acceptable soft-lock rate in [0, 1].</summary>
        public double MaxSoftLockRate { get; }

        /// <summary>Gets the minimum acceptable mean simulated duration in seconds.</summary>
        public double MinAverageSimulatedSeconds { get; }

        /// <summary>Gets the maximum acceptable mean simulated duration in seconds.</summary>
        public double MaxAverageSimulatedSeconds { get; }

        /// <summary>Gets optional lower bounds for mean custom metric values.</summary>
        public IReadOnlyDictionary<string, double> MinMetricAverages { get; }

        /// <summary>Gets optional upper bounds for mean custom metric values.</summary>
        public IReadOnlyDictionary<string, double> MaxMetricAverages { get; }

        private static IReadOnlyDictionary<string, double> CopyMetrics(IReadOnlyDictionary<string, double> source)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            if (source == null) return result;
            foreach (KeyValuePair<string, double> pair in source)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key))
                    result[pair.Key] = pair.Value;
            }
            return result;
        }
    }

    /// <summary>Aggregated balance, pacing, and stability report across a batch of persona trials.</summary>
    public sealed class PersonaPlaytestReport
    {
        /// <summary>Initializes an aggregated playtest batch report.</summary>
        public PersonaPlaytestReport(
            string scenarioId,
            PlaytestPersonaKind persona,
            int trialCount,
            int winCount,
            int softLockCount,
            double averageSimulatedSeconds,
            double p50SimulatedSeconds,
            double p95SimulatedSeconds,
            double averageDecisions,
            IReadOnlyDictionary<string, double> metricAverages,
            IReadOnlyList<string> violations)
        {
            ScenarioId = scenarioId ?? string.Empty;
            Persona = persona;
            TrialCount = trialCount;
            WinCount = winCount;
            SoftLockCount = softLockCount;
            AverageSimulatedSeconds = averageSimulatedSeconds;
            P50SimulatedSeconds = p50SimulatedSeconds;
            P95SimulatedSeconds = p95SimulatedSeconds;
            AverageDecisions = averageDecisions;
            MetricAverages = metricAverages ?? new Dictionary<string, double>(StringComparer.Ordinal);
            Violations = violations ?? Array.Empty<string>();
        }

        /// <summary>Gets the scenario or campaign identifier.</summary>
        public string ScenarioId { get; }

        /// <summary>Gets the player archetype executed for this batch.</summary>
        public PlaytestPersonaKind Persona { get; }

        /// <summary>Gets the number of deterministic trials executed.</summary>
        public int TrialCount { get; }

        /// <summary>Gets the number of cleared trials.</summary>
        public int WinCount { get; }

        /// <summary>Gets the number of soft-locked trials.</summary>
        public int SoftLockCount { get; }

        /// <summary>Gets the clear rate in [0, 1].</summary>
        public double WinRate => TrialCount > 0 ? (double)WinCount / TrialCount : 0.0;

        /// <summary>Gets the soft-lock rate in [0, 1].</summary>
        public double SoftLockRate => TrialCount > 0 ? (double)SoftLockCount / TrialCount : 0.0;

        /// <summary>Gets the mean simulated duration across trials in seconds.</summary>
        public double AverageSimulatedSeconds { get; }

        /// <summary>Gets the median simulated duration in seconds.</summary>
        public double P50SimulatedSeconds { get; }

        /// <summary>Gets the 95th-percentile simulated duration in seconds.</summary>
        public double P95SimulatedSeconds { get; }

        /// <summary>Gets the mean number of decisions per trial.</summary>
        public double AverageDecisions { get; }

        /// <summary>Gets the mean value of each reported custom metric.</summary>
        public IReadOnlyDictionary<string, double> MetricAverages { get; }

        /// <summary>Gets any balance gate violations detected for this batch.</summary>
        public IReadOnlyList<string> Violations { get; }

        /// <summary>Gets a value indicating whether all configured balance gates passed.</summary>
        public bool Passed => Violations.Count == 0;
    }

    /// <summary>
    /// Deterministic headless runner for Monte-Carlo persona playtesting, balance gate evaluation,
    /// and compact Markdown digest generation.
    /// </summary>
    public static class PersonaPlaytestRunner
    {
        /// <summary>Executes <paramref name="trialCount"/> deterministic trials and evaluates an optional balance gate.</summary>
        public static PersonaPlaytestReport Run(
            string scenarioId,
            PlaytestPersonaKind persona,
            int trialCount,
            int baseSeed,
            Func<int, PlaytestTrialResult> executeTrial,
            PlaytestBalanceGate gate = null)
        {
            if (string.IsNullOrWhiteSpace(scenarioId))
                throw new ArgumentException("Scenario identifier is required.", nameof(scenarioId));
            if (trialCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(trialCount));
            if (executeTrial == null)
                throw new ArgumentNullException(nameof(executeTrial));

            int wins = 0;
            int softLocks = 0;
            double totalSeconds = 0.0;
            double totalDecisions = 0.0;
            var durations = new double[trialCount];
            var metricSums = new Dictionary<string, double>(StringComparer.Ordinal);
            var metricCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < trialCount; i++)
            {
                int seed = unchecked(baseSeed + (i * 7919));
                PlaytestTrialResult result = executeTrial(seed)
                    ?? throw new InvalidOperationException($"Playtest trial {i} (seed {seed}) returned null.");

                if (result.Cleared) wins++;
                if (result.SoftLocked) softLocks++;
                totalSeconds += result.SimulatedSeconds;
                totalDecisions += result.DecisionsCount;
                durations[i] = result.SimulatedSeconds;

                foreach (KeyValuePair<string, double> pair in result.Metrics)
                {
                    metricSums[pair.Key] = (metricSums.TryGetValue(pair.Key, out double acc) ? acc : 0.0) + pair.Value;
                    metricCounts[pair.Key] = (metricCounts.TryGetValue(pair.Key, out int cnt) ? cnt : 0) + 1;
                }
            }

            Array.Sort(durations);
            double avgSeconds = totalSeconds / trialCount;
            double p50 = Percentile(durations, 0.50);
            double p95 = Percentile(durations, 0.95);
            double avgDecisions = totalDecisions / trialCount;

            var metricAverages = new Dictionary<string, double>(metricSums.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> pair in metricSums)
                metricAverages[pair.Key] = pair.Value / metricCounts[pair.Key];

            var violations = new List<string>();
            if (gate != null)
            {
                double winRate = (double)wins / trialCount;
                double softLockRate = (double)softLocks / trialCount;

                if (winRate < gate.MinWinRate)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "WinRate {0:P1} < MinWinRate {1:P1}", winRate, gate.MinWinRate));
                if (winRate > gate.MaxWinRate)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "WinRate {0:P1} > MaxWinRate {1:P1}", winRate, gate.MaxWinRate));
                if (softLockRate > gate.MaxSoftLockRate)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "SoftLockRate {0:P1} > MaxSoftLockRate {1:P1}", softLockRate, gate.MaxSoftLockRate));
                if (avgSeconds < gate.MinAverageSimulatedSeconds)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "AvgSeconds {0:F1}s < Min {1:F1}s", avgSeconds, gate.MinAverageSimulatedSeconds));
                if (avgSeconds > gate.MaxAverageSimulatedSeconds)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "AvgSeconds {0:F1}s > Max {1:F1}s", avgSeconds, gate.MaxAverageSimulatedSeconds));

                foreach (KeyValuePair<string, double> bound in gate.MinMetricAverages)
                {
                    if (!metricAverages.TryGetValue(bound.Key, out double observed) || observed < bound.Value)
                        violations.Add(string.Format(CultureInfo.InvariantCulture, "Metric '{0}' avg {1:F2} < Min {2:F2}", bound.Key, observed, bound.Value));
                }

                foreach (KeyValuePair<string, double> bound in gate.MaxMetricAverages)
                {
                    if (metricAverages.TryGetValue(bound.Key, out double observed) && observed > bound.Value)
                        violations.Add(string.Format(CultureInfo.InvariantCulture, "Metric '{0}' avg {1:F2} > Max {2:F2}", bound.Key, observed, bound.Value));
                }
            }

            return new PersonaPlaytestReport(
                scenarioId,
                persona,
                trialCount,
                wins,
                softLocks,
                avgSeconds,
                p50,
                p95,
                avgDecisions,
                metricAverages,
                violations);
        }

        /// <summary>Formats one or more persona playtest reports into a compact Markdown summary table.</summary>
        public static string FormatMarkdownSummary(IReadOnlyList<PersonaPlaytestReport> reports)
        {
            if (reports == null) throw new ArgumentNullException(nameof(reports));

            var sb = new StringBuilder();
            sb.AppendLine("| Scenario | Persona | Trials | Win Rate | Soft-Lock | Avg / P95 Sim | Decisions | Status |");
            sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |");
            for (int i = 0; i < reports.Count; i++)
            {
                PersonaPlaytestReport r = reports[i];
                if (r == null) continue;
                string status = r.Passed ? "PASS" : "FAIL (" + string.Join("; ", r.Violations) + ")";
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2} | {3:P1} | {4:P1} | {5:F1}s / {6:F1}s | {7:F1} | {8} |",
                    r.ScenarioId,
                    r.Persona,
                    r.TrialCount,
                    r.WinRate,
                    r.SoftLockRate,
                    r.AverageSimulatedSeconds,
                    r.P95SimulatedSeconds,
                    r.AverageDecisions,
                    status);
                sb.AppendLine();
            }

            return sb.ToString();
        }

        private static double Percentile(double[] sorted, double p)
        {
            int index = (int)Math.Ceiling(p * sorted.Length) - 1;
            if (index < 0) index = 0;
            if (index >= sorted.Length) index = sorted.Length - 1;
            return sorted[index];
        }
    }
}

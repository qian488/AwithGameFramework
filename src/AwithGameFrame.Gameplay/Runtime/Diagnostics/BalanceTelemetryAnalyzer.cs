using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwithGameFrame.Gameplay.Diagnostics
{
    /// <summary>
    /// Immutable telemetry record for a single balance evaluation run (campaign clear, stage fight, or match),
    /// tagging the primary build archetype and any chosen items, relics, charms, or traits.
    /// </summary>
    public sealed class BalanceRunSample
    {
        private static readonly IReadOnlyList<string> EmptyTags = Array.Empty<string>();

        /// <summary>Initializes a new balance run sample.</summary>
        /// <param name="seed">Deterministic seed for reproducibility.</param>
        /// <param name="archetypeId">Primary build, faction, synergy, or strategy identifier.</param>
        /// <param name="won">Whether the run achieved victory / clear.</param>
        /// <param name="progressScore">Numeric progression score (e.g., stages cleared, remaining HP ratio, or floor reached).</param>
        /// <param name="simulatedSeconds">Simulated duration in seconds.</param>
        /// <param name="tags">Optional items, relics, charms, or secondary traits picked during the run.</param>
        public BalanceRunSample(
            int seed,
            string archetypeId,
            bool won,
            double progressScore = 0.0,
            double simulatedSeconds = 0.0,
            IReadOnlyList<string> tags = null)
        {
            if (string.IsNullOrWhiteSpace(archetypeId))
                throw new ArgumentException("ArchetypeId is required.", nameof(archetypeId));
            if (double.IsNaN(progressScore) || double.IsInfinity(progressScore))
                throw new ArgumentOutOfRangeException(nameof(progressScore));
            if (double.IsNaN(simulatedSeconds) || double.IsInfinity(simulatedSeconds) || simulatedSeconds < 0.0)
                throw new ArgumentOutOfRangeException(nameof(simulatedSeconds));

            Seed = seed;
            ArchetypeId = archetypeId;
            Won = won;
            ProgressScore = progressScore;
            SimulatedSeconds = simulatedSeconds;

            if (tags == null || tags.Count == 0)
            {
                Tags = EmptyTags;
            }
            else
            {
                var unique = new List<string>(tags.Count);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < tags.Count; i++)
                {
                    string tag = tags[i];
                    if (!string.IsNullOrWhiteSpace(tag) && seen.Add(tag))
                        unique.Add(tag);
                }
                Tags = unique.Count == 0 ? EmptyTags : unique.AsReadOnly();
            }
        }

        /// <summary>Gets the deterministic seed for this run.</summary>
        public int Seed { get; }

        /// <summary>Gets the primary build/faction/synergy archetype identifier.</summary>
        public string ArchetypeId { get; }

        /// <summary>Gets a value indicating whether the run succeeded.</summary>
        public bool Won { get; }

        /// <summary>Gets the numeric progression score recorded for this run.</summary>
        public double ProgressScore { get; }

        /// <summary>Gets the simulated duration in seconds.</summary>
        public double SimulatedSeconds { get; }

        /// <summary>Gets the distinct items, relics, charms, or trait tags active in this run.</summary>
        public IReadOnlyList<string> Tags { get; }
    }

    /// <summary>Aggregated performance metrics for a single build/faction/synergy archetype.</summary>
    public sealed class ArchetypeBalanceSummary
    {
        /// <summary>Initializes an archetype balance summary.</summary>
        public ArchetypeBalanceSummary(
            string archetypeId,
            int runCount,
            int wins,
            double pickShare,
            double winRate,
            double winRateDelta,
            double averageProgress,
            double averageSimulatedSeconds)
        {
            ArchetypeId = archetypeId;
            RunCount = runCount;
            Wins = wins;
            PickShare = pickShare;
            WinRate = winRate;
            WinRateDelta = winRateDelta;
            AverageProgress = averageProgress;
            AverageSimulatedSeconds = averageSimulatedSeconds;
        }

        /// <summary>Gets the archetype identifier.</summary>
        public string ArchetypeId { get; }

        /// <summary>Gets the total runs evaluated for this archetype.</summary>
        public int RunCount { get; }

        /// <summary>Gets total wins achieved by this archetype.</summary>
        public int Wins { get; }

        /// <summary>Gets the share of all runs played by this archetype (0..1).</summary>
        public double PickShare { get; }

        /// <summary>Gets the win rate of this archetype (0..1).</summary>
        public double WinRate { get; }

        /// <summary>Gets the win-rate delta relative to the overall scenario win rate.</summary>
        public double WinRateDelta { get; }

        /// <summary>Gets the mean progression score for this archetype.</summary>
        public double AverageProgress { get; }

        /// <summary>Gets the mean simulated duration in seconds.</summary>
        public double AverageSimulatedSeconds { get; }
    }

    /// <summary>Pick-rate and win-rate delta summary for an individual item, relic, charm, or trait tag.</summary>
    public sealed class TagDeltaSummary
    {
        /// <summary>Initializes an item/tag win-rate delta summary.</summary>
        public TagDeltaSummary(
            string tagId,
            int pickCount,
            double pickRate,
            double winRateWhenPicked,
            double winRateWhenAbsent,
            double winRateDelta,
            double averageProgressDelta)
        {
            TagId = tagId;
            PickCount = pickCount;
            PickRate = pickRate;
            WinRateWhenPicked = winRateWhenPicked;
            WinRateWhenAbsent = winRateWhenAbsent;
            WinRateDelta = winRateDelta;
            AverageProgressDelta = averageProgressDelta;
        }

        /// <summary>Gets the item, relic, charm, or trait identifier.</summary>
        public string TagId { get; }

        /// <summary>Gets the number of runs in which this tag appeared.</summary>
        public int PickCount { get; }

        /// <summary>Gets the fraction of total runs in which this tag appeared (0..1).</summary>
        public double PickRate { get; }

        /// <summary>Gets the win rate across runs containing this tag.</summary>
        public double WinRateWhenPicked { get; }

        /// <summary>Gets the win rate across runs not containing this tag.</summary>
        public double WinRateWhenAbsent { get; }

        /// <summary>Gets the win-rate lift (<see cref="WinRateWhenPicked"/> minus <see cref="WinRateWhenAbsent"/>).</summary>
        public double WinRateDelta { get; }

        /// <summary>Gets the mean progression score lift when this tag is picked versus absent.</summary>
        public double AverageProgressDelta { get; }
    }

    /// <summary>
    /// Quantitative balance health gates modeled on roguelike &amp; auto-battler balance frameworks
    /// (archetype viability bands, spread cap, normalized Shannon diversity, and item/relic win-rate delta bounds).
    /// </summary>
    public sealed class BalanceHealthGate
    {
        /// <summary>Initializes a new balance health gate.</summary>
        public BalanceHealthGate(
            double minArchetypeWinRate = 0.25,
            double maxArchetypeWinRate = 1.0,
            double maxArchetypeWinRateSpread = 0.50,
            double minNormalizedDiversity = 0.70,
            double maxTagWinRateDelta = 0.45,
            double minTagWinRateDelta = -0.45,
            int minSamplesForTagGate = 4)
        {
            if (minArchetypeWinRate < 0.0 || minArchetypeWinRate > 1.0) throw new ArgumentOutOfRangeException(nameof(minArchetypeWinRate));
            if (maxArchetypeWinRate < minArchetypeWinRate || maxArchetypeWinRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxArchetypeWinRate));
            if (maxArchetypeWinRateSpread < 0.0 || maxArchetypeWinRateSpread > 1.0) throw new ArgumentOutOfRangeException(nameof(maxArchetypeWinRateSpread));
            if (minNormalizedDiversity < 0.0 || minNormalizedDiversity > 1.0) throw new ArgumentOutOfRangeException(nameof(minNormalizedDiversity));
            if (maxTagWinRateDelta < 0.0 || maxTagWinRateDelta > 1.0) throw new ArgumentOutOfRangeException(nameof(maxTagWinRateDelta));
            if (minTagWinRateDelta < -1.0 || minTagWinRateDelta > 0.0) throw new ArgumentOutOfRangeException(nameof(minTagWinRateDelta));
            if (minSamplesForTagGate < 1) throw new ArgumentOutOfRangeException(nameof(minSamplesForTagGate));

            MinArchetypeWinRate = minArchetypeWinRate;
            MaxArchetypeWinRate = maxArchetypeWinRate;
            MaxArchetypeWinRateSpread = maxArchetypeWinRateSpread;
            MinNormalizedDiversity = minNormalizedDiversity;
            MaxTagWinRateDelta = maxTagWinRateDelta;
            MinTagWinRateDelta = minTagWinRateDelta;
            MinSamplesForTagGate = minSamplesForTagGate;
        }

        /// <summary>Gets the minimum acceptable win rate for any evaluated archetype (prevents dead builds).</summary>
        public double MinArchetypeWinRate { get; }

        /// <summary>Gets the maximum acceptable win rate for any evaluated archetype.</summary>
        public double MaxArchetypeWinRate { get; }

        /// <summary>Gets the maximum allowed spread between the strongest and weakest archetype win rates.</summary>
        public double MaxArchetypeWinRateSpread { get; }

        /// <summary>Gets the minimum normalized Shannon diversity (0..1) computed over winning archetype shares.</summary>
        public double MinNormalizedDiversity { get; }

        /// <summary>Gets the maximum allowed positive win-rate delta for a single item/relic/tag (flags must-pick outliers).</summary>
        public double MaxTagWinRateDelta { get; }

        /// <summary>Gets the minimum allowed negative win-rate delta for a single item/relic/tag (flags trap items).</summary>
        public double MinTagWinRateDelta { get; }

        /// <summary>Gets the minimum pick count (and absent count) required before enforcing tag delta gates.</summary>
        public int MinSamplesForTagGate { get; }
    }

    /// <summary>Complete balance telemetry report covering archetype parity, diversity, item/relic deltas, and gate checks.</summary>
    public sealed class BalanceTelemetryReport
    {
        /// <summary>Initializes a new balance telemetry report.</summary>
        public BalanceTelemetryReport(
            string scenarioId,
            int totalRuns,
            double overallWinRate,
            double archetypeWinRateSpread,
            double normalizedWinningDiversity,
            IReadOnlyList<ArchetypeBalanceSummary> archetypes,
            IReadOnlyList<TagDeltaSummary> tagDeltas,
            IReadOnlyList<string> violations)
        {
            ScenarioId = scenarioId;
            TotalRuns = totalRuns;
            OverallWinRate = overallWinRate;
            ArchetypeWinRateSpread = archetypeWinRateSpread;
            NormalizedWinningDiversity = normalizedWinningDiversity;
            Archetypes = archetypes;
            TagDeltas = tagDeltas;
            Violations = violations;
        }

        /// <summary>Gets the evaluated scenario identifier.</summary>
        public string ScenarioId { get; }

        /// <summary>Gets the total runs analyzed.</summary>
        public int TotalRuns { get; }

        /// <summary>Gets the overall win rate across all runs.</summary>
        public double OverallWinRate { get; }

        /// <summary>Gets the win-rate spread between the highest and lowest performing archetypes.</summary>
        public double ArchetypeWinRateSpread { get; }

        /// <summary>Gets the normalized Shannon entropy (0..1) of winning runs across archetypes.</summary>
        public double NormalizedWinningDiversity { get; }

        /// <summary>Gets per-archetype summaries ordered by descending win rate.</summary>
        public IReadOnlyList<ArchetypeBalanceSummary> Archetypes { get; }

        /// <summary>Gets per-tag pick-rate and win-rate delta summaries ordered by descending absolute win-rate delta.</summary>
        public IReadOnlyList<TagDeltaSummary> TagDeltas { get; }

        /// <summary>Gets all balance health gate violation messages.</summary>
        public IReadOnlyList<string> Violations { get; }

        /// <summary>Gets a value indicating whether every balance gate passed.</summary>
        public bool Passed => Violations.Count == 0;

        /// <summary>Returns the archetype summary matching <paramref name="archetypeId"/>, or null if absent.</summary>
        public ArchetypeBalanceSummary GetArchetype(string archetypeId)
        {
            for (int i = 0; i < Archetypes.Count; i++)
            {
                if (string.Equals(Archetypes[i].ArchetypeId, archetypeId, StringComparison.Ordinal))
                    return Archetypes[i];
            }
            return null;
        }

        /// <summary>Returns the tag delta summary matching <paramref name="tagId"/>, or null if absent.</summary>
        public TagDeltaSummary GetTagDelta(string tagId)
        {
            for (int i = 0; i < TagDeltas.Count; i++)
            {
                if (string.Equals(TagDeltas[i].TagId, tagId, StringComparison.Ordinal))
                    return TagDeltas[i];
            }
            return null;
        }

        /// <summary>Formats the archetype parity table and top item/tag deltas as Markdown.</summary>
        public string ToMarkdown(int maxTags = 12)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "### {0} ({1} runs · Overall Win {2:0.0}% · Spread {3:0.0}% · Diversity {4:0.00} · {5})",
                ScenarioId,
                TotalRuns,
                OverallWinRate * 100.0,
                ArchetypeWinRateSpread * 100.0,
                NormalizedWinningDiversity,
                Passed ? "PASS" : "FAIL"));
            sb.AppendLine();
            sb.AppendLine("| Archetype | Runs | Pick % | Win % | Delta vs Mean | Avg Progress | Avg Sim |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
            for (int i = 0; i < Archetypes.Count; i++)
            {
                ArchetypeBalanceSummary a = Archetypes[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2:0.0}% | {3:0.0}% | {4:+0.0%;-0.0%;0.0%} | {5:0.00} | {6:0.0}s |",
                    a.ArchetypeId,
                    a.RunCount,
                    a.PickShare * 100.0,
                    a.WinRate * 100.0,
                    a.WinRateDelta,
                    a.AverageProgress,
                    a.AverageSimulatedSeconds));
            }

            int shownTags = Math.Min(Math.Max(0, maxTags), TagDeltas.Count);
            if (shownTags > 0)
            {
                sb.AppendLine();
                sb.AppendLine("| Item / Tag | Picks | Pick % | Win (With) | Win (Without) | Win Delta | Progress Delta |");
                sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
                for (int i = 0; i < shownTags; i++)
                {
                    TagDeltaSummary t = TagDeltas[i];
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "| {0} | {1} | {2:0.0}% | {3:0.0}% | {4:0.0}% | {5:+0.0%;-0.0%;0.0%} | {6:+0.00;-0.00;0.00} |",
                        t.TagId,
                        t.PickCount,
                        t.PickRate * 100.0,
                        t.WinRateWhenPicked * 100.0,
                        t.WinRateWhenAbsent * 100.0,
                        t.WinRateDelta,
                        t.AverageProgressDelta));
                }
            }

            if (Violations.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Violations:");
                for (int i = 0; i < Violations.Count; i++)
                    sb.AppendLine("- " + Violations[i]);
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Deterministic analyzer for build/archetype parity, meta diversity (normalized Shannon entropy),
    /// and per-item/relic win-rate deltas.
    /// </summary>
    public static class BalanceTelemetryAnalyzer
    {
        /// <summary>
        /// Analyzes <paramref name="samples"/> and checks archetype parity, winning diversity, and item/tag deltas
        /// against <paramref name="gate"/>.
        /// </summary>
        public static BalanceTelemetryReport Analyze(
            string scenarioId,
            IReadOnlyList<BalanceRunSample> samples,
            BalanceHealthGate gate = null)
        {
            if (string.IsNullOrWhiteSpace(scenarioId)) throw new ArgumentException("ScenarioId is required.", nameof(scenarioId));
            if (samples == null || samples.Count == 0) throw new ArgumentException("At least one run sample is required.", nameof(samples));

            gate = gate ?? new BalanceHealthGate();

            int totalRuns = samples.Count;
            int totalWins = 0;
            double totalProgress = 0.0;

            var archetypeStats = new Dictionary<string, Accumulator>(StringComparer.Ordinal);
            var tagStats = new Dictionary<string, Accumulator>(StringComparer.Ordinal);

            for (int i = 0; i < totalRuns; i++)
            {
                BalanceRunSample sample = samples[i] ?? throw new ArgumentException("Run samples cannot contain null.", nameof(samples));
                if (sample.Won) totalWins++;
                totalProgress += sample.ProgressScore;

                if (!archetypeStats.TryGetValue(sample.ArchetypeId, out Accumulator arch))
                {
                    arch = new Accumulator();
                    archetypeStats[sample.ArchetypeId] = arch;
                }
                arch.Count++;
                if (sample.Won) arch.Wins++;
                arch.ProgressSum += sample.ProgressScore;
                arch.SecondsSum += sample.SimulatedSeconds;

                for (int t = 0; t < sample.Tags.Count; t++)
                {
                    string tag = sample.Tags[t];
                    if (!tagStats.TryGetValue(tag, out Accumulator tagAcc))
                    {
                        tagAcc = new Accumulator();
                        tagStats[tag] = tagAcc;
                    }
                    tagAcc.Count++;
                    if (sample.Won) tagAcc.Wins++;
                    tagAcc.ProgressSum += sample.ProgressScore;
                }
            }

            double overallWinRate = (double)totalWins / totalRuns;

            var archetypes = new List<ArchetypeBalanceSummary>(archetypeStats.Count);
            double minArchWin = 1.0;
            double maxArchWin = 0.0;
            double entropy = 0.0;

            foreach (KeyValuePair<string, Accumulator> pair in archetypeStats)
            {
                Accumulator acc = pair.Value;
                double pickShare = (double)acc.Count / totalRuns;
                double winRate = (double)acc.Wins / acc.Count;
                if (winRate < minArchWin) minArchWin = winRate;
                if (winRate > maxArchWin) maxArchWin = winRate;

                if (totalWins > 0 && acc.Wins > 0)
                {
                    double winShare = (double)acc.Wins / totalWins;
                    entropy -= winShare * Math.Log(winShare);
                }

                archetypes.Add(new ArchetypeBalanceSummary(
                    pair.Key,
                    acc.Count,
                    acc.Wins,
                    pickShare,
                    winRate,
                    winRate - overallWinRate,
                    acc.ProgressSum / acc.Count,
                    acc.SecondsSum / acc.Count));
            }

            archetypes.Sort((a, b) =>
            {
                int cmp = b.WinRate.CompareTo(a.WinRate);
                return cmp != 0 ? cmp : string.Compare(a.ArchetypeId, b.ArchetypeId, StringComparison.Ordinal);
            });

            double spread = archetypes.Count > 1 ? maxArchWin - minArchWin : 0.0;
            double normalizedDiversity = archetypes.Count <= 1
                ? (totalWins > 0 ? 1.0 : 0.0)
                : (totalWins > 0 ? entropy / Math.Log(archetypes.Count) : 0.0);

            var tagDeltas = new List<TagDeltaSummary>(tagStats.Count);
            foreach (KeyValuePair<string, Accumulator> pair in tagStats)
            {
                Accumulator acc = pair.Value;
                int absentCount = totalRuns - acc.Count;
                double winWith = (double)acc.Wins / acc.Count;
                double winWithout = absentCount > 0 ? (double)(totalWins - acc.Wins) / absentCount : overallWinRate;
                double progressWith = acc.ProgressSum / acc.Count;
                double progressWithout = absentCount > 0 ? (totalProgress - acc.ProgressSum) / absentCount : progressWith;

                tagDeltas.Add(new TagDeltaSummary(
                    pair.Key,
                    acc.Count,
                    (double)acc.Count / totalRuns,
                    winWith,
                    winWithout,
                    winWith - winWithout,
                    progressWith - progressWithout));
            }

            tagDeltas.Sort((a, b) =>
            {
                int cmp = Math.Abs(b.WinRateDelta).CompareTo(Math.Abs(a.WinRateDelta));
                return cmp != 0 ? cmp : string.Compare(a.TagId, b.TagId, StringComparison.Ordinal);
            });

            var violations = new List<string>();
            for (int i = 0; i < archetypes.Count; i++)
            {
                ArchetypeBalanceSummary a = archetypes[i];
                if (a.WinRate < gate.MinArchetypeWinRate)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Archetype '{0}' win rate {1:P1} is below min {2:P1}.",
                        a.ArchetypeId,
                        a.WinRate,
                        gate.MinArchetypeWinRate));
                }
                if (a.WinRate > gate.MaxArchetypeWinRate)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Archetype '{0}' win rate {1:P1} exceeds max {2:P1}.",
                        a.ArchetypeId,
                        a.WinRate,
                        gate.MaxArchetypeWinRate));
                }
            }

            if (archetypes.Count > 1 && spread > gate.MaxArchetypeWinRateSpread)
            {
                violations.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Archetype win-rate spread {0:P1} exceeds max {1:P1}.",
                    spread,
                    gate.MaxArchetypeWinRateSpread));
            }

            if (archetypes.Count > 1 && normalizedDiversity < gate.MinNormalizedDiversity)
            {
                violations.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Winning diversity {0:0.00} is below min {1:0.00}.",
                    normalizedDiversity,
                    gate.MinNormalizedDiversity));
            }

            for (int i = 0; i < tagDeltas.Count; i++)
            {
                TagDeltaSummary t = tagDeltas[i];
                int absentCount = totalRuns - t.PickCount;
                if (t.PickCount < gate.MinSamplesForTagGate || absentCount < gate.MinSamplesForTagGate)
                    continue;

                if (t.WinRateDelta > gate.MaxTagWinRateDelta)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Tag '{0}' win-rate delta {1:+0.0%;-0.0%;0.0%} exceeds max {2:+0.0%;-0.0%;0.0%}.",
                        t.TagId,
                        t.WinRateDelta,
                        gate.MaxTagWinRateDelta));
                }
                if (t.WinRateDelta < gate.MinTagWinRateDelta)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Tag '{0}' win-rate delta {1:+0.0%;-0.0%;0.0%} is below min {2:+0.0%;-0.0%;0.0%}.",
                        t.TagId,
                        t.WinRateDelta,
                        gate.MinTagWinRateDelta));
                }
            }

            return new BalanceTelemetryReport(
                scenarioId,
                totalRuns,
                overallWinRate,
                spread,
                normalizedDiversity,
                archetypes.AsReadOnly(),
                tagDeltas.AsReadOnly(),
                violations.AsReadOnly());
        }

        private sealed class Accumulator
        {
            public int Count;
            public int Wins;
            public double ProgressSum;
            public double SecondsSum;
        }
    }
}

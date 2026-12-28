using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AwithGameFrame.Gameplay.Diagnostics
{
    /// <summary>Standardized skill tiers for fair, behavior-differentiated PvP bots.</summary>
    public enum PvpBotDifficulty
    {
        /// <summary>Entry-level opponent with higher reaction delay and suboptimal resource/combo usage.</summary>
        Easy = 0,

        /// <summary>Standard opponent following readable heuristics without micro-optimization.</summary>
        Normal = 1,

        /// <summary>Challenging opponent optimizing reaction windows, economy, and tactical counters under identical rules.</summary>
        Hard = 2
    }

    /// <summary>Descriptor for a bot contestant evaluated inside a <see cref="PvpLadderEvaluator"/> round-robin.</summary>
    public sealed class PvpBotEntry
    {
        /// <summary>Initializes a new PvP bot contestant entry.</summary>
        public PvpBotEntry(string id, string displayName, PvpBotDifficulty difficulty, int tierOrder)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Bot id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Display name is required.", nameof(displayName));

            Id = id;
            DisplayName = displayName;
            Difficulty = difficulty;
            TierOrder = tierOrder;
        }

        /// <summary>Gets the stable unique identifier for this bot.</summary>
        public string Id { get; }

        /// <summary>Gets the human-readable display name used in summaries.</summary>
        public string DisplayName { get; }

        /// <summary>Gets the nominal difficulty tier of this bot.</summary>
        public PvpBotDifficulty Difficulty { get; }

        /// <summary>Gets the ascending expected skill rank order (lower = easier, higher = harder).</summary>
        public int TierOrder { get; }
    }

    /// <summary>Immutable outcome of a single deterministic headless PvP match between seat 0 and seat 1.</summary>
    public sealed class PvpMatchOutcome
    {
        private static readonly IReadOnlyDictionary<string, double> EmptyMetrics =
            new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Initializes a single PvP match outcome.</summary>
        /// <param name="seed">Deterministic seed used for the match.</param>
        /// <param name="winnerSeat">Winning seat index: 0 for seat 0, 1 for seat 1, or -1 for a draw/timeout.</param>
        /// <param name="simulatedSeconds">Total simulated duration in seconds.</param>
        /// <param name="isCloseMatch">Whether the match stayed competitive (for example, winner ended below 35% remaining health/life).</param>
        /// <param name="softLocked">Whether the match hit an unrecoverable stall or unexpected termination.</param>
        /// <param name="seatZeroDecisions">Count of meaningful decisions made by seat 0.</param>
        /// <param name="seatOneDecisions">Count of meaningful decisions made by seat 1.</param>
        /// <param name="metrics">Optional numeric telemetry metrics.</param>
        public PvpMatchOutcome(
            int seed,
            int winnerSeat,
            double simulatedSeconds,
            bool isCloseMatch = false,
            bool softLocked = false,
            int seatZeroDecisions = 0,
            int seatOneDecisions = 0,
            IReadOnlyDictionary<string, double> metrics = null)
        {
            if (winnerSeat < -1 || winnerSeat > 1)
                throw new ArgumentOutOfRangeException(nameof(winnerSeat), "WinnerSeat must be -1 (draw), 0, or 1.");
            if (double.IsNaN(simulatedSeconds) || double.IsInfinity(simulatedSeconds) || simulatedSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(simulatedSeconds));
            if (seatZeroDecisions < 0) throw new ArgumentOutOfRangeException(nameof(seatZeroDecisions));
            if (seatOneDecisions < 0) throw new ArgumentOutOfRangeException(nameof(seatOneDecisions));

            Seed = seed;
            WinnerSeat = winnerSeat;
            SimulatedSeconds = simulatedSeconds;
            IsCloseMatch = isCloseMatch;
            SoftLocked = softLocked;
            SeatZeroDecisions = seatZeroDecisions;
            SeatOneDecisions = seatOneDecisions;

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

        /// <summary>Gets the deterministic seed for this match.</summary>
        public int Seed { get; }

        /// <summary>Gets the winning seat index (0, 1, or -1 for draw).</summary>
        public int WinnerSeat { get; }

        /// <summary>Gets the simulated duration of the match in seconds.</summary>
        public double SimulatedSeconds { get; }

        /// <summary>Gets a value indicating whether the match was close/contested.</summary>
        public bool IsCloseMatch { get; }

        /// <summary>Gets a value indicating whether the match stalled or soft-locked.</summary>
        public bool SoftLocked { get; }

        /// <summary>Gets the decision count recorded for seat 0.</summary>
        public int SeatZeroDecisions { get; }

        /// <summary>Gets the decision count recorded for seat 1.</summary>
        public int SeatOneDecisions { get; }

        /// <summary>Gets optional custom numeric metrics for this match.</summary>
        public IReadOnlyDictionary<string, double> Metrics { get; }
    }

    /// <summary>Aggregated head-to-head statistics for an unordered pair of bots (with seat swapping).</summary>
    public sealed class PvpMatchupSummary
    {
        /// <summary>Initializes an aggregated matchup summary.</summary>
        public PvpMatchupSummary(
            string firstBotId,
            string secondBotId,
            int matchCount,
            int firstWins,
            int secondWins,
            int draws,
            int softLocks,
            int closeMatches,
            double seatZeroScoreRate,
            double averageSimulatedSeconds,
            double p50SimulatedSeconds,
            double p95SimulatedSeconds)
        {
            FirstBotId = firstBotId;
            SecondBotId = secondBotId;
            MatchCount = matchCount;
            FirstWins = firstWins;
            SecondWins = secondWins;
            Draws = draws;
            SoftLocks = softLocks;
            CloseMatches = closeMatches;
            SeatZeroScoreRate = seatZeroScoreRate;
            AverageSimulatedSeconds = averageSimulatedSeconds;
            P50SimulatedSeconds = p50SimulatedSeconds;
            P95SimulatedSeconds = p95SimulatedSeconds;
        }

        /// <summary>Gets the first bot identifier in this pair.</summary>
        public string FirstBotId { get; }

        /// <summary>Gets the second bot identifier in this pair.</summary>
        public string SecondBotId { get; }

        /// <summary>Gets the total matches played between these two bots.</summary>
        public int MatchCount { get; }

        /// <summary>Gets wins by <see cref="FirstBotId"/> across both seats.</summary>
        public int FirstWins { get; }

        /// <summary>Gets wins by <see cref="SecondBotId"/> across both seats.</summary>
        public int SecondWins { get; }

        /// <summary>Gets drawn matches.</summary>
        public int Draws { get; }

        /// <summary>Gets matches that ended in a soft-lock.</summary>
        public int SoftLocks { get; }

        /// <summary>Gets matches flagged as close/contested.</summary>
        public int CloseMatches { get; }

        /// <summary>Gets the pure win rate of <see cref="FirstBotId"/>.</summary>
        public double FirstWinRate => MatchCount > 0 ? (double)FirstWins / MatchCount : 0.0;

        /// <summary>Gets the Elo score rate of <see cref="FirstBotId"/> counting draws as 0.5.</summary>
        public double FirstScoreRate => MatchCount > 0 ? (FirstWins + (Draws * 0.5)) / MatchCount : 0.0;

        /// <summary>Gets the fraction of matches that ended in a draw.</summary>
        public double DrawRate => MatchCount > 0 ? (double)Draws / MatchCount : 0.0;

        /// <summary>Gets the fraction of matches that stalled or soft-locked.</summary>
        public double SoftLockRate => MatchCount > 0 ? (double)SoftLocks / MatchCount : 0.0;

        /// <summary>Gets the fraction of matches flagged as close/contested.</summary>
        public double CloseMatchRate => MatchCount > 0 ? (double)CloseMatches / MatchCount : 0.0;

        /// <summary>Gets seat 0's Elo score rate across all matches in this pairing (0.5 indicates zero seat bias).</summary>
        public double SeatZeroScoreRate { get; }

        /// <summary>Gets the mean simulated match duration in seconds.</summary>
        public double AverageSimulatedSeconds { get; }

        /// <summary>Gets the median (P50) simulated match duration in seconds.</summary>
        public double P50SimulatedSeconds { get; }

        /// <summary>Gets the 95th percentile simulated match duration in seconds.</summary>
        public double P95SimulatedSeconds { get; }
    }

    /// <summary>Computed Elo rating and aggregate record for a single bot tier across the round-robin.</summary>
    public sealed class PvpBotRating
    {
        /// <summary>Initializes a bot rating entry.</summary>
        public PvpBotRating(
            string botId,
            string displayName,
            int tierOrder,
            double eloRating,
            int matchesPlayed,
            int wins,
            int losses,
            int draws)
        {
            BotId = botId;
            DisplayName = displayName;
            TierOrder = tierOrder;
            EloRating = eloRating;
            MatchesPlayed = matchesPlayed;
            Wins = wins;
            Losses = losses;
            Draws = draws;
        }

        /// <summary>Gets the bot identifier.</summary>
        public string BotId { get; }

        /// <summary>Gets the bot display name.</summary>
        public string DisplayName { get; }

        /// <summary>Gets the expected ascending tier order.</summary>
        public int TierOrder { get; }

        /// <summary>Gets the computed Elo rating anchored around 1000.</summary>
        public double EloRating { get; }

        /// <summary>Gets the total matches played by this bot (including mirrors).</summary>
        public int MatchesPlayed { get; }

        /// <summary>Gets total wins.</summary>
        public int Wins { get; }

        /// <summary>Gets total losses.</summary>
        public int Losses { get; }

        /// <summary>Gets total draws.</summary>
        public int Draws { get; }

        /// <summary>Gets overall Elo score rate across all matches played.</summary>
        public double OverallScoreRate => MatchesPlayed > 0 ? (Wins + (Draws * 0.5)) / MatchesPlayed : 0.0;
    }

    /// <summary>Quantitative acceptance gates validating difficulty gradient monotonicity, fairness, and stability.</summary>
    public sealed class PvpLadderGate
    {
        /// <summary>Initializes a new PvP difficulty ladder gate.</summary>
        public PvpLadderGate(
            double minAdjacentScoreRate = 0.60,
            double maxAdjacentScoreRate = 0.95,
            double minCrossTierScoreRate = 0.75,
            double maxMirrorDeviation = 0.12,
            double maxSeatBias = 0.10,
            double maxSoftLockRate = 0.0,
            double maxDrawRate = 0.65,
            double minAdjacentEloGap = 40.0,
            bool requireStrictEloMonotonicity = true)
        {
            if (minAdjacentScoreRate < 0.0 || minAdjacentScoreRate > 1.0) throw new ArgumentOutOfRangeException(nameof(minAdjacentScoreRate));
            if (maxAdjacentScoreRate < minAdjacentScoreRate || maxAdjacentScoreRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxAdjacentScoreRate));
            if (minCrossTierScoreRate < 0.0 || minCrossTierScoreRate > 1.0) throw new ArgumentOutOfRangeException(nameof(minCrossTierScoreRate));
            if (maxMirrorDeviation < 0.0 || maxMirrorDeviation > 0.5) throw new ArgumentOutOfRangeException(nameof(maxMirrorDeviation));
            if (maxSeatBias < 0.0 || maxSeatBias > 0.5) throw new ArgumentOutOfRangeException(nameof(maxSeatBias));
            if (maxSoftLockRate < 0.0 || maxSoftLockRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxSoftLockRate));
            if (maxDrawRate < 0.0 || maxDrawRate > 1.0) throw new ArgumentOutOfRangeException(nameof(maxDrawRate));
            if (minAdjacentEloGap < 0.0) throw new ArgumentOutOfRangeException(nameof(minAdjacentEloGap));

            MinAdjacentScoreRate = minAdjacentScoreRate;
            MaxAdjacentScoreRate = maxAdjacentScoreRate;
            MinCrossTierScoreRate = minCrossTierScoreRate;
            MaxMirrorDeviation = maxMirrorDeviation;
            MaxSeatBias = maxSeatBias;
            MaxSoftLockRate = maxSoftLockRate;
            MaxDrawRate = maxDrawRate;
            MinAdjacentEloGap = minAdjacentEloGap;
            RequireStrictEloMonotonicity = requireStrictEloMonotonicity;
        }

        /// <summary>Gets the minimum expected score rate for a higher tier against the immediately lower tier.</summary>
        public double MinAdjacentScoreRate { get; }

        /// <summary>Gets the maximum expected score rate for a higher tier against the immediately lower tier.</summary>
        public double MaxAdjacentScoreRate { get; }

        /// <summary>Gets the minimum expected score rate when skipping at least one tier (for example Hard vs Easy).</summary>
        public double MinCrossTierScoreRate { get; }

        /// <summary>Gets the maximum allowed deviation from 0.50 in mirror matches (same bot vs itself).</summary>
        public double MaxMirrorDeviation { get; }

        /// <summary>Gets the maximum allowed overall deviation of seat 0 score rate from 0.50.</summary>
        public double MaxSeatBias { get; }

        /// <summary>Gets the maximum allowed soft-lock rate across all matches.</summary>
        public double MaxSoftLockRate { get; }

        /// <summary>Gets the maximum allowed draw rate across non-mirror pairings.</summary>
        public double MaxDrawRate { get; }

        /// <summary>Gets the minimum Elo rating gap required between adjacent tier orders.</summary>
        public double MinAdjacentEloGap { get; }

        /// <summary>Gets a value indicating whether higher <see cref="PvpBotEntry.TierOrder"/> must strictly exceed lower tiers in Elo.</summary>
        public bool RequireStrictEloMonotonicity { get; }
    }

    /// <summary>Complete round-robin ladder evaluation report with ratings, matchup matrix, and gate violations.</summary>
    public sealed class PvpLadderReport
    {
        /// <summary>Initializes a new PvP ladder report.</summary>
        public PvpLadderReport(
            string scenarioId,
            IReadOnlyList<PvpBotEntry> entries,
            IReadOnlyList<PvpMatchupSummary> matchups,
            IReadOnlyList<PvpBotRating> ratings,
            int totalMatches,
            double overallSeatZeroBias,
            double overallCloseMatchRate,
            double overallSoftLockRate,
            IReadOnlyList<string> violations)
        {
            ScenarioId = scenarioId;
            Entries = entries;
            Matchups = matchups;
            Ratings = ratings;
            TotalMatches = totalMatches;
            OverallSeatZeroBias = overallSeatZeroBias;
            OverallCloseMatchRate = overallCloseMatchRate;
            OverallSoftLockRate = overallSoftLockRate;
            Violations = violations;
        }

        /// <summary>Gets the evaluated PvP scenario identifier.</summary>
        public string ScenarioId { get; }

        /// <summary>Gets the ordered contestant entries.</summary>
        public IReadOnlyList<PvpBotEntry> Entries { get; }

        /// <summary>Gets all head-to-head matchup summaries.</summary>
        public IReadOnlyList<PvpMatchupSummary> Matchups { get; }

        /// <summary>Gets the computed Elo ratings ordered by ascending <see cref="PvpBotEntry.TierOrder"/>.</summary>
        public IReadOnlyList<PvpBotRating> Ratings { get; }

        /// <summary>Gets the total matches executed across the entire round-robin.</summary>
        public int TotalMatches { get; }

        /// <summary>Gets the signed seat-0 bias (seat 0 score rate minus 0.50; 0.0 is perfectly fair).</summary>
        public double OverallSeatZeroBias { get; }

        /// <summary>Gets the fraction of matches flagged as close/contested.</summary>
        public double OverallCloseMatchRate { get; }

        /// <summary>Gets the fraction of matches that stalled or soft-locked.</summary>
        public double OverallSoftLockRate { get; }

        /// <summary>Gets all gate violation messages.</summary>
        public IReadOnlyList<string> Violations { get; }

        /// <summary>Gets a value indicating whether every ladder gate passed.</summary>
        public bool Passed => Violations.Count == 0;

        /// <summary>Returns the matchup summary for <paramref name="firstBotId"/> vs <paramref name="secondBotId"/>, or null if absent.</summary>
        public PvpMatchupSummary GetMatchup(string firstBotId, string secondBotId)
        {
            for (int i = 0; i < Matchups.Count; i++)
            {
                PvpMatchupSummary item = Matchups[i];
                if (string.Equals(item.FirstBotId, firstBotId, StringComparison.Ordinal) &&
                    string.Equals(item.SecondBotId, secondBotId, StringComparison.Ordinal))
                {
                    return item;
                }
            }
            return null;
        }

        /// <summary>Formats the ladder ratings and head-to-head matrix as a Markdown report.</summary>
        public string ToMarkdown()
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "### {0} ({1} matches · Seat0 bias {2:+0.0%;-0.0%;0.0%} · Close {3:0.0%} · SoftLock {4:0.0%} · {5})",
                ScenarioId,
                TotalMatches,
                OverallSeatZeroBias,
                OverallCloseMatchRate,
                OverallSoftLockRate,
                Passed ? "PASS" : "FAIL"));
            sb.AppendLine();
            sb.AppendLine("| Tier | Bot | Elo | W-L-D | Score % |");
            sb.AppendLine("| ---: | --- | ---: | ---: | ---: |");
            for (int i = 0; i < Ratings.Count; i++)
            {
                PvpBotRating r = Ratings[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2:0} | {3}-{4}-{5} | {6:0.0}% |",
                    r.TierOrder,
                    r.DisplayName,
                    r.EloRating,
                    r.Wins,
                    r.Losses,
                    r.Draws,
                    r.OverallScoreRate * 100.0));
            }
            sb.AppendLine();
            sb.AppendLine("| Matchup (A vs B) | Matches | A Win / Draw / B Win | A Score % | Close % | P50 / P95 Sim |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: |");
            for (int i = 0; i < Matchups.Count; i++)
            {
                PvpMatchupSummary m = Matchups[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} vs {1} | {2} | {3} / {4} / {5} | {6:0.0}% | {7:0.0}% | {8:0.0}s / {9:0.0}s |",
                    m.FirstBotId,
                    m.SecondBotId,
                    m.MatchCount,
                    m.FirstWins,
                    m.Draws,
                    m.SecondWins,
                    m.FirstScoreRate * 100.0,
                    m.CloseMatchRate * 100.0,
                    m.P50SimulatedSeconds,
                    m.P95SimulatedSeconds));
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
    /// Deterministic round-robin PvP bot ladder evaluator for measuring difficulty gradients, Elo separation,
    /// seat fairness, and match tension without requiring manual human playtesting.
    /// </summary>
    public static class PvpLadderEvaluator
    {
        /// <summary>
        /// Executes a full round-robin (including mirror matches and optional seat swaps) across <paramref name="entries"/>
        /// and evaluates the resulting ratings and matchups against <paramref name="gate"/>.
        /// </summary>
        /// <param name="scenarioId">Human-readable scenario identifier.</param>
        /// <param name="entries">Bot contestants ordered or labeled by <see cref="PvpBotEntry.TierOrder"/>.</param>
        /// <param name="seedsPerPair">Number of deterministic seeds executed per pair (doubled when <paramref name="swapSeats"/> is true).</param>
        /// <param name="baseSeed">Starting seed value.</param>
        /// <param name="runMatch">Callback executing a single match for (seed, seat0Bot, seat1Bot).</param>
        /// <param name="gate">Optional acceptance gate; defaults to standard gradient thresholds when null.</param>
        /// <param name="swapSeats">When true, each seed is played twice with seat 0 and seat 1 swapped to isolate seat bias.</param>
        public static PvpLadderReport Evaluate(
            string scenarioId,
            IReadOnlyList<PvpBotEntry> entries,
            int seedsPerPair,
            int baseSeed,
            Func<int, PvpBotEntry, PvpBotEntry, PvpMatchOutcome> runMatch,
            PvpLadderGate gate = null,
            bool swapSeats = true)
        {
            if (string.IsNullOrWhiteSpace(scenarioId)) throw new ArgumentException("ScenarioId is required.", nameof(scenarioId));
            if (entries == null || entries.Count < 2) throw new ArgumentException("At least two bot entries are required.", nameof(entries));
            if (seedsPerPair <= 0) throw new ArgumentOutOfRangeException(nameof(seedsPerPair), "SeedsPerPair must be positive.");
            if (runMatch == null) throw new ArgumentNullException(nameof(runMatch));

            gate = gate ?? new PvpLadderGate();

            var ordered = new List<PvpBotEntry>(entries.Count);
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                PvpBotEntry entry = entries[i] ?? throw new ArgumentException("Bot entries cannot contain null.", nameof(entries));
                if (!seenIds.Add(entry.Id))
                    throw new ArgumentException("Duplicate bot id: " + entry.Id, nameof(entries));
                ordered.Add(entry);
            }
            ordered.Sort((a, b) =>
            {
                int cmp = a.TierOrder.CompareTo(b.TierOrder);
                return cmp != 0 ? cmp : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });

            int count = ordered.Count;
            var winsByIndex = new int[count];
            var lossesByIndex = new int[count];
            var drawsByIndex = new int[count];
            var playedByIndex = new int[count];
            var pairScores = new double[count, count];
            var pairCounts = new int[count, count];

            var matchups = new List<PvpMatchupSummary>();
            int totalMatches = 0;
            int totalSoftLocks = 0;
            int totalCloseMatches = 0;
            double totalSeatZeroPoints = 0.0;
            int seedCursor = baseSeed;

            for (int i = 0; i < count; i++)
            {
                for (int j = i; j < count; j++)
                {
                    PvpBotEntry botA = ordered[i];
                    PvpBotEntry botB = ordered[j];
                    int aWins = 0;
                    int bWins = 0;
                    int draws = 0;
                    int softLocks = 0;
                    int closeMatches = 0;
                    double pairSeatZeroPoints = 0.0;
                    int pairMatches = 0;
                    var durations = new List<double>(seedsPerPair * (swapSeats ? 2 : 1));

                    for (int s = 0; s < seedsPerPair; s++)
                    {
                        int seed = seedCursor++;
                        // Leg 1: botA at seat 0, botB at seat 1
                        PvpMatchOutcome leg1 = runMatch(seed, botA, botB)
                            ?? throw new InvalidOperationException("Match callback returned null.");
                        RecordOutcome(
                            leg1,
                            aIsSeatZero: true,
                            i,
                            j,
                            ref aWins,
                            ref bWins,
                            ref draws,
                            ref softLocks,
                            ref closeMatches,
                            ref pairSeatZeroPoints,
                            ref pairMatches,
                            durations,
                            winsByIndex,
                            lossesByIndex,
                            drawsByIndex,
                            playedByIndex,
                            pairScores,
                            pairCounts);

                        if (swapSeats)
                        {
                            // For distinct bots, reuse the same seed with swapped seats to cancel per-seed RNG bias.
                            // For mirror matches (i == j), advance the seed so leg 2 is an independent sample rather than a duplicate.
                            int leg2Seed = i == j ? seedCursor++ : seed;
                            PvpMatchOutcome leg2 = runMatch(leg2Seed, botB, botA)
                                ?? throw new InvalidOperationException("Match callback returned null.");
                            RecordOutcome(
                                leg2,
                                aIsSeatZero: false,
                                i,
                                j,
                                ref aWins,
                                ref bWins,
                                ref draws,
                                ref softLocks,
                                ref closeMatches,
                                ref pairSeatZeroPoints,
                                ref pairMatches,
                                durations,
                                winsByIndex,
                                lossesByIndex,
                                drawsByIndex,
                                playedByIndex,
                                pairScores,
                                pairCounts);
                        }
                    }

                    durations.Sort();
                    double avgDuration = 0.0;
                    for (int d = 0; d < durations.Count; d++) avgDuration += durations[d];
                    avgDuration = durations.Count > 0 ? avgDuration / durations.Count : 0.0;

                    matchups.Add(new PvpMatchupSummary(
                        botA.Id,
                        botB.Id,
                        pairMatches,
                        aWins,
                        bWins,
                        draws,
                        softLocks,
                        closeMatches,
                        pairMatches > 0 ? pairSeatZeroPoints / pairMatches : 0.5,
                        avgDuration,
                        Percentile(durations, 0.50),
                        Percentile(durations, 0.95)));

                    totalMatches += pairMatches;
                    totalSoftLocks += softLocks;
                    totalCloseMatches += closeMatches;
                    totalSeatZeroPoints += pairSeatZeroPoints;
                }
            }

            double[] elos = ComputeEloRatings(count, pairScores, pairCounts);
            var ratings = new List<PvpBotRating>(count);
            for (int i = 0; i < count; i++)
            {
                ratings.Add(new PvpBotRating(
                    ordered[i].Id,
                    ordered[i].DisplayName,
                    ordered[i].TierOrder,
                    elos[i],
                    playedByIndex[i],
                    winsByIndex[i],
                    lossesByIndex[i],
                    drawsByIndex[i]));
            }

            double overallSeatBias = totalMatches > 0 ? (totalSeatZeroPoints / totalMatches) - 0.5 : 0.0;
            double overallCloseRate = totalMatches > 0 ? (double)totalCloseMatches / totalMatches : 0.0;
            double overallSoftLockRate = totalMatches > 0 ? (double)totalSoftLocks / totalMatches : 0.0;

            List<string> violations = ValidateGates(ordered, matchups, ratings, overallSeatBias, overallSoftLockRate, gate);

            return new PvpLadderReport(
                scenarioId,
                ordered.AsReadOnly(),
                matchups.AsReadOnly(),
                ratings.AsReadOnly(),
                totalMatches,
                overallSeatBias,
                overallCloseRate,
                overallSoftLockRate,
                violations.AsReadOnly());
        }

        private static void RecordOutcome(
            PvpMatchOutcome outcome,
            bool aIsSeatZero,
            int indexA,
            int indexB,
            ref int aWins,
            ref int bWins,
            ref int draws,
            ref int softLocks,
            ref int closeMatches,
            ref double pairSeatZeroPoints,
            ref int pairMatches,
            List<double> durations,
            int[] winsByIndex,
            int[] lossesByIndex,
            int[] drawsByIndex,
            int[] playedByIndex,
            double[,] pairScores,
            int[,] pairCounts)
        {
            pairMatches++;
            durations.Add(outcome.SimulatedSeconds);
            if (outcome.SoftLocked) softLocks++;
            if (outcome.IsCloseMatch) closeMatches++;

            double seatZeroScore = outcome.WinnerSeat == 0 ? 1.0 : (outcome.WinnerSeat == 1 ? 0.0 : 0.5);
            pairSeatZeroPoints += seatZeroScore;

            bool isMirror = indexA == indexB;
            double scoreA;
            if (outcome.WinnerSeat == -1)
            {
                draws++;
                scoreA = 0.5;
                if (isMirror)
                {
                    drawsByIndex[indexA]++;
                    playedByIndex[indexA]++;
                }
                else
                {
                    drawsByIndex[indexA]++;
                    drawsByIndex[indexB]++;
                    playedByIndex[indexA]++;
                    playedByIndex[indexB]++;
                }
            }
            else
            {
                bool aWon = (outcome.WinnerSeat == 0 && aIsSeatZero) || (outcome.WinnerSeat == 1 && !aIsSeatZero);
                if (aWon)
                {
                    aWins++;
                    scoreA = 1.0;
                    if (isMirror)
                    {
                        winsByIndex[indexA]++;
                        playedByIndex[indexA]++;
                    }
                    else
                    {
                        winsByIndex[indexA]++;
                        lossesByIndex[indexB]++;
                        playedByIndex[indexA]++;
                        playedByIndex[indexB]++;
                    }
                }
                else
                {
                    bWins++;
                    scoreA = 0.0;
                    if (isMirror)
                    {
                        lossesByIndex[indexA]++;
                        playedByIndex[indexA]++;
                    }
                    else
                    {
                        lossesByIndex[indexA]++;
                        winsByIndex[indexB]++;
                        playedByIndex[indexA]++;
                        playedByIndex[indexB]++;
                    }
                }
            }

            if (!isMirror)
            {
                pairScores[indexA, indexB] += scoreA;
                pairScores[indexB, indexA] += 1.0 - scoreA;
                pairCounts[indexA, indexB]++;
                pairCounts[indexB, indexA]++;
            }
        }

        private static double[] ComputeEloRatings(int count, double[,] pairScores, int[,] pairCounts)
        {
            var ratings = new double[count];
            for (int i = 0; i < count; i++) ratings[i] = 1000.0;

            const double kFactor = 24.0;
            const int iterations = 80;
            for (int iter = 0; iter < iterations; iter++)
            {
                var deltas = new double[count];
                for (int i = 0; i < count; i++)
                {
                    for (int j = i + 1; j < count; j++)
                    {
                        int n = pairCounts[i, j];
                        if (n <= 0) continue;
                        double actualI = pairScores[i, j] / n;
                        double expectedI = 1.0 / (1.0 + Math.Pow(10.0, (ratings[j] - ratings[i]) / 400.0));
                        double shift = kFactor * (actualI - expectedI);
                        deltas[i] += shift;
                        deltas[j] -= shift;
                    }
                }

                double mean = 0.0;
                for (int i = 0; i < count; i++)
                {
                    ratings[i] += deltas[i];
                    mean += ratings[i];
                }
                mean /= count;
                double offset = 1000.0 - mean;
                for (int i = 0; i < count; i++)
                    ratings[i] += offset;
            }

            return ratings;
        }

        private static List<string> ValidateGates(
            IReadOnlyList<PvpBotEntry> ordered,
            IReadOnlyList<PvpMatchupSummary> matchups,
            IReadOnlyList<PvpBotRating> ratings,
            double overallSeatBias,
            double overallSoftLockRate,
            PvpLadderGate gate)
        {
            var violations = new List<string>();
            if (overallSoftLockRate > gate.MaxSoftLockRate)
            {
                violations.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Overall soft-lock rate {0:P1} exceeds max {1:P1}.",
                    overallSoftLockRate,
                    gate.MaxSoftLockRate));
            }

            if (Math.Abs(overallSeatBias) > gate.MaxSeatBias)
            {
                violations.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Overall seat-0 bias {0:+0.0%;-0.0%;0.0%} exceeds max +/-{1:0.0%}.",
                    overallSeatBias,
                    gate.MaxSeatBias));
            }

            var entryById = new Dictionary<string, PvpBotEntry>(StringComparer.Ordinal);
            for (int i = 0; i < ordered.Count; i++) entryById[ordered[i].Id] = ordered[i];

            for (int i = 0; i < matchups.Count; i++)
            {
                PvpMatchupSummary m = matchups[i];
                PvpBotEntry first = entryById[m.FirstBotId];
                PvpBotEntry second = entryById[m.SecondBotId];

                if (string.Equals(first.Id, second.Id, StringComparison.Ordinal))
                {
                    double mirrorDev = Math.Abs(m.SeatZeroScoreRate - 0.5);
                    if (mirrorDev > gate.MaxMirrorDeviation)
                    {
                        violations.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "Mirror matchup {0} seat-0 score rate {1:P1} deviates from 50% by {2:P1} > {3:P1}.",
                            first.Id,
                            m.SeatZeroScoreRate,
                            mirrorDev,
                            gate.MaxMirrorDeviation));
                    }
                    continue;
                }

                if (m.DrawRate > gate.MaxDrawRate)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Matchup {0} vs {1} draw rate {2:P1} exceeds max {3:P1}.",
                        first.Id,
                        second.Id,
                        m.DrawRate,
                        gate.MaxDrawRate));
                }

                int tierGap = second.TierOrder - first.TierOrder;
                if (tierGap <= 0) continue;

                // Because entries are sorted ascending, second is the higher tier.
                double higherScoreRate = 1.0 - m.FirstScoreRate;
                if (tierGap == 1)
                {
                    if (higherScoreRate < gate.MinAdjacentScoreRate)
                    {
                        violations.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "Adjacent matchup {0} over {1} score rate {2:P1} is below min {3:P1}.",
                            second.Id,
                            first.Id,
                            higherScoreRate,
                            gate.MinAdjacentScoreRate));
                    }
                    if (higherScoreRate > gate.MaxAdjacentScoreRate)
                    {
                        violations.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "Adjacent matchup {0} over {1} score rate {2:P1} exceeds max {3:P1} (cliff too steep).",
                            second.Id,
                            first.Id,
                            higherScoreRate,
                            gate.MaxAdjacentScoreRate));
                    }
                }
                else
                {
                    if (higherScoreRate < gate.MinCrossTierScoreRate)
                    {
                        violations.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "Cross-tier matchup {0} over {1} score rate {2:P1} is below min {3:P1}.",
                            second.Id,
                            first.Id,
                            higherScoreRate,
                            gate.MinCrossTierScoreRate));
                    }
                }
            }

            for (int i = 1; i < ratings.Count; i++)
            {
                PvpBotRating lower = ratings[i - 1];
                PvpBotRating higher = ratings[i];
                if (higher.TierOrder <= lower.TierOrder) continue;

                double gap = higher.EloRating - lower.EloRating;
                if (gate.RequireStrictEloMonotonicity && gap <= 0.0)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Elo inversion: tier {0} ({1:0}) did not outrank tier {2} ({3:0}).",
                        higher.BotId,
                        higher.EloRating,
                        lower.BotId,
                        lower.EloRating));
                }
                else if (higher.TierOrder - lower.TierOrder == 1 && gap < gate.MinAdjacentEloGap)
                {
                    violations.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Adjacent Elo gap {0} ({1:0}) - {2} ({3:0}) = {4:0.0} is below min {5:0.0}.",
                        higher.BotId,
                        higher.EloRating,
                        lower.BotId,
                        lower.EloRating,
                        gap,
                        gate.MinAdjacentEloGap));
                }
            }

            return violations;
        }

        private static double Percentile(IReadOnlyList<double> sorted, double quantile)
        {
            if (sorted.Count == 0) return 0.0;
            int index = (int)Math.Ceiling(quantile * sorted.Count) - 1;
            if (index < 0) index = 0;
            if (index >= sorted.Count) index = sorted.Count - 1;
            return sorted[index];
        }
    }
}

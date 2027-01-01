using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace TrunkDuel.Application.TrunkDuel
{
    public enum DuelCompetitiveTask
    {
        CompleteThreeMatches,
        WinOneMatch
    }

    public sealed class DuelCompetitiveSeason
    {
        [JsonConstructor]
        public DuelCompetitiveSeason(int id, DateTimeOffset start, DateTimeOffset end)
        {
            Id = id;
            Start = start;
            End = end;
        }

        public int Id { get; }
        public DateTimeOffset Start { get; }
        public DateTimeOffset End { get; }
    }

    public sealed class DuelCompetitiveSnapshot
    {
        [JsonConstructor]
        public DuelCompetitiveSnapshot(int seasonId, int rating, int wins, int losses, int draws,
            int completedMatches, DateTimeOffset? lastCompletedAt, bool matchesTaskClaimed = false,
            bool winTaskClaimed = false)
        {
            SeasonId = seasonId;
            Rating = rating;
            Wins = wins;
            Losses = losses;
            Draws = draws;
            CompletedMatches = completedMatches;
            LastCompletedAt = lastCompletedAt;
            MatchesTaskClaimed = matchesTaskClaimed;
            WinTaskClaimed = winTaskClaimed;
        }

        [JsonProperty] public int SeasonId { get; private set; }
        [JsonProperty] public int Rating { get; private set; }
        [JsonProperty] public int Wins { get; private set; }
        [JsonProperty] public int Losses { get; private set; }
        [JsonProperty] public int Draws { get; private set; }
        [JsonProperty] public int CompletedMatches { get; private set; }
        [JsonProperty] public DateTimeOffset? LastCompletedAt { get; private set; }
        [JsonProperty] public bool MatchesTaskClaimed { get; private set; }
        [JsonProperty] public bool WinTaskClaimed { get; private set; }
    }

    public sealed class DuelCompetitiveMatchResult
    {
        [JsonConstructor]
        public DuelCompetitiveMatchResult(int seasonId, int ratingBefore, int ratingAfter, int completedMatches, int wins)
        {
            SeasonId = seasonId;
            RatingBefore = ratingBefore;
            RatingAfter = ratingAfter;
            CompletedMatches = completedMatches;
            Wins = wins;
        }

        [JsonProperty] public int SeasonId { get; private set; }
        [JsonProperty] public int RatingBefore { get; private set; }
        [JsonProperty] public int RatingAfter { get; private set; }
        [JsonProperty] public int CompletedMatches { get; private set; }
        [JsonProperty] public int Wins { get; private set; }
    }

    public sealed class DuelCompetitiveState
    {
        [JsonConstructor]
        public DuelCompetitiveState(string name, int seasonId, int rating, int wins, int losses, int draws,
            int completedMatches, int winTaskProgress, bool matchesTaskClaimed, bool winTaskClaimed,
            DateTimeOffset? lastCompletedAt, DuelCompetitiveSnapshot previousSeason)
        {
            Name = name;
            SeasonId = seasonId;
            Rating = rating;
            Wins = wins;
            Losses = losses;
            Draws = draws;
            CompletedMatches = completedMatches;
            WinTaskProgress = winTaskProgress;
            MatchesTaskClaimed = matchesTaskClaimed;
            WinTaskClaimed = winTaskClaimed;
            LastCompletedAt = lastCompletedAt;
            PreviousSeason = previousSeason;
        }

        [JsonProperty] public string Name { get; private set; }
        [JsonProperty] public int SeasonId { get; private set; }
        [JsonProperty] public int Rating { get; private set; }
        [JsonProperty] public int Wins { get; private set; }
        [JsonProperty] public int Losses { get; private set; }
        [JsonProperty] public int Draws { get; private set; }
        [JsonProperty] public int CompletedMatches { get; private set; }
        [JsonProperty] public int WinTaskProgress { get; private set; }
        [JsonProperty] public bool MatchesTaskClaimed { get; private set; }
        [JsonProperty] public bool WinTaskClaimed { get; private set; }
        [JsonProperty] public DateTimeOffset? LastCompletedAt { get; private set; }
        [JsonProperty] public DuelCompetitiveSnapshot PreviousSeason { get; private set; }
    }

    public sealed class DuelCompetitiveTaskClaim
    {
        [JsonConstructor]
        public DuelCompetitiveTaskClaim(DuelCompetitiveState state, int gold, int shards)
        {
            State = state;
            Gold = gold;
            Shards = shards;
        }

        public DuelCompetitiveState State { get; }
        public int Gold { get; }
        public int Shards { get; }
    }

    public sealed class DuelCompetitiveStanding
    {
        [JsonConstructor]
        public DuelCompetitiveStanding(string name, int rating, int wins, int losses, int draws,
            int completedMatches, DateTimeOffset? lastCompletedAt, int rank)
        {
            Name = name;
            Rating = rating;
            Wins = wins;
            Losses = losses;
            Draws = draws;
            CompletedMatches = completedMatches;
            LastCompletedAt = lastCompletedAt;
            Rank = rank;
        }

        public string Name { get; }
        public int Rating { get; }
        public int Wins { get; }
        public int Losses { get; }
        public int Draws { get; }
        public int CompletedMatches { get; }
        public DateTimeOffset? LastCompletedAt { get; }
        public int Rank { get; }
    }

    public sealed class DuelCompetitiveLeaderboard
    {
        [JsonConstructor]
        public DuelCompetitiveLeaderboard(DuelCompetitiveSeason season,
            IReadOnlyList<DuelCompetitiveStanding> entries, int? queryRank)
        {
            Season = season;
            Entries = entries;
            QueryRank = queryRank;
        }

        public DuelCompetitiveSeason Season { get; }
        public IReadOnlyList<DuelCompetitiveStanding> Entries { get; }
        public int? QueryRank { get; }
    }

    public static class DuelCompetitiveRules
    {
        public const int StartingRating = 1000;
        public const int WinRating = 25;
        public const int LossRating = 15;
        public const int DrawRating = 5;
        public const int MatchTaskTarget = 3;
        public const int WinTaskTarget = 1;
        public const int MatchTaskGold = 5;
        public const int WinTaskShards = 2;
        private const int SeasonDays = 28;
        private static readonly DateTimeOffset Epoch = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);

        public static DuelCompetitiveSeason SeasonAt(DateTimeOffset now)
        {
            now = Utc(now);
            long days = (now - Epoch).Ticks / TimeSpan.TicksPerDay;
            int id = days < 0 ? 0 : checked((int)(days / SeasonDays));
            DateTimeOffset start = Epoch.AddDays((long)id * SeasonDays);
            return new DuelCompetitiveSeason(id, start, start.AddDays(SeasonDays));
        }

        public static DuelCompetitiveState Create(string name, DateTimeOffset now)
        {
            ValidateName(name);
            var season = SeasonAt(now);
            return NewSeason(name, season, null);
        }

        public static DuelCompetitiveState Normalize(DuelCompetitiveState state, DateTimeOffset now)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var season = SeasonAt(now);
            if (state.SeasonId >= season.Id) return state;
            var previous = state.SeasonId == season.Id - 1 ? Snapshot(state) :
                new DuelCompetitiveSnapshot(season.Id - 1, StartingRating, 0, 0, 0, 0, null);
            return NewSeason(state.Name, season, previous);
        }

        public static DuelCompetitiveState Apply(DuelCompetitiveState state, DuelProfileOutcome outcome,
            DateTimeOffset completedAt)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var season = SeasonAt(completedAt);
            state = Normalize(state, completedAt);
            if (state.SeasonId != season.Id) throw new InvalidOperationException("Competitive state season is not current.");
            DateTimeOffset timestamp = Utc(completedAt);
            if (state.LastCompletedAt is DateTimeOffset last && last > timestamp) timestamp = last;
            int rating = state.Rating;
            int wins = state.Wins;
            int losses = state.Losses;
            int draws = state.Draws;
            switch (outcome)
            {
                case DuelProfileOutcome.Win:
                    rating = checked(rating + WinRating);
                    wins++;
                    break;
                case DuelProfileOutcome.Loss:
                    rating = Math.Max(0, rating - LossRating);
                    losses++;
                    break;
                case DuelProfileOutcome.Draw:
                    rating = checked(rating + DrawRating);
                    draws++;
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(outcome));
            }

            return new DuelCompetitiveState(state.Name, state.SeasonId, rating, wins, losses, draws,
                checked(state.CompletedMatches + 1), outcome == DuelProfileOutcome.Win
                    ? Math.Min(WinTaskTarget, state.WinTaskProgress + 1) : state.WinTaskProgress,
                state.MatchesTaskClaimed, state.WinTaskClaimed, timestamp, state.PreviousSeason);
        }

        internal static (DuelCompetitiveState State, DuelCompetitiveMatchResult Result) Settle(
            DuelCompetitiveState state, DuelProfileOutcome outcome, DateTimeOffset completedAt)
        {
            int seasonId = SeasonAt(completedAt).Id;
            if (seasonId < state.SeasonId - 1) return (state, null);

            var previous = state.PreviousSeason;
            var before = seasonId >= state.SeasonId ? Normalize(state, completedAt) :
                previous == null ? Create(state.Name, completedAt) :
                new DuelCompetitiveState(state.Name, previous.SeasonId, previous.Rating, previous.Wins,
                    previous.Losses, previous.Draws, previous.CompletedMatches, Math.Min(WinTaskTarget, previous.Wins),
                    previous.MatchesTaskClaimed, previous.WinTaskClaimed, previous.LastCompletedAt, null);
            var after = Apply(before, outcome, completedAt);
            var result = new DuelCompetitiveMatchResult(seasonId, before.Rating, after.Rating, after.CompletedMatches, after.Wins);
            if (seasonId >= state.SeasonId) return (after, result);

            // An intent replayed after rollover belongs to its completion season.
            return (new DuelCompetitiveState(state.Name, state.SeasonId, state.Rating, state.Wins, state.Losses,
                state.Draws, state.CompletedMatches, state.WinTaskProgress, state.MatchesTaskClaimed,
                state.WinTaskClaimed, state.LastCompletedAt, Snapshot(after)), result);
        }

        public static DuelCompetitiveTaskClaim Claim(DuelCompetitiveState state, DuelCompetitiveTask task)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            switch (task)
            {
                case DuelCompetitiveTask.CompleteThreeMatches:
                    if (state.MatchesTaskClaimed || state.CompletedMatches < MatchTaskTarget)
                        return new DuelCompetitiveTaskClaim(state, 0, 0);
                    return new DuelCompetitiveTaskClaim(Copy(state, matchesClaimed: true), MatchTaskGold, 0);
                case DuelCompetitiveTask.WinOneMatch:
                    if (state.WinTaskClaimed || state.WinTaskProgress < WinTaskTarget)
                        return new DuelCompetitiveTaskClaim(state, 0, 0);
                    return new DuelCompetitiveTaskClaim(Copy(state, winClaimed: true), 0, WinTaskShards);
                default: throw new ArgumentOutOfRangeException(nameof(task));
            }
        }

        public static DuelCompetitiveLeaderboard Leaderboard(IEnumerable<DuelCompetitiveState> states,
            string queryName, DateTimeOffset now, int pageSize = 20)
        {
            if (states == null) throw new ArgumentNullException(nameof(states));
            if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize));
            if (queryName != null) ValidateName(queryName);
            var season = SeasonAt(now);
            var normalized = states.Select(state => Normalize(state, now))
                .Where(state => state.SeasonId == season.Id).ToArray();
            if (normalized.GroupBy(state => state.Name, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
                throw new ArgumentException("Leaderboard names must be unique.", nameof(states));
            var sorted = normalized.OrderByDescending(state => state.Rating)
                .ThenByDescending(state => state.Wins)
                .ThenBy(state => state.LastCompletedAt ?? DateTimeOffset.MaxValue)
                .ThenBy(state => state.Name, StringComparer.Ordinal)
                .ToArray();
            var entries = sorted.Take(pageSize).Select((state, index) => Standing(state, index + 1)).ToArray();
            int? queryRank = null;
            if (queryName != null)
            {
                int index = Array.FindIndex(sorted, state => string.Equals(state.Name, queryName, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) queryRank = index + 1;
            }
            return new DuelCompetitiveLeaderboard(season, Array.AsReadOnly(entries), queryRank);
        }

        private static DuelCompetitiveState NewSeason(string name, DuelCompetitiveSeason season,
            DuelCompetitiveSnapshot previous) => new DuelCompetitiveState(name, season.Id, StartingRating, 0, 0, 0,
                0, 0, false, false, null, previous);

        private static DuelCompetitiveSnapshot Snapshot(DuelCompetitiveState state) =>
            new DuelCompetitiveSnapshot(state.SeasonId, state.Rating, state.Wins, state.Losses, state.Draws,
                state.CompletedMatches, state.LastCompletedAt, state.MatchesTaskClaimed, state.WinTaskClaimed);

        private static DuelCompetitiveState Copy(DuelCompetitiveState state, bool matchesClaimed = false,
            bool winClaimed = false) => new DuelCompetitiveState(state.Name, state.SeasonId, state.Rating, state.Wins,
                state.Losses, state.Draws, state.CompletedMatches, state.WinTaskProgress,
                matchesClaimed || state.MatchesTaskClaimed, winClaimed || state.WinTaskClaimed,
                state.LastCompletedAt, state.PreviousSeason);

        private static DuelCompetitiveStanding Standing(DuelCompetitiveState state, int rank) =>
            new DuelCompetitiveStanding(state.Name, state.Rating, state.Wins, state.Losses, state.Draws,
                state.CompletedMatches, state.LastCompletedAt, rank);

        private static DateTimeOffset Utc(DateTimeOffset value) => value.ToUniversalTime();

        private static void ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A competitive name is required.", nameof(name));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TrunkDuel.Application.TrunkDuel
{
    public enum DuelAutoSettlement
    {
        None,
        Pending,
        Saved
    }

    public sealed partial class DuelOnlineState
    {
        public DuelAutoSettlement AutoSettlement { get; set; }
    }

    public sealed class DuelQueueState
    {
        public DuelOnlineState Match { get; set; }
    }

    public sealed class DuelMatchHistory
    {
        public DuelMatchHistory(IReadOnlyList<DuelMatchHistoryEntry> matches) => Matches = matches;

        public IReadOnlyList<DuelMatchHistoryEntry> Matches { get; }
    }

    public sealed class DuelMatchHistoryEntry
    {
        public DuelMatchHistoryEntry(Guid matchId, string opponent, DuelProfileOutcome outcome, int gold, int shards,
            DateTimeOffset? completedAt)
        {
            MatchId = matchId;
            Opponent = opponent;
            Outcome = outcome;
            Gold = gold;
            Shards = shards;
            CompletedAt = completedAt;
        }

        public Guid MatchId { get; }
        public string Opponent { get; }
        public DuelProfileOutcome Outcome { get; }
        public int Gold { get; }
        public int Shards { get; }
        public DateTimeOffset? CompletedAt { get; }
    }

    public sealed partial class DuelOnlineClient
    {
        public async Task<DuelQueueState> QueueMatchAsync(string profile, Guid ticket, CancellationToken token = default)
        {
            var state = await DecodeAsync<DuelQueueState>("queue", new { profile, ticket }, token);
            if (state.Match is { } match && (match.Match == null || match.Seat is not (0 or 1) ||
                string.IsNullOrEmpty(match.RoomCode) || string.IsNullOrEmpty(match.SeatToken) || match.Sequence < 0))
                throw new DuelOnlineException(0, "Invalid M001 match assignment.");
            return state;
        }

        public async Task CancelMatchAsync(Guid ticket, CancellationToken token = default) =>
            await SendAsync("cancel-queue", new { ticket }, token);

        public Task<DuelMatchHistory> HistoryAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<DuelMatchHistory>("history", new { profile }, token);

        public Task<DuelReplayPage> ReplayAsync(string profile, Guid matchId, int index, CancellationToken token = default) =>
            DecodeAsync<DuelReplayPage>("replay", new { profile, matchId, index }, token);
    }
}

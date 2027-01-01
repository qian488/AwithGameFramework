using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private const int QueueIdleTicks = Rate * 5;
        private const int QueueLimit = RoomLimit * 2;
        private const string PendingSettlementMessage = "Your previous competitive match is still being saved. Try again shortly.";
        private readonly Dictionary<Guid, QueueEntry> queue = new Dictionary<Guid, QueueEntry>();
        private long nextQueuePosition;

        private async Task<IResult> QueueMatchAsync(QueueRequest request, CancellationToken token)
        {
            if (request.Ticket == Guid.Empty || !DuelProfileStore.IsValidName(request.Profile))
                return Results.BadRequest();
            string name = request.Profile.ToLowerInvariant();
            lock (gate)
            {
                if (!readiness.Snapshot().Ready) return Results.StatusCode(503);
                if (queue.TryGetValue(request.Ticket, out var entry)) return PollQueue(entry, name);
                if (HasPendingCompetitiveMatch(name)) return Results.Conflict(new { error = PendingSettlementMessage });
            }

            // Only a new ticket loads a roster. Polling keeps the roster from the moment the user joined the queue.
            return await WithOptionalProfileAsync(name, profile =>
            {
                lock (gate)
                {
                    if (!readiness.Snapshot().Ready) return Results.StatusCode(503);
                    if (queue.TryGetValue(request.Ticket, out var entry)) return PollQueue(entry, name);
                    if (HasPendingCompetitiveMatch(name)) return Results.Conflict(new { error = PendingSettlementMessage });
                    if (queue.Values.Any(candidate => BlocksNewTicket(candidate, name)))
                        return Results.Conflict(new { error = "This profile already has an active matchmaking ticket." });
                    if (queue.Values.Count(candidate => !candidate.Closed && candidate.Room == null) >= QueueLimit)
                        return Results.StatusCode(429);

                    entry = new QueueEntry(profile, nextQueuePosition++, clock);
                    queue.Add(request.Ticket, entry);
                    return PollQueue(entry, name);
                }
            }, token);
        }

        private IResult PollQueue(QueueEntry entry, string name)
        {
            if (entry.Closed) return Results.StatusCode(410);
            if (entry.Profile.Name != name) return Results.Conflict();

            entry.LastSeen = clock;
            if (entry.Room == null) TryPairQueuedProfiles();
            if (entry.Room == null) return Results.Ok(new DuelQueueState());

            Touch(entry.Room, entry.Seat);
            return Results.Ok(new DuelQueueState { Match = Capture(entry.Room, entry.Seat) });
        }

        private static bool BlocksNewTicket(QueueEntry entry, string name) =>
            !entry.Closed && entry.Profile.Name == name && entry.Room?.Match.Phase != DuelPhase.Finished;

        private bool HasPendingCompetitiveMatch(string name) => rooms.Values.Any(room =>
            AutoSettlement(room, CompletedAttempt(room)) == DuelAutoSettlement.Pending &&
            room.Seats.Any(seat => seat.Profile == name));

        private void TryPairQueuedProfiles()
        {
            if (rooms.Count >= RoomLimit) return;
            var pair = queue.Values.Where(entry => !entry.Closed && entry.Room == null)
                .OrderBy(entry => entry.Position).Take(2).ToArray();
            if (pair.Length < 2) return;

            var room = CreateRoom(pair[0].Profile);
            room.QueueEntries = pair;
            room.Match.TrySetRoster(1, pair[1].Profile.CreateRoster(rules));
            room.Seats[1] = new Seat(1, clock, pair[1].Profile.Name);
            foreach (var seat in room.Seats)
            {
                var entry = pair[seat.Index];
                entry.Room = room;
                entry.Seat = seat;
            }
        }

        private Room CreateRoom(DuelProfile profile, bool useFormation = false)
        {
            string code;
            do { code = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)); }
            while (rooms.ContainsKey(code));

            var match = new DuelSession(rules, DuelReplayArchive.MatchSeed, versusHuman: true);
            if (profile != null)
                match.TrySetRoster(0, useFormation ? profile.CreateFormationRoster(rules) : profile.CreateRoster(rules));
            var room = new Room(code, match, new Seat(0, clock, profile?.Name));
            rooms.Add(code, room);
            return room;
        }

        private void AcknowledgeSeat(Room room, Seat seat)
        {
            if (room.QueueEntries == null || room.Match.Phase != DuelPhase.WaitingForOpponent) return;
            seat.AssignmentAcknowledged = true;
            if (room.Seats.All(member => member.AssignmentAcknowledged) && room.Match.Start())
                room.Replay = DuelReplayArchive.Begin(room.Match, new[] { room.Match.Player.Roster.ToArray(), room.Match.Opponent.Roster.ToArray() });
        }

        private IResult CancelMatch(CancelQueueRequest request)
        {
            if (request.Ticket == Guid.Empty) return Results.BadRequest();
            lock (gate)
            {
                if (!queue.TryGetValue(request.Ticket, out var entry))
                {
                    // Keep a cancellation that arrived before the matching enqueue request.
                    if (queue.Count >= QueueLimit * 4) return Results.StatusCode(429);
                    entry = new QueueEntry(null, 0, clock);
                    queue.Add(request.Ticket, entry);
                }
                if (entry.Room != null) ReleaseSeat(entry.Room, entry.Seat);
                CloseQueueEntry(entry);
                return Results.NoContent();
            }
        }

        private void ReleaseSeat(Room room, Seat seat)
        {
            if (room.Match.Phase == DuelPhase.WaitingForOpponent)
            {
                if (room.QueueEntries == null) RemoveRoom(room);
                else DropUnstartedRoom(room, seat);
                return;
            }

            room.Match.Forfeit(seat.Index);
            StampCompleted(room);
            seat.Left = true;
            room.LastActivity = clock;
            if (room.QueueEntries != null) CloseQueueEntry(room.QueueEntries[seat.Index]);
            if (room.Seats.All(member => member.Left && member.Profile == null)) RemoveRoom(room);
        }

        private void DropUnstartedRoom(Room room, Seat released)
        {
            var other = room.Seats[1 - released.Index];
            var peer = room.QueueEntries[other.Index];
            CloseQueueEntry(room.QueueEntries[released.Index]);

            if (other.AssignmentAcknowledged || clock - other.LastSeen > QueueIdleTicks) CloseQueueEntry(peer);
            else
            {
                peer.Room = null;
                peer.Seat = null;
                peer.LastSeen = other.LastSeen;
            }
            rooms.Remove(room.Code);
        }

        private void CloseQueueEntry(QueueEntry entry)
        {
            entry.Closed = true;
            entry.LastSeen = clock;
            entry.Room = null;
            entry.Seat = null;
        }

        private void RemoveRoom(Room room)
        {
            rooms.Remove(room.Code);
            if (room.QueueEntries == null) return;
            foreach (var entry in room.QueueEntries) CloseQueueEntry(entry);
        }

        private void TrimQueue()
        {
            foreach (var pair in queue.ToArray())
            {
                var entry = pair.Value;
                if (entry.Closed && clock - entry.LastSeen > RoomRetentionTicks)
                    queue.Remove(pair.Key);
                else if (!entry.Closed && entry.Room == null && clock - entry.LastSeen > QueueIdleTicks)
                    CloseQueueEntry(entry);
            }
        }

        private Task<IResult> HistoryAsync(DuelProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.HistoryAsync(request.Profile, token));

        private Task<IResult> LeaderboardAsync(DuelProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.CompetitiveLeaderboardAsync(request.Profile, token));

        private Task<IResult> ClaimSeasonTaskAsync(SeasonTaskRequest request, CancellationToken token)
        {
            if (!request.Task.HasValue || !request.SeasonId.HasValue)
                return Task.FromResult<IResult>(Results.BadRequest());
            return ProfileOperationAsync(() => profiles.ClaimCompetitiveTaskAsync(request.Profile, request.Task.Value,
                request.SeasonId.Value, token));
        }

        private static DuelProfileOutcome Outcome(int winner, int seat) => winner switch
        {
            -1 => DuelProfileOutcome.Draw,
            _ when winner == seat => DuelProfileOutcome.Win,
            _ => DuelProfileOutcome.Loss
        };

        private sealed class QueueEntry
        {
            internal QueueEntry(DuelProfile profile, long position, long clock)
            {
                Profile = profile;
                Position = position;
                LastSeen = clock;
            }

            internal DuelProfile Profile { get; }
            internal long Position { get; }
            internal long LastSeen { get; set; }
            internal bool Closed { get; set; }
            internal Room Room { get; set; }
            internal Seat Seat { get; set; }
        }

        private sealed record QueueRequest(string Profile, Guid Ticket);
        private sealed record CancelQueueRequest(Guid Ticket);
        private sealed record SeasonTaskRequest(string Profile, DuelCompetitiveTask? Task, int? SeasonId);
    }
}

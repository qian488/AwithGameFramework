using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Server.Coop
{
    internal sealed class CoopGuardEndpoints
    {
        private const int IdleTicks = DuelSession.TicksPerSecond;
        private const int ReconnectTicks = IdleTicks * 15;
        private const int RetentionTicks = IdleTicks * 60;
        private readonly object gate = new object();
        private readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
        private readonly CoopGuardCatalog catalog;
        private readonly CoopGuardProgressStore progress;
        private readonly Func<DateTimeOffset> utcNow;
        private readonly ServerReadinessState readiness;
        private long clock;

        internal CoopGuardEndpoints(CoopGuardCatalog catalog, string profiles, Func<DateTimeOffset> utcNow,
            ServerReadinessState readiness)
        {
            this.catalog = catalog;
            this.utcNow = utcNow;
            this.readiness = readiness;
            progress = new CoopGuardProgressStore(profiles);
        }

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/coop/create", (Func<CreateRequest, IResult>)Create);
            web.MapPost("/trunk-duel/coop/join", (Func<JoinRequest, IResult>)Join);
            web.MapPost("/trunk-duel/coop/state", (Func<SeatRequest, IResult>)State);
            web.MapPost("/trunk-duel/coop/command", (Func<CommandRequest, IResult>)Command);
            web.MapPost("/trunk-duel/coop/leave", (Func<SeatRequest, IResult>)Leave);
            web.MapPost("/trunk-duel/coop/progress", (Func<ProfileRequest, CancellationToken, Task<IResult>>)ProgressAsync);
        }

        internal void Tick()
        {
            lock (gate)
            {
                ++clock;
                foreach (var room in rooms.Values.ToArray())
                {
                    if (room.Match.Phase is CoopGuardPhase.Preparing or CoopGuardPhase.Fighting)
                    {
                        if (room.Seats.Any(seat => clock - seat.LastSeen > ReconnectTicks)) room.Match.Abandon();
                        else if (!Paused(room)) room.Match.Step();
                    }
                    ScheduleClear(room);
                    bool pending = room.Match.Outcome == CoopGuardOutcome.Victory && room.Save?.IsCompletedSuccessfully != true;
                    if (!pending && clock - room.LastActivity > RetentionTicks) rooms.Remove(room.Code);
                }
            }
        }

        internal async Task FlushAsync(CancellationToken token)
        {
            Room[] won;
            lock (gate)
                won = rooms.Values.Where(room => room.Match.Outcome == CoopGuardOutcome.Victory).ToArray();
            foreach (var room in won)
            {
                if (room.Save != null)
                {
                    try { await room.Save.WaitAsync(token); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                if (room.Save?.IsCompletedSuccessfully != true)
                    await RecordClearAsync(room, token);
            }
        }

        private IResult Create(CreateRequest request)
        {
            if (!readiness.Snapshot().Ready) return Results.StatusCode(503);
            if (!DuelProfileStore.IsValidName(request.Profile) || !catalog.TryGet(request.Stage, out var stage)) return Results.BadRequest();
            lock (gate)
            {
                if (rooms.Count >= 32) return Results.StatusCode(429);
                string code;
                do { code = RandomToken(4); }
                while (rooms.ContainsKey(code));
                var room = new Room(code, stage, clock, request.Profile);
                rooms.Add(code, room);
                return Reply(room, room.Seats[0]);
            }
        }

        private IResult Join(JoinRequest request)
        {
            if (!readiness.Snapshot().Ready) return Results.StatusCode(503);
            if (!DuelProfileStore.IsValidName(request.Profile)) return Results.BadRequest();
            lock (gate)
            {
                if (request.RoomCode == null || !rooms.TryGetValue(request.RoomCode, out var room)) return Results.NotFound();
                if (room.Match.Phase != CoopGuardPhase.Waiting || clock - room.Seats[0].LastSeen > IdleTicks ||
                    string.Equals(room.Seats[0].Profile, request.Profile, StringComparison.OrdinalIgnoreCase))
                    return Results.Conflict();
                var seat = new Seat(1, request.Profile, clock);
                room.Seats[1] = seat;
                room.Match.Start();
                Touch(room, seat);
                return Reply(room, seat);
            }
        }

        private IResult State(SeatRequest request)
        {
            lock (gate)
            {
                if (!Find(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                Touch(room, seat);
                return Reply(room, seat);
            }
        }

        private IResult Command(CommandRequest request)
        {
            if (request.Sequence <= 0 || request.Kind is not (DuelCommandKind.Summon or DuelCommandKind.Merge or
                DuelCommandKind.Sell or DuelCommandKind.Ready)) return Results.BadRequest();
            lock (gate)
            {
                if (!Find(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                Touch(room, seat);
                if (request.Sequence == seat.Sequence)
                    return request == seat.LastCommand ? Reply(room, seat, seat.Accepted) : Results.Conflict();
                if (request.Sequence - 1 != seat.Sequence) return Results.Conflict();
                seat.Accepted = !Paused(room) && room.Match.Apply(seat.Index,
                    new DuelCommand(request.Kind, request.Source, request.Target));
                seat.Sequence = request.Sequence;
                seat.LastCommand = request;
                ScheduleClear(room);
                return Reply(room, seat, seat.Accepted);
            }
        }

        private IResult Leave(SeatRequest request)
        {
            lock (gate)
            {
                if (!Find(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NoContent();
                seat.Left = true;
                room.Match.Abandon();
                if (room.Seats.All(member => member == null || member.Left) &&
                    (room.Match.Outcome != CoopGuardOutcome.Victory || room.Save?.IsCompletedSuccessfully == true))
                    rooms.Remove(room.Code);
                return Results.NoContent();
            }
        }

        private async Task<IResult> ProgressAsync(ProfileRequest request, CancellationToken token)
        {
            if (!DuelProfileStore.IsValidName(request.Profile)) return Results.BadRequest();
            return Results.Ok(await progress.LoadAsync(request.Profile, token));
        }

        private void ScheduleClear(Room room)
        {
            if (room.Match.Outcome != CoopGuardOutcome.Victory || clock < room.NextSave ||
                room.Save is { IsCompleted: false } || room.Save?.IsCompletedSuccessfully == true) return;
            room.NextSave = clock + IdleTicks;
            room.CompletedAt ??= utcNow();
            var previous = room.Save;
            room.Save = Task.Run(async () =>
            {
                if (previous?.IsFaulted == true) Console.Error.WriteLine($"Co-op clear {room.Encounter} retry: {previous.Exception?.GetBaseException().Message}");
                await RecordClearAsync(room, CancellationToken.None);
            });
        }

        private Task RecordClearAsync(Room room, CancellationToken token) =>
            progress.RecordAsync(room.Seats[0].Profile, room.Seats[1].Profile, room.Encounter, room.CompletedAt ?? utcNow(), token);

        private bool Find(string code, string token, out Room room, out Seat seat)
        {
            room = null;
            seat = null;
            if (code == null || token == null || !rooms.TryGetValue(code, out room)) return false;
            seat = room.Seats.FirstOrDefault(member => member != null && !member.Left && member.Token == token);
            return seat != null;
        }

        private void Touch(Room room, Seat seat) => room.LastActivity = seat.LastSeen = clock;
        private bool Paused(Room room) => (room.Match.Phase is CoopGuardPhase.Preparing or CoopGuardPhase.Fighting) &&
            room.Seats.Any(seat => clock - seat.LastSeen > IdleTicks);

        private IResult Reply(Room room, Seat seat, bool accepted = false) => Results.Ok(new CoopGuardOnlineState
        {
            RoomCode = room.Code,
            SeatToken = seat.Token,
            Seat = seat.Index,
            Sequence = seat.Sequence,
            Accepted = accepted,
            Paused = Paused(room),
            ClearSaved = room.Save?.IsCompletedSuccessfully == true,
            Match = room.Match.Capture()
        });

        private static string RandomToken(int bytes) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes));

        private sealed record CreateRequest(string Profile, string Stage);
        private sealed record JoinRequest(string Profile, string RoomCode);
        private sealed record SeatRequest(string RoomCode, string SeatToken);
        private sealed record ProfileRequest(string Profile);
        private sealed record CommandRequest(string RoomCode, string SeatToken, long Sequence, DuelCommandKind Kind,
            int Source = -1, int Target = -1);

        private sealed class Room
        {
            public Room(string code, CoopGuardStage stage, long clock, string profile)
            {
                Code = code;
                Match = new CoopGuardSession(stage, 20261206u);
                Seats = new[] { new Seat(0, profile, clock), null };
                LastActivity = clock;
            }

            public string Code { get; }
            public Guid Encounter { get; } = Guid.NewGuid();
            public CoopGuardSession Match { get; }
            public Seat[] Seats { get; }
            public long LastActivity { get; set; }
            public Task Save { get; set; }
            public long NextSave { get; set; }
            public DateTimeOffset? CompletedAt { get; set; }
        }

        private sealed class Seat
        {
            public Seat(int index, string profile, long clock)
            {
                Index = index;
                Profile = profile;
                LastSeen = clock;
            }

            public int Index { get; }
            public string Profile { get; }
            public string Token { get; } = RandomToken(16);
            public long LastSeen { get; set; }
            public long Sequence { get; set; }
            public bool Left { get; set; }
            public bool Accepted { get; set; }
            public CommandRequest LastCommand { get; set; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Gameplay.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;
using TrunkDuel.Server.Coop;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule : GameModule
    {
        private const int Rate = DuelSession.TicksPerSecond;
        private const int IdleTicks = Rate;
        private const int ReconnectTicks = Rate * 15;
        private const int RoomRetentionTicks = Rate * 60;
        private const int RoomLimit = 32;
        private readonly int port;
        private readonly string profileDirectory;
        private readonly ServerReadinessState readiness;
        private readonly Func<DateTimeOffset> utcNow;
        private readonly object gate = new object();
        private readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
        private WebApplication web;
        private DuelRules rules;
        private DuelProfileStore profiles;
        private CoopGuardEndpoints coop;
        private CoopGuardProgressStore coopProgress;
        private DuelActivitiesEndpoints activitiesEndpoints;
        private DuelCollectionEndpoints collectionEndpoints;
        private DuelRealmEndpoints realmEndpoints;
        private DuelJourneyEndpoints journeyEndpoints;
        private DuelReplayArchive replayArchive;
        private long clock;
        private double elapsed;

        internal DuelOnlineModule(ServerOptions options, ServerReadinessState readiness,
            Func<DateTimeOffset> utcNow = null)
        {
            port = options.DuelPort;
            profileDirectory = options.DuelProfileDirectory;
            this.readiness = readiness;
            this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        }

        public override string Id => "TrunkDuel.trunk-duel";

        public override async Task StartAsync(GameContext context, CancellationToken token)
        {
            rules = await DuelCatalog.LoadAsync(token);
            profiles = new DuelProfileStore(profileDirectory, rules, utcNow);
            coop = new CoopGuardEndpoints(await CoopGuardCatalog.LoadAsync(rules, token), profileDirectory, utcNow, readiness);
            coopProgress = new CoopGuardProgressStore(profileDirectory);
            activitiesEndpoints = new DuelActivitiesEndpoints(profiles, coopProgress);
            collectionEndpoints = new DuelCollectionEndpoints(profiles, coopProgress);
            realmEndpoints = new DuelRealmEndpoints(profiles, rules);
            journeyEndpoints = new DuelJourneyEndpoints(profiles, coopProgress, () => realmEndpoints.Catalog);
            replayArchive = new DuelReplayArchive(profileDirectory, rules);
            await activitiesEndpoints.LoadAsync(token);
            await realmEndpoints.LoadAsync(token);
            await journeyEndpoints.LoadAsync(token);
            await ReplayPendingSettlementsAsync(token);
            web = ServerWebHosting.Build(port);
            web.Use(async (request, next) =>
            {
                var limits = request.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if (limits is { IsReadOnly: false })
                    limits.MaxRequestBodySize = request.Request.Path == DuelRealmEndpoints.SettlePath ? 12288 : 4096;
                request.Response.Headers.CacheControl = "no-store";
                await next(request);
            });
            web.MapGet("/trunk-duel/status", (Func<IResult>)(() => Results.Ok(new { ready = readiness.Snapshot().Ready })));
            web.MapPost("/trunk-duel/create", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)CreateAsync);
            web.MapPost("/trunk-duel/join", (Func<JoinRequest, CancellationToken, Task<IResult>>)JoinAsync);
            web.MapPost("/trunk-duel/add-bot", (Func<BotRequest, IResult>)AddBot);
            web.MapPost("/trunk-duel/state", (Func<SeatRequest, IResult>)State);
            web.MapPost("/trunk-duel/command", (Func<CommandRequest, IResult>)Command);
            web.MapPost("/trunk-duel/leave", (Func<SeatRequest, IResult>)Leave);
            web.MapPost("/trunk-duel/profile", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ProfileAsync);
            web.MapPost("/trunk-duel/roster", (Func<RosterRequest, CancellationToken, Task<IResult>>)RosterAsync);
            web.MapPost("/trunk-duel/upgrade", (Func<UpgradeRequest, CancellationToken, Task<IResult>>)UpgradeAsync);
            collectionEndpoints.Map(web);
            activitiesEndpoints.Map(web);
            realmEndpoints.Map(web);
            journeyEndpoints.Map(web);
            web.MapPost("/trunk-duel/settle", (Func<SeatRequest, CancellationToken, Task<IResult>>)SettleAsync);
            web.MapPost("/trunk-duel/claim-mail", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ClaimMailAsync);
            web.MapPost("/trunk-duel/claim-activity", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ClaimActivityAsync);
            web.MapPost("/trunk-duel/queue", (Func<QueueRequest, CancellationToken, Task<IResult>>)QueueMatchAsync);
            web.MapPost("/trunk-duel/cancel-queue", (Func<CancelQueueRequest, IResult>)CancelMatch);
            web.MapPost("/trunk-duel/history", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)HistoryAsync);
            replayArchive.Map(web);
            web.MapPost("/trunk-duel/leaderboard", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)LeaderboardAsync);
            web.MapPost("/trunk-duel/claim-season-task", (Func<SeasonTaskRequest, CancellationToken, Task<IResult>>)ClaimSeasonTaskAsync);
            coop.Map(web);
            await web.StartAsync(token);
        }

        public override async Task StopAsync(GameContext context, CancellationToken token)
        {
            if (web == null) return;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await web.StopAsync(deadline.Token);
                Room[] finishedMatches;
                lock (gate)
                    finishedMatches = rooms.Values.Where(room => AutoSettlement(room, CompletedAttempt(room)) == DuelAutoSettlement.Pending).ToArray();
                await Task.WhenAll(finishedMatches.Select(room => EnsureSettlementIntentAsync(room, deadline.Token)));
                await coop.FlushAsync(deadline.Token);
            }
            finally { await web.DisposeAsync(); }
        }

        public override void Tick(GameContext context, double deltaSeconds)
        {
            lock (gate)
            {
                elapsed += deltaSeconds;
                const double step = 1d / Rate;
                while (elapsed + 1e-9 >= step)
                {
                    elapsed -= step;
                    ++clock;
                    foreach (Room room in rooms.Values.ToArray()) Advance(room);
                    coop.Tick();
                    TrimQueue();
                }
            }
        }

        private void Advance(Room room)
        {
            if (room.QueueEntries != null && room.Match.Phase == DuelPhase.WaitingForOpponent)
            {
                var idle = room.Seats.FirstOrDefault(seat => clock - seat.LastSeen > QueueIdleTicks);
                if (idle != null) DropUnstartedRoom(room, idle);
                return;
            }

            if (room.Match.Phase is DuelPhase.WaitingForOpponent or DuelPhase.Finished)
            {
                ScheduleSettlement(room);
                if (clock - room.LastActivity > RoomRetentionTicks && AutoSettlement(room, CompletedAttempt(room)) != DuelAutoSettlement.Pending)
                    RemoveRoom(room);
                return;
            }

            foreach (Seat member in room.Seats)
            {
                if (member != null && member.IsBot)
                    member.LastSeen = clock;
            }

            bool hostExpired = clock - room.Seats[0].LastSeen > ReconnectTicks;
            bool guestExpired = clock - room.Seats[1].LastSeen > ReconnectTicks;
            if (hostExpired && guestExpired) RemoveRoom(room);
            else if (hostExpired || guestExpired) room.Match.Forfeit(hostExpired ? 0 : 1);
            else if (!IsPaused(room))
            {
                if (room.Match.Phase == DuelPhase.Preparing)
                {
                    foreach (Seat member in room.Seats)
                    {
                        if (member == null || !member.IsBot || room.Match.IsReady(member.Index) ||
                            member.LastPreparedRound == room.Match.Round)
                            continue;
                        IReadOnlyList<DuelCommand> botCommands = DuelPvpBot.PrepareSeat(
                            room.Match, member.Index, member.BotDifficulty, member.BotSeed);
                        member.LastPreparedRound = room.Match.Round;
                        if (room.Replay != null)
                        {
                            var replayCapture = room.Replay;
                            for (int c = 0; c < botCommands.Count; c++)
                                DuelReplayArchive.Record(ref replayCapture, room.Match, member.Index, botCommands[c]);
                            room.Replay = replayCapture;
                        }
                    }
                }
                var capture = room.Replay;
                DuelReplayArchive.Step(ref capture, room.Match);
                room.Replay = capture;
            }
            StampCompleted(room);
        }

        internal static Task VerifyReplayAsync(string directory, string profile, Guid match) =>
            DuelReplayArchive.VerifyAsync(directory, profile, match);

        private Task<IResult> CreateAsync(DuelProfileRequest request, CancellationToken token) =>
            WithOptionalProfileAsync(request.Profile, Create, token);

        private IResult Create(DuelProfile profile)
        {
            lock (gate)
            {
                if (!readiness.Snapshot().Ready) return Results.StatusCode(503);
                if (rooms.Count >= RoomLimit) return Results.StatusCode(429);
                var room = CreateRoom(profile, useFormation: true);
                return Reply(room, room.Seats[0]);
            }
        }

        private Task<IResult> JoinAsync(JoinRequest request, CancellationToken token) =>
            WithOptionalProfileAsync(request.Profile, profile => Join(request.RoomCode, profile), token);

        private IResult Join(string roomCode, DuelProfile profile)
        {
            lock (gate)
            {
                if (!FindRoom(roomCode, out var room)) return Results.NotFound();
                if (room.Match.Phase != DuelPhase.WaitingForOpponent || room.Seats[1] != null) return Results.Conflict();
                if (clock - room.Seats[0].LastSeen > IdleTicks) return Results.Conflict();
                if (profile != null && profile.Name == room.Seats[0].Profile) return Results.Conflict();
                var seat = new Seat(1, clock, profile?.Name);
                if (profile != null) room.Match.TrySetRoster(1, profile.CreateFormationRoster(rules));
                room.Seats[1] = seat;
                room.LastActivity = clock;
                room.Match.Start();
                return Reply(room, seat);
            }
        }

        private IResult AddBot(BotRequest request)
        {
            lock (gate)
            {
                if (!FindSeat(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                if (room.Match.Phase != DuelPhase.WaitingForOpponent || room.Seats[1] != null) return Results.Conflict();
                Touch(room, seat);
                PvpBotDifficulty difficulty = PvpBotDifficulty.Normal;
                if (!string.IsNullOrWhiteSpace(request.Difficulty))
                    difficulty = request.Difficulty.Trim().ToLowerInvariant() switch
                    {
                        "easy" or "novice" => PvpBotDifficulty.Easy,
                        "hard" or "optimal" => PvpBotDifficulty.Hard,
                        _ => PvpBotDifficulty.Normal
                    };
                string botName = "bot-" + difficulty.ToString().ToLowerInvariant();
                var botSeat = new Seat(1, clock, botName)
                {
                    IsBot = true,
                    BotDifficulty = difficulty,
                    BotSeed = room.MatchId.GetHashCode()
                };
                room.Seats[1] = botSeat;
                room.LastActivity = clock;
                room.Match.Start();
                return Reply(room, seat, accepted: true);
            }
        }

        private IResult State(SeatRequest request)
        {
            lock (gate)
            {
                if (!FindSeat(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                Touch(room, seat);
                AcknowledgeSeat(room, seat);
                return Reply(room, seat);
            }
        }

        private IResult Command(CommandRequest request)
        {
            DuelCommandKind kind = request.Kind switch
            {
                "summon" => DuelCommandKind.Summon,
                "merge" => DuelCommandKind.Merge,
                "ready" => DuelCommandKind.Ready,
                "sell" => DuelCommandKind.Sell,
                "blessing" => DuelCommandKind.ChooseBlessing,
                _ => 0
            };
            if (kind == 0 || request.Sequence <= 0) return Results.BadRequest();
            lock (gate)
            {
                if (!FindSeat(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                Touch(room, seat);
                AcknowledgeSeat(room, seat);
                if (request.Sequence == seat.Sequence)
                    return request == seat.LastCommand ? Reply(room, seat, seat.Accepted) : Results.Conflict();
                if (request.Sequence - 1 != seat.Sequence) return Results.Conflict();

                var command = new DuelCommand(kind, request.Source, request.Target);
                seat.Accepted = !IsPaused(room) && room.Match.Apply(seat.Index, command);
                if (seat.Accepted)
                {
                    var capture = room.Replay;
                    DuelReplayArchive.Record(ref capture, room.Match, seat.Index, command);
                    room.Replay = capture;
                }
                StampCompleted(room);
                seat.Sequence = request.Sequence;
                seat.LastCommand = request;
                return Reply(room, seat, seat.Accepted);
            }
        }

        private IResult Leave(SeatRequest request)
        {
            lock (gate)
            {
                if (!FindSeat(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NoContent();
                ReleaseSeat(room, seat);
                return Results.NoContent();
            }
        }

        private async Task<IResult> SettleAsync(SeatRequest request, CancellationToken token)
        {
            string profile;
            string opponent;
            Guid matchId;
            DuelProfileOutcome outcome;
            DateTimeOffset? completedAt;
            Task<SettlementAttempt> automatic = null;
            int seatIndex;
            lock (gate)
            {
                if (!FindSeat(request.RoomCode, request.SeatToken, out var room, out var seat)) return Results.NotFound();
                if (room.Match.Phase != DuelPhase.Finished || seat.Profile == null ||
                    (room.QueueEntries != null && room.Match.ForfeitedSeat != -1)) return Results.Conflict();
                Touch(room, seat);
                profile = seat.Profile;
                opponent = room.Seats[1 - seat.Index]?.Profile;
                matchId = room.MatchId;
                completedAt = room.CompletedAt;
                outcome = Outcome(room.Match.Winner, seat.Index);
                seatIndex = seat.Index;
                if (room.QueueEntries != null)
                {
                    ScheduleSettlement(room);
                    automatic = room.Settlement;
                    if (automatic == null) return Results.StatusCode(503);
                }
            }

            if (automatic != null)
            {
                var result = await automatic.WaitAsync(token);
                return result.Saved ? Results.Ok(result.Receipts[seatIndex]) : Results.StatusCode(503);
            }
            return await ProfileOperationAsync(() => profiles.SettleAsync(profile, matchId, outcome, token, completedAt, opponent));
        }

        private Task<IResult> ProfileAsync(DuelProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.GetAsync(request.Profile, token));

        private Task<IResult> RosterAsync(RosterRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.SaveCandidatesAsync(request.Profile, request.Candidates, token));

        private Task<IResult> UpgradeAsync(UpgradeRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.UpgradeAsync(request.Profile, request.HeroId, token));

        private Task<IResult> ClaimMailAsync(DuelProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.ClaimWelcomeMailAsync(request.Profile, token));

        private Task<IResult> ClaimActivityAsync(DuelProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.ClaimActivityAsync(request.Profile, token));

        private void StampCompleted(Room room)
        {
            if (room.Match.Phase != DuelPhase.Finished) return;
            room.CompletedAt ??= utcNow();
            ScheduleSettlement(room);
        }

        private async Task<IResult> WithOptionalProfileAsync(string name, Func<DuelProfile, IResult> use, CancellationToken token)
        {
            if (string.IsNullOrEmpty(name)) return use(null);
            try { return use(await profiles.GetAsync(name, token)); }
            catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
            catch (IOException) { return Results.StatusCode(500); }
        }

        private static Task<IResult> ProfileOperationAsync<T>(Func<Task<T>> action) =>
            DuelEndpointResults.ExecuteAsync(action);

        private IResult Reply(Room room, Seat seat, bool accepted = false) => Results.Ok(Capture(room, seat, accepted));

        private DuelOnlineState Capture(Room room, Seat seat, bool accepted = false)
        {
            var attempt = CompletedAttempt(room);
            var autoSettlement = AutoSettlement(room, attempt);
            return new DuelOnlineState
            {
                RoomCode = room.Code,
                SeatToken = seat.Token,
                Seat = seat.Index,
                Sequence = seat.Sequence,
                CommandAccepted = accepted,
                Paused = IsPaused(room),
                Match = room.Match.Capture(),
                AutoSettlement = autoSettlement,
                CompetitiveSaveRetrying = autoSettlement == DuelAutoSettlement.Pending &&
                    (room.SettlementRetrying || attempt?.Saved == false),
                Competitive = attempt?.Receipts?[seat.Index].Competitive
            };
        }

        private bool IsPaused(Room room) => room.Match.Phase is not (DuelPhase.WaitingForOpponent or DuelPhase.Finished) &&
            room.Seats.Any(seat => clock - seat.LastSeen > IdleTicks);

        private bool FindRoom(string code, out Room room)
        {
            room = null;
            return code?.Length == 8 && rooms.TryGetValue(code, out room);
        }

        private bool FindSeat(string code, string token, out Room room, out Seat seat)
        {
            seat = null;
            if (!FindRoom(code, out room) || token?.Length != 32) return false;
            seat = room.Seats.FirstOrDefault(member => member != null && !member.Left && member.Token == token);
            return seat != null;
        }

        private void Touch(Room room, Seat seat) => room.LastActivity = seat.LastSeen = clock;

        private sealed class Room
        {
            internal Room(string code, DuelSession match, Seat host)
            {
                Code = code;
                Match = match;
                Seats = new[] { host, null };
                LastActivity = host.LastSeen;
            }

            internal string Code { get; }
            internal Guid MatchId { get; } = Guid.NewGuid();
            internal DuelReplayCapture Replay { get; set; }
            internal DateTimeOffset? CompletedAt { get; set; }
            internal DuelSession Match { get; }
            internal Seat[] Seats { get; }
            internal long LastActivity { get; set; }
            internal QueueEntry[] QueueEntries { get; set; }
            internal Task<SettlementAttempt> Settlement { get; set; }
            internal long SettlementRetryAt { get; set; }
            internal bool SettlementRetrying { get; set; }
        }

        private sealed class Seat
        {
            internal Seat(int index, long seen, string profile) { Index = index; LastSeen = seen; Profile = profile; }

            internal int Index { get; }
            internal string Profile { get; }
            internal string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            internal long LastSeen { get; set; }
            internal long Sequence { get; set; }
            internal CommandRequest LastCommand { get; set; }
            internal bool Accepted { get; set; }
            internal bool Left { get; set; }
            internal bool AssignmentAcknowledged { get; set; }
            internal bool IsBot { get; set; }
            internal PvpBotDifficulty BotDifficulty { get; set; }
            internal int BotSeed { get; set; }
            internal int LastPreparedRound { get; set; }
        }

        private sealed record JoinRequest(string RoomCode, string Profile);
        private sealed record BotRequest(string RoomCode, string SeatToken, string Difficulty = "normal");
        private sealed record RosterRequest(string Profile, int[] Candidates);
        private sealed record UpgradeRequest(string Profile, int HeroId);
        private sealed record SeatRequest(string RoomCode, string SeatToken);
        private sealed record CommandRequest(string RoomCode, string SeatToken, long Sequence, string Kind, int Source = -1, int Target = -1);
    }
}

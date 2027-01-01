using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Gameplay.Diagnostics;
using BBads.Application.Pvp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace BBads.Server
{
    internal sealed class BBadsRooms : GameModule
    {
        public sealed record JoinRequest(string RoomId, string PlayerId, string ResumeToken);
        public sealed record InputRequest(string RoomId, string Token, int Buttons, int X, int Y);
        public sealed record BotRequest(string RoomId, string Token, string Difficulty);
        public sealed record SeatRequest(string RoomId, string Token);

        private const int MaximumRooms = 32;
        private const int MaximumPendingInputs = 24;
        private const string BotPlayerPrefix = "bot-";
        private const int ValidButtons = (int)(PvpButtons.EquipSword | PvpButtons.EquipBow | PvpButtons.EquipReserveFish |
            PvpButtons.AttackPressed | PvpButtons.Finish);
        private static readonly TimeSpan IdleRoomLimit = TimeSpan.FromMinutes(5);
        private readonly object gate = new object();
        private readonly Dictionary<string, Room> rooms = new(StringComparer.Ordinal);
        private DateTimeOffset nextSweep;
        private double pendingTime;

        public override string Id => "BBads.server.rooms";

        public void MapEndpoints(WebApplication web)
        {
            web.MapPost("/bbads/join", (Func<JoinRequest, IResult>)Join);
            web.MapGet("/bbads/room/{roomId}", (Func<string, string, IResult>)State);
            web.MapPost("/bbads/input", (Func<InputRequest, IResult>)Input);
            web.MapPost("/bbads/bot", (Func<BotRequest, IResult>)AddBot);
            web.MapPost("/bbads/leave", (Func<SeatRequest, IResult>)Leave);
        }

        public override void Tick(GameContext context, double deltaSeconds)
        {
            const double interval = 1d / BBadsPvpNetworkMatch.StepsPerSecond;
            pendingTime += context.Clock.UnscaledDeltaTime;
            if (pendingTime + 1e-9 < interval) return;

            lock (gate)
            {
                var now = DateTimeOffset.UtcNow;
                if (now >= nextSweep)
                {
                    foreach (Room room in rooms.Values.Where(room => now - room.LastAccess >= IdleRoomLimit).ToArray())
                        rooms.Remove(room.Id);
                    nextSweep = now.AddSeconds(1);
                }

                while (pendingTime + 1e-9 >= interval)
                {
                    pendingTime -= interval;
                    foreach (Room room in rooms.Values)
                    {
                        if (!room.Started || room.ForfeitWinner.HasValue || room.Match.Snapshot.Result != null) continue;
                        var next = room.Match.Snapshot.Tick + 1;
                        room.Match.Advance(room.Seats[0].TakeInput(room.Match.Snapshot, next, 0),
                            room.Seats[1].TakeInput(room.Match.Snapshot, next, 1));
                    }
                }
            }
        }

        private IResult Join(JoinRequest request)
        {
            if (!ValidId(request.RoomId) || !ValidId(request.PlayerId) ||
                request.PlayerId.StartsWith(BotPlayerPrefix, StringComparison.OrdinalIgnoreCase)) return Rejected("InvalidRoomOrPlayer");
            lock (gate)
            {
                if (!rooms.TryGetValue(request.RoomId, out Room room))
                {
                    if (rooms.Count >= MaximumRooms) return Rejected("RoomCapacity");
                    room = new Room(request.RoomId);
                    rooms.Add(room.Id, room);
                }

                int seat = Array.FindIndex(room.Seats, candidate => candidate?.Player == request.PlayerId);
                if (seat >= 0)
                {
                    if (string.IsNullOrEmpty(request.ResumeToken) || room.Seats[seat].Token != request.ResumeToken)
                        return Rejected("PlayerAlreadyJoined");
                }
                else
                {
                    if (room.HasEnded) return Rejected("MatchFinished");
                    seat = Array.FindIndex(room.Seats, candidate => candidate == null);
                    if (seat < 0) return Rejected("RoomFull");
                    room.Seats[seat] = new Seat(request.PlayerId, Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
                }

                room.Touch();
                return Results.Ok(new { accepted = true, reason = "", token = room.Seats[seat].Token, seat });
            }
        }

        private IResult State(string roomId, string token)
        {
            lock (gate)
            {
                if (!FindSeat(roomId, token, out Room room, out _)) return Results.Unauthorized();
                room.Touch();
                var snapshot = room.Match.Snapshot;
                object result = room.ForfeitWinner is int winner
                    ? new { snapshot.Tick, winner, loser = 1 - winner, reason = "PlayerLeft" }
                    : snapshot.Result;
                return Results.Ok(new
                {
                    snapshot.Tick, mode = "bbads", started = room.Started || room.HasEnded, snapshot.StateHash, snapshot.PlayerOne, snapshot.PlayerTwo,
                    phase = room.ForfeitWinner.HasValue ? BBadsPvpPhase.Finished : snapshot.Phase,
                    snapshot.CountdownTicksRemaining, result, snapshot.BBadsLane
                });
            }
        }

        private IResult Input(InputRequest request)
        {
            if ((request.Buttons & ~ValidButtons) != 0 || request.X < 0 || request.X > (BBadsPvpNetworkMatch.BoardColumns - 1) * 1000 ||
                request.Y < 0 || request.Y > (BBadsPvpNetworkMatch.BoardRows - 1) * 1000) return Rejected("InvalidInput");
            lock (gate)
            {
                if (!FindSeat(request.RoomId, request.Token, out Room room, out int seat)) return Results.Unauthorized();
                if (!room.Started) return Rejected("WaitingForOpponent");
                if (room.HasEnded) return Rejected("MatchFinished");
                var pending = room.Seats[seat].Inputs;
                if (pending.Count >= MaximumPendingInputs) return Rejected("InputQueueFull");
                pending.Enqueue(new PvpFrameControls { Buttons = request.Buttons, MoveX = request.X, MoveY = request.Y });
                room.Touch();
                return Accepted();
            }
        }

        private IResult AddBot(BotRequest request)
        {
            if (!Enum.TryParse(request.Difficulty, ignoreCase: true, out PvpBotDifficulty difficulty) ||
                !Enum.IsDefined(typeof(PvpBotDifficulty), difficulty)) return Rejected("InvalidDifficulty");
            lock (gate)
            {
                if (!FindSeat(request.RoomId, request.Token, out Room room, out int seat)) return Results.Unauthorized();
                if (room.HasEnded) return Rejected("MatchFinished");
                if (room.Started) return Rejected("RoomFull");
                room.Seats[1 - seat] = new Seat(BotPlayerPrefix + difficulty.ToString().ToLowerInvariant(), null,
                    new BBadsPvpBot(1 - seat, difficulty, 817));
                room.Touch();
                return Accepted();
            }
        }

        private IResult Leave(SeatRequest request)
        {
            lock (gate)
            {
                if (!FindSeat(request.RoomId, request.Token, out Room room, out int seat)) return Results.Unauthorized();
                if (room.Started && room.Seats[1 - seat].Bot == null && !room.HasEnded)
                    room.ForfeitWinner = 1 - seat;
                room.Seats[seat] = null;
                room.Touch();
                if (Array.TrueForAll(room.Seats, occupant => occupant == null || occupant.Bot != null))
                    rooms.Remove(room.Id);
                return Accepted();
            }
        }

        private bool FindSeat(string roomId, string token, out Room room, out int seat)
        {
            room = null;
            seat = -1;
            if (!ValidId(roomId) || string.IsNullOrWhiteSpace(token) || !rooms.TryGetValue(roomId, out room)) return false;
            seat = Array.FindIndex(room.Seats, candidate => candidate?.Token == token);
            return seat >= 0;
        }

        private static bool ValidId(string value) => value is { Length: > 0 and <= 40 } &&
            value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

        private static IResult Accepted() => Results.Ok(new { accepted = true });
        private static IResult Rejected(string reason) => Results.Ok(new { accepted = false, reason });

        private sealed class Room
        {
            public Room(string id) { Id = id; Touch(); }
            public string Id { get; }
            public BBadsPvpNetworkMatch Match { get; } = new();
            public Seat[] Seats { get; } = new Seat[2];
            public bool Started => Seats[0] != null && Seats[1] != null;
            public bool HasEnded => ForfeitWinner.HasValue || Match.Snapshot.Result != null;
            public int? ForfeitWinner { get; set; }
            public DateTimeOffset LastAccess { get; private set; }
            public void Touch() => LastAccess = DateTimeOffset.UtcNow;
        }

        private sealed class Seat
        {
            public Seat(string player, string token, BBadsPvpBot bot = null) { Player = player; Token = token; Bot = bot; }
            public string Player { get; }
            public string Token { get; }
            public BBadsPvpBot Bot { get; }
            public Queue<PvpFrameControls> Inputs { get; } = new();

            public PvpInputFrame TakeInput(PvpNetworkSnapshot snapshot, int tick, int seat)
            {
                var controls = Bot?.NextControls(snapshot, tick);
                if (controls == null) Inputs.TryDequeue(out controls);
                return controls == null ? PvpInputFrame.Neutral(tick, seat) :
                    new PvpInputFrame(tick, seat, (PvpButtons)controls.Buttons,
                        new Vector3(controls.MoveX / 1000f, 0, controls.MoveY / 1000f), Vector3.Zero);
            }
        }
    }
}

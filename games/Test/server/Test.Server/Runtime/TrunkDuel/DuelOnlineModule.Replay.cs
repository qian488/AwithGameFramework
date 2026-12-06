using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private const int ReplayRetention = 5;
        private const int MaxReplayFrames = 512;
        private const uint MatchSeed = 20261201;
        private static readonly SaveSerializer ReplaySerializer = new();
        private readonly ConcurrentDictionary<string, SemaphoreSlim> replayLocks = new(StringComparer.OrdinalIgnoreCase);

        private void StartReplay(Room room, DuelHero[][] rosters)
        {
            room.Replay = new ReplayCapture(rosters);
            RecordReplay(room);
        }

        private static void StepWithReplay(Room room)
        {
            DuelPhase phase = room.Match.Phase;
            room.Match.Step();
            if (room.Replay == null) return;
            room.Replay.Tick++;
            if (phase != room.Match.Phase) RecordReplay(room);
        }

        private static void RecordReplay(Room room, int seat = -1, DuelCommand command = default)
        {
            if (room.Replay == null) return;
            if (room.Replay.Frames.Count == MaxReplayFrames)
            {
                room.Replay = null;
                return;
            }
            room.Replay.Frames.Add(new DuelReplayFrame(room.Replay.Tick, room.Match.Capture(),
                seat, command.Kind, command.Source, command.Target));
        }

        private string PrepareReplay(Room room)
        {
            if (room.Replay == null) return null;
            return room.Replay.Json ??= JsonConvert.SerializeObject(new DuelReplay(room.MatchId, MatchSeed,
                DuelReplay.Fingerprint(rules), room.Replay.Rosters, room.Replay.Frames, DuelReplay.CurrentVersion));
        }

        private VersionedSaveService<ReplayIndex> ReplayStore(string profile) =>
            ReplayStore(profileDirectory, profile);

        private static VersionedSaveService<ReplayIndex> ReplayStore(string directory, string profile) =>
            new(Path.Combine(directory, "duel-replays", profile), ReplaySerializer, 1, maxSlots: 1);

        internal static async Task VerifyReplayAsync(string directory, string profile, Guid match)
        {
            if (!DuelProfileStore.IsValidName(profile) || match == Guid.Empty)
                throw new ArgumentException("Specify a valid local profile and match ID.");
            var index = (await ReplayStore(directory, profile.ToLowerInvariant()).LoadAsync(0)).Data;
            var entry = index?.Entries.SingleOrDefault(item => item.MatchId == match) ??
                throw new FileNotFoundException("No retained replay for the requested M001 match.");
            var replay = JsonConvert.DeserializeObject<DuelReplay>(entry.Json);
            if (replay == null || replay.MatchId != match) throw new InvalidDataException("Invalid M001 replay.");
            replay.Verify(await DuelCatalog.LoadAsync());
        }

        private async Task SaveReplayAsync(string profile, Guid match, string json, DateTimeOffset completedAt,
            int seat, DuelCompetitiveMatchResult competitive, CancellationToken token)
        {
            if (json == null) return;
            var gate = replayLocks.GetOrAdd(profile, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var store = ReplayStore(profile);
                var current = (await store.LoadAsync(0, token)).Data ?? new ReplayIndex();
                if (current.Entries.Any(entry => entry.MatchId == match)) return;
                current.Entries.Add(new ReplayEntry { MatchId = match, CompletedAt = completedAt, Json = json, Seat = seat,
                    Competitive = JsonConvert.SerializeObject(competitive) });
                current.Entries = current.Entries.OrderByDescending(entry => entry.CompletedAt)
                    .ThenBy(entry => entry.MatchId).Take(ReplayRetention).ToList();
                await store.SaveAsync(0, current, "M001 replay index", token);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Console.Error.WriteLine($"M001 replay {match} could not be saved for {profile}: {error.Message}");
            }
            finally { gate.Release(); }
        }

        private async Task<IResult> ReadReplayAsync(ReplayRequest request, CancellationToken token)
        {
            if (!DuelProfileStore.IsValidName(request.Profile) || request.MatchId == Guid.Empty || request.Index < 0)
                return Results.BadRequest();
            try
            {
                var saved = await ReplayStore(request.Profile.ToLowerInvariant()).LoadAsync(0, token);
                var entry = saved.Data?.Entries.SingleOrDefault(item => item.MatchId == request.MatchId);
                if (entry == null) return Results.NotFound();
                var replay = JsonConvert.DeserializeObject<DuelReplay>(entry.Json);
                if (replay == null || replay.MatchId != entry.MatchId || replay.Version != DuelReplay.CurrentVersion ||
                    replay.Frames.Count == 0)
                    return Results.UnprocessableEntity();
                if (request.Index >= replay.Frames.Count) return Results.BadRequest();
                var roundStarts = replay.Frames.Select((frame, index) => (frame.Match.Round, Index: index))
                    .GroupBy(frame => frame.Round).Select(round => round.First().Index).ToArray();
                return Results.Ok(new DuelReplayPage(request.Index, replay.Frames.Count, entry.Seat,
                    replay.Frames[request.Index], JsonConvert.DeserializeObject<DuelCompetitiveMatchResult>(entry.Competitive),
                    roundStarts));
            }
            catch (Exception error) when (error is IOException or JsonException or ArgumentException or InvalidOperationException)
            {
                return Results.UnprocessableEntity();
            }
        }

        private sealed record ReplayRequest(string Profile, Guid MatchId, int Index);

        private sealed class ReplayCapture
        {
            internal ReplayCapture(DuelHero[][] rosters) => Rosters = rosters;
            internal DuelHero[][] Rosters { get; }
            internal List<DuelReplayFrame> Frames { get; } = new();
            internal int Tick;
            internal string Json;
        }

        private sealed class ReplayIndex
        {
            public List<ReplayEntry> Entries { get; set; } = new();
        }

        private sealed class ReplayEntry
        {
            public Guid MatchId { get; set; }
            public DateTimeOffset CompletedAt { get; set; }
            public int Seat { get; set; }
            public string Json { get; set; }
            public string Competitive { get; set; }
        }
    }
}

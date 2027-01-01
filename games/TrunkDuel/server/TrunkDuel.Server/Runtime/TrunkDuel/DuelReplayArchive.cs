using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed class DuelReplayCapture
    {
        internal DuelReplayCapture(DuelHero[][] rosters) => Rosters = rosters;
        internal DuelHero[][] Rosters { get; }
        internal List<DuelReplayFrame> Frames { get; } = new();
        internal int Tick;
        internal string Json;
    }

    internal sealed class DuelReplayArchive
    {
        private const int ReplayRetention = 5;
        private const int MaxReplayFrames = 512;
        internal const uint MatchSeed = 20261201;
        private static readonly SaveSerializer ReplaySerializer = new();
        private readonly string profileDirectory;
        private readonly DuelRules rules;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> replayLocks = new(StringComparer.OrdinalIgnoreCase);

        internal DuelReplayArchive(string profileDirectory, DuelRules rules)
        {
            this.profileDirectory = profileDirectory;
            this.rules = rules;
        }

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/replay", (Func<ReplayRequest, CancellationToken, Task<IResult>>)ReadAsync);
        }

        internal static DuelReplayCapture Begin(DuelSession match, DuelHero[][] rosters)
        {
            var capture = new DuelReplayCapture(rosters);
            Record(ref capture, match);
            return capture;
        }

        internal static void Step(ref DuelReplayCapture capture, DuelSession match)
        {
            DuelPhase phase = match.Phase;
            match.Step();
            if (capture == null) return;
            capture.Tick++;
            if (phase != match.Phase) Record(ref capture, match);
        }

        internal static void Record(ref DuelReplayCapture capture, DuelSession match, int seat = -1, DuelCommand command = default)
        {
            if (capture == null) return;
            if (capture.Frames.Count == MaxReplayFrames)
            {
                capture = null;
                return;
            }
            capture.Frames.Add(new DuelReplayFrame(capture.Tick, match.Capture(),
                seat, command.Kind, command.Source, command.Target));
        }

        internal string Serialize(Guid matchId, DuelReplayCapture capture)
        {
            if (capture == null) return null;
            return capture.Json ??= JsonConvert.SerializeObject(new DuelReplay(matchId, MatchSeed,
                DuelReplay.Fingerprint(rules), capture.Rosters, capture.Frames, DuelReplay.CurrentVersion));
        }

        internal static async Task VerifyAsync(string directory, string profile, Guid match)
        {
            if (!DuelProfileStore.IsValidName(profile) || match == Guid.Empty)
                throw new ArgumentException("Specify a valid local profile and match ID.");
            var index = (await Store(directory, profile.ToLowerInvariant()).LoadAsync(0)).Data;
            var entry = index?.Entries.SingleOrDefault(item => item.MatchId == match) ??
                throw new FileNotFoundException("No retained replay for the requested M001 match.");
            var replay = JsonConvert.DeserializeObject<DuelReplay>(entry.Json);
            if (replay == null || replay.MatchId != match) throw new InvalidDataException("Invalid M001 replay.");
            replay.Verify(await DuelCatalog.LoadAsync());
        }

        internal async Task SaveAsync(string profile, Guid match, string json, DateTimeOffset completedAt,
            int seat, DuelCompetitiveMatchResult competitive, CancellationToken token)
        {
            if (json == null) return;
            var gate = replayLocks.GetOrAdd(profile, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token);
            try
            {
                var store = Store(profileDirectory, profile);
                var current = (await store.LoadAsync(0, token)).Data ?? new ReplayIndex();
                if (current.Entries.Any(entry => entry.MatchId == match)) return;
                current.Entries.Add(new ReplayEntry
                {
                    MatchId = match,
                    CompletedAt = completedAt,
                    Json = json,
                    Seat = seat,
                    Competitive = JsonConvert.SerializeObject(competitive)
                });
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

        private async Task<IResult> ReadAsync(ReplayRequest request, CancellationToken token)
        {
            if (!DuelProfileStore.IsValidName(request.Profile) || request.MatchId == Guid.Empty || request.Index < 0)
                return Results.BadRequest();
            try
            {
                var saved = await Store(profileDirectory, request.Profile.ToLowerInvariant()).LoadAsync(0, token);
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

        private static VersionedSaveService<ReplayIndex> Store(string directory, string profile) =>
            new(Path.Combine(directory, "duel-replays", profile), ReplaySerializer, 1, maxSlots: 1);

        private sealed record ReplayRequest(string Profile, Guid MatchId, int Index);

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

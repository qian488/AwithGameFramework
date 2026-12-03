using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using Newtonsoft.Json;
using Test.Domain.TrunkDuel;
using JsonSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Application.TrunkDuel
{
    public sealed class DuelProfileStore
    {
        private const int Slot = 0;
        private const int SchemaVersion = 2;
        private static readonly JsonSerializer Serializer = new JsonSerializer();
        private static readonly Regex ProfileName = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,23}\z", RegexOptions.CultureInvariant);
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new ConcurrentDictionary<string, SemaphoreSlim>(
            Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        private readonly string rootDirectory;
        private readonly int[] candidateIds;
        private readonly HashSet<int> knownHeroes;
        private readonly Func<DateTimeOffset> clock;

        public DuelProfileStore(string directory, DuelRules rules, Func<DateTimeOffset> clock = null)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A profile directory is required.", nameof(directory));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            rootDirectory = Path.GetFullPath(directory);
            candidateIds = rules.Heroes.Select(hero => hero.Id).ToArray();
            knownHeroes = new HashSet<int>(candidateIds);
            this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public static bool IsValidName(string name) => name != null && ProfileName.IsMatch(name);

        public Task<DuelProfile> GetAsync(string name, CancellationToken token = default) =>
            WithProfileAsync(name, (key, save, _) => Task.FromResult(Snapshot(key, save)), token);

        public Task<DuelMatchHistory> HistoryAsync(string name, CancellationToken token = default) =>
            WithProfileAsync(name, (_, save, _) => Task.FromResult(new DuelMatchHistory(save.Receipts
                .OrderByDescending(pair => pair.Value.CompletedAt).ThenBy(pair => pair.Key).Take(20).Select(pair =>
                    new DuelMatchHistoryEntry(pair.Key, pair.Value.Opponent, pair.Value.Outcome, pair.Value.Gold,
                        pair.Value.Shards, pair.Value.CompletedAt)).ToArray())), token);

        public Task<DuelProfile> ClaimWelcomeMailAsync(string name, CancellationToken token = default) =>
            WithProfileAsync(name, async (key, save, store) =>
            {
                if (save.Receipts.Count == 0) throw new InvalidOperationException("Finish and settle an M001 match to receive the mail.");
                if (!save.WelcomeMailClaimed)
                {
                    save.Gold = checked(save.Gold + 2);
                    save.WelcomeMailClaimed = true;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);

        public Task<DuelProfile> ClaimActivityAsync(string name, CancellationToken token = default) =>
            WithProfileAsync(name, async (key, save, store) =>
            {
                var now = clock();
                var start = ActivityStart(now);
                if (now >= start.AddDays(6) || ActivityMatches(save, start) < 2)
                    throw new InvalidOperationException("Settle two matches during the open activity week.");
                if (!save.ClaimedActivities.Contains(start))
                {
                    save.Gold = checked(save.Gold + 3);
                    save.ClaimedActivities.Add(start);
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);

        public Task<DuelProfile> SaveCandidatesAsync(string name, IReadOnlyList<int> candidates, CancellationToken token = default)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            int[] order = candidates.ToArray();
            if (!ValidCandidates(order))
                throw new ArgumentException("Candidate slots must contain each configured hero once.", nameof(candidates));

            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (!save.Candidates.SequenceEqual(order))
                {
                    save.Candidates = order;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);
        }

        public Task<DuelProfile> UpgradeAsync(string name, int heroId, CancellationToken token = default)
        {
            if (!knownHeroes.Contains(heroId)) throw new ArgumentException("Unknown configured hero.", nameof(heroId));

            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (save.Levels.ContainsKey(heroId)) throw new InvalidOperationException("Hero already reached the upgrade limit.");
                if (save.Gold < DuelProfile.UpgradeGoldCost || save.Shards < DuelProfile.UpgradeShardCost)
                    throw new InvalidOperationException("Insufficient gold or shards.");

                save.Gold -= DuelProfile.UpgradeGoldCost;
                save.Shards -= DuelProfile.UpgradeShardCost;
                save.Levels.Add(heroId, DuelProfile.MaxHeroLevel);
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return Snapshot(key, save);
            }, token);
        }

        public Task<DuelProfileReceipt> SettleAsync(string name, Guid matchId, DuelProfileOutcome outcome,
            CancellationToken token = default, DateTimeOffset? completedAt = null, string opponent = null)
        {
            if (matchId == Guid.Empty) throw new ArgumentException("A stable match ID is required.", nameof(matchId));
            DuelProfileReceipt receipt = outcome switch
            {
                DuelProfileOutcome.Loss => new DuelProfileReceipt(matchId, outcome, 1, 0),
                DuelProfileOutcome.Draw => new DuelProfileReceipt(matchId, outcome, 2, 0),
                DuelProfileOutcome.Win => new DuelProfileReceipt(matchId, outcome, 3, 1),
                _ => throw new ArgumentOutOfRangeException(nameof(outcome))
            };

            return WithProfileAsync(name, async (_, save, store) =>
            {
                if (save.Receipts.TryGetValue(matchId, out var previous))
                {
                    if (previous.Outcome != outcome) throw new InvalidOperationException("The match already has a different recorded outcome.");
                    return new DuelProfileReceipt(matchId, previous.Outcome, previous.Gold, previous.Shards);
                }

                save.Gold = checked(save.Gold + receipt.Gold);
                save.Shards = checked(save.Shards + receipt.Shards);
                save.Receipts.Add(matchId, new SavedReceipt
                {
                    Outcome = outcome, Gold = receipt.Gold, Shards = receipt.Shards, CompletedAt = completedAt ?? clock(),
                    Opponent = opponent
                });
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return receipt;
            }, token);
        }

        private async Task<TResult> WithProfileAsync<TResult>(string name,
            Func<string, ProfileSave, VersionedSaveService<ProfileSave>, Task<TResult>> action, CancellationToken token)
        {
            if (!IsValidName(name)) throw new ArgumentException("Use 1–24 ASCII letters, digits, hyphens or underscores, starting with a letter or digit.", nameof(name));
            string key = name.ToLowerInvariant();
            string location = Path.Combine(rootDirectory, "profile-" + key);
            var gate = Gates.GetOrAdd(location, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var store = new VersionedSaveService<ProfileSave>(location, Serializer, SchemaVersion,
                    new[] { new SaveMigration(1, 2, MigrateAsync) }, maxSlots: 1);
                var loaded = await store.LoadAsync(Slot, token).ConfigureAwait(false);
                var save = loaded.Status == SaveLoadStatus.NotFound
                    ? new ProfileSave { Candidates = candidateIds }
                    : loaded.Data;
                Validate(save);
                token.ThrowIfCancellationRequested();
                return await action(key, save, store).ConfigureAwait(false);
            }
            finally { gate.Release(); }
        }

        private async Task<byte[]> MigrateAsync(byte[] data, CancellationToken token)
        {
            var legacy = await Serializer.DeserializeAsync<LegacyProfile>(data).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (legacy == null) throw new InvalidDataException("Missing version 1 M001 profile.");
            var current = new ProfileSave { Gold = legacy.Gold, Candidates = legacy.Candidates, Levels = legacy.Levels };
            Validate(current);
            return await Serializer.SerializeAsync(current).ConfigureAwait(false);
        }

        private bool ValidCandidates(int[] candidates) => candidates != null && candidates.Length == candidateIds.Length &&
            knownHeroes.SetEquals(candidates);

        private void Validate(ProfileSave save)
        {
            if (save == null || save.Gold < 0 || save.Shards < 0 || !ValidCandidates(save.Candidates) || save.Levels == null ||
                save.Levels.Any(level => !knownHeroes.Contains(level.Key) || level.Value != DuelProfile.MaxHeroLevel) ||
                save.ClaimedActivities == null || save.Receipts == null || save.Receipts.Any(pair => pair.Key == Guid.Empty || pair.Value == null ||
                    !Enum.IsDefined(typeof(DuelProfileOutcome), pair.Value.Outcome) ||
                    pair.Value.Gold < 0 || pair.Value.Shards < 0))
                throw new InvalidDataException("Invalid M001 profile data.");
        }

        private DuelProfile Snapshot(string key, ProfileSave save)
        {
            var now = clock();
            var start = ActivityStart(now);
            var end = start.AddDays(6);
            var goals = new DuelProfileGoals(save.Receipts.Count, save.WelcomeMailClaimed, start, end, now < end,
                ActivityMatches(save, start), save.ClaimedActivities.Contains(start),
                save.ClaimedActivities.Count == 0 ? (DateTimeOffset?)null : save.ClaimedActivities.Max());
            return new DuelProfile(key, save.Gold, save.Shards, save.Candidates,
                candidateIds.Select(id => new DuelProfileHero(id, save.Levels.TryGetValue(id, out int level) ? level : 1)).ToArray(), goals);
        }

        private static DateTimeOffset ActivityStart(DateTimeOffset now)
        {
            var date = now.UtcDateTime.Date;
            int elapsedDays = ((int)date.DayOfWeek + 6) % 7;
            return new DateTimeOffset(date.AddDays(-elapsedDays), TimeSpan.Zero);
        }

        private static int ActivityMatches(ProfileSave save, DateTimeOffset start)
        {
            var end = start.AddDays(6);
            return save.Receipts.Values.Count(receipt => receipt.CompletedAt >= start && receipt.CompletedAt < end);
        }

        private static Task<SaveMetadata> SaveAsync(VersionedSaveService<ProfileSave> store, ProfileSave save, CancellationToken token) =>
            store.SaveAsync(Slot, save, "M001 player profile", token);

        private sealed class ProfileSave
        {
            [JsonProperty(Required = Required.Always)] public int Gold { get; set; }
            [JsonProperty(Required = Required.Always)] public int Shards { get; set; }
            [JsonProperty(Required = Required.Always)] public int[] Candidates { get; set; }
            [JsonProperty(Required = Required.Always)] public Dictionary<int, int> Levels { get; set; } = new Dictionary<int, int>();
            [JsonProperty(Required = Required.Always)] public Dictionary<Guid, SavedReceipt> Receipts { get; set; }
                = new Dictionary<Guid, SavedReceipt>();
            public bool WelcomeMailClaimed { get; set; }
            public HashSet<DateTimeOffset> ClaimedActivities { get; set; } = new HashSet<DateTimeOffset>();
        }

        private sealed class SavedReceipt
        {
            [JsonProperty(Required = Required.Always)] public DuelProfileOutcome Outcome { get; set; }
            [JsonProperty(Required = Required.Always)] public int Gold { get; set; }
            [JsonProperty(Required = Required.Always)] public int Shards { get; set; }
            public DateTimeOffset? CompletedAt { get; set; }
            public string Opponent { get; set; }
        }

        private sealed class LegacyProfile
        {
            [JsonProperty(Required = Required.Always)] public int Gold { get; set; }
            [JsonProperty(Required = Required.Always)] public int[] Candidates { get; set; }
            [JsonProperty(Required = Required.Always)] public Dictionary<int, int> Levels { get; set; }
        }
    }
}

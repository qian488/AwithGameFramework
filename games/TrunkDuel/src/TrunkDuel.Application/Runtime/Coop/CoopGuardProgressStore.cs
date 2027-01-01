using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Coop
{
    public sealed class CoopGuardProgress
    {
        public bool Cleared => FirstEncounter != Guid.Empty;
        public Guid FirstEncounter { get; set; }
        public DateTimeOffset? FirstClearedAt { get; set; }
    }

    public sealed class CoopGuardProgressStore
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);
        private readonly VersionedSaveService<ClearRegistry> store;
        private readonly SemaphoreSlim gate;

        public CoopGuardProgressStore(string duelProfileDirectory)
        {
            string directory = Path.GetFullPath(Path.Combine(duelProfileDirectory, "coop-progress"));
            store = new VersionedSaveService<ClearRegistry>(directory, new JsonSerializer(), 1, maxSlots: 1);
            gate = Gates.GetOrAdd(directory, _ => new SemaphoreSlim(1, 1));
        }

        public async Task<CoopGuardProgress> LoadAsync(string profile, CancellationToken token = default)
        {
            string key = ProfileKey(profile);
            var saved = await store.LoadAsync(0, token).ConfigureAwait(false);
            if (saved.Status != SaveLoadStatus.NotFound && saved.Data.Clears.TryGetValue(key, out var first))
                return first;
            return new CoopGuardProgress();
        }

        public async Task RecordAsync(string first, string second, Guid encounter, DateTimeOffset completedAt,
            CancellationToken token = default)
        {
            string firstKey = ProfileKey(first);
            string secondKey = ProfileKey(second);
            if (firstKey == secondKey) throw new ArgumentException("Co-op requires two different profiles.");
            if (encounter == Guid.Empty) throw new ArgumentException("An encounter ID is required.", nameof(encounter));
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var saved = await store.LoadAsync(0, token).ConfigureAwait(false);
                var registry = saved.Status == SaveLoadStatus.NotFound ? new ClearRegistry() : saved.Data;
                var record = new CoopGuardProgress { FirstEncounter = encounter, FirstClearedAt = completedAt };
                bool changed = registry.Clears.TryAdd(firstKey, record);
                changed |= registry.Clears.TryAdd(secondKey, record);
                if (changed) await store.SaveAsync(0, registry, "Co-op first clears", token).ConfigureAwait(false);
            }
            finally { gate.Release(); }
        }

        private static string ProfileKey(string profile)
        {
            if (!DuelProfileStore.IsValidName(profile)) throw new ArgumentException("Invalid profile name.", nameof(profile));
            return profile.ToLowerInvariant();
        }

        private sealed class ClearRegistry
        {
            public Dictionary<string, CoopGuardProgress> Clears { get; set; } = new Dictionary<string, CoopGuardProgress>();
        }
    }
}

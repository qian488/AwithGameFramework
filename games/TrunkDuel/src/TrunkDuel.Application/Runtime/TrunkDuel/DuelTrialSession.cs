using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using Newtonsoft.Json;
using TrunkDuel.Domain.TrunkDuel;
using JsonSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class DuelTrialResult
    {
        internal DuelTrialResult(int trialId, int round, int stars, int bestStars)
        {
            TrialId = trialId;
            Round = round;
            Stars = stars;
            BestStars = bestStars;
        }

        public int TrialId { get; }
        public int Round { get; }
        public int Stars { get; }
        public int BestStars { get; }
    }

    public sealed class DuelTrialSession
    {
        private const int Slot = 0;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> SaveGates = new ConcurrentDictionary<string, SemaphoreSlim>(
            Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        private readonly IDuelTrialProgressStore progress;
        private Dictionary<int, int> starsByTrial;
        private bool settling;

        private DuelTrialSession(DuelTrialCatalog catalog, IDuelTrialProgressStore progress, Dictionary<int, int> starsByTrial)
        {
            Catalog = catalog;
            this.progress = progress;
            this.starsByTrial = starsByTrial;
        }

        public static Task<DuelTrialSession> LoadAsync(DuelTrialCatalog catalog, string saveDirectory,
            CancellationToken token = default) => LoadAsync(catalog, new FileProgressStore(saveDirectory), token);

        public static async Task<DuelTrialSession> LoadAsync(DuelTrialCatalog catalog, IDuelTrialProgressStore progress,
            CancellationToken token = default)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            return new DuelTrialSession(catalog, progress, ValidateStars(await progress.ReadAsync(token)));
        }

        public DuelTrialCatalog Catalog { get; }
        public DuelTrial ActiveTrial { get; private set; }
        public DuelSession Match { get; private set; }
        public DuelTrialResult Result { get; private set; }

        public int BestStars(int id) => starsByTrial.TryGetValue(id, out int stars) ? stars : 0;

        public bool IsUnlocked(int id) => Catalog.TryGet(id, out var trial) && IsUnlocked(trial);

        public bool TryStart(int id, IReadOnlyList<DuelHero> playerRoster = null)
        {
            if (settling || (Match?.Phase == DuelPhase.Finished && Result == null) ||
                !Catalog.TryGet(id, out var trial) || !IsUnlocked(trial)) return false;
            DuelRules basis = Catalog.Rules;
            var rules = new DuelRules(basis.Columns, basis.Rows, basis.MatchLife, trial.OneStarRound,
                basis.FoodPerRound, basis.SummonCost, basis.PrepareTicks, basis.BattleTicks, basis.Heroes,
                additionalHeroes: basis.HeroDefinitions.Skip(basis.Heroes.Count).ToArray());
            Match = new DuelSession(rules, trial.Seed, false, trial, playerRoster);
            ActiveTrial = trial;
            Result = null;
            return true;
        }

        private bool IsUnlocked(DuelTrial trial) => trial.RequiredTrialId == 0 || BestStars(trial.RequiredTrialId) > 0;

        public async Task<DuelTrialResult> SettleAsync(CancellationToken token = default)
        {
            if (Result != null) return Result;
            if (Match?.Phase != DuelPhase.Finished) throw new InvalidOperationException("Finish the trial before settling it.");
            if (settling) throw new InvalidOperationException("The trial result is being saved.");
            settling = true;
            try
            {
                int id = ActiveTrial.Id;
                int round = Match.Round;
                int stars = Match.Winner == 0 ? ActiveTrial.StarsFor(round) : 0;
                starsByTrial = ValidateStars(await progress.RecordAsync(id, stars, token));
                return Result = new DuelTrialResult(id, round, stars, BestStars(id));
            }
            finally { settling = false; }
        }

        private static Dictionary<int, int> ValidateStars(Dictionary<int, int> stars)
        {
            if (stars == null) throw new InvalidDataException("Invalid M001 trial progress.");
            foreach (var entry in stars)
                if (entry.Key <= 0 || entry.Value < 1 || entry.Value > 3)
                    throw new InvalidDataException("Invalid M001 trial progress.");
            return stars;
        }

        private sealed class FileProgressStore : IDuelTrialProgressStore
        {
            private readonly VersionedSaveService<TrialSave> saves;
            private readonly SemaphoreSlim gate;

            public FileProgressStore(string directory)
            {
                saves = new VersionedSaveService<TrialSave>(directory, new JsonSerializer(), 1, maxSlots: 1);
                gate = SaveGates.GetOrAdd(saves.GetFilePath(Slot), _ => new SemaphoreSlim(1, 1));
            }

            public async Task<Dictionary<int, int>> ReadAsync(CancellationToken token)
            {
                var loaded = await saves.LoadAsync(Slot, token);
                return loaded.Status == SaveLoadStatus.NotFound ? new Dictionary<int, int>() : loaded.Data.Stars;
            }

            public async Task<Dictionary<int, int>> RecordAsync(int trialId, int stars, CancellationToken token)
            {
                await gate.WaitAsync(token);
                try
                {
                    var latest = ValidateStars(await ReadAsync(token));
                    if (stars > (latest.TryGetValue(trialId, out int previous) ? previous : 0))
                    {
                        latest[trialId] = stars;
                        await saves.SaveAsync(Slot, new TrialSave { Stars = latest }, "M001 trial progress", token);
                    }
                    return latest;
                }
                finally { gate.Release(); }
            }
        }

        private sealed class TrialSave
        {
            [JsonProperty(Required = Required.Always)] public Dictionary<int, int> Stars { get; set; }
        }
    }

    public interface IDuelTrialProgressStore
    {
        Task<Dictionary<int, int>> ReadAsync(CancellationToken token);
        Task<Dictionary<int, int>> RecordAsync(int trialId, int stars, CancellationToken token);
    }
}

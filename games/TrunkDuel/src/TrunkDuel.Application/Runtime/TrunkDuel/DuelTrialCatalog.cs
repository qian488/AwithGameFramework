using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Application.Configuration;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class DuelTrial
    {
        internal DuelTrial(TrunkDuelTrial row)
        {
            Id = row.Id;
            Name = row.Name;
            ThemeKey = row.ThemeKey;
            RequiredTrialId = row.RequiredTrialId;
            ThreeStarRound = row.ThreeStarRound;
            TwoStarRound = row.TwoStarRound;
            OneStarRound = row.OneStarRound;
            OpponentLife = row.OpponentLife;
            Seed = (uint)row.Seed;
            EnemySlots = Array.AsReadOnly((int[])row.EnemySlots.Clone());
            EnemyHeroes = Array.AsReadOnly((int[])row.EnemyHeroes.Clone());
        }

        public int Id { get; }
        public string Name { get; }
        public string ThemeKey { get; }
        public int RequiredTrialId { get; }
        public int ThreeStarRound { get; }
        public int TwoStarRound { get; }
        public int OneStarRound { get; }
        public int OpponentLife { get; }
        public uint Seed { get; }
        public IReadOnlyList<int> EnemySlots { get; }
        public IReadOnlyList<int> EnemyHeroes { get; }

        internal int StarsFor(int round) => round <= ThreeStarRound ? 3 : round <= TwoStarRound ? 2 : 1;
    }

    public sealed class DuelTrialCatalog
    {
        private const string ResourceName = "TrunkDuel.TrunkDuel.Trials.json";
        private readonly Dictionary<int, DuelTrial> byId;

        private DuelTrialCatalog(DuelRules rules, DuelTrial[] trials)
        {
            Rules = rules;
            Trials = Array.AsReadOnly(trials);
            byId = trials.ToDictionary(trial => trial.Id);
        }

        internal DuelRules Rules { get; }
        public IReadOnlyList<DuelTrial> Trials { get; }

        public bool TryGet(int id, out DuelTrial trial) => byId.TryGetValue(id, out trial);

        public static async Task<DuelTrialCatalog> LoadAsync(DuelRules rules, CancellationToken token = default)
        {
            using var stream = typeof(DuelTrialCatalog).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Missing embedded configuration '{ResourceName}'.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            return await LoadAsync(rules, bytes.ToArray(), token).ConfigureAwait(false);
        }

        public static async Task<DuelTrialCatalog> LoadAsync(DuelRules rules, ReadOnlyMemory<byte> data,
            CancellationToken token = default)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var table = await ConfigTable<TrunkDuelTrial>.LoadAsync(data.ToArray(), new JsonSerializer(),
                TrunkDuelTrial.SchemaHash, row => row.Id, token).ConfigureAwait(false);
            if (table.Rows.Count == 0) throw new ConfigurationValidationException("TrunkDuelTrial requires at least one trial.");

            var roster = new HashSet<int>(rules.Heroes.Select(hero => hero.Id));
            int size = rules.Columns * rules.Rows;
            var trials = new List<DuelTrial>(table.Rows.Count);
            foreach (var row in table.Rows)
            {
                if (string.IsNullOrWhiteSpace(row.ThemeKey))
                    throw new ConfigurationValidationException($"TrunkDuelTrial ID {row.Id}: ThemeKey is required.");
                if (row.Id <= 0 || string.IsNullOrWhiteSpace(row.Name) || row.Seed <= 0 || row.OpponentLife <= 0 ||
                    row.ThreeStarRound < row.OpponentLife || row.TwoStarRound <= row.ThreeStarRound ||
                    row.OneStarRound <= row.TwoStarRound)
                    throw new ConfigurationValidationException($"TrunkDuelTrial ID {row.Id}: invalid identity, opponent life or star thresholds.");
                if (row.EnemySlots == null || row.EnemyHeroes == null || row.EnemySlots.Length == 0 ||
                    row.EnemySlots.Length != row.EnemyHeroes.Length || row.EnemySlots.Distinct().Count() != row.EnemySlots.Length ||
                    row.EnemySlots.Any(slot => (uint)slot >= size) || row.EnemyHeroes.Any(hero => !roster.Contains(hero)))
                    throw new ConfigurationValidationException($"TrunkDuelTrial ID {row.Id}: invalid enemy hero or board slot.");
                if (row.RequiredTrialId < 0 || (row.RequiredTrialId > 0 &&
                    (row.RequiredTrialId >= row.Id || !table.TryGet(row.RequiredTrialId, out _))))
                    throw new ConfigurationValidationException($"TrunkDuelTrial ID {row.Id}: prerequisite must reference an earlier trial.");
                trials.Add(new DuelTrial(row));
            }
            return new DuelTrialCatalog(rules, trials.OrderBy(trial => trial.Id).ToArray());
        }
    }
}

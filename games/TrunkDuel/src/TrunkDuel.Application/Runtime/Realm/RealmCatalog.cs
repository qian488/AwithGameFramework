using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Application.Configuration;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Realm
{
    public sealed class RealmStage
    {
        internal RealmStage(RealmChapter row)
        {
            Trial = new DuelTrial(new TrunkDuelTrial
            {
                Id = row.Id,
                Name = row.Name,
                ThemeKey = row.ThemeKey,
                RequiredTrialId = row.RequiredStageId,
                ThreeStarRound = 1,
                TwoStarRound = 2,
                OneStarRound = RealmCatalog.MaxRounds,
                OpponentLife = row.OpponentLife,
                Seed = row.Seed,
                EnemySlots = row.EnemySlots,
                EnemyHeroes = row.EnemyHeroes
            });
        }

        internal DuelTrial Trial { get; }
        public int Id => Trial.Id;
        public string Name => Trial.Name;
        public string ThemeKey => Trial.ThemeKey;
        public int RequiredStageId => Trial.RequiredTrialId;
    }

    public sealed class RealmReward
    {
        internal RealmReward(int stars, int gold, int shards) => (Stars, Gold, Shards) = (stars, gold, shards);

        public int Stars { get; }
        public int Gold { get; }
        public int Shards { get; }
    }

    public sealed class RealmCatalog
    {
        private const string ResourceName = "TrunkDuel.TrunkDuel.Realm.json";
        private const int SimulationVersion = 1;
        internal const int MaxRounds = 3;
        private readonly Dictionary<int, RealmStage> byId;

        private RealmCatalog(DuelRules rules, string fingerprint, RealmStage[] stages, RealmReward[] rewards)
        {
            Rules = rules;
            Fingerprint = fingerprint;
            Stages = Array.AsReadOnly(stages);
            Rewards = Array.AsReadOnly(rewards);
            byId = stages.ToDictionary(stage => stage.Id);
        }

        internal DuelRules Rules { get; }
        public string Fingerprint { get; }
        public IReadOnlyList<RealmStage> Stages { get; }
        public IReadOnlyList<RealmReward> Rewards { get; }
        public bool TryGet(int id, out RealmStage stage) => byId.TryGetValue(id, out stage);

        public static async Task<RealmCatalog> LoadAsync(DuelRules rules, CancellationToken token = default)
        {
            using var stream = typeof(RealmCatalog).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Missing embedded configuration '{ResourceName}'.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            return await LoadAsync(rules, bytes.ToArray(), token).ConfigureAwait(false);
        }

        public static async Task<RealmCatalog> LoadAsync(DuelRules rules, ReadOnlyMemory<byte> data,
            CancellationToken token = default)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var bytes = data.ToArray();
            var table = await ConfigTable<RealmChapter>.LoadAsync(bytes, new JsonSerializer(),
                RealmChapter.SchemaHash, row => row.Id, token).ConfigureAwait(false);
            if (table.Rows.Count == 0) throw new ConfigurationValidationException("RealmChapter requires at least one chapter.");

            var heroIds = rules.HeroDefinitions.Select(hero => hero.Id).ToHashSet();
            int boardSize = rules.Columns * rules.Rows;
            var stages = new List<RealmStage>(table.Rows.Count);
            var rewards = new List<RealmReward>();
            var rewardStars = new HashSet<int>();
            foreach (var row in table.Rows.OrderBy(row => row.Id))
            {
                if (row.Id <= 0 || string.IsNullOrWhiteSpace(row.Name) || string.IsNullOrWhiteSpace(row.ThemeKey) ||
                    row.OpponentLife is < 1 or > MaxRounds || row.Seed <= 0)
                    throw InvalidRow(row, "invalid identity, theme, seed or enemy life");
                if (row.RequiredStageId < 0 || (row.RequiredStageId > 0 &&
                    (row.RequiredStageId >= row.Id || !table.TryGet(row.RequiredStageId, out _))))
                    throw InvalidRow(row, "prerequisite must reference an earlier chapter");
                if (row.EnemySlots == null || row.EnemyHeroes == null || row.EnemySlots.Length == 0 ||
                    row.EnemySlots.Length != row.EnemyHeroes.Length || row.EnemySlots.Distinct().Count() != row.EnemySlots.Length ||
                    row.EnemySlots.Any(slot => (uint)slot >= boardSize) || row.EnemyHeroes.Any(hero => !heroIds.Contains(hero)))
                    throw InvalidRow(row, "invalid enemy hero or board slot");

                stages.Add(new RealmStage(row));
                if (row.RewardStars == 0 && row.RewardGold == 0 && row.RewardShards == 0) continue;
                if (row.RewardStars <= 0 || row.RewardStars > MaxRounds * table.Rows.Count || !rewardStars.Add(row.RewardStars) ||
                    row.RewardGold < 0 || row.RewardShards < 0 || (row.RewardGold == 0 && row.RewardShards == 0))
                    throw InvalidRow(row, "invalid or duplicate cumulative star reward");
                rewards.Add(new RealmReward(row.RewardStars, row.RewardGold, row.RewardShards));
            }

            var realmRules = new DuelRules(rules.Columns, rules.Rows, rules.MatchLife, MaxRounds, rules.FoodPerRound,
                rules.SummonCost, rules.PrepareTicks, rules.BattleTicks, rules.Heroes,
                additionalHeroes: rules.HeroDefinitions.Skip(rules.Heroes.Count).ToArray());
            return new RealmCatalog(realmRules, BuildFingerprint(bytes, realmRules), stages.ToArray(),
                rewards.OrderBy(reward => reward.Stars).ToArray());
        }

        private static string BuildFingerprint(byte[] data, DuelRules rules)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
            writer.Write(SimulationVersion);
            writer.Write(rules.Columns);
            writer.Write(rules.Rows);
            writer.Write(rules.MatchLife);
            writer.Write(rules.MaxRounds);
            writer.Write(rules.FoodPerRound);
            writer.Write(rules.SummonCost);
            writer.Write(rules.PrepareTicks);
            writer.Write(rules.BattleTicks);
            writer.Write(rules.Heroes.Count);
            writer.Write(rules.HeroDefinitions.Count);
            foreach (var hero in rules.HeroDefinitions)
            {
                writer.Write(hero.Id);
                writer.Write(hero.Health);
                writer.Write(hero.Damage);
                writer.Write(hero.Range);
                writer.Write(hero.SkillBonus);
            }
            writer.Write(data);
            writer.Flush();
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(bytes.ToArray()));
        }

        private static ConfigurationValidationException InvalidRow(RealmChapter row, string detail) =>
            new ConfigurationValidationException($"RealmChapter ID {row.Id}: {detail}.");
    }
}

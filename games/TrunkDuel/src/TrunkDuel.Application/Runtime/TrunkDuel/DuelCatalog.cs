using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Application.Configuration;
using TrunkDuel.Application.HeroCollection;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    public static class DuelCatalog
    {
        private const string ResourceName = "TrunkDuel.TrunkDuel.Rules.json";

        public static async Task<DuelRules> LoadAsync(CancellationToken token = default)
        {
            using var stream = typeof(DuelCatalog).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Missing embedded configuration '{ResourceName}'.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            return await LoadAsync(bytes.ToArray(), token).ConfigureAwait(false);
        }

        public static Task<DuelRules> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken token = default) =>
            LoadAsync(data, null, token);

        public static async Task<DuelRules> LoadAsync(ReadOnlyMemory<byte> data, HeroCollectionCatalog heroCollection,
            CancellationToken token)
        {
            var table = await ConfigTable<Configuration.TrunkDuel>.LoadAsync(data.ToArray(), new JsonSerializer(),
                Configuration.TrunkDuel.SchemaHash, row => row.Id, token).ConfigureAwait(false);
            if (!table.TryGet(1, out var row))
                throw new ConfigurationValidationException("TrunkDuel requires the default rules with ID 1.");

            int count = row.HeroIds?.Length ?? 0;
            if (count == 0 || row.HeroNames?.Length != count || row.HeroHealth?.Length != count ||
                row.HeroDamage?.Length != count || row.HeroRange?.Length != count || row.HeroSkillBonus?.Length != count)
                throw new ConfigurationValidationException($"TrunkDuel ID {row.Id}: hero columns must share a nonzero length.");

            int blessingCount = row.BlessingIds?.Length ?? 0;
            if (row.BlessingNames?.Length != blessingCount || row.BlessingHealth?.Length != blessingCount ||
                row.BlessingDamage?.Length != blessingCount)
                throw new ConfigurationValidationException($"TrunkDuel ID {row.Id}: blessing columns must share a length.");

            var heroes = new DuelHero[count];
            var blessings = new DuelBlessing[blessingCount];
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    heroes[i] = new DuelHero(row.HeroIds[i], row.HeroNames[i], row.HeroHealth[i],
                        row.HeroDamage[i], row.HeroRange[i], row.HeroSkillBonus[i]);
                }
                for (int i = 0; i < blessings.Length; ++i)
                {
                    blessings[i] = new DuelBlessing(row.BlessingIds[i], row.BlessingNames[i],
                        row.BlessingHealth[i], row.BlessingDamage[i]);
                }
                return new DuelRules(row.Columns, row.Rows, row.MatchLife, row.MaxRounds, row.FoodPerRound,
                    row.SummonCost, row.PrepareTicks, row.BattleTicks, heroes, row.BlessingRound, blessings,
                    HeroCollectionCatalog.CompatibleWith(heroes, heroCollection));
            }
            catch (ArgumentException error)
            {
                throw new ConfigurationValidationException($"TrunkDuel ID {row.Id}: {error.Message}");
            }
        }
    }
}

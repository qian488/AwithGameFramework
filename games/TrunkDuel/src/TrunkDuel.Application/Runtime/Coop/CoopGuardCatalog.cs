using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Foundation.DataPersistence;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Coop
{
    public sealed class CoopGuardCatalog
    {
        private readonly Dictionary<string, CoopGuardStage> stages;
        private CoopGuardCatalog(Dictionary<string, CoopGuardStage> stages) => this.stages = stages;

        public bool TryGet(string id, out CoopGuardStage stage) =>
            stages.TryGetValue(id ?? "lantern-watch", out stage);

        public static async Task<CoopGuardCatalog> LoadAsync(DuelRules rules, CancellationToken token = default)
        {
            using var stream = typeof(CoopGuardCatalog).Assembly.GetManifestResourceStream("TrunkDuel.CoopGuard.json")
                ?? throw new InvalidDataException("Missing co-op guard configuration.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, 81920, token).ConfigureAwait(false);
            var rows = await new JsonSerializer().DeserializeAsync<StageRow[]>(bytes.ToArray()).ConfigureAwait(false);
            var stages = new Dictionary<string, CoopGuardStage>(StringComparer.Ordinal);
            foreach (var row in rows)
                stages.Add(row.Id, new CoopGuardStage(row.Id, row.EnemySlots, rules));
            if (!stages.ContainsKey("lantern-watch")) throw new InvalidDataException("Missing the default co-op stage.");
            return new CoopGuardCatalog(stages);
        }

        private sealed class StageRow
        {
            public string Id { get; set; }
            public int[][] EnemySlots { get; set; }
        }
    }
}

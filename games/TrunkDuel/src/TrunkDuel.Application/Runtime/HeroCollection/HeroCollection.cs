using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.HeroCollection
{
    public sealed class HeroCollectionState
    {
        public HeroCollectionState(IReadOnlyList<int> ownedHeroIds, IReadOnlyList<IReadOnlyList<int>> plans,
            int activePlanIndex, bool trialCleared, bool coopCleared)
        {
            OwnedHeroIds = Array.AsReadOnly(ownedHeroIds.ToArray());
            Plans = Array.AsReadOnly(plans.Select(plan => (IReadOnlyList<int>)Array.AsReadOnly(plan.ToArray())).ToArray());
            ActivePlanIndex = activePlanIndex;
            TrialCleared = trialCleared;
            CoopCleared = coopCleared;
        }

        public IReadOnlyList<int> OwnedHeroIds { get; }
        public IReadOnlyList<IReadOnlyList<int>> Plans { get; }
        public int ActivePlanIndex { get; }
        public bool TrialCleared { get; }
        public bool CoopCleared { get; }
        [JsonIgnore] public IReadOnlyList<int> ActiveHeroIds => Plans[ActivePlanIndex];
    }

    public sealed class HeroUnlockDefinition
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int Health { get; set; }
        public int Damage { get; set; }
        public int Range { get; set; }
        public int SkillBonus { get; set; }
        public int TrialId { get; set; }
        public bool CoopClear { get; set; }
        public int ShardCost { get; set; }

        internal DuelHero ToHero() => new DuelHero(Id, Name, Health, Damage, Range, SkillBonus);
    }

    public sealed class HeroCollectionCatalog
    {
        private static readonly Lazy<HeroCollectionCatalog> EmbeddedCatalog =
            new Lazy<HeroCollectionCatalog>(ReadEmbedded);
        private readonly HeroUnlockDefinition[] rows;

        public const int PlanCount = 2;

        private HeroCollectionCatalog(HeroUnlockDefinition[] rows) => this.rows = rows;

        internal static HeroCollectionCatalog Embedded => EmbeddedCatalog.Value;

        public bool TryGet(DuelRules rules, int heroId, out HeroUnlockDefinition definition)
        {
            var row = rows.FirstOrDefault(candidate => candidate.Id == heroId);
            if (row == null || !rules.HeroDefinitions.Any(hero => hero.Id == heroId) ||
                rules.Heroes.Any(hero => hero.Id == heroId))
            {
                definition = null;
                return false;
            }
            definition = new HeroUnlockDefinition
            {
                Id = row.Id, Name = row.Name, Health = row.Health, Damage = row.Damage, Range = row.Range,
                SkillBonus = row.SkillBonus, TrialId = row.TrialId, CoopClear = row.CoopClear, ShardCost = row.ShardCost
            };
            return true;
        }

        internal static DuelHero[] CompatibleWith(IReadOnlyList<DuelHero> heroes, HeroCollectionCatalog catalog) =>
            heroes.Select(hero => hero.Id).ToHashSet().SetEquals(new[] { 1, 2, 3 })
                ? (catalog ?? Embedded).rows.Select(row => row.ToHero()).ToArray() : Array.Empty<DuelHero>();

        private static HeroCollectionCatalog ReadEmbedded()
        {
            using var stream = typeof(HeroCollectionCatalog).Assembly.GetManifestResourceStream("TrunkDuel.HeroCollection.json")
                ?? throw new InvalidDataException("Missing hero collection configuration.");
            using var reader = new StreamReader(stream);
            return Load(reader.ReadToEnd());
        }

        public static HeroCollectionCatalog Load(string json)
        {
            var rows = JsonConvert.DeserializeObject<HeroUnlockDefinition[]>(json);
            if (rows == null || rows.Length != 3 || rows.Any(row => row == null || row.TrialId < 0 || row.ShardCost < 0 ||
                (row.TrialId > 0 ? 1 : 0) + (row.CoopClear ? 1 : 0) + (row.ShardCost > 0 ? 1 : 0) != 1) ||
                rows.Select(row => row.Id).Distinct().Count() != rows.Length)
                throw new InvalidDataException("Invalid hero collection configuration.");
            foreach (var row in rows) row.ToHero();
            return new HeroCollectionCatalog(rows);
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.HeroCollection;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelProfileStore
    {
        public Task<DuelProfile> SaveFormationAsync(string name, int plan, int[] heroIds,
            CancellationToken token = default)
        {
            ValidatePlanIndex(plan);
            if (heroIds == null || heroIds.Length != candidateIds.Length || heroIds.Distinct().Count() != heroIds.Length)
                throw new ArgumentException("Choose one distinct owned hero per formation slot.", nameof(heroIds));
            var formation = (int[])heroIds.Clone();
            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (formation.Any(id => !save.Collection.OwnedHeroIds.Contains(id)))
                    throw new InvalidOperationException("A formation can only use owned heroes.");
                if (!save.Collection.Plans[plan].SequenceEqual(formation))
                {
                    save.Collection.Plans[plan] = formation;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);
        }

        public Task<DuelProfile> ActivateFormationAsync(string name, int plan, CancellationToken token = default)
        {
            ValidatePlanIndex(plan);
            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (save.Collection.ActivePlanIndex != plan)
                {
                    save.Collection.ActivePlanIndex = plan;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);
        }

        public Task<DuelProfile> RecordCollectionTrialAsync(string name, int trialId, int stars,
            CancellationToken token = default)
        {
            if (trialId <= 0 || stars is < 1 or > 3) throw new ArgumentException("A successful trial result is required.");
            bool eligibleTrial = rules.HeroDefinitions.Any(hero =>
                HeroCollectionCatalog.Embedded.TryGet(rules, hero.Id, out var unlock) && unlock.TrialId == trialId);
            if (!eligibleTrial) return GetAsync(name, token);
            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (!save.Collection.TrialCleared)
                {
                    save.Collection.TrialCleared = true;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return Snapshot(key, save);
            }, token);
        }

        public Task<DuelProfile> UnlockHeroAsync(string name, int heroId, bool coopCleared = false,
            CancellationToken token = default)
        {
            if (!HeroCollectionCatalog.Embedded.TryGet(rules, heroId, out var unlock))
                throw new ArgumentException("Unknown collectible hero.", nameof(heroId));
            return WithProfileAsync(name, async (key, save, store) =>
            {
                if (save.Collection.OwnedHeroIds.Contains(heroId)) return Snapshot(key, save);
                if (unlock.TrialId > 0 && !save.Collection.TrialCleared)
                    throw new InvalidOperationException("Clear Lantern Gate with this profile to unlock this hero.");
                if (unlock.CoopClear && !coopCleared)
                    throw new InvalidOperationException("Complete a cooperative guard run with this profile to unlock this hero.");
                if (save.Shards < unlock.ShardCost)
                    throw new InvalidOperationException("Insufficient shards.");

                save.Shards -= unlock.ShardCost;
                save.Collection.CoopCleared |= coopCleared;
                save.Collection.OwnedHeroIds = save.Collection.OwnedHeroIds.Append(heroId).ToArray();
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return Snapshot(key, save);
            }, token);
        }

        private async Task<byte[]> MigrateCollectionAsync(byte[] data, CancellationToken token)
        {
            var save = await Serializer.DeserializeAsync<ProfileSave>(data).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Validate(save);
            save.Collection = CreateCollection(save.Candidates);
            return await Serializer.SerializeAsync(save).ConfigureAwait(false);
        }

        private CollectionSave CreateCollection(int[] candidates) => new CollectionSave
        {
            OwnedHeroIds = (int[])candidateIds.Clone(),
            Plans = new[] { (int[])candidates.Clone(), (int[])candidates.Clone() }
        };

        private void ValidateCollection(ProfileSave save)
        {
            var collection = save.Collection;
            if (collection?.OwnedHeroIds == null || collection.Plans == null ||
                collection.Plans.Length != HeroCollectionCatalog.PlanCount ||
                collection.ActivePlanIndex < 0 || collection.ActivePlanIndex >= HeroCollectionCatalog.PlanCount)
                throw new InvalidDataException("Invalid hero collection or formation.");
            var owned = collection.OwnedHeroIds.ToHashSet();
            if (!owned.IsSupersetOf(candidateIds) || owned.Count != collection.OwnedHeroIds.Length ||
                owned.Any(id => !rules.HeroDefinitions.Any(hero => hero.Id == id)) ||
                save.Levels.Keys.Any(id => !owned.Contains(id)) ||
                collection.Plans.Any(plan => plan == null || plan.Length != candidateIds.Length ||
                    plan.Distinct().Count() != plan.Length || plan.Any(id => !owned.Contains(id))))
                throw new InvalidDataException("Invalid hero collection or formation.");
        }

        private static HeroCollectionState CaptureCollection(CollectionSave collection) => new HeroCollectionState(
            collection.OwnedHeroIds, collection.Plans, collection.ActivePlanIndex, collection.TrialCleared, collection.CoopCleared);

        private static void ValidatePlanIndex(int plan)
        {
            if ((uint)plan >= HeroCollectionCatalog.PlanCount) throw new ArgumentOutOfRangeException(nameof(plan));
        }

        private sealed class CollectionSave
        {
            public int[] OwnedHeroIds { get; set; }
            public int[][] Plans { get; set; }
            public int ActivePlanIndex { get; set; }
            public bool TrialCleared { get; set; }
            public bool CoopCleared { get; set; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Realm;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelProfileStore
    {
        public Task<RealmOverview> RealmAsync(string name, RealmCatalog catalog, CancellationToken token = default) =>
            WithProfileAsync(name, (_, save, _) => Task.FromResult(BuildRealm(catalog, save)), token,
                persistNormalization: false);

        public Task<RealmOverview> SaveRealmFormationAsync(string name, RealmCatalog catalog, int[] formation,
            CancellationToken token = default)
        {
            if (!HasThreeDifferentHeroes(formation)) throw new ArgumentException("Select three distinct realm heroes.", nameof(formation));
            var selection = (int[])formation.Clone();
            return WithProfileAsync(name, async (_, save, store) =>
            {
                if (!selection.All(save.Collection.OwnedHeroIds.Contains))
                    throw new InvalidOperationException("Unlock all three realm heroes before saving the formation.");
                if (!selection.SequenceEqual(RealmFormation(save)))
                {
                    EnsureRealm(save).Formation = selection;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return BuildRealm(catalog, save);
            }, token);
        }

        public Task<RealmAttempt> StartRealmAsync(string name, RealmCatalog catalog, int stageId, string fingerprint,
            CancellationToken token = default)
        {
            if (!catalog.TryGet(stageId, out var stage)) throw new ArgumentException("Unknown realm chapter.", nameof(stageId));
            if (!string.Equals(catalog.Fingerprint, fingerprint, StringComparison.Ordinal))
                throw new InvalidOperationException("The realm configuration changed. Reload the client before starting a run.");
            return WithProfileAsync(name, async (_, save, store) =>
            {
                if (!RealmUnlocked(save.Realm, stage)) throw new InvalidOperationException("Clear the previous chapter to unlock this one.");
                var realm = EnsureRealm(save);
                realm.Attempt = new RealmAttempt
                {
                    Id = Guid.NewGuid(), StageId = stageId, Formation = (int[])realm.Formation.Clone(), Fingerprint = fingerprint
                };
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return realm.Attempt;
            }, token);
        }

        public Task<RealmSettlement> SettleRealmAsync(string name, RealmCatalog catalog, Guid attemptId,
            IReadOnlyList<RealmCommand> commands, CancellationToken token = default)
        {
            if (attemptId == Guid.Empty) throw new ArgumentException("A realm attempt ID is required.", nameof(attemptId));
            if (commands == null || commands.Count > RealmRun.MaxCommands)
                throw new ArgumentException("Invalid realm command recording.", nameof(commands));
            var recording = commands.ToArray();
            return WithProfileAsync(name, async (_, save, store) =>
            {
                var realm = save.Realm;
                if (realm?.LastResult?.Id == attemptId) return BuildRealmSettlement(catalog, save, realm.LastResult);
                var attempt = realm?.Attempt;
                if (attempt == null || attempt.Id != attemptId)
                    throw new InvalidOperationException("This realm attempt is no longer current.");
                if (!string.Equals(catalog.Fingerprint, attempt.Fingerprint, StringComparison.Ordinal))
                    throw new InvalidOperationException("The realm configuration changed. Start a new run.");
                var result = RealmRun.Verify(catalog, attempt.StageId, attempt.Formation, recording);
                if (result.Stars > BestRealmStars(realm, attempt.StageId)) realm.BestStars[attempt.StageId] = result.Stars;
                realm.LastResult = new RealmSavedResult { Id = attemptId, Round = result.Round, Stars = result.Stars };
                realm.Attempt = null;
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return BuildRealmSettlement(catalog, save, realm.LastResult);
            }, token);
        }

        public Task<RealmOverview> ClaimRealmRewardAsync(string name, RealmCatalog catalog, int stars,
            CancellationToken token = default)
        {
            var reward = catalog.Rewards.SingleOrDefault(item => item.Stars == stars)
                ?? throw new ArgumentException("Unknown realm reward.", nameof(stars));
            return WithProfileAsync(name, async (_, save, store) =>
            {
                var realm = save.Realm;
                if (realm?.ClaimedRewards.Contains(stars) == true) return BuildRealm(catalog, save);
                if (TotalRealmStars(catalog, realm) < stars)
                    throw new InvalidOperationException("Earn more realm stars before claiming this reward.");
                save.Gold = checked(save.Gold + reward.Gold);
                save.Shards = checked(save.Shards + reward.Shards);
                realm.ClaimedRewards.Add(stars);
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return BuildRealm(catalog, save);
            }, token);
        }

        private RealmSave EnsureRealm(ProfileSave save) => save.Realm ??= new RealmSave { Formation = (int[])candidateIds.Clone() };

        private int[] RealmFormation(ProfileSave save) => save.Realm?.Formation ?? candidateIds;

        private static bool HasThreeDifferentHeroes(int[] formation) => formation?.Length == 3 && formation.Distinct().Count() == 3;

        private static int BestRealmStars(RealmSave realm, int id) =>
            realm != null && realm.BestStars.TryGetValue(id, out int stars) ? stars : 0;

        private static bool RealmUnlocked(RealmSave realm, RealmStage stage) =>
            stage.RequiredStageId == 0 || BestRealmStars(realm, stage.RequiredStageId) > 0;

        private static int TotalRealmStars(RealmCatalog catalog, RealmSave realm) =>
            catalog.Stages.Sum(stage => BestRealmStars(realm, stage.Id));

        private RealmOverview BuildRealm(RealmCatalog catalog, ProfileSave save)
        {
            var realm = save.Realm;
            return new RealmOverview
            {
                Formation = (int[])RealmFormation(save).Clone(), Gold = save.Gold, Shards = save.Shards,
                TotalStars = TotalRealmStars(catalog, realm),
                Stages = catalog.Stages.Select(stage => new RealmStageProgress
                {
                    Id = stage.Id, Name = stage.Name, ThemeKey = stage.ThemeKey,
                    BestStars = BestRealmStars(realm, stage.Id), Unlocked = RealmUnlocked(realm, stage)
                }).ToArray(),
                Rewards = catalog.Rewards.Select(reward => new RealmRewardProgress
                {
                    Stars = reward.Stars, Gold = reward.Gold, Shards = reward.Shards,
                    Claimed = realm?.ClaimedRewards.Contains(reward.Stars) == true
                }).ToArray()
            };
        }

        private RealmSettlement BuildRealmSettlement(RealmCatalog catalog, ProfileSave save, RealmSavedResult result) =>
            new RealmSettlement { Round = result.Round, Stars = result.Stars, Overview = BuildRealm(catalog, save) };

        private async Task<byte[]> MigrateRealmAsync(byte[] data, CancellationToken token)
        {
            var save = await Serializer.DeserializeAsync<ProfileSave>(data).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Validate(save);
            ValidateCollection(save);
            ValidateActivityRewards(save);
            save.Realm = null;
            return await Serializer.SerializeAsync(save).ConfigureAwait(false);
        }

        private static void ValidateRealm(ProfileSave save)
        {
            var realm = save.Realm;
            if (realm == null) return;
            if (!HasThreeDifferentHeroes(realm.Formation) || !realm.Formation.All(save.Collection.OwnedHeroIds.Contains) ||
                realm.BestStars == null || realm.BestStars.Any(pair => pair.Key <= 0 || pair.Value is < 1 or > 3) ||
                realm.ClaimedRewards == null || realm.ClaimedRewards.Any(stars => stars <= 0) ||
                (realm.LastResult is { } result && (result.Id == Guid.Empty || result.Round is < 1 or > 3 ||
                    result.Stars is < 0 or > 3 || (result.Stars != 0 && result.Stars != 4 - result.Round))) ||
                (realm.Attempt is { } attempt && (attempt.Id == Guid.Empty || attempt.StageId <= 0 ||
                    string.IsNullOrEmpty(attempt.Fingerprint) || !HasThreeDifferentHeroes(attempt.Formation) ||
                    !attempt.Formation.All(save.Collection.OwnedHeroIds.Contains))))
                throw new InvalidDataException("Invalid Alien Realm profile data.");
        }

        private sealed class RealmSave
        {
            public int[] Formation { get; set; }
            public Dictionary<int, int> BestStars { get; set; } = new Dictionary<int, int>();
            public HashSet<int> ClaimedRewards { get; set; } = new HashSet<int>();
            public RealmAttempt Attempt { get; set; }
            public RealmSavedResult LastResult { get; set; }
        }

        private sealed class RealmSavedResult
        {
            public Guid Id { get; set; }
            public int Round { get; set; }
            public int Stars { get; set; }
        }
    }
}

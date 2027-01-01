using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Activities;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelProfileStore
    {
        public Task<DuelActivityOverview> ActivitiesAsync(string name, DuelActivityCatalog catalog,
            DateTimeOffset? coopFirstClear, CancellationToken token = default) =>
            WithProfileAsync(name, (_, save, _) => Task.FromResult(BuildActivities(catalog, save, coopFirstClear, clock())),
                token, persistNormalization: false);

        public Task<DuelActivityOverview> ClaimActivityRewardAsync(string name, DuelActivityCatalog catalog,
            DateTimeOffset? coopFirstClear, string activityId, string periodKey, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(activityId) || activityId.Length > 32 ||
                string.IsNullOrWhiteSpace(periodKey) || periodKey.Length > 43)
                throw new ArgumentException("An activity and its period key are required.");

            return WithProfileAsync(name, async (_, save, store) =>
            {
                var now = clock();
                var view = BuildActivities(catalog, save, coopFirstClear, now);
                var activity = view.Activities.SingleOrDefault(item => item.Id == activityId)
                    ?? throw new ArgumentException("Unknown activity.", nameof(activityId));
                if (activity.PeriodKey != periodKey)
                    throw new InvalidOperationException("The activity period changed. Refresh the activities before claiming.");
                if (activity.Claimed) return view;
                if (!activity.CanClaim) throw new InvalidOperationException("The activity reward is not available.");

                save.Gold = checked(save.Gold + activity.RewardGold);
                save.Shards = checked(save.Shards + activity.RewardShards);
                save.ClaimedActivityRewards.Add(activity.PeriodKey);
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return BuildActivities(catalog, save, coopFirstClear, now);
            }, token, persistNormalization: false);
        }

        private static DuelActivityOverview BuildActivities(DuelActivityCatalog catalog, ProfileSave save,
            DateTimeOffset? coopFirstClear, DateTimeOffset now)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var competitiveMatches = save.Receipts.Values.Where(receipt => receipt.Competitive != null && receipt.CompletedAt.HasValue)
                .Select(receipt => receipt.CompletedAt.Value).ToArray();
            return catalog.BuildView(now, competitiveMatches, coopFirstClear, save.ClaimedActivityRewards, save.Gold, save.Shards);
        }

        private static async Task<byte[]> MigrateActivityRewardsAsync(byte[] data, CancellationToken token)
        {
            var save = await Serializer.DeserializeAsync<ProfileSave>(data).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (save == null) throw new InvalidDataException("Missing version 4 M001 profile.");
            save.ClaimedActivityRewards = new HashSet<string>(StringComparer.Ordinal);
            return await Serializer.SerializeAsync(save).ConfigureAwait(false);
        }

        private static void ValidateActivityRewards(ProfileSave save)
        {
            if (save.ClaimedActivityRewards == null || save.ClaimedActivityRewards.Any(key =>
                string.IsNullOrEmpty(key) || key.Length > 43))
                throw new InvalidDataException("Invalid M001 activity reward receipts.");
        }
    }
}

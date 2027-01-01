using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Activities;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelOnlineClient
    {
        public Task<DuelActivityOverview> ActivitiesAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<DuelActivityOverview>("activities", new { profile }, token);

        public Task<DuelActivityOverview> ClaimActivityRewardAsync(string profile, string activityId, string periodKey,
            CancellationToken token = default) =>
            DecodeAsync<DuelActivityOverview>("activities/claim", new { profile, activityId, periodKey }, token);
    }
}

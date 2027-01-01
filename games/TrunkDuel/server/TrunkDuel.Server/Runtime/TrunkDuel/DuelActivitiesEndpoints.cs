using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Activities;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed class DuelActivitiesEndpoints
    {
        private readonly DuelProfileStore profiles;
        private readonly CoopGuardProgressStore coopProgress;
        private DuelActivityCatalog catalog;

        internal DuelActivitiesEndpoints(DuelProfileStore profiles, CoopGuardProgressStore coopProgress)
        {
            this.profiles = profiles;
            this.coopProgress = coopProgress;
        }

        internal async Task LoadAsync(CancellationToken token) => catalog = await DuelActivityCatalog.LoadAsync(token);

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/activities", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ReadAsync);
            web.MapPost("/trunk-duel/activities/claim", (Func<ActivityClaimRequest, CancellationToken, Task<IResult>>)ClaimAsync);
        }

        private Task<IResult> ReadAsync(DuelProfileRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(async () =>
            {
                var progress = await coopProgress.LoadAsync(request.Profile, token);
                return await profiles.ActivitiesAsync(request.Profile, catalog, progress.FirstClearedAt, token);
            });

        private Task<IResult> ClaimAsync(ActivityClaimRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(async () =>
            {
                var progress = await coopProgress.LoadAsync(request.Profile, token);
                return await profiles.ClaimActivityRewardAsync(request.Profile, catalog, progress.FirstClearedAt,
                    request.ActivityId, request.PeriodKey, token);
            });

        private sealed record ActivityClaimRequest(string Profile, string ActivityId, string PeriodKey);
    }
}

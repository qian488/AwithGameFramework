using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Test.Application.Activities;
using Test.Application.Coop;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private DuelActivityCatalog activities;
        private CoopGuardProgressStore activityCoopProgress;

        private async Task LoadActivitiesAsync(CancellationToken token)
        {
            activities = await DuelActivityCatalog.LoadAsync(token);
            activityCoopProgress = new CoopGuardProgressStore(profileDirectory);
        }

        private void MapActivities()
        {
            web.MapPost("/trunk-duel/activities", (Func<ProfileRequest, CancellationToken, Task<IResult>>)ReadActivitiesAsync);
            web.MapPost("/trunk-duel/activities/claim", (Func<ActivityClaimRequest, CancellationToken, Task<IResult>>)ClaimActivityRewardAsync);
        }

        private Task<IResult> ReadActivitiesAsync(ProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(async () =>
            {
                var progress = await activityCoopProgress.LoadAsync(request.Profile, token);
                return await profiles.ActivitiesAsync(request.Profile, activities, progress.FirstClearedAt, token);
            });

        private Task<IResult> ClaimActivityRewardAsync(ActivityClaimRequest request, CancellationToken token) =>
            ProfileOperationAsync(async () =>
            {
                var progress = await activityCoopProgress.LoadAsync(request.Profile, token);
                return await profiles.ClaimActivityRewardAsync(request.Profile, activities, progress.FirstClearedAt,
                    request.ActivityId, request.PeriodKey, token);
            });

        private sealed record ActivityClaimRequest(string Profile, string ActivityId, string PeriodKey);
    }
}

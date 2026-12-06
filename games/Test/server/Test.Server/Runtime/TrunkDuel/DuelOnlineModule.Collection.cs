using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Test.Application.Coop;
using Test.Application.TrunkDuel;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private void MapHeroCollection()
        {
            web.MapPost("/trunk-duel/collection/formation", (Func<FormationRequest, CancellationToken, Task<IResult>>)
                SaveFormationAsync);
            web.MapPost("/trunk-duel/collection/activate", (Func<FormationRequest, CancellationToken, Task<IResult>>)
                ActivateFormationAsync);
            web.MapPost("/trunk-duel/collection/trial", (Func<TrialResultRequest, CancellationToken, Task<IResult>>)
                RecordCollectionTrialAsync);
            web.MapPost("/trunk-duel/collection/unlock", (Func<HeroUnlockRequest, CancellationToken, Task<IResult>>)
                UnlockCollectedHeroAsync);
        }

        private Task<IResult> SaveFormationAsync(FormationRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.SaveFormationAsync(request.Profile, request.Plan, request.HeroIds, token));

        private Task<IResult> ActivateFormationAsync(FormationRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.ActivateFormationAsync(request.Profile, request.Plan, token));

        private Task<IResult> RecordCollectionTrialAsync(TrialResultRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.RecordCollectionTrialAsync(request.Profile, request.TrialId, request.Stars, token));

        private Task<IResult> UnlockCollectedHeroAsync(HeroUnlockRequest request, CancellationToken token) =>
            ProfileOperationAsync(async () =>
            {
                if (!DuelProfileStore.IsValidName(request.Profile)) throw new ArgumentException("Invalid profile name.");
                var coopProgress = await new CoopGuardProgressStore(profileDirectory).LoadAsync(request.Profile, token);
                return await profiles.UnlockHeroAsync(request.Profile, request.HeroId, coopProgress.Cleared, token);
            });

        private sealed record FormationRequest(string Profile, int Plan, int[] HeroIds);
        private sealed record TrialResultRequest(string Profile, int TrialId, int Stars);
        private sealed record HeroUnlockRequest(string Profile, int HeroId);
    }
}

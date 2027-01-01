using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed class DuelCollectionEndpoints
    {
        private readonly DuelProfileStore profiles;
        private readonly CoopGuardProgressStore coopProgress;

        internal DuelCollectionEndpoints(DuelProfileStore profiles, CoopGuardProgressStore coopProgress)
        {
            this.profiles = profiles;
            this.coopProgress = coopProgress;
        }

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/collection/formation", (Func<FormationRequest, CancellationToken, Task<IResult>>)SaveFormationAsync);
            web.MapPost("/trunk-duel/collection/activate", (Func<FormationRequest, CancellationToken, Task<IResult>>)ActivateFormationAsync);
            web.MapPost("/trunk-duel/collection/trial", (Func<TrialResultRequest, CancellationToken, Task<IResult>>)RecordTrialAsync);
            web.MapPost("/trunk-duel/collection/unlock", (Func<HeroUnlockRequest, CancellationToken, Task<IResult>>)UnlockHeroAsync);
        }

        private Task<IResult> SaveFormationAsync(FormationRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.SaveFormationAsync(request.Profile, request.Plan, request.HeroIds, token));

        private Task<IResult> ActivateFormationAsync(FormationRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.ActivateFormationAsync(request.Profile, request.Plan, token));

        private Task<IResult> RecordTrialAsync(TrialResultRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.RecordCollectionTrialAsync(request.Profile, request.TrialId, request.Stars, token));

        private Task<IResult> UnlockHeroAsync(HeroUnlockRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(async () =>
            {
                if (!DuelProfileStore.IsValidName(request.Profile)) throw new ArgumentException("Invalid profile name.");
                var progress = await coopProgress.LoadAsync(request.Profile, token);
                return await profiles.UnlockHeroAsync(request.Profile, request.HeroId, progress.Cleared, token);
            });

        private sealed record FormationRequest(string Profile, int Plan, int[] HeroIds);
        private sealed record TrialResultRequest(string Profile, int TrialId, int Stars);
        private sealed record HeroUnlockRequest(string Profile, int HeroId);
    }
}

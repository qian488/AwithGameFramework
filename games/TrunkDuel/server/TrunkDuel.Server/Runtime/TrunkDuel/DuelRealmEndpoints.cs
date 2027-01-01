using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Realm;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed class DuelRealmEndpoints
    {
        internal const string SettlePath = "/trunk-duel/realm/settle";
        private readonly DuelProfileStore profiles;
        private readonly DuelRules rules;

        internal DuelRealmEndpoints(DuelProfileStore profiles, DuelRules rules)
        {
            this.profiles = profiles;
            this.rules = rules;
        }

        internal RealmCatalog Catalog { get; private set; }

        internal async Task LoadAsync(CancellationToken token) => Catalog = await RealmCatalog.LoadAsync(rules, token);

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/realm", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ReadAsync);
            web.MapPost("/trunk-duel/realm/formation", (Func<RealmFormationRequest, CancellationToken, Task<IResult>>)SaveFormationAsync);
            web.MapPost("/trunk-duel/realm/start", (Func<RealmStartRequest, CancellationToken, Task<IResult>>)StartAsync);
            web.MapPost(SettlePath, (Func<RealmSettleRequest, CancellationToken, Task<IResult>>)SettleAsync);
            web.MapPost("/trunk-duel/realm/claim", (Func<RealmClaimRequest, CancellationToken, Task<IResult>>)ClaimAsync);
        }

        private Task<IResult> ReadAsync(DuelProfileRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.RealmAsync(request.Profile, Catalog, token));

        private Task<IResult> SaveFormationAsync(RealmFormationRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.SaveRealmFormationAsync(request.Profile, Catalog, request.Formation, token));

        private Task<IResult> StartAsync(RealmStartRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.StartRealmAsync(request.Profile, Catalog, request.StageId, request.Fingerprint, token));

        private Task<IResult> SettleAsync(RealmSettleRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.SettleRealmAsync(request.Profile, Catalog, request.Id, request.Commands, token));

        private Task<IResult> ClaimAsync(RealmClaimRequest request, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(() => profiles.ClaimRealmRewardAsync(request.Profile, Catalog, request.Stars, token));

        private sealed record RealmFormationRequest(string Profile, int[] Formation);
        private sealed record RealmStartRequest(string Profile, int StageId, string Fingerprint);
        private sealed record RealmSettleRequest(string Profile, Guid Id, RealmCommand[] Commands);
        private sealed record RealmClaimRequest(string Profile, int Stars);
    }
}

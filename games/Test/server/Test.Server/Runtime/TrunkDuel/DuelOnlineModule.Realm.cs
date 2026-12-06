using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Test.Application.Realm;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private const string RealmSettlePath = "/trunk-duel/realm/settle";
        private RealmCatalog realmCatalog;

        private async Task LoadRealmAsync(CancellationToken token) => realmCatalog = await RealmCatalog.LoadAsync(rules, token);

        private void MapRealm()
        {
            web.MapPost("/trunk-duel/realm", (Func<ProfileRequest, CancellationToken, Task<IResult>>)ReadRealmAsync);
            web.MapPost("/trunk-duel/realm/formation", (Func<RealmFormationRequest, CancellationToken, Task<IResult>>)SaveRealmFormationAsync);
            web.MapPost("/trunk-duel/realm/start", (Func<RealmStartRequest, CancellationToken, Task<IResult>>)StartRealmAsync);
            web.MapPost(RealmSettlePath, (Func<RealmSettleRequest, CancellationToken, Task<IResult>>)SettleRealmAsync);
            web.MapPost("/trunk-duel/realm/claim", (Func<RealmClaimRequest, CancellationToken, Task<IResult>>)ClaimRealmRewardAsync);
        }

        private Task<IResult> ReadRealmAsync(ProfileRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.RealmAsync(request.Profile, realmCatalog, token));

        private Task<IResult> SaveRealmFormationAsync(RealmFormationRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.SaveRealmFormationAsync(request.Profile, realmCatalog, request.Formation, token));

        private Task<IResult> StartRealmAsync(RealmStartRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.StartRealmAsync(request.Profile, realmCatalog, request.StageId, request.Fingerprint, token));

        private Task<IResult> SettleRealmAsync(RealmSettleRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.SettleRealmAsync(request.Profile, realmCatalog, request.Id, request.Commands, token));

        private Task<IResult> ClaimRealmRewardAsync(RealmClaimRequest request, CancellationToken token) =>
            ProfileOperationAsync(() => profiles.ClaimRealmRewardAsync(request.Profile, realmCatalog, request.Stars, token));

        private sealed record RealmFormationRequest(string Profile, int[] Formation);
        private sealed record RealmStartRequest(string Profile, int StageId, string Fingerprint);
        private sealed record RealmSettleRequest(string Profile, Guid Id, RealmCommand[] Commands);
        private sealed record RealmClaimRequest(string Profile, int Stars);
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.Journey;
using TrunkDuel.Application.Realm;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Server.TrunkDuel
{
    internal sealed class DuelJourneyEndpoints
    {
        private readonly DuelProfileStore profiles;
        private readonly CoopGuardProgressStore coopProgress;
        private readonly Func<RealmCatalog> realmCatalog;
        private JourneyCatalog catalog;

        internal DuelJourneyEndpoints(DuelProfileStore profiles, CoopGuardProgressStore coopProgress, Func<RealmCatalog> realmCatalog)
        {
            this.profiles = profiles;
            this.coopProgress = coopProgress;
            this.realmCatalog = realmCatalog;
        }

        internal async Task LoadAsync(CancellationToken token) => catalog = await JourneyCatalog.LoadAsync(token);

        internal void Map(WebApplication web)
        {
            web.MapPost("/trunk-duel/journey", (Func<DuelProfileRequest, CancellationToken, Task<IResult>>)ReadAsync);
            web.MapPost("/trunk-duel/journey/complete", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)CompleteChapterAsync);
            web.MapPost("/trunk-duel/journey/read", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)ReadMailAsync);
            web.MapPost("/trunk-duel/journey/claim", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)ClaimMailAsync);
        }

        private Task<IResult> ReadAsync(DuelProfileRequest request, CancellationToken token) =>
            ExecuteAsync(request.Profile, cleared => profiles.JourneyAsync(request.Profile, catalog, realmCatalog(), cleared, token), token);

        private Task<IResult> CompleteChapterAsync(JourneyChapterRequest request, CancellationToken token) =>
            ExecuteAsync(request.Profile, cleared => profiles.CompleteJourneyChapterAsync(request.Profile, catalog,
                realmCatalog(), cleared, request.ChapterId, token), token);

        private Task<IResult> ReadMailAsync(JourneyChapterRequest request, CancellationToken token) =>
            ExecuteAsync(request.Profile, cleared => profiles.ReadJourneyMailAsync(request.Profile, catalog,
                realmCatalog(), cleared, request.ChapterId, token), token);

        private Task<IResult> ClaimMailAsync(JourneyChapterRequest request, CancellationToken token) =>
            ExecuteAsync(request.Profile, cleared => profiles.ClaimJourneyMailAsync(request.Profile, catalog,
                realmCatalog(), cleared, request.ChapterId, token), token);

        private Task<IResult> ExecuteAsync(string name, Func<bool, Task<JourneyOverview>> run, CancellationToken token) =>
            DuelEndpointResults.ExecuteAsync(async () => await run((await coopProgress.LoadAsync(name, token)).Cleared));

        private sealed record JourneyChapterRequest(string Profile, int ChapterId);
    }
}

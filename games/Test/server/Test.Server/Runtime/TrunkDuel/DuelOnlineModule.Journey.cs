using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Test.Application.Journey;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private JourneyCatalog journeyCatalog;

        private async Task LoadJourneyAsync(CancellationToken token) => journeyCatalog = await JourneyCatalog.LoadAsync(token);

        private void MapJourney()
        {
            web.MapPost("/trunk-duel/journey", (Func<ProfileRequest, CancellationToken, Task<IResult>>)ReadJourneyAsync);
            web.MapPost("/trunk-duel/journey/complete", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)CompleteJourneyChapterAsync);
            web.MapPost("/trunk-duel/journey/read", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)ReadJourneyMailAsync);
            web.MapPost("/trunk-duel/journey/claim", (Func<JourneyChapterRequest, CancellationToken, Task<IResult>>)ClaimJourneyMailAsync);
        }

        private Task<IResult> ReadJourneyAsync(ProfileRequest request, CancellationToken token) =>
            JourneyOperationAsync(request.Profile, cleared => profiles.JourneyAsync(request.Profile, journeyCatalog, realmCatalog, cleared, token), token);

        private Task<IResult> CompleteJourneyChapterAsync(JourneyChapterRequest request, CancellationToken token) =>
            JourneyOperationAsync(request.Profile, cleared => profiles.CompleteJourneyChapterAsync(request.Profile, journeyCatalog,
                realmCatalog, cleared, request.ChapterId, token), token);

        private Task<IResult> ReadJourneyMailAsync(JourneyChapterRequest request, CancellationToken token) =>
            JourneyOperationAsync(request.Profile, cleared => profiles.ReadJourneyMailAsync(request.Profile, journeyCatalog,
                realmCatalog, cleared, request.ChapterId, token), token);

        private Task<IResult> ClaimJourneyMailAsync(JourneyChapterRequest request, CancellationToken token) =>
            JourneyOperationAsync(request.Profile, cleared => profiles.ClaimJourneyMailAsync(request.Profile, journeyCatalog,
                realmCatalog, cleared, request.ChapterId, token), token);

        private Task<IResult> JourneyOperationAsync(string name, Func<bool, Task<JourneyOverview>> run, CancellationToken token) =>
            ProfileOperationAsync(async () => await run((await coopProgress.LoadAsync(name, token)).Cleared));

        private sealed record JourneyChapterRequest(string Profile, int ChapterId);
    }
}

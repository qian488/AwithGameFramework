using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Journey;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelOnlineClient
    {
        public Task<JourneyOverview> JourneyAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<JourneyOverview>("journey", new { profile }, token);

        public Task<JourneyOverview> CompleteJourneyChapterAsync(string profile, int chapterId, CancellationToken token = default) =>
            DecodeAsync<JourneyOverview>("journey/complete", new { profile, chapterId }, token);

        public Task<JourneyOverview> ReadJourneyMailAsync(string profile, int chapterId, CancellationToken token = default) =>
            DecodeAsync<JourneyOverview>("journey/read", new { profile, chapterId }, token);

        public Task<JourneyOverview> ClaimJourneyMailAsync(string profile, int chapterId, CancellationToken token = default) =>
            DecodeAsync<JourneyOverview>("journey/claim", new { profile, chapterId }, token);
    }
}

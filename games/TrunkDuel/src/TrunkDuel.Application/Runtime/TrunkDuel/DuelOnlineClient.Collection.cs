using System.Threading;
using System.Threading.Tasks;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelOnlineClient
    {
        public Task<DuelProfile> SaveFormationAsync(string profile, int plan, int[] heroIds, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("collection/formation", new { profile, plan, heroIds }, token);

        public Task<DuelProfile> ActivateFormationAsync(string profile, int plan, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("collection/activate", new { profile, plan }, token);

        public Task<DuelProfile> ReportCollectionTrialAsync(string profile, int trialId, int stars, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("collection/trial", new { profile, trialId, stars }, token);

        public Task<DuelProfile> UnlockHeroAsync(string profile, int heroId, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("collection/unlock", new { profile, heroId }, token);
    }
}

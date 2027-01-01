using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Realm;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelOnlineClient
    {
        public Task<RealmOverview> RealmAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<RealmOverview>("realm", new { profile }, token);

        public Task<RealmOverview> SaveRealmFormationAsync(string profile, int[] formation, CancellationToken token = default) =>
            DecodeAsync<RealmOverview>("realm/formation", new { profile, formation }, token);

        public Task<RealmAttempt> StartRealmAsync(string profile, int stageId, string fingerprint, CancellationToken token = default) =>
            DecodeAsync<RealmAttempt>("realm/start", new { profile, stageId, fingerprint }, token);

        public Task<RealmSettlement> SettleRealmAsync(string profile, Guid id, IReadOnlyList<RealmCommand> commands,
            CancellationToken token = default) => DecodeAsync<RealmSettlement>("realm/settle", new { profile, id, commands }, token);

        public Task<RealmOverview> ClaimRealmRewardAsync(string profile, int stars, CancellationToken token = default) =>
            DecodeAsync<RealmOverview>("realm/claim", new { profile, stars }, token);
    }
}

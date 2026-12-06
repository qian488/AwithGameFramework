using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using Test.Application.Coop;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task CoopGuardReconnectResumesTheSharedWaveAndStoresBothFirstClears()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            var token = timeout.Token;
            var archive = Directory.CreateTempSubdirectory("awith-coop-loopback-");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = archive.FullName };
            var readiness = new ServerReadinessState("coop-guard-loopback");
            using var hosting = new ServerWebHosting(options);
            var beforeActivity = new DateTimeOffset(2026, 11, 30, 23, 59, 59, TimeSpan.Zero);
            var duringActivity = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
            var now = beforeActivity;
            var module = new DuelOnlineModule(options, hosting, readiness, () => now);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var host = await first.CreateCoopAsync("guard-alpha", "lantern-watch", token);
                var guest = await second.JoinCoopAsync("guard-beta", host.RoomCode, token);
                Assert.That(guest.Match.Phase, Is.EqualTo(CoopGuardPhase.Preparing));
                Assert.That(guest.Match.Seats.Count, Is.EqualTo(3));
                long firstSeq = 0;
                long secondSeq = 0;

                async Task<CoopGuardOnlineState> Send(DuelOnlineClient client, CoopGuardOnlineState state, long sequence,
                    DuelCommandKind kind, int source = -1)
                {
                    var snapshot = await client.CoopCommandAsync(state.RoomCode, state.SeatToken, sequence,
                        kind, source, token: token);
                    Assert.That(snapshot.Accepted, Is.True);
                    return snapshot;
                }

                var initial = await Send(first, host, ++firstSeq, DuelCommandKind.Summon);
                var repeated = await Send(first, host, firstSeq, DuelCommandKind.Summon);
                Assert.That(repeated.Match.Seats[0].Food, Is.EqualTo(initial.Match.Seats[0].Food));
                Assert.That(repeated.Match.Seats[0].Cells.Count(piece => piece != null), Is.EqualTo(1));
                await Send(first, host, ++firstSeq, DuelCommandKind.Sell, 0);

                async Task<CoopGuardOnlineState> PrepareAsync(int wave)
                {
                    for (int unit = 0; unit < 4; unit++)
                    {
                        await Send(first, host, ++firstSeq, DuelCommandKind.Summon);
                        await Send(second, guest, ++secondSeq, DuelCommandKind.Summon);
                    }
                    await Send(first, host, ++firstSeq, DuelCommandKind.Ready);
                    var ready = await Send(second, guest, ++secondSeq, DuelCommandKind.Ready);
                    Assert.That(ready.Match.Wave, Is.EqualTo(wave));
                    return ready;
                }

                await PrepareAsync(1);
                module.Tick(null, 1.1);
                var paused = await first.CoopStateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(paused.Paused, Is.True);
                Assert.That(paused.Match.Phase, Is.EqualTo(CoopGuardPhase.Fighting));
                module.Tick(null, .5);
                var resumed = await second.CoopStateAsync(guest.RoomCode, guest.SeatToken, token);
                Assert.That(resumed.Paused, Is.False);
                Assert.That(resumed.Sequence, Is.EqualTo(secondSeq));
                Assert.That(JsonConvert.SerializeObject(resumed.Match), Is.EqualTo(JsonConvert.SerializeObject(paused.Match)));

                async Task<CoopGuardOnlineState> FinishWaveAsync()
                {
                    for (int beat = 0; beat < 25; beat++)
                    {
                        module.Tick(null, 1d);
                        var state = await first.CoopStateAsync(host.RoomCode, host.SeatToken, token);
                        await second.CoopStateAsync(guest.RoomCode, guest.SeatToken, token);
                        if (state.Match.Phase != CoopGuardPhase.Fighting) return state;
                    }
                    throw new InvalidOperationException("The co-op wave did not finish.");
                }

                Assert.That((await FinishWaveAsync()).Match.Wave, Is.EqualTo(2));
                await PrepareAsync(2);
                var finished = await FinishWaveAsync();
                Assert.That(finished.Match.Outcome, Is.EqualTo(CoopGuardOutcome.Victory));
                var guestFinish = await second.CoopStateAsync(guest.RoomCode, guest.SeatToken, token);
                Assert.That(JsonConvert.SerializeObject(guestFinish.Match), Is.EqualTo(JsonConvert.SerializeObject(finished.Match)));
                async Task<CoopGuardProgress> WaitForFirstClearAsync(string profile)
                {
                    var progress = await first.CoopProgressAsync(profile, token);
                    for (int attempt = 0; !progress.Cleared && attempt < 100; attempt++)
                    {
                        await Task.Delay(20, token);
                        progress = await first.CoopProgressAsync(profile, token);
                    }
                    Assert.That(progress.Cleared, Is.True);
                    return progress;
                }
                var prior = await WaitForFirstClearAsync("guard-alpha");
                Assert.That(prior.FirstClearedAt, Is.EqualTo(beforeActivity));
                Assert.That((await second.CoopProgressAsync("guard-beta", token)).FirstEncounter, Is.EqualTo(prior.FirstEncounter));

                now = duringActivity;
                const string eligible = "guard-fresh";
                const string returning = "guard-beta";
                host = await first.CreateCoopAsync(eligible, "lantern-watch", token);
                guest = await second.JoinCoopAsync(returning, host.RoomCode, token);
                firstSeq = host.Sequence;
                secondSeq = guest.Sequence;
                await PrepareAsync(1);
                Assert.That((await FinishWaveAsync()).Match.Wave, Is.EqualTo(2));
                await PrepareAsync(2);
                Assert.That((await FinishWaveAsync()).Match.Outcome, Is.EqualTo(CoopGuardOutcome.Victory));
                Assert.That((await second.CoopStateAsync(guest.RoomCode, guest.SeatToken, token)).Match.Outcome,
                    Is.EqualTo(CoopGuardOutcome.Victory));

                var firstClear = await WaitForFirstClearAsync(eligible);
                Assert.That(firstClear.FirstClearedAt, Is.EqualTo(duringActivity));
                Assert.That(firstClear.FirstEncounter, Is.Not.EqualTo(prior.FirstEncounter));
                var returningClear = await second.CoopProgressAsync(returning, token);
                Assert.That((returningClear.FirstEncounter, returningClear.FirstClearedAt),
                    Is.EqualTo((prior.FirstEncounter, prior.FirstClearedAt)));
                var activity = (await first.ActivitiesAsync(eligible, token)).Activities.Single(item => item.Id == "coop-first-clear");
                var returningActivity = (await second.ActivitiesAsync(returning, token)).Activities.Single(item => item.Id == activity.Id);
                Assert.That((activity.Progress, activity.CanClaim), Is.EqualTo((1, true)));
                Assert.That((returningActivity.Progress, returningActivity.CanClaim), Is.EqualTo((0, false)));
                var blockedReward = Assert.ThrowsAsync<DuelOnlineException>(() =>
                    second.ClaimActivityRewardAsync(returning, activity.Id, activity.PeriodKey, token));
                Assert.That(blockedReward.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                var rewards = await Task.WhenAll(first.ClaimActivityRewardAsync(eligible, activity.Id, activity.PeriodKey, token),
                    second.ClaimActivityRewardAsync(eligible.ToUpperInvariant(), activity.Id, activity.PeriodKey, token));
                Assert.That(rewards.Select(reward => reward.Shards), Is.All.EqualTo(2));
                Assert.That(rewards.Select(reward => reward.Activities.Single(item => item.Id == activity.Id).Claimed), Is.All.True);
                Assert.That((await second.ProfileAsync("guard-beta", token)).Shards, Is.Zero);
                var interrupted = await first.CreateCoopAsync("guard-gamma", "ember-crossing", token);
                await second.JoinCoopAsync("guard-delta", interrupted.RoomCode, token);
                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness, () => now);
                await module.StartAsync(null, token);
                Assert.That((await first.CoopProgressAsync("guard-alpha", token)).FirstEncounter, Is.EqualTo(prior.FirstEncounter));
                Assert.That((await second.CoopProgressAsync(returning, token)).FirstEncounter, Is.EqualTo(prior.FirstEncounter));
                Assert.That((await first.CoopProgressAsync(eligible, token)).FirstEncounter, Is.EqualTo(firstClear.FirstEncounter));
                var retriedReward = await first.ClaimActivityRewardAsync(eligible, activity.Id, activity.PeriodKey, token);
                Assert.That(retriedReward.Shards, Is.EqualTo(2));
                var missing = Assert.ThrowsAsync<DuelOnlineException>(() =>
                    first.CoopStateAsync(interrupted.RoomCode, interrupted.SeatToken, token));
                Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var retry = await first.CreateCoopAsync("guard-gamma", "ember-crossing", token);
                var retryGuest = await second.JoinCoopAsync("guard-delta", retry.RoomCode, token);
                Assert.That(retryGuest.Match.Stage, Is.EqualTo("ember-crossing"));
                var expired = retryGuest;
                while (expired.Match.Phase == CoopGuardPhase.Preparing)
                {
                    module.Tick(null, 1d);
                    await first.CoopStateAsync(retry.RoomCode, retry.SeatToken, token);
                    expired = await second.CoopStateAsync(retryGuest.RoomCode, retryGuest.SeatToken, token);
                }
                Assert.That(expired.Match.Outcome, Is.EqualTo(CoopGuardOutcome.Defeat));
                Assert.That((await first.CoopProgressAsync("guard-gamma", token)).Cleared, Is.False);
                Assert.That((await second.CoopProgressAsync("guard-delta", token)).Cleared, Is.False);
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                archive.Delete(true);
            }
        }
    }
}

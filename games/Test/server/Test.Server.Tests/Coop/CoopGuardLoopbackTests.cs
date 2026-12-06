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
            var module = new DuelOnlineModule(options, hosting, readiness);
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
                var progress = await first.CoopProgressAsync("guard-alpha", token);
                for (int attempt = 0; !progress.Cleared && attempt < 100; attempt++)
                {
                    await Task.Delay(20, token);
                    progress = await first.CoopProgressAsync("guard-alpha", token);
                }
                Assert.That(progress.Cleared, Is.True);
                Assert.That((await second.CoopProgressAsync("guard-beta", token)).FirstEncounter, Is.EqualTo(progress.FirstEncounter));
                var interrupted = await first.CreateCoopAsync("guard-gamma", "ember-crossing", token);
                await second.JoinCoopAsync("guard-delta", interrupted.RoomCode, token);
                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness);
                await module.StartAsync(null, token);
                Assert.That((await first.CoopProgressAsync("guard-alpha", token)).FirstEncounter, Is.EqualTo(progress.FirstEncounter));
                Assert.That((await second.CoopProgressAsync("guard-beta", token)).FirstEncounter, Is.EqualTo(progress.FirstEncounter));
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

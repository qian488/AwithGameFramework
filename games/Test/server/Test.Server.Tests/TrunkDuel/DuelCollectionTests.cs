using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Coop;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task DuelCollectionHttpUsesProfileWalletAndLocksRoomFormationAtEntry()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-collection-").FullName;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-collection-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                const string name = "collector";
                var initial = await first.ProfileAsync(name, token);
                Assert.That(initial.Collection.ActiveHeroIds, Is.EqualTo(new[] { 1, 2, 3 }));
                var locked = Assert.ThrowsAsync<DuelOnlineException>(() => first.UnlockHeroAsync(name, 5, token));
                Assert.That(locked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                await first.ReportCollectionTrialAsync(name, 1, 1, token);
                Assert.That((await first.UnlockHeroAsync(name, 4, token)).Collection.OwnedHeroIds, Does.Contain(4));
                var coop = new CoopGuardProgressStore(directory);
                await coop.RecordAsync(name, "partner", Guid.NewGuid(), DateTimeOffset.UtcNow, token);
                Assert.That((await first.UnlockHeroAsync(name, 5, token)).Collection.OwnedHeroIds, Does.Contain(5));

                var store = new DuelProfileStore(directory, await DuelCatalog.LoadAsync(token));
                await store.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Win, token);
                await store.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Win, token);
                Assert.That((await first.UnlockHeroAsync(name, 6, token)).Shards, Is.Zero);
                Assert.That((await first.UnlockHeroAsync(name, 6, token)).Shards, Is.Zero);

                await first.SaveFormationAsync(name, 1, new[] { 4, 5, 6 }, token);
                await first.ActivateFormationAsync(name, 1, token);
                var host = await first.CreateAsync(name, token);
                await first.ActivateFormationAsync(name, 0, token);
                await second.JoinAsync(host.RoomCode, token);
                var summon = await first.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
                Assert.That(summon.Match.Seats[0].Cells[0].HeroId, Is.InRange(4, 6));

                var replacement = await first.CreateAsync(name, token);
                await second.JoinAsync(replacement.RoomCode, token);
                var next = await first.CommandAsync(replacement.RoomCode, replacement.SeatToken, 1, "summon", token: token);
                Assert.That(next.Match.Seats[0].Cells[0].HeroId, Is.InRange(1, 3));
                Assert.That((await first.ProfileAsync(name, token)).Collection.Plans[1], Is.EqualTo(new[] { 4, 5, 6 }));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}

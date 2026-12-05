using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task DuelSeasonTaskClaimsAreScopedToTheirSeasonAndPersistOnce()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-season-").FullName;
            var season = DuelCompetitiveRules.SeasonAt(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
            long ticks = season.Start.Ticks;
            DateTimeOffset Now() => new DateTimeOffset(Interlocked.Read(ref ticks), TimeSpan.Zero);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-season-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness, Now);
            const string name = "season-pilot";
            try
            {
                var profiles = new DuelProfileStore(directory, await DuelCatalog.LoadAsync(), Now);
                await profiles.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Win, token, competitive: true);
                await profiles.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Loss, token, competitive: true);
                await profiles.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Draw, token, competitive: true);
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var client = new DuelOnlineClient(port);
                var before = await client.ProfileAsync(name, token);
                var claimed = await client.ClaimSeasonTaskAsync(name, DuelCompetitiveTask.CompleteThreeMatches, season.Id, token);
                var won = await client.ClaimSeasonTaskAsync(name, DuelCompetitiveTask.WinOneMatch, season.Id, token);
                var repeat = await client.ClaimSeasonTaskAsync(name, DuelCompetitiveTask.WinOneMatch, season.Id, token);
                Assert.That((claimed.Gold, won.Gold, won.Shards, repeat.Shards),
                    Is.EqualTo((before.Gold + 5, before.Gold + 5, before.Shards + 2, before.Shards + 2)));
                Assert.That((won.Competitive.MatchesTaskClaimed, won.Competitive.WinTaskClaimed), Is.EqualTo((true, true)));

                Interlocked.Exchange(ref ticks, season.End.Ticks);
                await profiles.SettleAsync(name, Guid.NewGuid(), DuelProfileOutcome.Win, token, competitive: true);
                var stale = Assert.ThrowsAsync<DuelOnlineException>(() =>
                    client.ClaimSeasonTaskAsync(name, DuelCompetitiveTask.WinOneMatch, season.Id, token));
                Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                var next = await client.ProfileAsync(name, token);
                Assert.That((next.Competitive.SeasonId, next.Competitive.WinTaskClaimed,
                    next.Competitive.PreviousSeason.WinTaskClaimed, next.Competitive.PreviousSeason.MatchesTaskClaimed),
                    Is.EqualTo((season.Id + 1, false, true, true)));
                var nextClaim = await client.ClaimSeasonTaskAsync(name, DuelCompetitiveTask.WinOneMatch, season.Id + 1, token);
                Assert.That(nextClaim.Shards, Is.EqualTo(next.Shards + 2));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}

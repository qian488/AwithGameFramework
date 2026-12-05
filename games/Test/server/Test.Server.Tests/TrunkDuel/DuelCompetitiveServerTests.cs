using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task DuelCompetitiveUpgradeReplaysLegacyIntentAsAnUnratedMatch()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("duel-unrated-legacy-intent-").FullName;
            try
            {
                var rules = await DuelCatalog.LoadAsync(token);
                var profiles = new DuelProfileStore(directory, rules);
                Guid matchId = Guid.NewGuid();
                DateTimeOffset completedAt = DateTimeOffset.UtcNow;
                await profiles.SettleAsync("legacy-host", matchId, DuelProfileOutcome.Win, token, completedAt, "legacy-guest");
                var oldIntent = new VersionedSaveService<LegacyPendingResult>(
                    Path.Combine(directory, "pending-matches", matchId.ToString("N")), new JsonSerializer(), 1, maxSlots: 1);
                await oldIntent.SaveAsync(0, new LegacyPendingResult(matchId, "legacy-host", "legacy-guest", 0, completedAt),
                    cancellationToken: token);

                await using var server = await ServerProcess.StartAsync(token, duel: true, duelProfiles: directory);
                using var client = new DuelOnlineClient(server.Session.Port);
                var host = await client.ProfileAsync("legacy-host", token);
                var guest = await client.ProfileAsync("legacy-guest", token);
                Assert.That((host.Gold, host.Competitive.Rating, host.Competitive.CompletedMatches), Is.EqualTo((3, 1000, 0)));
                Assert.That((guest.Gold, guest.Competitive.Rating, guest.Competitive.CompletedMatches), Is.EqualTo((1, 1000, 0)));
                Assert.That((await client.HistoryAsync("legacy-guest", token)).Matches.Single().MatchId, Is.EqualTo(matchId));
                Assert.That((await client.LeaderboardAsync("legacy-host", token)).Entries, Is.Empty);
                Assert.That(File.Exists(oldIntent.GetFilePath(0)), Is.False);
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        [Test]
        public async Task DuelCompetitiveBoardSortsAndResetsAtSeasonBoundaryAcrossRestart()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("duel-competitive-board-").FullName;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var season = DuelCompetitiveRules.SeasonAt(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
            long nowTicks = season.End.AddTicks(-1).Ticks;
            DateTimeOffset Now() => new DateTimeOffset(Interlocked.Read(ref nowTicks), TimeSpan.Zero);
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-board-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness, Now);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var client = new DuelOnlineClient(port);
                var empty = await client.LeaderboardAsync("alpha", token);
                Assert.That(empty.Entries, Is.Empty);
                Assert.That(empty.QueryRank, Is.Null);

                await PlayCompetitiveFixtureAsync(module, client, "charlie", "bravo", token);
                await PlayCompetitiveFixtureAsync(module, client, "alpha", "bravo", token);
                var board = await client.LeaderboardAsync("BRAVO", token);
                Assert.That(board.Entries.Select(row => row.Name), Is.EqualTo(new[] { "alpha", "charlie", "bravo" }));
                Assert.That(board.Entries.Select(row => row.Rating), Is.EqualTo(new[] { 1025, 1025, 970 }));
                Assert.That(board.QueryRank, Is.EqualTo(3));

                var rules = await DuelCatalog.LoadAsync(token);
                var profiles = new DuelProfileStore(directory, rules, Now);
                for (int index = 0; index < 18; ++index)
                    await profiles.SettleAsync("fixture-" + index.ToString("D2"), Guid.NewGuid(), DuelProfileOutcome.Win,
                        token, Now(), competitive: true);
                var outside = await client.LeaderboardAsync("bravo", token);
                Assert.That(outside.Entries.Count, Is.EqualTo(20));
                Assert.That(outside.Entries.Any(row => row.Name == "bravo"), Is.False);
                Assert.That(outside.QueryRank, Is.EqualTo(21));

                Interlocked.Exchange(ref nowTicks, season.End.Ticks);
                var current = await client.ProfileAsync("alpha", token);
                Assert.That((current.Competitive.Rating, current.Competitive.CompletedMatches), Is.EqualTo((1000, 0)));
                Assert.That((current.Competitive.PreviousSeason.SeasonId, current.Competitive.PreviousSeason.Rating),
                    Is.EqualTo((season.Id, 1025)));
                Assert.That((await client.LeaderboardAsync("alpha", token)).Entries, Is.Empty);

                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness, Now);
                await module.StartAsync(null, token);
                var reopened = (await client.ProfileAsync("alpha", token)).Competitive;
                Assert.That((reopened.SeasonId, reopened.Rating, reopened.CompletedMatches), Is.EqualTo((season.Id + 1, 1000, 0)));
                Assert.That((reopened.PreviousSeason.Rating, reopened.PreviousSeason.CompletedMatches), Is.EqualTo((1025, 1)));
                Assert.That((await client.LeaderboardAsync("alpha", token)).QueryRank, Is.Null);
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }

        private static async Task PlayCompetitiveFixtureAsync(DuelOnlineModule module, DuelOnlineClient client,
            string winner, string loser, CancellationToken token)
        {
            Guid ticket = Guid.NewGuid();
            await client.QueueMatchAsync(winner, ticket, token);
            var guest = (await client.QueueMatchAsync(loser, Guid.NewGuid(), token)).Match;
            var host = (await client.QueueMatchAsync(winner, ticket, token)).Match;
            Assert.That(host.Seat, Is.Zero);
            await client.StateAsync(host.RoomCode, host.SeatToken, token);
            await client.StateAsync(guest.RoomCode, guest.SeatToken, token);
            await PlayQueuedDuelAsync(client, host, client, guest, token, module);
            var receipt = await client.SettleAsync(host.RoomCode, host.SeatToken, token);
            Assert.That(receipt.Competitive, Is.Not.Null);
        }

        private sealed record LegacyPendingResult(Guid MatchId, string First, string Second, int Winner, DateTimeOffset CompletedAt);
    }
}

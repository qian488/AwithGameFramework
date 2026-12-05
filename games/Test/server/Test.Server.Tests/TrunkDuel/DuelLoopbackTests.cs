using System;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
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
        public async Task DuelPreparationCommandsApplyOnceAndRecoverTheSameBlessingState()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-preparation-").FullName;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-preparation-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var host = await first.CreateAsync(token);
                var guest = await second.JoinAsync(host.RoomCode, token);

                var summon = await first.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
                Assert.That(summon.CommandAccepted, Is.True);
                Assert.That(summon.Match.Seats[0].BlessingOffers, Is.Empty);
                using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/trunk-duel/") };
                using var missingSource = await http.PostAsJsonAsync("command",
                    new { host.RoomCode, host.SeatToken, Sequence = 2, Kind = "sell" }, token);
                Assert.That(missingSource.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                var unsold = await first.StateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(unsold.Sequence, Is.EqualTo(2));
                Assert.That(unsold.Match.Seats[0].Cells[0], Is.Not.Null);
                Assert.That(unsold.Match.Seats[0].Food, Is.EqualTo(summon.Match.Seats[0].Food));

                var sold = await first.CommandAsync(host.RoomCode, host.SeatToken, 3, "sell", 0, token: token);
                var replay = await first.CommandAsync(host.RoomCode, host.SeatToken, 3, "sell", 0, token: token);
                Assert.That(sold.CommandAccepted, Is.True);
                Assert.That(replay.CommandAccepted, Is.True);
                Assert.That(replay.Match.Seats[0].Cells[0], Is.Null);
                Assert.That(replay.Match.Seats[0].Food, Is.EqualTo(summon.Match.Seats[0].Food + 1));
                var conflict = Assert.ThrowsAsync<DuelOnlineException>(() =>
                    first.CommandAsync(host.RoomCode, host.SeatToken, 3, "sell", 1, token: token));
                Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                await first.CommandAsync(host.RoomCode, host.SeatToken, 4, "ready", token: token);
                var round = await second.CommandAsync(guest.RoomCode, guest.SeatToken, 1, "ready", token: token);
                Assert.That(round.Match.Phase, Is.EqualTo(DuelPhase.RoundResult));
                module.Tick(null, .8);
                await first.StateAsync(host.RoomCode, host.SeatToken, token);
                await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                module.Tick(null, .7);
                var preparation = await first.StateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(preparation.Match.Round, Is.EqualTo(2));
                var hostOffers = preparation.Match.Seats[0].BlessingOffers;
                var guestOffers = preparation.Match.Seats[1].BlessingOffers.Select(offer => offer.Id).ToArray();
                Assert.That(hostOffers.Select(offer => offer.Id).Distinct().Count(), Is.EqualTo(2));
                Assert.That(guestOffers.Distinct().Count(), Is.EqualTo(2));

                var invalid = await first.CommandAsync(host.RoomCode, host.SeatToken, 5, "blessing", -1, token: token);
                Assert.That(invalid.CommandAccepted, Is.False);
                int chosenId = hostOffers[0].Id;
                var chosen = await first.CommandAsync(host.RoomCode, host.SeatToken, 6, "blessing", chosenId, token: token);
                Assert.That(chosen.CommandAccepted, Is.True);
                var repeated = await first.CommandAsync(host.RoomCode, host.SeatToken, 6, "blessing", chosenId, token: token);
                Assert.That(repeated.CommandAccepted, Is.True);
                var secondChoice = await first.CommandAsync(host.RoomCode, host.SeatToken, 7, "blessing", hostOffers[1].Id, token: token);
                Assert.That(secondChoice.CommandAccepted, Is.False);

                module.Tick(null, 1.1);
                Assert.That((await first.StateAsync(host.RoomCode, host.SeatToken, token)).Paused, Is.True);
                using var reconnected = new DuelOnlineClient(port);
                var restored = await reconnected.StateAsync(guest.RoomCode, guest.SeatToken, token);
                Assert.That(restored.Paused, Is.False);
                Assert.That(restored.Sequence, Is.EqualTo(1));
                Assert.That(restored.Match.Seats[0].Blessing.Id, Is.EqualTo(chosenId));
                Assert.That(restored.Match.Seats[0].BlessingOffers, Is.Empty);
                Assert.That(restored.Match.Seats[1].Blessing, Is.Null);
                Assert.That(restored.Match.Seats[1].BlessingOffers.Select(offer => offer.Id), Is.EqualTo(guestOffers));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public async Task DuelActivityClosesWithoutBlockingBasicMatchesAndRetainsPreviousAward()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-activity-").FullName;
            var weekStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            long utcTicks = weekStart.Ticks;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-activity-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness,
                () => new DateTimeOffset(Interlocked.Read(ref utcTicks), TimeSpan.Zero));
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var client = new DuelOnlineClient(port);
                using var opponent = new DuelOnlineClient(port);
                const string profile = "duel-activity-pilot";

                var first = await CompleteDuelAsync(module, client, opponent, profile, token);
                var afterFirst = await client.ProfileAsync(profile, token);
                Assert.That(afterFirst.Goals.ActivityOpen, Is.True);
                Assert.That(afterFirst.Goals.ActivityMatches, Is.EqualTo(1));
                var tooEarly = Assert.ThrowsAsync<DuelOnlineException>(() => client.ClaimActivityAsync(profile, token));
                Assert.That(tooEarly.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                Interlocked.Exchange(ref utcTicks, weekStart.AddDays(6).AddTicks(-1).Ticks);
                var second = await CompleteDuelAsync(module, client, opponent, profile, token);
                Assert.That(second.MatchId, Is.Not.EqualTo(first.MatchId));
                var claimed = await client.ClaimActivityAsync(profile, token);
                var repeated = await client.ClaimActivityAsync(profile, token);
                Assert.That(claimed.Goals.ActivityMatches, Is.EqualTo(2));
                Assert.That(claimed.Goals.ActivityClaimed, Is.True);
                Assert.That(claimed.Goals.LatestClaimedWeek, Is.EqualTo(weekStart));
                Assert.That(claimed.Gold, Is.EqualTo(first.Gold + second.Gold + 3));
                Assert.That(repeated.Gold, Is.EqualTo(claimed.Gold));

                Interlocked.Exchange(ref utcTicks, weekStart.AddDays(6).Ticks);
                var closed = await client.ProfileAsync(profile, token);
                Assert.That(closed.Goals.ActivityOpen, Is.False);
                Assert.That(closed.Goals.ActivityClaimed, Is.True);
                var sunday = await CompleteDuelAsync(module, client, opponent, profile, token);
                var closedAfterDuel = await client.ProfileAsync(profile, token);
                Assert.That(closedAfterDuel.Goals.ActivityMatches, Is.EqualTo(2));
                Assert.That(closedAfterDuel.Goals.CompletedMatches, Is.EqualTo(3));
                Assert.That(closedAfterDuel.Goals.LatestClaimedWeek, Is.EqualTo(weekStart));
                Assert.That(closedAfterDuel.Gold, Is.EqualTo(claimed.Gold + sunday.Gold));
                var tooLate = Assert.ThrowsAsync<DuelOnlineException>(() => client.ClaimActivityAsync(profile, token));
                Assert.That(tooLate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                Interlocked.Exchange(ref utcTicks, weekStart.AddDays(7).Ticks);
                var nextWeek = await client.ProfileAsync(profile, token);
                Assert.That(nextWeek.Goals.ActivityOpen, Is.True);
                Assert.That(nextWeek.Goals.ActivityMatches, Is.Zero);
                Assert.That(nextWeek.Goals.ActivityClaimed, Is.False);
                Assert.That(nextWeek.Goals.LatestClaimedWeek, Is.EqualTo(weekStart));
                Assert.That(nextWeek.Goals.CompletedMatches, Is.EqualTo(3));
                Assert.That(nextWeek.Gold, Is.EqualTo(closedAfterDuel.Gold));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }

        private static async Task<DuelProfileReceipt> CompleteDuelAsync(DuelOnlineModule module, DuelOnlineClient client,
            DuelOnlineClient opponent, string profile, CancellationToken token)
        {
            var host = await client.CreateAsync(profile, token);
            var guest = await opponent.JoinAsync(host.RoomCode, token);
            Assert.That(guest.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            var summon = await client.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
            Assert.That(summon.CommandAccepted, Is.True);
            long hostSequence = summon.Sequence;
            long guestSequence = guest.Sequence;
            for (int round = 1; round <= 4; ++round)
            {
                // The guest stays empty. Readiness settles that battle as a clear without forfeiting.
                var ready = await client.CommandAsync(host.RoomCode, host.SeatToken, ++hostSequence, "ready", token: token);
                Assert.That(ready.CommandAccepted, Is.True);
                var result = await opponent.CommandAsync(guest.RoomCode, guest.SeatToken, ++guestSequence, "ready", token: token);
                Assert.That(result.CommandAccepted, Is.True);
                Assert.That(result.Match.RoundWinner, Is.EqualTo(0));
                Assert.That(result.Match.Round, Is.EqualTo(round));
                Assert.That(result.Match.Seats[1].Life, Is.EqualTo(4 - round));
                if (result.Match.Phase == DuelPhase.Finished)
                {
                    Assert.That(result.Match.Winner, Is.EqualTo(0));
                    Assert.That(result.Match.ForfeitedSeat, Is.EqualTo(-1));
                    return await client.SettleAsync(host.RoomCode, host.SeatToken, token);
                }

                Assert.That(result.Match.Phase, Is.EqualTo(DuelPhase.RoundResult));
                module.Tick(null, .8);
                await client.StateAsync(host.RoomCode, host.SeatToken, token);
                await opponent.StateAsync(guest.RoomCode, guest.SeatToken, token);
                module.Tick(null, .7);
            }
            throw new InvalidOperationException("The base duel did not finish after four cleared rounds.");
        }

        [Test]
        public async Task DuelAwardAndUpgradePersistAndAffectTheNextRoom()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-profiles-").FullName;
            try
            {
                await using var server = await ServerProcess.StartAsync(token, duel: true, duelProfiles: directory);
                using var client = new DuelOnlineClient(server.Session.Port);
                using var opponent = new DuelOnlineClient(server.Session.Port);
                const string profile = "duel-tester";
                var saved = await client.SaveCandidatesAsync(profile, new[] { 3, 2, 1 }, token);
                Assert.That(saved.Candidates, Is.EqualTo(new[] { 3, 2, 1 }));
                var host = await client.CreateAsync(profile, token);
                var guest = await opponent.JoinAsync(host.RoomCode, token);
                var premature = Assert.ThrowsAsync<DuelOnlineException>(() => client.SettleAsync(host.RoomCode, host.SeatToken, token));
                Assert.That(premature.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                await opponent.LeaveAsync(guest.RoomCode, guest.SeatToken, token);
                var paid = await client.SettleAsync(host.RoomCode, host.SeatToken, token);
                var repeated = await client.SettleAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(repeated.MatchId, Is.EqualTo(paid.MatchId));
                Assert.That(paid.Outcome, Is.EqualTo(DuelProfileOutcome.Win));
                var balance = await client.ProfileAsync(profile, token);
                Assert.That(balance.Gold, Is.EqualTo(DuelProfile.UpgradeGoldCost));
                Assert.That(balance.Shards, Is.EqualTo(DuelProfile.UpgradeShardCost));
                Assert.That(balance.Goals.CompletedMatches, Is.EqualTo(1));
                Assert.That(balance.Goals.WelcomeMailClaimed, Is.False);

                var upgraded = await client.UpgradeAsync(profile, 3, token);
                Assert.That(upgraded.Gold, Is.Zero);
                Assert.That(upgraded.Shards, Is.Zero);
                Assert.That((await client.ClaimWelcomeMailAsync(profile, token)).Gold, Is.EqualTo(2));
                Assert.That((await client.ClaimWelcomeMailAsync(profile, token)).Gold, Is.EqualTo(2));
                await server.StopAsync();
                await using var replacement = await ServerProcess.StartAsync(token, server.Session.Port, duel: true, duelProfiles: directory);
                var reopened = await client.ProfileAsync(profile, token);
                Assert.That(reopened.Candidates, Is.EqualTo(saved.Candidates));
                Assert.That(reopened.Heroes.Single(hero => hero.HeroId == 3).Level, Is.EqualTo(DuelProfile.MaxHeroLevel));
                Assert.That(reopened.Goals.WelcomeMailClaimed, Is.True);
                Assert.That(reopened.Gold, Is.EqualTo(2));

                host = await client.CreateAsync(profile, token);
                guest = await opponent.JoinAsync(host.RoomCode, token);
                var summon = await client.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
                Assert.That(summon.Match.Seats[0].Cells[0].HeroId, Is.EqualTo(3));
                await client.CommandAsync(host.RoomCode, host.SeatToken, 2, "ready", token: token);
                await opponent.CommandAsync(guest.RoomCode, guest.SeatToken, 1, "summon", token: token);
                var battle = await opponent.CommandAsync(guest.RoomCode, guest.SeatToken, 2, "ready", token: token);
                var hero = battle.Match.Fighters.Single(unit => unit.Seat == 0);
                Assert.That(hero.MaxHealth, Is.GreaterThan(37));
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        [Test]
        public async Task DuelRecoversSeatAndRejectsOldRoomAfterServerRestart()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            await using var server = await ServerProcess.StartAsync(token, duel: true);
            using var first = new DuelOnlineClient(server.Session.Port);
            using var second = new DuelOnlineClient(server.Session.Port);
            var host = await first.CreateAsync(token);
            Assert.That(host.Match.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));
            var guest = await second.JoinAsync(host.RoomCode, token);
            Assert.That(guest.Seat, Is.EqualTo(1));
            Assert.That(guest.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(host.SeatToken, Is.Not.EqualTo(guest.SeatToken));

            var summon = await first.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
            var duplicate = await first.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
            Assert.That(summon.CommandAccepted && duplicate.CommandAccepted, Is.True);
            Assert.That(duplicate.Match.Seats[0].Cells.Count(piece => piece != null), Is.EqualTo(1));
            Assert.That(duplicate.Match.Seats[1].Cells.All(piece => piece == null), Is.True);
            Assert.That(duplicate.Match.Seats[0].Food, Is.EqualTo(15));

            DuelOnlineState paused;
            do
            {
                await Task.Delay(150, token);
                paused = await first.StateAsync(host.RoomCode, host.SeatToken, token);
            } while (!paused.Paused);
            await Task.Delay(250, token);
            var stillPaused = await first.StateAsync(host.RoomCode, host.SeatToken, token);
            Assert.That(stillPaused.Match.RemainingTicks, Is.EqualTo(paused.Match.RemainingTicks));

            using var resumed = new DuelOnlineClient(server.Session.Port);
            var recovered = await resumed.StateAsync(guest.RoomCode, guest.SeatToken, token);
            Assert.That(recovered.Paused, Is.False);
            Assert.That(recovered.Match.Round, Is.EqualTo(stillPaused.Match.Round));
            Assert.That(recovered.Match.Seats.Select(seat => seat.Life), Is.EqualTo(new[] { 4, 4 }));
            Assert.That(recovered.Match.Seats[0].Cells.Select(piece => piece?.HeroId),
                Is.EqualTo(stillPaused.Match.Seats[0].Cells.Select(piece => piece?.HeroId)));

            await resumed.LeaveAsync(guest.RoomCode, guest.SeatToken, token);
            var final = await first.StateAsync(host.RoomCode, host.SeatToken, token);
            Assert.That(final.Match.Phase, Is.EqualTo(DuelPhase.Finished));
            Assert.That(final.Match.Winner, Is.EqualTo(0));
            Assert.That(final.Match.ForfeitedSeat, Is.EqualTo(1));

            await server.StopAsync();
            await using var replacement = await ServerProcess.StartAsync(token, server.Session.Port, duel: true);
            var expired = Assert.ThrowsAsync<DuelOnlineException>(() => first.StateAsync(host.RoomCode, host.SeatToken, token));
            Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            var newRoom = await first.CreateAsync(token);
            Assert.That(newRoom.RoomCode, Is.Not.EqualTo(host.RoomCode));
            Assert.That(newRoom.Match.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));
        }
    }
}

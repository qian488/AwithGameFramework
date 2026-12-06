using System;
using System.IO;
using System.Linq;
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
        public async Task DuelQueueCompletesAndPersistsExactlyOneReceiptPerProfile()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-matchmaking-").FullName;
            try
            {
                const string hostName = "queue-host";
                const string guestName = "queue-guest";
                await using var server = await ServerProcess.StartAsync(token, duel: true, duelProfiles: directory);
                int port = server.Session.Port;
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var hostTicket = Guid.NewGuid();
                var guestTicket = Guid.NewGuid();

                Assert.That((await first.QueueMatchAsync(hostName, hostTicket, token)).Match, Is.Null);
                Assert.That((await first.QueueMatchAsync(hostName.ToUpperInvariant(), hostTicket, token)).Match, Is.Null);
                var reusedTicket = Assert.ThrowsAsync<DuelOnlineException>(() => second.QueueMatchAsync(guestName, hostTicket, token));
                var duplicateProfile = Assert.ThrowsAsync<DuelOnlineException>(() => second.QueueMatchAsync(hostName, guestTicket, token));
                Assert.That(reusedTicket.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(duplicateProfile.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                var guest = (await second.QueueMatchAsync(guestName, guestTicket, token)).Match;
                var host = (await first.QueueMatchAsync(hostName, hostTicket, token)).Match;
                Assert.That(guest.Match.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));
                Assert.That(host.RoomCode, Is.EqualTo(guest.RoomCode));
                Assert.That(host.Seat, Is.EqualTo(0));
                Assert.That(guest.Seat, Is.EqualTo(1));
                Assert.That((await second.QueueMatchAsync(guestName, guestTicket, token)).Match.SeatToken, Is.EqualTo(guest.SeatToken));

                host = await first.StateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(host.Match.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));
                guest = await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                Assert.That(guest.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
                await PlayQueuedDuelAsync(first, host, second, guest, token);

                // Wait for automatic settlement before making either profile's first manual claim.
                while ((await first.StateAsync(host.RoomCode, host.SeatToken, token)).AutoSettlement != DuelAutoSettlement.Saved)
                    await Task.Delay(50, token);
                var hostHistory = (await first.HistoryAsync(hostName, token)).Matches.Single();
                var guestHistory = (await second.HistoryAsync(guestName, token)).Matches.Single();
                Assert.That(hostHistory.MatchId, Is.EqualTo(guestHistory.MatchId));
                Assert.That(hostHistory.CompletedAt, Is.EqualTo(guestHistory.CompletedAt));
                Assert.That(hostHistory.CompletedAt, Is.Not.Null);
                Assert.That(hostHistory.Opponent, Is.EqualTo(guestName));
                Assert.That(guestHistory.Opponent, Is.EqualTo(hostName));
                Assert.That(hostHistory.Outcome, Is.EqualTo(DuelProfileOutcome.Win));
                Assert.That(guestHistory.Outcome, Is.EqualTo(DuelProfileOutcome.Loss));
                Assert.That((hostHistory.Gold, hostHistory.Shards), Is.EqualTo((3, 1)));
                Assert.That((guestHistory.Gold, guestHistory.Shards), Is.EqualTo((1, 0)));
                var replay = await first.ReplayAsync(hostName, hostHistory.MatchId, 0, token);
                Assert.That((replay.Index, replay.Seat, replay.Frame.Match.Round), Is.EqualTo((0, 0, 1)));
                Assert.That(replay.RoundStarts.Count, Is.EqualTo(4));
                var lastFrame = await second.ReplayAsync(guestName, hostHistory.MatchId, replay.Count - 1, token);
                Assert.That((lastFrame.Seat, lastFrame.Frame.Match.Phase, lastFrame.Competitive.RatingAfter),
                    Is.EqualTo((1, DuelPhase.Finished, 985)));
                await DuelOnlineModule.VerifyReplayAsync(directory, hostName, hostHistory.MatchId);
                await DuelOnlineModule.VerifyReplayAsync(directory, guestName, guestHistory.MatchId);

                var claimed = await Task.WhenAll(first.SettleAsync(host.RoomCode, host.SeatToken, token),
                    first.SettleAsync(host.RoomCode, host.SeatToken, token));
                Assert.That(claimed.Select(receipt => receipt.MatchId), Is.All.EqualTo(hostHistory.MatchId));
                var balance = await first.ProfileAsync(hostName, token);
                Assert.That((balance.Gold, balance.Shards, balance.Goals.CompletedMatches), Is.EqualTo((3, 1, 1)));
                Assert.That((balance.Competitive.Rating, balance.Competitive.CompletedMatches, balance.Competitive.Wins),
                    Is.EqualTo((1025, 1, 1)));
                Assert.That(claimed.Select(receipt => receipt.Competitive.RatingAfter), Is.All.EqualTo(1025));
                var saved = await first.StateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That((saved.Competitive.RatingBefore, saved.Competitive.RatingAfter), Is.EqualTo((1000, 1025)));
                var loser = await second.ProfileAsync(guestName, token);
                Assert.That((loser.Competitive.Rating, loser.Competitive.CompletedMatches, loser.Competitive.Wins),
                    Is.EqualTo((985, 1, 0)));

                await server.StopAsync();
                await using var restarted = await ServerProcess.StartAsync(token, port, duel: true, duelProfiles: directory);
                Assert.That((await first.HistoryAsync(hostName, token)).Matches.Single().MatchId, Is.EqualTo(hostHistory.MatchId));
                Assert.That((await second.HistoryAsync(guestName, token)).Matches.Single().MatchId, Is.EqualTo(guestHistory.MatchId));
                Assert.That((await second.ProfileAsync(guestName, token)).Gold, Is.EqualTo(1));
                var reopenedReplay = await first.ReplayAsync(hostName, hostHistory.MatchId, replay.Count - 1, token);
                Assert.That((reopenedReplay.Count, reopenedReplay.Frame.Match.Winner, reopenedReplay.Competitive.RatingAfter),
                    Is.EqualTo((replay.Count, 0, 1025)));
                var leaderboard = await second.LeaderboardAsync(guestName, token);
                Assert.That(leaderboard.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { hostName, guestName }));
                Assert.That(leaderboard.QueryRank, Is.EqualTo(2));
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        [Test]
        public async Task DuelQueueReplaysPriorIntentAfterOneProfileFailsAndServerRestarts()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-settlement-replay-").FullName;
            try
            {
                const string hostName = "replay-host";
                const string guestName = "replay-guest";
                await using var server = await ServerProcess.StartAsync(token, duel: true, duelProfiles: directory);
                int port = server.Session.Port;
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var ticket = Guid.NewGuid();
                await first.QueueMatchAsync(hostName, ticket, token);
                var guest = (await second.QueueMatchAsync(guestName, Guid.NewGuid(), token)).Match;
                var host = (await first.QueueMatchAsync(hostName, ticket, token)).Match;
                await first.StateAsync(host.RoomCode, host.SeatToken, token);
                await second.StateAsync(guest.RoomCode, guest.SeatToken, token);

                string guestDirectory = Directory.CreateDirectory(Path.Combine(directory, "profile-" + guestName)).FullName;
                string brokenProfile = Path.Combine(guestDirectory, "slot-0.save");
                await File.WriteAllTextAsync(brokenProfile, "deliberately invalid save", token);
                await PlayQueuedDuelAsync(first, host, second, guest, token);

                DuelMatchHistory hostHistory;
                do
                {
                    await Task.Delay(50, token);
                    hostHistory = await first.HistoryAsync(hostName, token);
                } while (hostHistory.Matches.Count == 0);
                Guid matchId = hostHistory.Matches.Single().MatchId;
                string pending = Path.Combine(directory, "pending-matches", matchId.ToString("N"), "slot-0.save");
                Assert.That(File.Exists(pending), Is.True);
                var manual = Assert.ThrowsAsync<DuelOnlineException>(() => first.SettleAsync(host.RoomCode, host.SeatToken, token));
                Assert.That(manual.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                var saving = await first.StateAsync(host.RoomCode, host.SeatToken, token);
                Assert.That(saving.AutoSettlement, Is.EqualTo(DuelAutoSettlement.Pending));
                Assert.That(saving.CompetitiveSaveRetrying, Is.True);
                Assert.That(saving.Competitive, Is.Null);

                var original = (await first.QueueMatchAsync(hostName, ticket, token)).Match;
                Assert.That((original.RoomCode, original.SeatToken, original.AutoSettlement),
                    Is.EqualTo((host.RoomCode, host.SeatToken, DuelAutoSettlement.Pending)));

                Guid nextTicket = Guid.NewGuid();
                using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/trunk-duel/") };
                using var rejected = await http.PostAsJsonAsync("queue", new { profile = hostName, ticket = nextTicket }, token);
                Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(await rejected.Content.ReadAsStringAsync(token),
                    Does.Contain("previous competitive match is still being saved"));

                await first.LeaveAsync(host.RoomCode, host.SeatToken, token);
                var afterLeave = Assert.ThrowsAsync<DuelOnlineException>(() => first.QueueMatchAsync(hostName, nextTicket, token));
                Assert.That(afterLeave.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                await server.StopAsync();
                File.Delete(brokenProfile);
                await using var restarted = await ServerProcess.StartAsync(token, port, duel: true, duelProfiles: directory);
                var restoredHost = (await first.HistoryAsync(hostName, token)).Matches.Single();
                var restoredGuest = (await second.HistoryAsync(guestName, token)).Matches.Single();
                Assert.That(restoredHost.MatchId, Is.EqualTo(matchId));
                Assert.That(restoredGuest.MatchId, Is.EqualTo(matchId));
                Assert.That(restoredGuest.CompletedAt, Is.EqualTo(restoredHost.CompletedAt));
                Assert.That(restoredGuest.Outcome, Is.EqualTo(DuelProfileOutcome.Loss));
                var winnerProfile = await first.ProfileAsync(hostName, token);
                var loserProfile = await second.ProfileAsync(guestName, token);
                Assert.That((winnerProfile.Gold, winnerProfile.Competitive.Rating, winnerProfile.Competitive.CompletedMatches),
                    Is.EqualTo((3, 1025, 1)));
                Assert.That((loserProfile.Gold, loserProfile.Competitive.Rating, loserProfile.Competitive.CompletedMatches),
                    Is.EqualTo((1, 985, 1)));
                Assert.That(File.Exists(pending), Is.False);
                Assert.That((await first.QueueMatchAsync(hostName, nextTicket, token)).Match, Is.Null);
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        [Test]
        public async Task DuelQueueRejectsLateEnqueueAfterCancellationAndExpiresIdleTickets()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            string directory = Directory.CreateTempSubdirectory("awith-duel-queue-cancel-").FullName;
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-queue-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var client = new DuelOnlineClient(port);
                var cancelledTicket = Guid.NewGuid();
                await client.CancelMatchAsync(cancelledTicket, token);
                var late = Assert.ThrowsAsync<DuelOnlineException>(() => client.QueueMatchAsync("late", cancelledTicket, token));
                Assert.That(late.StatusCode, Is.EqualTo(HttpStatusCode.Gone));

                var idleTicket = Guid.NewGuid();
                Assert.That((await client.QueueMatchAsync("idle", idleTicket, token)).Match, Is.Null);
                module.Tick(null, 5.1);
                var expired = Assert.ThrowsAsync<DuelOnlineException>(() => client.QueueMatchAsync("idle", idleTicket, token));
                Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.Gone));

                var firstTicket = Guid.NewGuid();
                var secondTicket = Guid.NewGuid();
                var thirdTicket = Guid.NewGuid();
                Assert.That((await client.QueueMatchAsync("first", firstTicket, token)).Match, Is.Null);
                var cancelled = (await client.QueueMatchAsync("second", secondTicket, token)).Match;
                Assert.That(cancelled.Seat, Is.EqualTo(1));
                await client.CancelMatchAsync(secondTicket, token);
                Assert.That((await client.QueueMatchAsync("first", firstTicket, token)).Match, Is.Null);
                var third = (await client.QueueMatchAsync("third", thirdTicket, token)).Match;
                var first = (await client.QueueMatchAsync("first", firstTicket, token)).Match;
                Assert.That(third.RoomCode, Is.Not.EqualTo(cancelled.RoomCode));
                Assert.That(third.RoomCode, Is.EqualTo(first.RoomCode));
                Assert.That(first.Seat, Is.EqualTo(0));
                Assert.That((await client.HistoryAsync("second", token)).Matches, Is.Empty);

                await client.StateAsync(first.RoomCode, first.SeatToken, token);
                Assert.That((await client.StateAsync(third.RoomCode, third.SeatToken, token)).Match.Phase,
                    Is.EqualTo(DuelPhase.Preparing));
                await client.CancelMatchAsync(thirdTicket, token);
                var forfeit = await client.StateAsync(first.RoomCode, first.SeatToken, token);
                Assert.That(forfeit.Match.ForfeitedSeat, Is.EqualTo(1));
                Assert.That(forfeit.AutoSettlement, Is.EqualTo(DuelAutoSettlement.None));
                var refusedAward = Assert.ThrowsAsync<DuelOnlineException>(
                    () => client.SettleAsync(first.RoomCode, first.SeatToken, token));
                Assert.That(refusedAward.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That((await client.HistoryAsync("first", token)).Matches, Is.Empty);
                Assert.That((await client.LeaderboardAsync("first", token)).Entries, Is.Empty);
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }

        private static async Task PlayQueuedDuelAsync(DuelOnlineClient first, DuelOnlineState host,
            DuelOnlineClient second, DuelOnlineState guest, CancellationToken token, DuelOnlineModule module = null)
        {
            var summon = await first.CommandAsync(host.RoomCode, host.SeatToken, 1, "summon", token: token);
            Assert.That(summon.CommandAccepted, Is.True);
            long hostSequence = summon.Sequence;
            long guestSequence = guest.Sequence;
            for (int round = 1; round <= 4; ++round)
            {
                var ready = await first.CommandAsync(host.RoomCode, host.SeatToken, ++hostSequence, "ready", token: token);
                Assert.That(ready.CommandAccepted, Is.True);
                var result = await second.CommandAsync(guest.RoomCode, guest.SeatToken, ++guestSequence, "ready", token: token);
                Assert.That(result.CommandAccepted, Is.True);
                Assert.That(result.Match.Seats[1].Life, Is.EqualTo(4 - round));
                if (round == 4)
                {
                    Assert.That(result.Match.Phase, Is.EqualTo(DuelPhase.Finished));
                    Assert.That(result.Match.ForfeitedSeat, Is.EqualTo(-1));
                    return;
                }

                if (module != null)
                {
                    module.Tick(null, .8);
                    await first.StateAsync(host.RoomCode, host.SeatToken, token);
                    await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                    module.Tick(null, .7);
                    continue;
                }

                while (result.Match.Phase != DuelPhase.Preparing || result.Match.Round <= round)
                {
                    await Task.Delay(100, token);
                    await first.StateAsync(host.RoomCode, host.SeatToken, token);
                    result = await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                }
            }
        }
    }
}

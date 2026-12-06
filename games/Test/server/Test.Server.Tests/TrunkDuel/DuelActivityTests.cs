using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Activities;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task ActivityRewardsFollowCompetitiveCompletionTimeAndPersistOneConcurrentClaim()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            var directory = Directory.CreateTempSubdirectory("awith-activities-");
            var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory.FullName };
            var readiness = new ServerReadinessState("activities");
            using var hosting = new ServerWebHosting(options);
            var week = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var now = week.AddTicks(-1);
            var module = new DuelOnlineModule(options, hosting, readiness, () => now);
            const string name = "activities-host";
            const string opponent = "activities-guest";
            const string competition = "competitive-week";
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var upcoming = await first.ActivitiesAsync(name, token);
                Assert.That(upcoming.Activities.Count, Is.EqualTo(2));
                Assert.That(upcoming.Activities.Select(activity => activity.Phase), Is.All.EqualTo(DuelActivityPhase.Upcoming));
                Assert.That(directory.GetDirectories("profile-*").Length, Is.Zero);

                now = week;
                var open = (await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition);
                Assert.That((open.Phase, open.Progress, open.CanClaim), Is.EqualTo((DuelActivityPhase.Open, 0, false)));
                var early = Assert.ThrowsAsync<DuelOnlineException>(() => first.ClaimActivityRewardAsync(name, competition, open.PeriodKey, token));
                Assert.That(early.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

                var cancelledTicket = Guid.NewGuid();
                Assert.That((await first.QueueMatchAsync(name, cancelledTicket, token)).Match, Is.Null);
                await first.CancelMatchAsync(cancelledTicket, token);
                Assert.That((await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition).Progress,
                    Is.Zero);

                var room = await first.CreateAsync(name, token);
                var roomGuest = await second.JoinAsync(room.RoomCode, "activities-room-guest", token);
                await PlayQueuedDuelAsync(first, room, second, roomGuest, token, module);
                await first.SettleAsync(room.RoomCode, room.SeatToken, token);
                Assert.That((await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition).Progress,
                    Is.Zero);

                var abandonTicket = Guid.NewGuid();
                await first.QueueMatchAsync(name, abandonTicket, token);
                var abandonGuest = (await second.QueueMatchAsync("activities-abandon", Guid.NewGuid(), token)).Match;
                var abandonHost = (await first.QueueMatchAsync(name, abandonTicket, token)).Match;
                await first.StateAsync(abandonHost.RoomCode, abandonHost.SeatToken, token);
                await second.StateAsync(abandonGuest.RoomCode, abandonGuest.SeatToken, token);
                await second.LeaveAsync(abandonGuest.RoomCode, abandonGuest.SeatToken, token);
                Assert.That((await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition).Progress,
                    Is.Zero);

                async Task PlayCompetitiveAsync()
                {
                    var ticket = Guid.NewGuid();
                    await first.QueueMatchAsync(name, ticket, token);
                    var guest = (await second.QueueMatchAsync(opponent, Guid.NewGuid(), token)).Match;
                    var host = (await first.QueueMatchAsync(name, ticket, token)).Match;
                    await first.StateAsync(host.RoomCode, host.SeatToken, token);
                    await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                    await PlayQueuedDuelAsync(first, host, second, guest, token, module);
                    while ((await first.StateAsync(host.RoomCode, host.SeatToken, token)).AutoSettlement != DuelAutoSettlement.Saved)
                        await Task.Delay(10, token);
                }

                now = week.AddHours(1);
                await PlayCompetitiveAsync();
                Assert.That((await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition).Progress,
                    Is.EqualTo(1));
                now = week.AddDays(4).AddHours(23);
                await PlayCompetitiveAsync();
                now = week.AddDays(5);
                var grace = await first.ActivitiesAsync(name, token);
                var graceActivity = grace.Activities.Single(activity => activity.Id == competition);
                Assert.That((graceActivity.Phase, graceActivity.Progress, graceActivity.CanClaim),
                    Is.EqualTo((DuelActivityPhase.ClaimOnly, 2, true)));
                var guestGrace = await second.ActivitiesAsync(opponent, token);
                Assert.That(guestGrace.Activities.Single(activity => activity.Id == competition).CanClaim, Is.True);

                var claims = await Task.WhenAll(first.ClaimActivityRewardAsync(name, competition, open.PeriodKey, token),
                    second.ClaimActivityRewardAsync(name.ToUpperInvariant(), competition, open.PeriodKey, token));
                Assert.That(claims.Select(claim => claim.Gold), Is.All.EqualTo(grace.Gold + 4));
                Assert.That(claims.Select(claim => claim.Activities.Single(activity => activity.Id == competition).Claimed),
                    Is.All.True);

                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness, () => now);
                await module.StartAsync(null, token);
                now = week.AddDays(6);
                var closed = await first.ClaimActivityRewardAsync(name, competition, open.PeriodKey, token);
                Assert.That(closed.Gold, Is.EqualTo(grace.Gold + 4));
                Assert.That(closed.Activities.Single(activity => activity.Id == competition).Phase, Is.EqualTo(DuelActivityPhase.Closed));
                var expired = Assert.ThrowsAsync<DuelOnlineException>(() => second.ClaimActivityRewardAsync(opponent, competition, open.PeriodKey, token));
                Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That((await second.ActivitiesAsync(opponent, token)).Gold, Is.EqualTo(guestGrace.Gold));

                now = week.AddDays(7);
                var next = (await first.ActivitiesAsync(name, token)).Activities.Single(activity => activity.Id == competition);
                Assert.That((next.Phase, next.Progress, next.Claimed), Is.EqualTo((DuelActivityPhase.Open, 0, false)));
                Assert.That(next.PeriodKey, Is.Not.EqualTo(open.PeriodKey));
                var stale = Assert.ThrowsAsync<DuelOnlineException>(() => first.ClaimActivityRewardAsync(name, competition, open.PeriodKey, token));
                Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That((await first.ProfileAsync(name, token)).Gold, Is.EqualTo(grace.Gold + 4));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                directory.Delete(recursive: true);
            }
        }
    }
}

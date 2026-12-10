using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Coop;
using Test.Application.Realm;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task JourneyUsesAuthoritativeResultsAndPersistsMailStateAcrossRestart()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            var token = timeout.Token;
            var directory = Directory.CreateTempSubdirectory("awith-journey-loopback-");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory.FullName };
            var readiness = new ServerReadinessState("journey-loopback");
            using var hosting = new ServerWebHosting(options);
            var now = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
            var module = new DuelOnlineModule(options, hosting, readiness, () => now);
            const string name = "journey-pilot";
            const string partner = "journey-partner";

            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                var initial = await first.JourneyAsync(name, token);
                Assert.That(initial.Chapters.Select(chapter => (chapter.Id, chapter.Progress, chapter.Unlocked, chapter.Delivered)),
                    Is.EqualTo(new[] { (1, 0, true, false), (2, 0, false, false), (3, 0, false, false) }));
                Assert.That(initial.Mail, Is.Empty);
                Assert.That(directory.GetDirectories("profile-*").Length, Is.Zero);
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.CompleteJourneyChapterAsync(name, 1, token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.ClaimJourneyMailAsync(name, 1, token));

                await PlayJourneyCoopAsync(first, second, name, partner, module, token);
                var realm = await RealmCatalog.LoadAsync(await DuelCatalog.LoadAsync(token), token);
                var challenge = await first.StartRealmAsync(name, 1, realm.Fingerprint, token);
                var battle = PlayRealmTestRun(realm, challenge);
                Assert.That((await first.SettleRealmAsync(name, challenge.Id, battle.Commands, token)).Stars, Is.EqualTo(3));
                var outOfOrder = await first.JourneyAsync(name, token);
                Assert.That(outOfOrder.Chapters.Select(chapter => (chapter.Progress, chapter.Unlocked)),
                    Is.EqualTo(new[] { (0, true), (1, false), (3, false) }));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.CompleteJourneyChapterAsync(name, 2, token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.CompleteJourneyChapterAsync(name, 3, token));
                var cancelledTicket = Guid.NewGuid();
                await first.QueueMatchAsync(name, cancelledTicket, token);
                await first.CancelMatchAsync(cancelledTicket, token);
                var privateRoom = await first.CreateAsync(name, token);
                var privateGuest = await second.JoinAsync(privateRoom.RoomCode, partner, token);
                await PlayQueuedDuelAsync(first, privateRoom, second, privateGuest, token, module);
                await first.SettleAsync(privateRoom.RoomCode, privateRoom.SeatToken, token);
                Assert.That((await first.JourneyAsync(name, token)).Chapters[0].Progress, Is.Zero);

                var ticket = Guid.NewGuid();
                await first.QueueMatchAsync(name, ticket, token);
                var guest = (await second.QueueMatchAsync(partner, Guid.NewGuid(), token)).Match;
                var host = (await first.QueueMatchAsync(name, ticket, token)).Match;
                await first.StateAsync(host.RoomCode, host.SeatToken, token);
                await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                await PlayQueuedDuelAsync(first, host, second, guest, token, module);
                while ((await first.StateAsync(host.RoomCode, host.SeatToken, token)).AutoSettlement != DuelAutoSettlement.Saved)
                    await Task.Delay(10, token);

                var baseline = await first.JourneyAsync(name, token);
                Assert.That(baseline.Chapters[0].Progress, Is.EqualTo(1));
                var deliveries = await Task.WhenAll(first.CompleteJourneyChapterAsync(name, 1, token),
                    second.CompleteJourneyChapterAsync(name.ToUpperInvariant(), 1, token));
                foreach (var delivery in deliveries)
                {
                    Assert.That(delivery.Chapters[0].Delivered && delivery.Chapters[1].Unlocked, Is.True);
                    Assert.That((delivery.Gold, delivery.Shards, delivery.UnreadCount), Is.EqualTo((baseline.Gold, baseline.Shards, 1)));
                    var mail = delivery.Mail.Single();
                    Assert.That((mail.ChapterId, mail.Gold, mail.Shards, mail.Read, mail.Claimed), Is.EqualTo((1, 4, 0, false, false)));
                }

                var opened = await first.ReadJourneyMailAsync(name, 1, token);
                Assert.That((opened.UnreadCount, opened.Mail.Single().Read, opened.Mail.Single().Claimed, opened.Gold),
                    Is.EqualTo((0, true, false, baseline.Gold)));
                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness, () => now);
                await module.StartAsync(null, token);
                var reopened = await second.JourneyAsync(name, token);
                Assert.That((reopened.Mail.Single().Read, reopened.Mail.Single().Claimed, reopened.UnreadCount), Is.EqualTo((true, false, 0)));

                var claims = await Task.WhenAll(first.ClaimJourneyMailAsync(name, 1, token),
                    second.ClaimJourneyMailAsync(name.ToUpperInvariant(), 1, token));
                Assert.That(claims.Select(claim => (claim.Mail.Single().Claimed, claim.Gold, claim.Shards)),
                    Is.All.EqualTo((true, baseline.Gold + 4, baseline.Shards)));
                await second.CompleteJourneyChapterAsync(name, 2, token);
                var allDelivered = await first.CompleteJourneyChapterAsync(name, 3, token);
                Assert.That(allDelivered.UnreadCount, Is.EqualTo(2));
                Assert.That((allDelivered.Gold, allDelivered.Shards), Is.EqualTo((baseline.Gold + 4, baseline.Shards)));
                await first.ClaimJourneyMailAsync(name, 2, token);
                await second.ClaimJourneyMailAsync(name, 3, token);

                await module.StopAsync(null, token);
                module = new DuelOnlineModule(options, hosting, readiness, () => now);
                await module.StartAsync(null, token);
                var archived = await second.ClaimJourneyMailAsync(name, 3, token);
                Assert.That(archived.Chapters.All(chapter => chapter.Delivered), Is.True);
                Assert.That(archived.Mail.Select(mail => (mail.ChapterId, mail.Read, mail.Claimed)),
                    Is.EquivalentTo(new[] { (1, true, true), (2, true, true), (3, true, true) }));
                Assert.That((archived.Gold, archived.Shards, archived.UnreadCount), Is.EqualTo((baseline.Gold + 10, baseline.Shards + 3, 0)));
                Assert.That((await second.JourneyAsync(partner, token)).Mail, Is.Empty);
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                directory.Delete(recursive: true);
            }
        }

        private static async Task PlayJourneyCoopAsync(DuelOnlineClient first, DuelOnlineClient second, string name, string partner,
            DuelOnlineModule module, CancellationToken token)
        {
            var host = await first.CreateCoopAsync(name, "lantern-watch", token);
            var guest = await second.JoinCoopAsync(partner, host.RoomCode, token);
            long hostSequence = host.Sequence;
            long guestSequence = guest.Sequence;

            async Task SendAsync(DuelOnlineClient client, CoopGuardOnlineState state, long sequence, DuelCommandKind kind)
            {
                var result = await client.CoopCommandAsync(state.RoomCode, state.SeatToken, sequence, kind, token: token);
                Assert.That(result.Accepted, Is.True);
            }

            for (int wave = 1; wave <= 2; wave++)
            {
                for (int unit = 0; unit < 4; unit++)
                {
                    await SendAsync(first, host, ++hostSequence, DuelCommandKind.Summon);
                    await SendAsync(second, guest, ++guestSequence, DuelCommandKind.Summon);
                }
                await SendAsync(first, host, ++hostSequence, DuelCommandKind.Ready);
                await SendAsync(second, guest, ++guestSequence, DuelCommandKind.Ready);
                CoopGuardOnlineState state;
                do
                {
                    module.Tick(null, 1d);
                    state = await first.CoopStateAsync(host.RoomCode, host.SeatToken, token);
                    await second.CoopStateAsync(guest.RoomCode, guest.SeatToken, token);
                } while (state.Match.Phase == CoopGuardPhase.Fighting);
                if (wave == 1) Assert.That(state.Match.Wave, Is.EqualTo(2));
                else Assert.That(state.Match.Outcome, Is.EqualTo(CoopGuardOutcome.Victory));
            }

            while (!(await first.CoopProgressAsync(name, token)).Cleared) await Task.Delay(10, token);
        }
    }
}

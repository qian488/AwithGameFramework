using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Test.Application.TrunkDuel;
using Test.Server.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task DuelReplayRetainsFiveIndependentlyOfHistoryAndReportsAnInvalidArchive()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-replay-limit-").FullName;
            var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();
            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            using var hosting = new ServerWebHosting(options);
            var readiness = new ServerReadinessState("duel-replay-test");
            var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
            var module = new DuelOnlineModule(options, hosting, readiness, () => now);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var first = new DuelOnlineClient(port);
                using var second = new DuelOnlineClient(port);
                const string hostName = "replay-host";
                const string guestName = "replay-guest";
                var matches = new List<Guid>();
                for (int index = 0; index < 6; index++)
                {
                    now = now.AddMinutes(1);
                    var hostTicket = Guid.NewGuid();
                    await first.QueueMatchAsync(hostName, hostTicket, token);
                    var guest = (await second.QueueMatchAsync(guestName, Guid.NewGuid(), token)).Match;
                    var host = (await first.QueueMatchAsync(hostName, hostTicket, token)).Match;
                    await first.StateAsync(host.RoomCode, host.SeatToken, token);
                    await second.StateAsync(guest.RoomCode, guest.SeatToken, token);
                    await PlayQueuedDuelAsync(first, host, second, guest, token, module);
                    while ((await first.StateAsync(host.RoomCode, host.SeatToken, token)).AutoSettlement != DuelAutoSettlement.Saved)
                        await Task.Delay(10, token);
                    matches.Add((await first.HistoryAsync(hostName, token)).Matches[0].MatchId);
                }

                var expired = Assert.ThrowsAsync<DuelOnlineException>(() => first.ReplayAsync(hostName, matches[0], 0, token));
                Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
                foreach (Guid match in matches.Skip(1))
                    Assert.That((await first.ReplayAsync(hostName, match, 0, token)).Count, Is.GreaterThan(1));
                Assert.That((await first.HistoryAsync(hostName, token)).Matches.Select(match => match.MatchId),
                    Is.EqualTo(matches.AsEnumerable().Reverse()));

                string replayDirectory = Path.Combine(directory, "duel-replays", hostName);
                var store = new VersionedSaveService<JObject>(replayDirectory, new SaveSerializer(), 1, maxSlots: 1);
                var indexData = (await store.LoadAsync(0, token)).Data;
                var entry = indexData["Entries"].Single(item => Guid.Parse(item.Value<string>("MatchId")) == matches[5]);
                var captured = JObject.Parse(entry.Value<string>("Json"));
                var originalFingerprint = captured["RulesFingerprint"];
                captured["RulesFingerprint"] = "previous rules";
                entry["Json"] = captured.ToString(Formatting.None);
                await store.SaveAsync(0, indexData, cancellationToken: token);
                Assert.That((await first.ReplayAsync(hostName, matches[5], 0, token)).Frame.Match.Round, Is.EqualTo(1));
                var differentRules = Assert.ThrowsAsync<InvalidOperationException>(() => DuelOnlineModule.VerifyReplayAsync(directory, hostName, matches[5]));
                Assert.That(differentRules.Message, Does.Contain("different format or rules version"));

                captured["RulesFingerprint"] = originalFingerprint;
                captured["Frames"][0]["Match"]["Round"] = 42;
                entry["Json"] = captured.ToString(Formatting.None);
                await store.SaveAsync(0, indexData, cancellationToken: token);
                var divergence = Assert.ThrowsAsync<InvalidOperationException>(() => DuelOnlineModule.VerifyReplayAsync(directory, hostName, matches[5]));
                Assert.That(divergence.Message, Does.Contain("diverged at frame 0, tick 0"));

                string archive = Path.Combine(replayDirectory, "slot-0.save");
                File.Delete(archive + ".bak");
                await File.WriteAllTextAsync(archive, "invalid archive", token);
                var damaged = Assert.ThrowsAsync<DuelOnlineException>(() => first.ReplayAsync(hostName, matches[5], 0, token));
                Assert.That((int)damaged.StatusCode, Is.EqualTo(422));
                Assert.That((await first.HistoryAsync(hostName, token)).Matches.Count, Is.EqualTo(6));
                Assert.That((await second.ReplayAsync(guestName, matches[5], 0, token)).Count, Is.GreaterThan(1));
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}

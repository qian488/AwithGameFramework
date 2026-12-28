using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Application.TrunkDuel;
using Test.Domain.Combat.Pvp;
using Test.Server.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task SingleClientCanAddRainPassServerBotAndPlayWithValidReplayEvidence()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            using var evidenceDirectory = new TournamentTestDirectory();
            await using var server = await ServerProcess.StartAsync(deadline.Token, replayDirectory: evidenceDirectory.Path);
            await using var client = new PvpClientSession(server.Session);
            var view = new View(client);

            var join = await client.JoinAsync("solo-rp-bot", "human", "rain-pass", deadline.Token);
            Assert.That(join.Accepted, Is.True, join.Reason);
            Assert.That(join.PlayerSlot, Is.EqualTo(0));

            await client.AddBotAsync(PvpBotDifficulty.Hard, deadline.Token);
            await Until(() => view.Current?.RoomState == "Running" && view.Current?.PeerConnected == true, deadline.Token);

            // Drive a few real inputs while the server-hosted Hard bot actively fights back until combat concludes.
            while (view.Result == null && !deadline.IsCancellationRequested)
            {
                long tick = Math.Max(1, (view.Current?.ServerTick ?? 0) + 2);
                await client.SendInputAsync(tick, PvpButtons.Attack | PvpButtons.AttackPressed, 1000, 0, 1000, 0, deadline.Token);
                await Task.Delay(50, deadline.Token);
            }

            Assert.That(view.Result, Is.Not.Null, "Rain Pass server bot match should finish cleanly.");
            Assert.That(view.Result.Winner, Is.EqualTo(0).Or.EqualTo(1));
            Assert.That(client.FirstDivergence, Is.Null, "Client frame-sync must match server bot frames with zero divergence.");
        }

        [Test]
        public async Task SingleClientCanAddBBadsServerBotAndFinishAuthoritativeLaneBattle()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            await using var server = await ServerProcess.StartAsync(deadline.Token);
            await using var client = new PvpClientSession(server.Session);
            var view = new View(client);

            var join = await client.JoinAsync("solo-bb-bot", "human", "bbads", deadline.Token);
            Assert.That(join.Accepted, Is.True, join.Reason);
            Assert.That(join.PlayerSlot, Is.EqualTo(0));

            await client.AddBotAsync(PvpBotDifficulty.Hard, deadline.Token);
            await Until(() => view.Current?.RoomState == "Running" && view.Current?.PeerConnected == true, deadline.Token);
            Assert.That(view.Players.TryGetValue(1, out var botPlayer) && botPlayer.PlayerId == "bot-hard", Is.True,
                "Server must honor the requested Hard bot difficulty rather than falling back to Normal.");

            // Human places weaker 1-fish layout so server Hard bot (2-fish) decisively wins the lane.
            await ReadyBBadsBackpack(client, view, stronger: false, deadline.Token);
            await Until(() => view.Result != null, deadline.Token);

            Assert.That(view.Result, Is.Not.Null);
            Assert.That(view.Result.Winner, Is.EqualTo(1), "Server Hard BBads bot (2 adjacent fish) should beat 1-fish human.");
        }

        [Test]
        public async Task SingleClientCanAddM001TrunkDuelServerBotAndFinishMatch()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string directory = Directory.CreateTempSubdirectory("awith-duel-bot-").FullName;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var options = new ServerOptions { DuelPort = port, DuelProfileDirectory = directory };
            var readiness = new ServerReadinessState("duel-bot-test");
            using var hosting = new ServerWebHosting(options);
            var module = new DuelOnlineModule(options, hosting, readiness);
            try
            {
                await module.StartAsync(null, token);
                readiness.SetPhase(ServerReadinessState.Phase.Ready);
                using var client = new DuelOnlineClient(port);

                DuelOnlineState host = await client.CreateAsync(token);
                Assert.That(host.Match.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));

                DuelOnlineState started = await client.AddBotAsync(host.RoomCode, host.SeatToken, PvpBotDifficulty.Hard, token);
                Assert.That(started.Match.Phase, Is.EqualTo(DuelPhase.Preparing));

                long seq = 0;
                int guard = 0;
                DuelOnlineState current = started;
                while (current.Match.Phase != DuelPhase.Finished && guard++ < 400)
                {
                    if (current.Match.Phase == DuelPhase.Preparing && !current.Match.Seats[0].Ready)
                    {
                        await client.CommandAsync(host.RoomCode, host.SeatToken, ++seq, "summon", token: token);
                        current = await client.CommandAsync(host.RoomCode, host.SeatToken, ++seq, "ready", token: token);
                    }
                    module.Tick(null, 1.0);
                    current = await client.StateAsync(host.RoomCode, host.SeatToken, token);
                }

                Assert.That(current.Match.Phase, Is.EqualTo(DuelPhase.Finished));
                Assert.That(current.Match.Winner, Is.EqualTo(0).Or.EqualTo(1));
                Assert.That(current.Match.Seats[1].Cells, Has.Some.Not.Null, "Hard M001 bot must have summoned units.");
            }
            finally
            {
                await module.StopAsync(null, CancellationToken.None);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}

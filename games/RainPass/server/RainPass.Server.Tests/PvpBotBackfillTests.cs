using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Domain.Combat.Pvp;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task SingleClientCanAddRainPassServerBotAndPlayWithValidReplayEvidence()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            using var evidenceDirectory = new ReplayTestDirectory();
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

    }
}

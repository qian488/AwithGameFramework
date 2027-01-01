using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.FeatureTemplate.Application;
using AwithGameFrame.FeatureTemplate.Domain;
using NUnit.Framework;

namespace AwithGameFrame.FeatureTemplate.Tests
{
    [TestFixture]
    public sealed class FeatureSessionDriverTests
    {
        [Test]
        public async Task LocalRecordingKeepsAcceptedCommandsWhenNotificationRejectsReentryAndThrows()
        {
            var initial = new FeatureState { IsEnabled = false };
            var local = new LocalSimulationFeatureSessionDriver(initial);
            var enable = new FeatureCommand(1, true);
            var disable = new FeatureCommand(2, false);
            var repeatedEnable = new FeatureCommand(3, true);
            var failure = new InvalidOperationException("Listener failed.");
            local.StatePublished += _ =>
            {
                Assert.ThrowsAsync<InvalidOperationException>(() => local.SubmitCommandAsync(disable));
                throw failure;
            };

            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => local.SubmitCommandAsync(enable)), Is.SameAs(failure));
            Assert.ThrowsAsync<OperationCanceledException>(() =>
                local.SubmitCommandAsync(disable, new CancellationToken(canceled: true)));
            await local.SubmitCommandAsync(repeatedEnable);

            Assert.That(local.RecordedCommands, Is.EqualTo(new[] { enable, repeatedEnable }));
            var replay = new ReplayFeatureSessionDriver(initial, local.RecordedCommands);
            Assert.That(replay.StepNext(), Is.True);
            Assert.That(replay.StepNext(), Is.True);
            Assert.That(replay.StepNext(), Is.False);
            Assert.That(replay.CurrentState.IsEnabled, Is.EqualTo(local.CurrentState.IsEnabled).And.True);
        }

        [Test]
        public async Task OnlineLocalAndReplayDriversProduceIdenticalDeterministicStates()
        {
            var initial = new FeatureState { IsEnabled = false };
            var commands = new[]
            {
                new FeatureCommand(1, true),
                new FeatureCommand(2, false),
                new FeatureCommand(3, true)
            };

            // 1. Local simulation driver records commands and advances state locally.
            var local = (LocalSimulationFeatureSessionDriver)FeatureDriverFactory.Create(FeatureDriverMode.LocalSimulation, initial);
            var localPublished = new List<bool>();
            local.StatePublished += s => localPublished.Add(s.IsEnabled);
            foreach (FeatureCommand cmd in commands)
            {
                await local.SubmitCommandAsync(cmd);
            }

            // 2. Replay driver consumes the recorded command log deterministically and blocks live writes.
            var replay = (ReplayFeatureSessionDriver)FeatureDriverFactory.Create(
                FeatureDriverMode.Replay,
                initial,
                replayCommands: local.RecordedCommands);
            var replayPublished = new List<bool>();
            replay.StatePublished += s => replayPublished.Add(s.IsEnabled);
            while (replay.StepNext())
            {
            }

            Assert.ThrowsAsync<InvalidOperationException>(() => replay.SubmitCommandAsync(new FeatureCommand(4, false)));

            // 3. Online driver sends commands over a transport and applies authoritative snapshots.
            var sent = new List<FeatureCommand>();
            FeatureState serverState = FeatureRules.Copy(initial);
            OnlineFeatureSessionDriver online = null;
            online = (OnlineFeatureSessionDriver)FeatureDriverFactory.Create(
                FeatureDriverMode.Online,
                initial,
                onlineSender: (cmd, _) =>
                {
                    sent.Add(cmd);
                    serverState = FeatureRules.SetEnabled(serverState, cmd.SetEnabled);
                    online.ApplyAuthoritativeSnapshot(serverState);
                    return Task.CompletedTask;
                });
            var onlinePublished = new List<bool>();
            online.StatePublished += s => onlinePublished.Add(s.IsEnabled);
            foreach (FeatureCommand cmd in commands)
            {
                await online.SubmitCommandAsync(cmd);
            }

            Assert.Multiple(() =>
            {
                Assert.That(local.CurrentState.IsEnabled, Is.True);
                Assert.That(replay.CurrentState.IsEnabled, Is.True);
                Assert.That(online.CurrentState.IsEnabled, Is.True);
                Assert.That(localPublished, Is.EqualTo(new[] { true, false, true }));
                Assert.That(replayPublished, Is.EqualTo(localPublished));
                Assert.That(onlinePublished, Is.EqualTo(localPublished));
                Assert.That(sent, Has.Count.EqualTo(3));
            });
        }
    }
}

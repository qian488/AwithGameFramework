using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Replay;
using AwithGameFrame.Networking.Realtime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using Test.Domain.Combat;
using Test.Domain.Combat.Pvp;
using DomainInput = Test.Domain.Combat.Pvp.PvpInputFrame;
using SimCue = Test.Application.Combat.Pvp.PvpCombatCue;

namespace Test.Application.Tests.Pvp
{
    public sealed class CombatDualControlTests
    {
        [Test]
        public void TwoRunsWithTheSameFramesHaveTheSameHashesAndCueOrder()
        {
            var first = new PvpCombatMatch();
            var second = new PvpCombatMatch();
            var firstCues = new List<SimCue>();
            var secondCues = new List<SimCue>();

            for (int tick = 1; tick <= 90; tick++)
            {
                PvpButtons playerOne = PvpButtons.None;
                PvpButtons playerTwo = PvpButtons.None;
                if (tick == 1) playerOne = PvpButtons.Attack;
                if (tick >= 5 && tick <= 20) playerTwo |= PvpButtons.Guard;
                if (tick == 35) playerOne = PvpButtons.EquipBow;
                if (tick == 36) playerOne = PvpButtons.Attack;
                if (tick == 67) playerTwo = PvpButtons.Dodge;

                var firstStep = first.Advance(Frame(tick, 0, playerOne, Vector3.UnitX),
                    Frame(tick, 1, playerTwo, -Vector3.UnitX));
                var secondStep = second.Advance(Frame(tick, 0, playerOne, Vector3.UnitX),
                    Frame(tick, 1, playerTwo, -Vector3.UnitX));
                Assert.That(secondStep.Snapshot.StateHash, Is.EqualTo(firstStep.Snapshot.StateHash));
                Assert.That(secondStep.Cues.Select(CueKey), Is.EqualTo(firstStep.Cues.Select(CueKey)));
                firstCues.AddRange(firstStep.Cues);
                secondCues.AddRange(secondStep.Cues);
            }

            Assert.That(second.Snapshot.StateHash, Is.EqualTo(first.Snapshot.StateHash));
            Assert.That(secondCues.Select(CueKey), Is.EqualTo(firstCues.Select(CueKey)));
            Assert.That(first.Snapshot.StateHash, Has.Length.EqualTo(64));
        }

        [Test]
        public void GuardAndDeflectUseTheExistingCombatRulesWindows()
        {
            var deflect = new PvpCombatMatch();
            PvpStepResult deflectStep = null;
            for (int tick = 1; tick <= 12; tick++)
            {
                var step = deflect.Advance(Frame(tick, 0, tick == 1 ? PvpButtons.Attack : PvpButtons.None, Vector3.UnitX),
                    Frame(tick, 1, tick >= 5 ? PvpButtons.Guard : PvpButtons.None, -Vector3.UnitX));
                if (step.Cues.Count > 0) deflectStep = step;
            }

            Assert.That(deflectStep, Is.Not.Null);
            Assert.That(deflectStep.Cues.Single().Result, Is.EqualTo(ContactResult.Deflect));
            Assert.That(deflectStep.Snapshot.PlayerOne.Health, Is.EqualTo(100));
            Assert.That(deflectStep.Snapshot.PlayerTwo.Health, Is.EqualTo(100));

            var guard = new PvpCombatMatch();
            PvpStepResult guardStep = null;
            for (int tick = 1; tick <= 12; tick++)
            {
                var step = guard.Advance(Frame(tick, 0, tick == 1 ? PvpButtons.Attack : PvpButtons.None, Vector3.UnitX),
                    Frame(tick, 1, PvpButtons.Guard, -Vector3.UnitX));
                if (step.Cues.Count > 0) guardStep = step;
            }

            Assert.That(guardStep.Cues.Single().Result, Is.EqualTo(ContactResult.Guard));
        }

        [Test]
        public void DodgeAvoidsAContactAndBowProducesAnArrowCue()
        {
            var dodge = new PvpCombatMatch();
            PvpStepResult dodgeStep = null;
            for (int tick = 1; tick <= 12; tick++)
            {
                var step = dodge.Advance(Frame(tick, 0, tick == 1 ? PvpButtons.Attack : PvpButtons.None, Vector3.UnitX),
                    Frame(tick, 1, tick == 5 ? PvpButtons.Dodge : PvpButtons.None, -Vector3.UnitX,
                        tick == 5 ? -Vector3.UnitX : Vector3.Zero));
                if (step.Cues.Count > 0) dodgeStep = step;
            }

            Assert.That(dodgeStep.Cues.Single().Result, Is.EqualTo(ContactResult.Dodge));
            Assert.That(dodgeStep.Snapshot.PlayerTwo.Health, Is.EqualTo(100));

            var bow = new PvpCombatMatch();
            PvpStepResult arrowStep = null;
            for (int tick = 1; tick <= 40; tick++)
            {
                PvpButtons buttons = tick == 1 ? PvpButtons.EquipBow : tick == 2 ? PvpButtons.Attack : PvpButtons.None;
                var step = bow.Advance(Frame(tick, 0, buttons, Vector3.UnitX),
                    Frame(tick, 1, PvpButtons.None, -Vector3.UnitX));
                if (step.Cues.Any(cue => cue.IsArrow)) arrowStep = step;
            }

            Assert.That(arrowStep, Is.Not.Null);
            Assert.That(arrowStep.Cues.Single(cue => cue.IsArrow).Result, Is.EqualTo(ContactResult.Hit));
            Assert.That(arrowStep.Snapshot.PlayerOne.ArrowsRemaining, Is.EqualTo(5));
            Assert.That(arrowStep.Snapshot.PlayerTwo.Health, Is.EqualTo(82));
        }

        [Test]
        public void FinishEndsTheMatchAndRepeatedSettlementDoesNotEmitAnotherResult()
        {
            var match = new PvpCombatMatch(new PvpCombatConfig(100, 15, 6,
                new Vector3(-1.1f, 0, 0), new Vector3(1.1f, 0, 0)));
            PvpStepResult completed = null;
            for (int tick = 1; tick <= 55; tick++)
            {
                PvpButtons buttons = tick == 1 || tick >= 30 ? PvpButtons.Attack : PvpButtons.None;
                if (tick >= 30) buttons = PvpButtons.Finish;
                var step = match.Advance(Frame(tick, 0, buttons, Vector3.UnitX),
                    Frame(tick, 1, PvpButtons.None, -Vector3.UnitX));
                if (step.Result != null) completed = step;
            }

            Assert.That(completed, Is.Not.Null);
            Assert.That(completed.Result.Winner, Is.EqualTo(0));
            Assert.That(completed.Result.Loser, Is.EqualTo(1));
            Assert.That(completed.Snapshot.Status, Is.EqualTo(PvpMatchStatus.Victory));
            Assert.That(completed.Cues.Any(cue => cue.Result == ContactResult.Finish), Is.True);

            var repeated = match.Advance(Frame(56, 0, PvpButtons.None, Vector3.UnitX),
                Frame(56, 1, PvpButtons.None, -Vector3.UnitX));
            Assert.That(repeated.Result, Is.Null);
            Assert.That(repeated.Cues, Is.Empty);
            Assert.That(repeated.Snapshot.Tick, Is.EqualTo(completed.Snapshot.Tick));
            Assert.That(match.Result.Tick, Is.EqualTo(completed.Result.Tick));
        }

        [Test]
        public void MovementStaysInsideTheCourtyard()
        {
            var match = new PvpCombatMatch();
            for (int tick = 1; tick <= 300; tick++)
                match.Advance(new DomainInput(tick, 0, PvpButtons.None, new Vector3(-1, 0, 1), Vector3.Zero),
                    DomainInput.Neutral(tick, 1));
            Assert.That(match.Snapshot.PlayerOne.Position, Is.EqualTo(new Vector3(-8.5f, 0, 10.5f)));
        }

        [Test]
        public void InputFramesMustBeTheTwoPlayersForTheNextFixedTick()
        {
            var match = new PvpCombatMatch();
            Assert.Throws<System.ArgumentException>(() => match.Advance(
                Frame(2, 0, PvpButtons.None, Vector3.UnitX), Frame(2, 1, PvpButtons.None, -Vector3.UnitX)));
            Assert.Throws<System.ArgumentException>(() => match.Advance(
                Frame(1, 1, PvpButtons.None, Vector3.UnitX), Frame(1, 0, PvpButtons.None, -Vector3.UnitX)));
        }

        [Test]
        public async Task DualClientFailureRecordsReceivedFramesAndExportsOfflineReproducibleTrace()
        {
            const int totalTicks = 30;
            const int divergeTick = 23;
            var authoritative = new RainPassPvpNetworkMatch();
            var honestFrames = new List<PvpSimulationFrame>(totalTicks);
            for (int tick = 1; tick <= totalTicks; tick++)
            {
                var c0 = new PvpFrameControls
                {
                    Buttons = (int)(tick == 1 ? PvpButtons.AttackPressed : tick == 15 ? PvpButtons.EquipBow : tick == 16 ? PvpButtons.AttackPressed : PvpButtons.None),
                    MoveX = 500,
                    AimX = 1000
                };
                var c1 = new PvpFrameControls
                {
                    Buttons = (int)(tick >= 5 && tick <= 12 ? PvpButtons.Guard : PvpButtons.None),
                    MoveX = -250,
                    AimX = -1000
                };
                var step = authoritative.Advance(PvpFrameSync.Decode(tick, 0, c0), PvpFrameSync.Decode(tick, 1, c1));
                honestFrames.Add(new PvpSimulationFrame
                {
                    Tick = tick,
                    StateHash = step.Snapshot.StateHash,
                    Controls = new[] { c0, c1 }
                });
            }

            var divergedFrames = honestFrames.Select(f => new PvpSimulationFrame
            {
                Tick = f.Tick,
                StateHash = f.Tick == divergeTick ? "deadbeef-corrupted-peer-hash" : f.StateHash,
                Controls = f.Controls
            }).ToList();

            var clientATransport = new ScriptedPvpTransportFactory("room-repro", "match-repro", "alpha", 0, honestFrames);
            var clientBTransport = new ScriptedPvpTransportFactory("room-repro", "match-repro", "beta", 1, divergedFrames);

            await using var clientA = new PvpClientSession(new Uri("ws://127.0.0.1/pvp/session"), clientATransport);
            await using var clientB = new PvpClientSession(new Uri("ws://127.0.0.1/pvp/session"), clientBTransport);

            var clientADone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var clientBDiverged = new TaskCompletionSource<ReplayDivergence>(TaskCreationOptions.RunContinuationsAsynchronously);
            clientA.SnapshotReceived += snap => { if (snap.ServerTick == totalTicks) clientADone.TrySetResult(true); };
            clientB.DivergenceDetected += div => clientBDiverged.TrySetResult(div);

            var joinA = await clientA.JoinAsync("room-repro", "alpha", "rain-pass");
            var joinB = await clientB.JoinAsync("room-repro", "beta", "rain-pass");
            Assert.That(joinA.Accepted, Is.True);
            Assert.That(joinB.Accepted, Is.True);

            Assert.That(await Task.WhenAny(clientADone.Task, Task.Delay(5000)), Is.SameAs(clientADone.Task));
            Assert.That(await Task.WhenAny(clientBDiverged.Task, Task.Delay(5000)), Is.SameAs(clientBDiverged.Task));

            Assert.That(clientA.FirstDivergence, Is.Null);
            var traceA = clientA.CaptureClientTrace();
            Assert.That(traceA.Frames, Has.Count.EqualTo(totalTicks));
            Assert.That(traceA.DroppedFrames, Is.Zero);
            Assert.That(RainPassReplayVerifier.VerifyTrace(traceA), Is.Null);

            var liveDivergence = await clientBDiverged.Task;
            Assert.That(liveDivergence.Reason, Is.EqualTo("StateMismatch"));
            Assert.That(liveDivergence.ExpectedTick, Is.EqualTo(divergeTick));
            Assert.That(liveDivergence.ExpectedHash, Is.EqualTo("deadbeef-corrupted-peer-hash"));
            Assert.That(liveDivergence.ActualHash, Is.EqualTo(honestFrames[divergeTick - 1].StateHash));

            // Export Client B's failure trace to JSON and reproduce the exact divergence offline.
            string traceJson = clientB.CaptureClientTrace().ToJson();
            var reloadedTrace = RainPassClientTrace.FromJson(traceJson);
            Assert.That(reloadedTrace.MatchId, Is.EqualTo("match-repro"));
            Assert.That(reloadedTrace.PlayerSlot, Is.EqualTo(1));
            Assert.That(reloadedTrace.Frames, Has.Count.EqualTo(divergeTick));
            Assert.That(reloadedTrace.FirstDivergence, Is.Not.Null);
            Assert.That(reloadedTrace.FirstDivergence.Tick, Is.EqualTo(divergeTick));

            var offlineReproduction = RainPassReplayVerifier.VerifyTrace(reloadedTrace);
            Assert.That(offlineReproduction, Is.Not.Null);
            Assert.That(offlineReproduction.Reason, Is.EqualTo("StateMismatch"));
            Assert.That(offlineReproduction.Tick, Is.EqualTo(divergeTick));
            Assert.That(offlineReproduction.ExpectedHash, Is.EqualTo("deadbeef-corrupted-peer-hash"));
            Assert.That(offlineReproduction.ActualHash, Is.EqualTo(honestFrames[divergeTick - 1].StateHash));
            Assert.That(offlineReproduction.Controls, Has.Length.EqualTo(2));
        }

        private static DomainInput Frame(int tick, int playerId, PvpButtons buttons, Vector3 aim) =>
            new DomainInput(tick, playerId, buttons, Vector3.Zero, aim);

        private static DomainInput Frame(int tick, int playerId, PvpButtons buttons, Vector3 aim, Vector3 move) =>
            new DomainInput(tick, playerId, buttons, move, aim);

        private static string CueKey(SimCue cue) =>
            $"{cue.Sequence}:{cue.Tick}:{cue.Attacker}:{cue.Target}:{(int)cue.Result}:{cue.IsArrow}";

        private sealed class ScriptedPvpTransportFactory : IWebSocketTransportFactory
        {
            private readonly string roomId, matchId, playerId;
            private readonly int slot;
            private readonly IReadOnlyList<PvpSimulationFrame> frames;

            public ScriptedPvpTransportFactory(string roomId, string matchId, string playerId, int slot, IReadOnlyList<PvpSimulationFrame> frames)
            {
                this.roomId = roomId;
                this.matchId = matchId;
                this.playerId = playerId;
                this.slot = slot;
                this.frames = frames;
            }

            public IWebSocketTransport Create(int maxMessageBytes) => new ScriptedTransport(roomId, matchId, playerId, slot, frames);

            private sealed class ScriptedTransport : IWebSocketTransport
            {
                private readonly BinaryRealtimeCodec codec = new BinaryRealtimeCodec();
                private readonly ConcurrentQueue<byte[]> inbox = new ConcurrentQueue<byte[]>();
                private readonly SemaphoreSlim ready = new SemaphoreSlim(0);
                private readonly string roomId, matchId, playerId;
                private readonly int slot;
                private readonly IReadOnlyList<PvpSimulationFrame> frames;
                private long pushSequence;
                private bool closed;

                public ScriptedTransport(string roomId, string matchId, string playerId, int slot, IReadOnlyList<PvpSimulationFrame> frames)
                {
                    this.roomId = roomId;
                    this.matchId = matchId;
                    this.playerId = playerId;
                    this.slot = slot;
                    this.frames = frames;
                }

                public Task ConnectAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken) => Task.CompletedTask;

                public Task SendAsync(byte[] message, CancellationToken cancellationToken)
                {
                    var decoded = codec.Decode(message);
                    if (decoded.Kind == RealtimeMessageKind.Ping)
                    {
                        Enqueue(codec.Encode(new RealtimeMessage(RealtimeMessageKind.Pong, heartbeatId: decoded.HeartbeatId)));
                        return Task.CompletedTask;
                    }
                    if (decoded.Kind != RealtimeMessageKind.Business) return Task.CompletedTask;
                    var envelope = JObject.Parse(Encoding.UTF8.GetString(decoded.Payload));
                    if ((string)envelope["type"] == "join")
                    {
                        EnqueuePush("joinResponse", new PvpJoinResponse
                        {
                            Accepted = true, ProtocolVersion = GameProtocol.Version, RoomId = roomId, MatchId = matchId,
                            PlayerId = playerId, PlayerSlot = slot, SessionEpoch = 1, ResumeToken = "r1", RoomState = "Running"
                        });
                        var batch = new JObject
                        {
                            ["header"] = JObject.FromObject(new PvpSnapshotMessage
                            {
                                ProtocolVersion = GameProtocol.Version, RoomId = roomId, MatchId = matchId, SessionEpoch = 1,
                                SnapshotSequence = 1, ServerTick = frames[frames.Count - 1].Tick, PlayerCount = 2,
                                RoomState = "Running", PeerConnected = true, StateHash = frames[frames.Count - 1].StateHash
                            }),
                            ["playerIds"] = JArray.FromObject(new[] { "alpha", "beta" }),
                            ["frames"] = JArray.FromObject(frames),
                            ["endReason"] = null
                        };
                        EnqueuePush("frames", batch);
                    }
                    return Task.CompletedTask;
                }

                public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
                {
                    await ready.WaitAsync(cancellationToken).ConfigureAwait(false);
                    if (closed && inbox.IsEmpty) return null;
                    return inbox.TryDequeue(out var bytes) ? bytes : null;
                }

                public Task CloseAsync(CancellationToken cancellationToken)
                {
                    closed = true;
                    ready.Release();
                    return Task.CompletedTask;
                }

                public ValueTask DisposeAsync()
                {
                    closed = true;
                    ready.Release();
                    return default;
                }

                private void EnqueuePush(string type, object message)
                {
                    var envelope = new JObject
                    {
                        ["type"] = type,
                        ["message"] = message is JToken token ? token : JToken.FromObject(message)
                    };
                    byte[] payload = Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None));
                    Enqueue(codec.Encode(new RealtimeMessage(RealtimeMessageKind.Push, payload, Interlocked.Increment(ref pushSequence))));
                }

                private void Enqueue(byte[] raw)
                {
                    inbox.Enqueue(raw);
                    ready.Release();
                }
            }
        }
    }
}

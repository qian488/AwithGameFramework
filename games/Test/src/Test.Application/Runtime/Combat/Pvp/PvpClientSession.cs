using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Replay;
using AwithGameFrame.Networking.Realtime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Test.Application.Protocol;
using Test.Domain.Combat.Pvp;
using WireInput = Test.Application.Protocol.PvpInputFrame;
using WirePlayer = Test.Application.Protocol.PvpPlayerSnapshot;
using WireCue = Test.Application.Protocol.PvpCombatCue;

namespace Test.Application.Combat.Pvp
{
    public sealed class PvpClientSession : IAsyncDisposable
    {
        private const int DefaultMaxRecordedFrames = 36000;
        private readonly object traceSync = new object();
        private readonly RealtimeClient realtime;
        private readonly IReadOnlyDictionary<string, string> headers;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly TaskCompletionSource<PvpJoinResponse> initialJoin =
            new TaskCompletionSource<PvpJoinResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        private PvpJoinResponse active;
        private PvpJoinResponse lastAcceptedJoin;
        private Task running;
        private long sequence;
        private long lastSnapshot;
        private RainPassPvpNetworkMatch simulation;
        private DeterministicTickVerifier tickVerifier;
        private ReplayLog<PvpSimulationFrame> frameLog;
        private ReplayDivergence firstDivergence;
        private PvpFrameControls[] firstDivergenceControls;
        private string simulationMatchId;
        private string rulesFingerprint;
        private bool tournament;
        private PvpTournamentState tournamentState;
        private int simulationTick;
        private int replayedFrames;
        private int disposed;

        public PvpClientSession(Uri websocketUri, IWebSocketTransportFactory transportFactory = null)
            : this(websocketUri, transportFactory, null) { }

        public PvpClientSession(Uri websocketUri, IWebSocketTransportFactory transportFactory, string accessToken)
        {
            if (!string.IsNullOrEmpty(accessToken))
            {
                if (websocketUri?.Scheme != "wss")
                    throw new ArgumentException("PvP access tokens require WSS.", nameof(websocketUri));
                headers = new Dictionary<string, string> { ["Authorization"] = "Bearer " + accessToken };
            }
            realtime = new RealtimeClient(websocketUri, transportFactory ?? new ClientWebSocketTransportFactory(), new BinaryRealtimeCodec(),
                new ConnectionRecovery(), new RealtimeOptions(16384, maxReconnectAttempts: 0,
                    connectTimeout: TimeSpan.FromSeconds(2), heartbeatInterval: TimeSpan.FromSeconds(2),
                    heartbeatTimeout: TimeSpan.FromSeconds(2)));
        }

        public bool IsConnected => Volatile.Read(ref active)?.Accepted == true && realtime.IsConnected;
        public long SessionEpoch => Volatile.Read(ref active)?.SessionEpoch ?? 0;
        public string RoomId => Volatile.Read(ref active)?.RoomId;
        public string PlayerId => Volatile.Read(ref active)?.PlayerId;
        public int PlayerSlot => Volatile.Read(ref active)?.PlayerSlot ?? -1;
        public string MatchId => Volatile.Read(ref active)?.MatchId;
        public int SimulationTick => Volatile.Read(ref simulationTick);
        public int ReplayedFrames => Volatile.Read(ref replayedFrames);
        public ReplayDivergence FirstDivergence { get { lock (traceSync) return firstDivergence; } }

        public event Action<PvpRoomMessage> RoomChanged;
        public event Action<PvpSnapshotMessage> SnapshotReceived;
        public event Action<WirePlayer> PlayerReceived;
        public event Action<WireCue> CueReceived;
        public event Action<IReadOnlyList<Vector3>> ArrowsReceived;
        public event Action<PvpRecoveryResponse> RecoveryReceived;
        public event Action<PvpMatchResultMessage> ResultReceived;
        public event Action<PvpTournamentState> TournamentChanged;
        public event Action<PvpSnapshotMessage, BBadsLaneState> BBadsLaneReceived;
        public event Action<ReplayDivergence> DivergenceDetected;

        public RainPassClientTrace CaptureClientTrace()
        {
            var current = Volatile.Read(ref active) ?? Volatile.Read(ref lastAcceptedJoin);
            lock (traceSync)
            {
                var frames = frameLog == null ? new List<PvpSimulationFrame>() : new List<PvpSimulationFrame>(frameLog.Snapshot());
                RainPassReplayDifference diff = firstDivergence == null ? null : new RainPassReplayDifference(
                    firstDivergence.Reason, firstDivergence.ExpectedTick, firstDivergence.RecordedTick,
                    firstDivergence.SimulatedTick, firstDivergence.ExpectedHash, firstDivergence.ActualHash,
                    CloneControls(firstDivergenceControls));
                return new RainPassClientTrace
                {
                    FormatVersion = frameLog?.FormatVersion ?? 1,
                    RulesFingerprint = rulesFingerprint,
                    RoomId = current?.RoomId,
                    MatchId = simulationMatchId ?? current?.MatchId,
                    PlayerId = current?.PlayerId,
                    PlayerSlot = current?.PlayerSlot ?? -1,
                    DroppedFrames = frameLog?.DroppedCount ?? 0,
                    Frames = frames,
                    FirstDivergence = diff
                };
            }
        }

        public async Task<PvpJoinResponse> JoinAsync(string requestedRoomId, string requestedPlayerId, string mode = "rain-pass",
            CancellationToken cancellationToken = default, string resumeToken = null)
        {
            if (running != null) throw new InvalidOperationException("This PvP session has already been started.");
            if (mode == "rain-pass" || mode == null) ResetRainPassSimulation(null);
            tournament = mode == PvpTournamentRules.Tournament;
            using var cancelInitialJoin = cancellationToken.Register(() =>
            {
                if (!initialJoin.Task.IsCompletedSuccessfully) lifetime.Cancel();
            });
            running = RunAsync(new PvpJoinRequest
            {
                ProtocolVersion = GameProtocol.Version, RoomId = requestedRoomId, PlayerId = requestedPlayerId,
                Mode = mode, ResumeToken = resumeToken
            });
            return await initialJoin.Task.ConfigureAwait(false);
        }

        public Task ReadyTournamentAsync(CancellationToken cancellationToken = default)
        {
            var state = Volatile.Read(ref tournamentState);
            if (!IsConnected || state?.Phase != PvpTournament.AwaitingReady)
                throw new InvalidOperationException("The tournament is not waiting for players to ready up.");
            return SendAsync("tournamentReady", new PvpTournamentReady
            {
                TournamentId = state.TournamentId, TournamentVersion = state.TournamentVersion
            }, cancellationToken);
        }

        /// <summary>Requests a server-hosted PvP bot opponent of the given difficulty for the open seat in the current room.</summary>
        public Task AddBotAsync(AwithGameFrame.Gameplay.Diagnostics.PvpBotDifficulty difficulty = AwithGameFrame.Gameplay.Diagnostics.PvpBotDifficulty.Normal,
            CancellationToken cancellationToken = default)
        {
            if (!IsConnected) throw new InvalidOperationException("The PvP session is not connected.");
            return SendAsync("addBot", new { difficulty = difficulty.ToString().ToLowerInvariant() }, cancellationToken);
        }

        public Task SendInputAsync(long simulationTick, PvpButtons buttons, int moveX, int moveY, int aimX, int aimY,
            CancellationToken cancellationToken = default, string expectedMatchId = null)
        {
            var current = Volatile.Read(ref active);
            if (expectedMatchId != null && expectedMatchId != current?.MatchId) return Task.CompletedTask;
            if (current == null || !realtime.IsConnected) throw new RealtimeDisconnectedException("The PvP session is reconnecting.");
            return SendAsync("input", new WireInput
            {
                ProtocolVersion = GameProtocol.Version, RoomId = current.RoomId, MatchId = current.MatchId,
                PlayerId = current.PlayerId, SessionEpoch = current.SessionEpoch, SimulationTick = simulationTick,
                InputSequence = Interlocked.Increment(ref sequence), Buttons = (int)buttons,
                MoveX = moveX, MoveY = moveY, AimX = aimX, AimY = aimY
            }, cancellationToken);
        }

        public async Task LeaveAsync()
        {
            if (!IsConnected) return;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await SendAsync("leave", null, deadline.Token).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            lifetime.Cancel();
            await realtime.DisposeAsync().ConfigureAwait(false);
            if (running != null) await running.ConfigureAwait(false);
            lifetime.Dispose();
        }

        private async Task RunAsync(PvpJoinRequest request)
        {
            var token = lifetime.Token;
            Exception failure = null;
            try
            {
                int attempts = tournament ? 20 : 4;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    if (attempt != 0) await Task.Delay(tournament ? 500 : attempt * 250, token).ConfigureAwait(false);
                    var reply = new TaskCompletionSource<PvpJoinResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Task connection = realtime.RunSessionAsync(0, (push, cancellation) =>
                        ApplyAsync(push, reply, cancellation), headers, token);
                    try
                    {
                        while (!realtime.IsConnected)
                        {
                            if (connection.IsCompleted) await connection.ConfigureAwait(false);
                            await Task.Delay(20, token).ConfigureAwait(false);
                        }
                        request.LastSimulationTick = SimulationTick;
                        request.LastMatchId = simulationMatchId;
                        await SendAsync("join", request, token).ConfigureAwait(false);
                        var join = await AwaitJoinAsync(reply.Task, connection, token).ConfigureAwait(false);
                        initialJoin.TrySetResult(join);
                        if (!join.Accepted)
                        {
                            if (request.ResumeToken != null) ReportRecovery(join.Reason);
                            return;
                        }
                        request.ResumeToken = join.ResumeToken;
                        request.LastSnapshotSequence = Interlocked.Read(ref lastSnapshot);
                        request.LastInputSequence = Interlocked.Read(ref sequence);
                        attempt = 0;
                        await connection.ConfigureAwait(false);
                    }
                    catch (Exception error) when (error is IOException || error is TimeoutException ||
                        error is System.Net.WebSockets.WebSocketException || error is PushRecoveryException ||
                        error is PushApplicationException { InnerException: FrameGapException })
                    {
                        failure = error;
                        if (request.ResumeToken == null) break;
                    }
                    finally
                    {
                        Volatile.Write(ref active, null);
                        await realtime.StopAsync().ConfigureAwait(false);
                        if (connection.IsFaulted) _ = connection.Exception;
                    }
                }
                if (request.ResumeToken != null) ReportRecovery("ReconnectFailed");
                initialJoin.TrySetException(failure ?? new RealtimeDisconnectedException("The PvP connection could not be established."));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { initialJoin.TrySetCanceled(token); }
            catch (Exception error)
            {
                initialJoin.TrySetException(error);
                if (!token.IsCancellationRequested)
                    ReportRecovery(error is PushApplicationException && error.InnerException != null
                        ? error.InnerException.Message : error.Message);
            }
        }

        private void ReportRecovery(string reason) =>
            RecoveryReceived?.Invoke(new PvpRecoveryResponse { Accepted = false, Reason = reason });

        private static async Task<PvpJoinResponse> AwaitJoinAsync(Task<PvpJoinResponse> reply, Task connection, CancellationToken token)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            var delay = Task.Delay(TimeSpan.FromSeconds(3), timeout.Token);
            var completed = await Task.WhenAny(reply, connection, delay).ConfigureAwait(false);
            timeout.Cancel();
            if (completed == reply) return await reply.ConfigureAwait(false);
            if (completed == connection) await connection.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("The PvP room did not reply.");
        }

        private Task SendAsync(string type, object message, CancellationToken token)
        {
            var command = message == null ? new JObject() : JObject.FromObject(message);
            command["type"] = type;
            return realtime.SendAsync(Encoding.UTF8.GetBytes(command.ToString(Formatting.None)), token);
        }

        private Task ApplyAsync(RealtimePush push, TaskCompletionSource<PvpJoinResponse> reply, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var envelope = JObject.Parse(Encoding.UTF8.GetString(push.Payload));
            var message = envelope["message"];
            switch ((string)envelope["type"])
            {
                case "joinResponse":
                    var join = message.ToObject<PvpJoinResponse>();
                    if (join.Accepted)
                    {
                        Volatile.Write(ref active, join);
                        Volatile.Write(ref lastAcceptedJoin, join);
                        if (simulation != null && string.IsNullOrEmpty(simulationMatchId))
                            simulationMatchId = join.MatchId;
                    }
                    reply.TrySetResult(join);
                    break;
                case "tournamentState":
                    ApplyTournament(message.ToObject<PvpTournamentState>());
                    break;
                case "snapshot":
                    if (simulation != null) throw new RealtimeProtocolException("Rain Pass expects input frames.");
                    ApplySnapshot(message);
                    break;
                case "frames":
                    ApplyFrameBatch(message);
                    break;
                case "frameReplay":
                    ApplyFrames(message.ToObject<PvpSimulationFrame[]>(), null);
                    break;
                case "result":
                    if (Volatile.Read(ref active) != null) ResultReceived?.Invoke(message.ToObject<PvpMatchResultMessage>());
                    break;
            }
            return Task.CompletedTask;
        }

        private void ApplyTournament(PvpTournamentState state)
        {
            var current = Volatile.Read(ref active);
            if (!tournament || current == null || state.RoomId != current.RoomId) return;
            var previous = Volatile.Read(ref tournamentState);
            if (previous != null && (previous.TournamentId != state.TournamentId ||
                previous.TournamentVersion > state.TournamentVersion)) return;
            if (state.MatchId != simulationMatchId)
            {
                if (state.Mode == PvpTournamentRules.RainPass && state.MatchId != null)
                    ResetRainPassSimulation(state.MatchId);
                else
                    ClearRainPassSimulation(state.MatchId);
                Volatile.Write(ref simulationTick, 0);
                Interlocked.Exchange(ref lastSnapshot, 0);
            }
            Volatile.Write(ref active, new PvpJoinResponse
            {
                Accepted = true, ProtocolVersion = current.ProtocolVersion, RoomId = current.RoomId,
                MatchId = state.MatchId, PlayerId = current.PlayerId, PlayerSlot = current.PlayerSlot,
                SessionEpoch = current.SessionEpoch, ResumeToken = current.ResumeToken, RoomState = state.Phase
            });
            Volatile.Write(ref tournamentState, state);
            TournamentChanged?.Invoke(state);
        }

        private void ApplySnapshot(JToken message)
        {
            var header = message["header"].ToObject<PvpSnapshotMessage>();
            var joined = Volatile.Read(ref active);
            if (!IsCurrent(header, joined)) return;

            var players = message["players"].ToObject<WirePlayer[]>();
            var cues = message["cues"].ToObject<WireCue[]>();
            if (players.Length != 2 || cues.Length != header.CueCount)
                throw new RealtimeProtocolException("Incomplete PvP snapshot.");
            var positions = message["arrows"].Select(arrow =>
                new Vector3((float)arrow["x"], (float)arrow["y"], (float)arrow["z"])).ToArray();
            if (header.Mode == PvpTournamentRules.BBads)
            {
                var lane = message["bbadsLane"]?.ToObject<BBadsLaneState>();
                if (lane?.Units == null || lane.Projectiles == null)
                    throw new RealtimeProtocolException("Incomplete BBads battle state.");
                BBadsLaneReceived?.Invoke(header, lane);
            }
            Publish(header, joined, players, cues, positions, (string)message["endReason"]);
        }

        private void ApplyFrameBatch(JToken message)
        {
            var header = message["header"].ToObject<PvpSnapshotMessage>();
            var joined = Volatile.Read(ref active);
            if (!IsCurrent(header, joined)) return;
            var playerIds = message["playerIds"].ToObject<string[]>();
            if (playerIds.Length != 2) throw new RealtimeProtocolException("A Rain Pass room requires two slots.");
            var contacts = new List<PvpNetworkCue>();
            ApplyFrames(message["frames"].ToObject<PvpSimulationFrame[]>(), contacts);
            var local = simulation.Snapshot;
            if (local.Tick != header.ServerTick)
            {
                var gap = new ReplayDivergence("NonContinuousTick", (int)header.ServerTick, local.Tick, local.Tick, header.StateHash, local.StateHash,
                    $"Expected Rain Pass tick {header.ServerTick}, applied {local.Tick}.");
                RecordDivergence(gap, null);
                throw new FrameGapException(gap.Detail);
            }
            if (local.StateHash != header.StateHash)
            {
                var mismatch = new ReplayDivergence("StateMismatch", local.Tick, (int)header.ServerTick, local.Tick, header.StateHash, local.StateHash,
                    $"Rain Pass header hash differs at tick {local.Tick}.");
                RecordDivergence(mismatch, null);
                throw new RealtimeProtocolException(mismatch.ToString());
            }
            header.StateHash = local.StateHash;
            header.CueCount = contacts.Count;
            var players = new[] { PvpFrameSync.Project(header, local.PlayerOne, playerIds[0]),
                PvpFrameSync.Project(header, local.PlayerTwo, playerIds[1]) };
            var cues = contacts.Select(cue => new WireCue
            {
                ProtocolVersion = header.ProtocolVersion, RoomId = header.RoomId, MatchId = header.MatchId,
                SessionEpoch = header.SessionEpoch, SnapshotSequence = header.SnapshotSequence,
                CueSequence = cue.Sequence, ServerTick = cue.Tick, PlayerId = playerIds[cue.Attacker],
                CueType = cue.Result.ToString(), Value = cue.Target, IsArrow = cue.IsArrow
            }).ToArray();
            Publish(header, joined, players, cues, local.Arrows.Select(arrow => arrow.Position).ToArray(),
                (string)message["endReason"]);
        }

        private void ApplyFrames(PvpSimulationFrame[] frames, List<PvpNetworkCue> contacts)
        {
            if (simulation == null) throw new RealtimeProtocolException("Unexpected Rain Pass input frames.");
            foreach (var frame in frames)
            {
                if (frame == null)
                    throw new RealtimeProtocolException("Received null Rain Pass simulation frame.");
                if (frame.Tick <= SimulationTick) continue;

                lock (traceSync)
                {
                    frameLog?.TryAppend(CloneFrame(frame));
                }

                PvpNetworkStepResult step = null;
                ReplayDivergence divergence = tickVerifier.VerifyNextTick(frame.Tick, frame.StateHash, nextTick =>
                {
                    if (frame.Controls?.Length != 2 || frame.Controls[0] == null || frame.Controls[1] == null)
                        return (false, null, "InvalidControls");
                    step = simulation.Advance(
                        PvpFrameSync.Decode(nextTick, 0, frame.Controls[0]),
                        PvpFrameSync.Decode(nextTick, 1, frame.Controls[1]));
                    if (step.Snapshot.Tick != nextTick)
                        return (false, step.Snapshot.StateHash, "StateMismatch");
                    return (true, step.Snapshot.StateHash, null);
                });

                if (divergence != null)
                {
                    RecordDivergence(divergence, frame.Controls);
                    if (divergence.Reason == "NonContinuousTick")
                        throw new FrameGapException($"Missing Rain Pass input before tick {frame.Tick}.");
                    throw new RealtimeProtocolException(divergence.ToString());
                }

                Volatile.Write(ref simulationTick, frame.Tick);
                if (contacts == null) Interlocked.Increment(ref replayedFrames);
                else if (step != null) contacts.AddRange(step.Cues);
            }
        }

        private void ResetRainPassSimulation(string matchId)
        {
            var nextSim = new RainPassPvpNetworkMatch();
            var initial = nextSim.Snapshot;
            string fp = DeterministicDigest.CombineFingerprint(RainPassReplayVerifier.RulesVersion, initial.StateHash);
            lock (traceSync)
            {
                simulation = nextSim;
                simulationMatchId = matchId;
                rulesFingerprint = fp;
                tickVerifier = new DeterministicTickVerifier(initial.Tick, initial.StateHash);
                frameLog = new ReplayLog<PvpSimulationFrame>(1, fp, DefaultMaxRecordedFrames);
                firstDivergence = null;
                firstDivergenceControls = null;
            }
        }

        private void ClearRainPassSimulation(string matchId)
        {
            lock (traceSync)
            {
                simulation = null;
                simulationMatchId = matchId;
                rulesFingerprint = null;
                tickVerifier = null;
                frameLog = null;
                firstDivergence = null;
                firstDivergenceControls = null;
            }
        }

        private void RecordDivergence(ReplayDivergence divergence, PvpFrameControls[] controls)
        {
            bool isFirst = false;
            lock (traceSync)
            {
                if (firstDivergence == null)
                {
                    firstDivergence = divergence;
                    firstDivergenceControls = CloneControls(controls);
                    isFirst = true;
                }
            }
            if (isFirst) DivergenceDetected?.Invoke(divergence);
        }

        private static PvpSimulationFrame CloneFrame(PvpSimulationFrame frame) => new PvpSimulationFrame
        {
            Tick = frame.Tick,
            StateHash = frame.StateHash,
            Controls = CloneControls(frame.Controls)
        };

        private static PvpFrameControls[] CloneControls(PvpFrameControls[] controls)
        {
            if (controls == null) return null;
            var copy = new PvpFrameControls[controls.Length];
            for (int i = 0; i < controls.Length; i++)
            {
                var c = controls[i];
                if (c != null)
                {
                    copy[i] = new PvpFrameControls
                    {
                        Buttons = c.Buttons,
                        MoveX = c.MoveX,
                        MoveY = c.MoveY,
                        AimX = c.AimX,
                        AimY = c.AimY
                    };
                }
            }
            return copy;
        }

        private bool IsCurrent(PvpSnapshotMessage header, PvpJoinResponse joined) =>
            joined != null && header.MatchId == joined.MatchId && header.SessionEpoch == joined.SessionEpoch &&
            header.SnapshotSequence > Interlocked.Read(ref lastSnapshot);

        private void Publish(PvpSnapshotMessage header, PvpJoinResponse joined, WirePlayer[] players, WireCue[] cues,
            Vector3[] arrowPositions, string endReason)
        {
            Interlocked.Exchange(ref lastSnapshot, header.SnapshotSequence);

            int playerCount = 0;
            foreach (var player in players)
                if (!string.IsNullOrEmpty(player.PlayerId)) playerCount++;
            RoomChanged?.Invoke(new PvpRoomMessage
            {
                ProtocolVersion = GameProtocol.Version, RoomId = header.RoomId, MatchId = header.MatchId,
                SessionEpoch = header.SessionEpoch, ServerTick = header.ServerTick, RoomState = header.RoomState,
                PlayerCount = playerCount, MaxPlayers = 2, PlayerId = joined.PlayerId, PlayerSlot = joined.PlayerSlot,
                Reason = endReason
            });
            SnapshotReceived?.Invoke(header);
            foreach (var player in players) PlayerReceived?.Invoke(player);
            foreach (var cue in cues) CueReceived?.Invoke(cue);

            ArrowsReceived?.Invoke(Array.AsReadOnly(arrowPositions));
        }

        private sealed class FrameGapException : Exception
        {
            internal FrameGapException(string message) : base(message) { }
        }

        private sealed class ConnectionRecovery : IPushRecovery
        {
            public Task<PushRecoveryBatch> RecoverAsync(long afterSequence, CancellationToken cancellationToken)
            {
                if (afterSequence != 0)
                    throw new PushRecoveryException("A connection gap requires reconnecting to restore the input stream or current match state.");
                return Task.FromResult(new PushRecoveryBatch(0, Array.Empty<RealtimePush>()));
            }
        }
    }

    public sealed class PvpMatchResultMessage
    {
        [JsonProperty("tick")] public int Tick { get; set; }
        [JsonProperty("winner")] public int Winner { get; set; }
        [JsonProperty("loser")] public int Loser { get; set; }
        [JsonProperty("reason")] public string Reason { get; set; }
    }
}

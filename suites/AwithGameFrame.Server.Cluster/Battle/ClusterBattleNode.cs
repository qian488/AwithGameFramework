using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Server.Cluster.Logic;
using AwithGameFrame.Server.Cluster.Topology;

namespace AwithGameFrame.Server.Cluster.Battle
{
    /// <summary>Verified claims extracted from a signed cluster battle room admission token.</summary>
    public sealed class ClusterAdmissionClaim
    {
        /// <summary>Initializes an admission claim.</summary>
        public ClusterAdmissionClaim(string roomId, string playerId, int seat, string battleNodeId, DateTimeOffset expiresUtc)
        {
            RoomId = roomId;
            PlayerId = playerId;
            Seat = seat;
            BattleNodeId = battleNodeId;
            ExpiresUtc = expiresUtc;
        }

        /// <summary>Gets the target room identifier.</summary>
        public string RoomId { get; }

        /// <summary>Gets the authorized player identifier.</summary>
        public string PlayerId { get; }

        /// <summary>Gets the assigned player seat index.</summary>
        public int Seat { get; }

        /// <summary>Gets the battle node identifier pinned to this admission token.</summary>
        public string BattleNodeId { get; }

        /// <summary>Gets the UTC expiration timestamp.</summary>
        public DateTimeOffset ExpiresUtc { get; }
    }

    /// <summary>
    /// HMAC-SHA256 admission token issuer and constant-time verifier binding a player join request
    /// to a specific battle node and room before dispatching into <see cref="ShardedBattleHostPool"/>.
    /// </summary>
    public static class ClusterAdmissionToken
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        /// <summary>Issues a Base64Url signed token bound to <paramref name="battleNodeId"/> and <paramref name="roomId"/>.</summary>
        public static string Issue(
            string roomId,
            string playerId,
            int seat,
            string battleNodeId,
            DateTimeOffset expiresUtc,
            byte[] secret)
        {
            ValidateField(roomId, nameof(roomId));
            ValidateField(playerId, nameof(playerId));
            ValidateField(battleNodeId, nameof(battleNodeId));
            if (seat < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(seat), "Seat index cannot be negative.");
            }

            ValidateSecret(secret);
            long expiresUnix = expiresUtc.ToUniversalTime().ToUnixTimeSeconds();
            string payload = string.Join(
                "|",
                roomId,
                playerId,
                seat.ToString(CultureInfo.InvariantCulture),
                battleNodeId,
                expiresUnix.ToString(CultureInfo.InvariantCulture));
            byte[] payloadBytes = Utf8.GetBytes(payload);
            byte[] signature = ComputeHmac(payloadBytes, secret);
            return ToBase64Url(payloadBytes) + "." + ToBase64Url(signature);
        }

        /// <summary>Verifies signature integrity, expiration, and optional expected battle node ID in constant time.</summary>
        public static bool TryVerify(
            string token,
            byte[] secret,
            DateTimeOffset utcNow,
            out ClusterAdmissionClaim claim,
            string expectedBattleNodeId = null)
        {
            claim = null;
            if (string.IsNullOrWhiteSpace(token) || secret == null || secret.Length < 16)
            {
                return false;
            }

            int dot = token.IndexOf('.', StringComparison.Ordinal);
            if (dot <= 0 || dot != token.LastIndexOf('.') || dot == token.Length - 1)
            {
                return false;
            }

            byte[] payloadBytes;
            byte[] providedSignature;
            try
            {
                payloadBytes = FromBase64Url(token.Substring(0, dot));
                providedSignature = FromBase64Url(token.Substring(dot + 1));
            }
            catch (FormatException)
            {
                return false;
            }

            byte[] expectedSignature = ComputeHmac(payloadBytes, secret);
            if (!CryptographicOperations.FixedTimeEquals(providedSignature, expectedSignature))
            {
                return false;
            }

            string payload;
            try
            {
                payload = Utf8.GetString(payloadBytes);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            string[] parts = payload.Split('|');
            if (parts.Length != 5)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(parts[0]) ||
                string.IsNullOrWhiteSpace(parts[1]) ||
                string.IsNullOrWhiteSpace(parts[3]))
            {
                return false;
            }

            if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int seat) ||
                !long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long expiresUnix))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(expectedBattleNodeId) &&
                !string.Equals(parts[3], expectedBattleNodeId, StringComparison.Ordinal))
            {
                return false;
            }

            DateTimeOffset expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expiresUnix);
            if (utcNow.ToUniversalTime() >= expiresUtc)
            {
                return false;
            }

            claim = new ClusterAdmissionClaim(parts[0], parts[1], seat, parts[3], expiresUtc);
            return true;
        }

        private static byte[] ComputeHmac(byte[] data, byte[] secret)
        {
            using var hmac = new HMACSHA256(secret);
            return hmac.ComputeHash(data);
        }

        private static void ValidateField(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Contains('|', StringComparison.Ordinal))
            {
                throw new ArgumentException("Field must be non-empty and cannot contain '|'.", paramName);
            }
        }

        private static void ValidateSecret(byte[] secret)
        {
            if (secret == null || secret.Length < 16)
            {
                throw new ArgumentException("Admission signing secret must be at least 16 bytes.", nameof(secret));
            }
        }

        private static string ToBase64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] FromBase64Url(string text)
        {
            string padded = text.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2:
                    padded += "==";
                    break;
                case 3:
                    padded += "=";
                    break;
                case 1:
                    throw new FormatException("Invalid Base64Url length.");
            }

            return Convert.FromBase64String(padded);
        }
    }

    /// <summary>
    /// Sharded single-threaded worker pool for authoritative room <see cref="GameHost"/> instances.
    /// Routes each room deterministically via FNV-1a to one owning shard thread that executes fixed-step ticks,
    /// queued commands, and single-room fault circuit breaking without locks inside simulation logic.
    /// </summary>
    public sealed class ShardedBattleHostPool : IAsyncDisposable
    {
        private sealed class HostSynchronizationContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<KeyValuePair<SendOrPostCallback, object>> queue =
                new ConcurrentQueue<KeyValuePair<SendOrPostCallback, object>>();

            public override void Post(SendOrPostCallback d, object state)
            {
                queue.Enqueue(new KeyValuePair<SendOrPostCallback, object>(d, state));
            }

            public override void Send(SendOrPostCallback d, object state)
            {
                d(state);
            }

            public void Drain(int maxCallbacks)
            {
                for (int i = 0; i < maxCallbacks && queue.TryDequeue(out KeyValuePair<SendOrPostCallback, object> item); i++)
                {
                    item.Key(item.Value);
                }
            }
        }

        private sealed class RoomSlot
        {
            public RoomSlot(string roomId, GameHost host, double createdAtSeconds)
            {
                RoomId = roomId;
                Host = host;
                CreatedAtSeconds = createdAtSeconds;
            }

            public string RoomId { get; }
            public GameHost Host { get; }
            public double CreatedAtSeconds { get; }
            public int ConsecutiveFaults { get; set; }
            public bool Stopping { get; set; }
        }

        private sealed class ShardWorker
        {
            private readonly ShardedBattleHostPool owner;
            private readonly int shardIndex;
            private readonly double stepSeconds;
            private readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();
            private readonly Dictionary<string, RoomSlot> rooms = new Dictionary<string, RoomSlot>(StringComparer.Ordinal);
            private readonly ManualResetEventSlim stopped = new ManualResetEventSlim(false);
            private readonly Thread thread;
            private volatile bool stopRequested;
            private int roomCount;

            public ShardWorker(ShardedBattleHostPool owner, int shardIndex)
            {
                this.owner = owner;
                this.shardIndex = shardIndex;
                stepSeconds = 1d / owner.tickRate;
                thread = new Thread(RunLoop)
                {
                    IsBackground = true,
                    Name = "AwithCluster-BattleShard-" + shardIndex.ToString(CultureInfo.InvariantCulture)
                };
                thread.Start();
            }

            public int RoomCount => Volatile.Read(ref roomCount);

            public void Post(Action action)
            {
                commands.Enqueue(action);
            }

            public Task StopAsync()
            {
                stopRequested = true;
                return Task.Run(() => stopped.Wait());
            }

            private void RunLoop()
            {
                SynchronizationContext previousContext = SynchronizationContext.Current;
                var syncContext = new HostSynchronizationContext();
                SynchronizationContext.SetSynchronizationContext(syncContext);
                var clock = Stopwatch.StartNew();
                double nextTick = clock.Elapsed.TotalSeconds + stepSeconds;

                try
                {
                    while (!stopRequested)
                    {
                        DrainCommandsAndContext(syncContext);

                        double now = clock.Elapsed.TotalSeconds;
                        int ticks = 0;
                        while (now >= nextTick && ticks < 4 && !stopRequested)
                        {
                            TickRooms();
                            nextTick += stepSeconds;
                            ticks++;
                        }

                        if (ticks == 4 && now >= nextTick)
                        {
                            nextTick = now + stepSeconds;
                        }

                        DrainCommandsAndContext(syncContext);
                        Thread.Sleep(1);
                    }
                }
                finally
                {
                    DrainCommandsAndContext(syncContext);
                    StopAllRoomsBlocking(syncContext);
                    SynchronizationContext.SetSynchronizationContext(previousContext);
                    stopped.Set();
                }
            }

            internal void ExecuteCreateRoom(
                string roomId,
                Action<GameHost> configureHost,
                TaskCompletionSource<int> completion,
                CancellationToken cancellationToken)
            {
                if (stopRequested)
                {
                    completion.TrySetException(new ObjectDisposedException(nameof(ShardedBattleHostPool)));
                    return;
                }

                if (rooms.ContainsKey(roomId))
                {
                    completion.TrySetException(new InvalidOperationException($"Room '{roomId}' already exists on shard {shardIndex}."));
                    return;
                }

                var host = new GameHost(dispatchBudgetPerTick: owner.dispatchBudgetPerTick);
                try
                {
                    configureHost(host);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                    return;
                }

                var slot = new RoomSlot(roomId, host, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
                rooms.Add(roomId, slot);
                Interlocked.Exchange(ref roomCount, rooms.Count);
                _ = StartRoomAsync(slot, completion, cancellationToken);
            }

            internal void ExecuteCommand(
                string roomId,
                Action<GameHost> action,
                TaskCompletionSource<bool> completion,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                if (!rooms.TryGetValue(roomId, out RoomSlot slot) || slot.Stopping)
                {
                    completion.TrySetException(new KeyNotFoundException($"Room '{roomId}' is not active on shard {shardIndex}."));
                    return;
                }

                try
                {
                    action(slot.Host);
                    completion.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            }

            internal void ExecuteRemoveRoom(string roomId, TaskCompletionSource<bool> completion)
            {
                if (!rooms.TryGetValue(roomId, out RoomSlot slot))
                {
                    completion.TrySetResult(false);
                    return;
                }

                _ = EvictRoomAsync(slot, "removed", null, completion);
            }

            private async Task StartRoomAsync(RoomSlot slot, TaskCompletionSource<int> completion, CancellationToken cancellationToken)
            {
                try
                {
                    await slot.Host.StartAsync(cancellationToken).ConfigureAwait(true);
                    completion.TrySetResult(shardIndex);
                }
                catch (Exception ex)
                {
                    rooms.Remove(slot.RoomId);
                    Interlocked.Exchange(ref roomCount, rooms.Count);
                    completion.TrySetException(ex);
                }
            }

            private void TickRooms()
            {
                if (rooms.Count == 0)
                {
                    return;
                }

                var snapshot = new List<RoomSlot>(rooms.Values);
                double wallNow = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    RoomSlot slot = snapshot[i];
                    if (slot.Stopping)
                    {
                        continue;
                    }

                    if (owner.maxRoomDuration.HasValue && (wallNow - slot.CreatedAtSeconds) >= owner.maxRoomDuration.Value.TotalSeconds)
                    {
                        _ = EvictRoomAsync(slot, "max_duration_exceeded", null, null);
                        continue;
                    }

                    try
                    {
                        slot.Host.Tick(stepSeconds);
                        slot.ConsecutiveFaults = 0;
                    }
                    catch (Exception error)
                    {
                        slot.ConsecutiveFaults++;
                        if (slot.ConsecutiveFaults >= owner.maxConsecutiveFaults)
                        {
                            _ = EvictRoomAsync(slot, "consecutive_tick_faults", error, null);
                        }
                    }
                }
            }

            private async Task EvictRoomAsync(RoomSlot slot, string reason, Exception fault, TaskCompletionSource<bool> completion)
            {
                if (slot.Stopping)
                {
                    completion?.TrySetResult(false);
                    return;
                }

                slot.Stopping = true;
                try
                {
                    await slot.Host.StopAsync().ConfigureAwait(true);
                }
                catch (Exception stopError)
                {
                    fault = fault == null ? stopError : new AggregateException(fault, stopError);
                }
                finally
                {
                    rooms.Remove(slot.RoomId);
                    Interlocked.Exchange(ref roomCount, rooms.Count);
                }

                try
                {
                    owner.RoomEvicted?.Invoke(slot.RoomId, reason, fault);
                }
                catch (Exception)
                {
                    // Observers must not crash the shard worker thread.
                }

                completion?.TrySetResult(true);
            }

            private void DrainCommandsAndContext(HostSynchronizationContext syncContext)
            {
                for (int i = 0; i < 256 && commands.TryDequeue(out Action action); i++)
                {
                    action();
                }

                syncContext.Drain(256);
            }

            private void StopAllRoomsBlocking(HostSynchronizationContext syncContext)
            {
                var stopTasks = new List<Task>();
                foreach (RoomSlot slot in new List<RoomSlot>(rooms.Values))
                {
                    slot.Stopping = true;
                    stopTasks.Add(slot.Host.StopAsync());
                }

                Task all = Task.WhenAll(stopTasks);
                while (!all.IsCompleted)
                {
                    syncContext.Drain(256);
                    foreach (RoomSlot slot in new List<RoomSlot>(rooms.Values))
                    {
                        try
                        {
                            slot.Host.Tick(0);
                        }
                        catch (Exception)
                        {
                            // Best-effort drain during teardown.
                        }
                    }

                    if (!all.IsCompleted)
                    {
                        Thread.Sleep(1);
                    }
                }

                rooms.Clear();
                Interlocked.Exchange(ref roomCount, 0);
            }
        }

        private readonly ShardWorker[] shards;
        private readonly int tickRate;
        private readonly int dispatchBudgetPerTick;
        private readonly int maxConsecutiveFaults;
        private readonly TimeSpan? maxRoomDuration;
        private int disposed;

        /// <summary>Initializes a sharded battle host pool with dedicated worker threads.</summary>
        public ShardedBattleHostPool(
            int shardCount,
            int tickRate = 30,
            int dispatchBudgetPerTick = 64,
            int maxConsecutiveFaults = 3,
            TimeSpan? maxRoomDuration = null)
        {
            if (shardCount < 1 || shardCount > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(shardCount), "Shard count must be in the range 1..64.");
            }

            if (tickRate < 1 || tickRate > 240)
            {
                throw new ArgumentOutOfRangeException(nameof(tickRate), "Tick rate must be in the range 1..240.");
            }

            ArgumentOutOfRangeException.ThrowIfLessThan(dispatchBudgetPerTick, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxConsecutiveFaults, 1);

            if (maxRoomDuration.HasValue && maxRoomDuration.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRoomDuration));
            }

            this.tickRate = tickRate;
            this.dispatchBudgetPerTick = dispatchBudgetPerTick;
            this.maxConsecutiveFaults = maxConsecutiveFaults;
            this.maxRoomDuration = maxRoomDuration;

            shards = new ShardWorker[shardCount];
            for (int i = 0; i < shardCount; i++)
            {
                shards[i] = new ShardWorker(this, i);
            }
        }

        /// <summary>Raised when a room is evicted due to removal, duration limit, or repeated tick faults.</summary>
        public event Action<string, string, Exception> RoomEvicted;

        /// <summary>Gets the number of shard worker threads in this pool.</summary>
        public int ShardCount => shards.Length;

        /// <summary>Gets the total number of currently active rooms across all shards.</summary>
        public int ActiveRoomCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < shards.Length; i++)
                {
                    total += shards[i].RoomCount;
                }

                return total;
            }
        }

        /// <summary>Computes the deterministic FNV-1a shard index for <paramref name="roomId"/>.</summary>
        public int GetShardIndex(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                throw new ArgumentException("Room ID is required.", nameof(roomId));
            }

            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < roomId.Length; i++)
                {
                    hash ^= roomId[i];
                    hash *= 16777619u;
                }

                return (int)(hash % (uint)shards.Length);
            }
        }

        /// <summary>Creates and starts a room <see cref="GameHost"/> on its owning shard thread and returns the shard index.</summary>
        public Task<int> CreateRoomAsync(string roomId, Action<GameHost> configureHost, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(configureHost);

            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteCreateRoom(roomId, configureHost, completion, cancellationToken));
            return completion.Task;
        }

        /// <summary>Dispatches a callback lock-free onto the owning shard thread of <paramref name="roomId"/>.</summary>
        public Task EnqueueAsync(string roomId, Action<GameHost> action, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);

            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteCommand(roomId, action, completion, cancellationToken));
            return completion.Task;
        }

        /// <summary>Stops and removes <paramref name="roomId"/> from its owning shard.</summary>
        public Task<bool> RemoveRoomAsync(string roomId)
        {
            ThrowIfDisposed();
            int shardIndex = GetShardIndex(roomId);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            shards[shardIndex].Post(() => shards[shardIndex].ExecuteRemoveRoom(roomId, completion));
            return completion.Task;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            var stops = new Task[shards.Length];
            for (int i = 0; i < shards.Length; i++)
            {
                stops[i] = shards[i].StopAsync();
            }

            await Task.WhenAll(stops).ConfigureAwait(false);
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        }
    }

    /// <summary>Allocation metadata returned when a battle node opens a new authoritative room.</summary>
    public sealed class BattleRoomAllocation
    {
        /// <summary>Initializes a room allocation descriptor.</summary>
        public BattleRoomAllocation(string roomId, string battleNodeId, string endpoint, int shardIndex, DateTimeOffset createdUtc)
        {
            RoomId = roomId;
            BattleNodeId = battleNodeId;
            Endpoint = endpoint;
            ShardIndex = shardIndex;
            CreatedUtc = createdUtc.ToUniversalTime();
        }

        /// <summary>Gets the allocated room identifier.</summary>
        public string RoomId { get; }

        /// <summary>Gets the battle node identifier hosting this room.</summary>
        public string BattleNodeId { get; }

        /// <summary>Gets the battle node endpoint for client connections.</summary>
        public string Endpoint { get; }

        /// <summary>Gets the shard worker index assigned to this room.</summary>
        public int ShardIndex { get; }

        /// <summary>Gets the UTC creation timestamp.</summary>
        public DateTimeOffset CreatedUtc { get; }
    }

    /// <summary>
    /// Battle node coordinator connecting a <see cref="ShardedBattleHostPool"/> with cluster registration,
    /// signed admission verification, load reporting, and idempotent settlement submission.
    /// </summary>
    public sealed class BattleNodeCoordinator : IAsyncDisposable
    {
        private readonly IClusterRegistry registry;
        private readonly ISettlementLedger settlementLedger;
        private readonly byte[] signingSecret;
        private readonly int capacity;
        private int disposed;

        /// <summary>Initializes a battle node coordinator.</summary>
        public BattleNodeCoordinator(
            string nodeId,
            string endpoint,
            int capacity,
            byte[] signingSecret,
            IClusterRegistry registry,
            ISettlementLedger settlementLedger,
            int shardCount = 2,
            int tickRate = 30,
            int maxConsecutiveFaults = 3,
            TimeSpan? maxRoomDuration = null)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
            {
                throw new ArgumentException("Node ID is required.", nameof(nodeId));
            }

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                throw new ArgumentException("Endpoint is required.", nameof(endpoint));
            }

            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");
            }

            if (signingSecret == null || signingSecret.Length < 16)
            {
                throw new ArgumentException("Signing secret must be at least 16 bytes.", nameof(signingSecret));
            }

            NodeId = nodeId;
            Endpoint = endpoint;
            this.capacity = capacity;
            this.signingSecret = (byte[])signingSecret.Clone();
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.settlementLedger = settlementLedger ?? throw new ArgumentNullException(nameof(settlementLedger));
            Pool = new ShardedBattleHostPool(
                shardCount: shardCount,
                tickRate: tickRate,
                maxConsecutiveFaults: maxConsecutiveFaults,
                maxRoomDuration: maxRoomDuration);
        }

        /// <summary>Gets the unique identifier of this battle node.</summary>
        public string NodeId { get; }

        /// <summary>Gets the client-facing endpoint of this battle node.</summary>
        public string Endpoint { get; }

        /// <summary>Gets the underlying sharded battle host pool.</summary>
        public ShardedBattleHostPool Pool { get; }

        /// <summary>Registers this battle node in <see cref="IClusterRegistry"/>.</summary>
        public Task StartAsync(DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            var descriptor = new ClusterNodeDescriptor(
                NodeId,
                ClusterNodeRole.Battle,
                Endpoint,
                capacity,
                Pool.ActiveRoomCount,
                utcNow,
                utcNow);
            return registry.RegisterAsync(descriptor, cancellationToken);
        }

        /// <summary>Reports current active room count as node load to <see cref="IClusterRegistry"/>.</summary>
        public Task<bool> ReportHeartbeatAsync(DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            return registry.HeartbeatAsync(NodeId, Pool.ActiveRoomCount, utcNow, cancellationToken);
        }

        /// <summary>Allocates a new authoritative room <see cref="GameHost"/> on its shard and updates cluster load.</summary>
        public async Task<BattleRoomAllocation> AllocateRoomAsync(
            string roomId,
            Action<GameHost> configureHost,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            int shardIndex = await Pool.CreateRoomAsync(roomId, configureHost, cancellationToken).ConfigureAwait(false);
            await registry.HeartbeatAsync(NodeId, Pool.ActiveRoomCount, utcNow, cancellationToken).ConfigureAwait(false);
            return new BattleRoomAllocation(roomId, NodeId, Endpoint, shardIndex, utcNow);
        }

        /// <summary>Issues a signed admission token pinned to this battle node.</summary>
        public string IssueAdmissionToken(string roomId, string playerId, int seat, DateTimeOffset expiresUtc)
        {
            return ClusterAdmissionToken.Issue(roomId, playerId, seat, NodeId, expiresUtc, signingSecret);
        }

        /// <summary>Verifies an incoming client admission token against this battle node's secret and ID.</summary>
        public bool TryVerifyAdmission(string token, DateTimeOffset utcNow, out ClusterAdmissionClaim claim)
        {
            return ClusterAdmissionToken.TryVerify(token, signingSecret, utcNow, out claim, NodeId);
        }

        /// <summary>Dispatches a room mutation callback lock-free onto the room's owning shard thread.</summary>
        public Task DispatchToRoomAsync(string roomId, Action<GameHost> action, CancellationToken cancellationToken = default)
        {
            return Pool.EnqueueAsync(roomId, action, cancellationToken);
        }

        /// <summary>Submits an idempotent match settlement record to the cluster settlement ledger.</summary>
        public Task<bool> SubmitSettlementAsync(MatchSettlementRecord record, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(record);

            if (!string.Equals(record.BattleNodeId, NodeId, StringComparison.Ordinal))
            {
                throw new ArgumentException($"Settlement record battleNodeId '{record.BattleNodeId}' does not match coordinator '{NodeId}'.", nameof(record));
            }

            return settlementLedger.TryCommitAsync(record, cancellationToken);
        }

        /// <summary>Stops and removes a room and refreshes cluster load.</summary>
        public async Task<bool> CloseRoomAsync(string roomId, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            bool removed = await Pool.RemoveRoomAsync(roomId).ConfigureAwait(false);
            await registry.HeartbeatAsync(NodeId, Pool.ActiveRoomCount, utcNow, cancellationToken).ConfigureAwait(false);
            return removed;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            await registry.UnregisterAsync(NodeId).ConfigureAwait(false);
            await Pool.DisposeAsync().ConfigureAwait(false);
        }
    }
}
